using System.Text.Json;
using PanelPilot;

internal static class NavigationTests
{
    internal static void CheckRules(Action<bool, string> check)
    {
        var config = Configuration.Parse("""
            {"persistSession":true,"panels":[
                {"name":"Site","url":"https://www.simbrief.com/home/","mode":"domain",
                 "domains":["https://navigraph.com","https://*.navigraph.com","https://simbrief.com"]},
                {"name":"Free","url":"https://a.test/","mode":"free"}]}
            """);
        var site = config.Panels[0];
        check(config.PersistSession, "explicit persistent profile");
        check(site.Permits("https://www.simbrief.com/system/login.php"), "same site, different path");
        check(site.Permits("https://IDENTITY.api.navigraph.com:443/connect/authorize?state=a%2Bb&return=%2F"),
            "nested provider host with dynamic parameters");
        check(site.Permits("https://simbrief.com/callback?state=xyz#ok"), "return with query and fragment");
        foreach (var url in new[] {
            "http://www.simbrief.com/home/", "https://navigraph.com:9443/",
            "https://evilnavigraph.com", "https://navigraph.com.other.test/",
            "https://other.test/?url=https://navigraph.com", "https://navigraph.com@other.test/",
            "https://www.simbrief.com.other.test/", "https://other.test/"
        }) check(!site.Permits(url), "domain refuses " + url);
        check(config.Panels[1].Permits("http://different.test:8380/path?view=1"), "free crosses sites");
        foreach (var url in new[] { "about:config", "javascript:void(0)", "data:text/html,test",
            "file:///C:/test", "ftp://example.org", "https://user:pass@host.test" })
            check(!config.Panels[1].Permits(url), "free still denies unsafe or non-web URL");
        check(PanelSpec.DisplayOrigin("https://example.test/secret?state=hidden#frag") == "https://example.test",
            "origin labels omit path, query and fragment");
        foreach (string rule in new[] { "https://*.com", "https://*", "https://*.127.0.0.1",
            "https://foo.*.test", "https://site.test/path", "https://site.test/?x", "https://a@b.test",
            "https://site.test/#", "https://site.test//", "site.test" })
            check(!PanelSpec.IsDomainRule(rule), "reject malformed rule " + rule);

        foreach (var entry in new[] {
            """{"name":"a","url":"https://test.dev","mode":"open"}""",
            """{"name":"a","url":"https://test.dev","domains":["https://test.net"]}""",
            """{"name":"a","url":"https://test.dev","mode":"domain","domains":[null]}""",
            """{"name":"a","url":"demo:clock","mode":"free"}"""
        })
        {
            try { Configuration.Parse("{\"panels\":[" + entry + "]}"); throw new Exception("Invalid rule accepted"); }
            catch (InvalidDataException) { check(true, "reject ambiguous panel"); }
        }
        var previous = Configuration.Parse("""{"panels":[{"name":"a","url":"https://a.test"}]}""");
        check(!previous.PersistSession && !previous.Panels[0].Permits("https://a.test/new"),
            "old configuration stays strict and temporary");
    }

    static async Task<string> Eval(FirefoxHost host, string context, string expression)
    {
        var reply = await host.Client.CallAsync("script.evaluate", new {
            expression, target = new { context }, awaitPromise = false
        });
        if (reply.GetProperty("type").GetString() != "success")
            throw new Exception(reply.ToString());
        var result = reply.GetProperty("result");
        return result.TryGetProperty("value", out var value) ? value.ToString() : "";
    }

