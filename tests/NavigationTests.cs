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
        check(!previous.PasswordManager && !previous.AutoFillPasswords &&
            !config.PasswordManager && !config.AutoFillPasswords, "persistent sessions alone never opt into passwords");
        foreach (var setting in new[] {
            "\"passwordManager\":true", "\"persistSession\":true,\"autoFillPasswords\":true"
        })
        {
            try
            {
                Configuration.Parse("{" + setting + ",\"panels\":[{\"name\":\"A\",\"url\":\"demo:clock\"}]}");
                throw new Exception("Invalid password combination accepted");
            }
            catch (InvalidDataException) { check(true, "reject inconsistent password options"); }
        }
        CheckSetup(check);
    }

    static void CheckSetup(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("PanelPilot setup ");
        try
        {
            string path = Path.Combine(folder.FullName, "panels.json");
            string before = """
                {"monitor":2,"panels":[
                    {"name":"MCDU","url":"http://localhost:8380/interfaces/mcdu"},
                    {"name":"Flugpläne","url":"https://www.simbrief.com/system/","allow":["https://host.test/legacy"]},
                    {"name":"Uhr","url":"demo:clock"}]}
                """;
            File.WriteAllText(path, before);
            string? backup = SimBriefSetup.Apply(path);
            check(backup != null && File.ReadAllText(backup) == before, "SimBrief setup preserves original configuration in backup");
            var result = Configuration.Parse(File.ReadAllText(path));
            check(result.Monitor == 2 && result.PersistSession && result.Panels.Length == 3 &&
                result.Panels[0].Mode == "strict" && result.Panels[2].IsDemo, "retain monitor, other panels and order");
            var site = result.Panels[1];
            check(site.Name == "Flugpläne" && site.Url == "https://www.simbrief.com/system/" &&
                site.Permits("https://host.test/legacy"), "preserve existing SimBrief label, URL and permissions");
            check(site.Permits("https://identity.api.navigraph.com/connect/authorize?state=dynamic") &&
                !site.Permits("https://navigraph.com.example.test"), "setup enables only intended provider domains");
            check(SimBriefSetup.Apply(path) == null, "applying preset twice is a no-op");
            File.WriteAllText(path, """{"panels":[{"name":"SimBrief","url":"https://othersimbrief.com/"}]}""");
            SimBriefSetup.Apply(path);
            result = Configuration.Parse(File.ReadAllText(path));
            check(result.Panels.Length == 2 && result.Panels[0].Mode == "strict" && result.Panels[1].Name == "SimBrief 2",
                "add missing panel without trusting a similarly named domain");
            File.WriteAllText(path, "{bad");
            try { SimBriefSetup.Apply(path); throw new Exception("Invalid user file overwritten"); }
            catch (System.Text.Json.JsonException) { check(File.ReadAllText(path) == "{bad", "invalid config untouched"); }
            File.Delete(path);
            SimBriefSetup.Apply(path);
            check(Configuration.Parse(File.ReadAllText(path)).Panels[0].Mode == "domain", "new configuration from built-in example");
            File.WriteAllText(path, before);
            var backup2 = SimBriefSetup.Apply(path, SimBriefSetup.Setup.WithPasswords);
            string enabled = File.ReadAllText(path);
            var changed = Configuration.Parse(enabled);
            check(backup2 != null && File.ReadAllText(backup2) == before && changed.Monitor == 2 &&
                changed.Panels.Length == 4 && changed.Panels[1].Name == "Flugpläne", "upgrade keeps panels, monitor and backup");
            check(changed.PersistSession && changed.PasswordManager && changed.AutoFillPasswords, "explicit Firefox save and fill");
            var charts = changed.Panels[^1];
            check(charts.Url == "https://charts.navigraph.com/" && charts.Mode == "domain" &&
                charts.Permits("https://identity.api.navigraph.com/connect/authorize?state=dynamic") &&
                charts.Permits("https://charts.navigraph.com/return?code=example") &&
                !charts.Permits("https://navigraph.com.example.test") && !charts.Permits("http://charts.navigraph.com/") &&
                !charts.Permits("about:logins"), "Charts and provider redirects stay constrained");
            check(SimBriefSetup.Apply(path, SimBriefSetup.Setup.WithPasswords) == null &&
                SimBriefSetup.Apply(path) == null && File.ReadAllText(path) == enabled, "idempotent setup including legacy shortcut");
            SimBriefSetup.Apply(path, SimBriefSetup.Setup.SessionsOnly);
            changed = Configuration.Parse(File.ReadAllText(path));
            check(changed.PersistSession && !changed.PasswordManager && !changed.AutoFillPasswords &&
                changed.Panels.Length == 4, "sessions-only choice turns both options off");
            File.WriteAllText(path, """
                {"panels":[{"name":"Karten","url":"https://charts.navigraph.com/flight/42","mode":"domain",
                "domains":["https://also.test"]},{"name":"Navigraph","url":"https://navigraph.com/"}]}
                """);
            SimBriefSetup.Apply(path, SimBriefSetup.Setup.WithPasswords);
            changed = Configuration.Parse(File.ReadAllText(path));
            check(changed.Panels.Length == 3 && changed.Panels[0].Name == "Karten" &&
                changed.Panels[0].Url.EndsWith("/flight/42") && changed.Panels[0].Permits("https://also.test/path") &&
                changed.Panels[1].Mode == "strict", "only Charts entries merge and retain custom routes");
            File.Delete(path);
            SimBriefSetup.Apply(path, SimBriefSetup.Setup.SessionsOnly);
            changed = Configuration.Parse(File.ReadAllText(path));
            check(changed.Panels.Length == 4 && !changed.PasswordManager && !changed.AutoFillPasswords,
                "fresh no-password setup overrides preset defaults");
            foreach (var (save, fill) in new[] { (true, true), (true, false), (false, false) })
            {
                var location = Directory.CreateDirectory(Path.Combine(folder.FullName, "options")).FullName;
                using var settings = new FirefoxHost(changed with { PasswordManager = save, AutoFillPasswords = fill }, location);
                settings.PrepareProfile();
                var js = File.ReadAllText(Path.Combine(settings.Profile, "user.js"));
                check(js.Contains($"user_pref(\"signon.rememberSignons\", {save.ToString().ToLowerInvariant()});") &&
                    js.Contains($"user_pref(\"signon.autofillForms\", {fill.ToString().ToLowerInvariant()});") &&
                    js.Contains("user_pref(\"signon.autofillForms.http\", false);"), $"Firefox preferences save={save}, fill={fill}");
            }
        }
        finally { folder.Delete(true); }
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
            using (var host = new FirefoxHost(config, root.FullName))
            {
                folder = host.Profile;
                try
                {
                    using var duplicate = new FirefoxHost(config, root.FullName);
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
                using var host = new FirefoxHost(config with { PersistSession = persistent }, root.FullName);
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