    internal static async Task RunAsync(Action<bool, string> check)
    {
        using var site = new Fixture();
        using var provider = new Fixture();
        using var third = new Fixture();
        string providerUrl = provider.Url.Replace("127.0.0.1", "localhost");
        provider.Partner = site.Url;
        site.Partner = providerUrl;
        var config = new Configuration([
            new PanelSpec("Site", site.Url + "home", Mode: "domain", Domains: [providerUrl]),
            new PanelSpec("Free", site.Url + "b", Mode: "free"),
            new PanelSpec("Locked", site.Url + "b")
        ], PersistSession: true);
        var root = Directory.CreateTempSubdirectory("PanelPilot Profile Test ");
        try
        {
            string folder;
            using (var host = new FirefoxHost(true, root.FullName))
            {
                folder = host.Profile;
                try
                {
                    using var duplicate = new FirefoxHost(true, root.FullName);
                    throw new Exception("Duplicate persistent profile opened");
                }
                catch (InvalidOperationException) { check(true, "second instance refuses busy profile"); }

                await host.StartAsync();
                var session = new PanelSession(host, config);
                await session.OpenAsync();
                string main = session.Context(0);
                async Task Wait(Func<Task<bool>> condition, string name)
                {
                    for (int attempt = 0; attempt < 100; attempt++)
                    {
                        if (session.Error != null) throw session.Error;
                        if (!host.Running || session.Closed) throw new Exception("Kiosk closed during " + name);
                        if (await condition()) { check(true, name); return; }
                        await Task.Delay(100);
                    }
                    throw new TimeoutException($"{name}: {session.State(0)}, {session.Origin(0)}, blocked {session.DeniedOrigin(0)}, child {session.Child(0) != null}");
                }
                Task WaitTitle(string title) => Wait(async () => session.State(0) == PanelState.Ready &&
                    await Eval(host, main, "document.title") == title, title);
                await WaitTitle("First visit");
                await Eval(host, main, "document.querySelector('#signin').click()");
                await WaitTitle("Consent");
                check(session.Origin(0) == providerUrl.TrimEnd('/'), "provider origin only, no query parameters");
                await Eval(host, main, "document.querySelector('form').requestSubmit()");
                await WaitTitle("Complete");
                check(session.Origin(0) == site.Url.TrimEnd('/'), "return to original domain in same panel");

                await Eval(host, main, $"location.href='{third.Url}blocked?test=1'");
                await Wait(() => Task.FromResult(session.State(0) == PanelState.Blocked), "unapproved origin blocked");
                check(!third.ForbiddenHit && session.DeniedOrigin(0) == third.Url.TrimEnd('/'), "no forbidden HTTP request or query in label");
                await Eval(host, session.Context(1), $"location.href='{third.Url}b'");
                await Wait(() => Task.FromResult(session.Origin(1) == third.Url.TrimEnd('/') &&
                    session.State(1) == PanelState.Ready), "free panel reaches third origin");
                await Eval(host, session.Context(2), $"location.href='{site.Url}blocked'");
                await Wait(() => Task.FromResult(session.State(2) == PanelState.Blocked),
                    "strict panel does not inherit domain permission");
                check(!site.ForbiddenHit, "strict block precedes network");
                await host.Client.CallAsync("browsingContext.navigate", new { context = main, url = site.Url + "opener", wait = "complete" });
                await session.SelectAsync(0);
                await host.Client.CallAsync("input.performActions", new {
                    context = main, actions = new[] { new {
                        type = "pointer", id = "test-pointer", parameters = new { pointerType = "mouse" },
                        actions = new object[] {
                            new { type = "pointerMove", x = 25, y = 25, duration = 0 },
                            new { type = "pointerDown", button = 0 },
                            new { type = "pointerUp", button = 0 }
                        }
                    } }
                });
                await Wait(async () => session.Child(0) is string child && session.State(0) == PanelState.Ready &&
                    await Eval(host, child, "document.title") == "Popup", "allowed sign-in window stays attached to its panel");
                await Eval(host, session.Child(0)!, $"location.href='{third.Url}blocked'");
                await Wait(() => Task.FromResult(session.State(0) == PanelState.Blocked), "sign-in window inherits origin rules");
                check(!third.ForbiddenHit, "popup could not escape allowlist");
                await session.ReloadAsync(0);
                await Wait(() => Task.FromResult(session.Child(0) == null && !session.Closed), "dismiss child without closing kiosk");
            }
            check(Directory.Exists(folder), "persistent profile retained after exit");
            File.WriteAllText(Path.Combine(folder, "WebDriverBiDiServer.json"), """{"ws_port":1}""");
            foreach (bool persistent in new[] { true, false })
            {
                using var host = new FirefoxHost(persistent, root.FullName);
                await host.StartAsync();
                var session = new PanelSession(host, config with { PersistSession = persistent });
                await session.OpenAsync();
                for (int i = 0; i < 100 && session.State(0) != PanelState.Ready; i++) await Task.Delay(100);
                string tab = session.Context(0);
                check(await Eval(host, tab, "document.title") == (persistent ? "Restored" : "First visit"),
                    persistent ? "persistent HTTP-only cookie survives Firefox restart" : "temporary mode does not read stored cookie");
                check(await Eval(host, tab, "localStorage.getItem('test-view') || 'empty'") == (persistent ? "dark" : "empty"),
                    persistent ? "local storage survives restart" : "temporary mode has separate local storage");
            }
        }
        finally { root.Delete(true); }
    }
}
