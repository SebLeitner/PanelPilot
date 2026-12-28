using System.Runtime.InteropServices;
using System.Text.Json;
using PanelPilot;

internal static class Tests
{
    static int checks;
    static void Check(bool success, string name)
    {
        if (!success) throw new Exception("FAIL " + name);
        Console.WriteLine($"OK {++checks}  {name}");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args is ["--package", var output])
                PackageTest.Run(output, Check);
            else if (args is ["--sessions"])
                NavigationTests.RunAsync(Check).GetAwaiter().GetResult();
            else if (args is ["--passwords"])
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                PasswordTests.Run(Check);
            }
            else if (args is ["--without-sdk"])
            {
                using var clock = new SimConnectClock();
                Check(clock.Poll(0) is { Status: "SimConnect.dll fehlt", Utc: "--:--:--", Local: "--:--:--" },
                    "missing optional library leaves both simulator clocks blank");
            }
            else if (args.Contains("--firefox"))
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                bool fixture = args.Contains("--fixture");
                if (fixture) CheckNativeClock();
                Smoke(fixture);
            }
            else Unit();
            Console.WriteLine($"{checks} checks passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void Unit()
    {
        NavigationTests.CheckRules(Check);
        int selected = 0;
        using (var remote = new PanelRemote(["Clock", "My Panel", "Clock"], () => selected,
            i => { selected = i; return Task.CompletedTask; }, "PanelPilot.Test." + Guid.NewGuid()))
        {
            string Send(string line) => remote.ExecuteAsync(line).GetAwaiter().GetResult();
            Check(Send("previous").Contains("\"active\":3"), "wrap previous");
            Check(Send("next").Contains("\"active\":1"), "wrap next");
            Check(Send("name my panel").Contains("\"active\":2"), "name with spaces");
            Check(Send("select 0").Contains("invalid_index") && Send("select 4").Contains("invalid_index") &&
                Send("name Clock").Contains("ambiguous_name") && Send("name abc").Contains("unknown_name") &&
                Send("open https://example.com").Contains("unknown_command") && selected == 1, "reject invalid requests");
            Check(Send("list").Contains("My Panel") && selected == 1, "list without switching");
        }
        Check(ClockReading.FromSeconds(86400, 0) is { Utc: "00:00:00", Local: "00:00:00" }, "clock midnight");
        Check(ClockReading.FromSeconds(86399.99, 3600.1) is { Utc: "23:59:59", Local: "01:00:00" }, "seconds and time zone rollover");
        foreach (double value in new[] { -1d, 86401d, double.NaN, double.PositiveInfinity })
            Check(ClockReading.FromSeconds(value, 0) == null && ClockReading.FromSeconds(0, value) == null,
                "invalid simulator sample rejected");
        Check(ClockReading.Unavailable("offline") is { Utc: "--:--:--", Local: "--:--:--" }, "no PC time fallback");
        var config = Configuration.Parse("""
            {"panels":[{"name":"MCDU","url":"http://localhost:8380/interfaces/mcdu",
                "allow":["https://host.test:443/login?id=A"]}]}
            """);
        var panel = config.Panels.Single();
        Check(panel.Permits("http://LOCALHOST:8380/interfaces/mcdu#left"), "host case and fragment");
        Check(panel.Permits("https://host.test/login?id=A"), "explicit secondary URL");
        foreach (var url in new[] {
            "http://localhost:8381/interfaces/mcdu", "https://localhost:8380/interfaces/mcdu",
            "http://localhost.evil.test:8380/interfaces/mcdu", "http://localhost:8380/interfaces/mcdu/x",
            "http://localhost:8380/interfaces/MCDU", "http://localhost:8380/interfaces/mcdu?mode=new",
            "https://host.test/login?id=a", "https://host.test/login?id=A&next=test",
            "http://a:b@localhost:8380/interfaces/mcdu", "file:///C:/test.html",
            "about:blank", "data:text/html,test", "javascript:void(0)", "http:\\\\example.org",
            "demo:clock", "not a URL" })
            Check(!panel.Permits(url), "deny " + url);
        foreach (var json in new[] {
            "{}", "null", """{"panels":[]}""", """{"panels":[null]}""",
            """{"panels":[{"name":"X","url":"file:///a"}]}""",
            """{"panels":[{"name":"X","url":"demo:bad"}]}""",
            """{"panels":[{"name":"X","url":"demo:clock","allow":[null]}]}""",
            """{"panels":[{"name":"X","url":"https://a.org","url":"https://b.org"}]}""",
            """{"panels":[{"name":"x","url":"https://a.org"},{"name":"X","url":"https://b.org"}]}""",
            """{"panels":[{"name":" ","url":"http://localhost:8000"}]}""",
            """{"panels":[{"name":"Test","url":"http://localhost:8000","alow":[]}]}""",
            """{"monitor":0,"panels":[{"name":"Test","url":"http://localhost:8000"}]}"""
        })
        {
            try { Configuration.Parse(json); throw new Exception("Invalid JSON accepted: " + json); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException)
            { Check(true, "reject invalid configuration"); }
        }
        var demo = Configuration.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "panels.json")));
        Check(demo.Panels.Length == 2 && demo.Panels.All(p => p.IsDemo), "packaged offline examples");
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr handle, uint cmd);

    static void CheckNativeClock()
    {
        using var clock = new SimConnectClock();
        var sample = clock.Poll(0);
        Check(sample is { Utc: "23:59:59", Local: "07:59:59" }, "native x64 Zulu and local time request: " + sample);
        Check(clock.Poll(5000) == sample, "sample does not drift toward PC time");
        Check(clock.Poll(6000).Utc == "--:--:--", "stale sample cleared");
        Check(clock.Poll(10500).Status == "Keine aktuellen Zeitdaten", "wait before reconnecting");
        Check(clock.Poll(11000).Status == "Warte auf MSFS", "simulator quit handled");
        Check(clock.Poll(16000) is { Utc: "01:02:03", Local: "09:02:03" }, "automatic reconnect after time change");
    }

    static void Smoke(bool fixture)
    {
        using var server = new Fixture();
        var config = new Configuration([
            new PanelSpec("A", server.Url + "a", [server.Url + "redirect"]),
            new PanelSpec("B", server.Url + "b"),
            new PanelSpec("Notizblock", "demo:notes"),
            new PanelSpec("Borduhr", "demo:clock")
        ]);
        string profile;
        using (var host = new FirefoxHost(config))
        {
            profile = host.Profile;
            var session = new PanelSession(host, config);
            Task.Run(async () =>
            {
                await host.StartAsync();
                Console.WriteLine("Firefox connected.");
                await session.OpenAsync();
                Console.WriteLine("Panels configured.");
            }).GetAwaiter().GetResult();

            void WaitUntil(Func<bool> done, string description)
            {
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (timer.Elapsed.TotalSeconds < 12)
                {
                    Application.DoEvents();
                    if (session.Error is not null) throw session.Error;
                    if (host.Client.Reader.IsFaulted) throw host.Client.Reader.Exception!;
                    if (session.Closed || !host.Running) throw new Exception("Firefox closed unexpectedly");
                    if (done()) { Check(true, description); return; }
                    Thread.Sleep(80);
                }
                Console.WriteLine(string.Join(", ", Enumerable.Range(0, 4).Select(session.State)));
                throw new TimeoutException(description);
            }

            string Eval(int index, string expression)
            {
                var reply = host.Client.CallAsync("script.evaluate", new {
                    expression, target = new { context = session.Context(index) }, awaitPromise = true
                }).GetAwaiter().GetResult();
                if (reply.GetProperty("type").GetString() != "success")
                    throw new Exception(reply.ToString());
                return reply.GetProperty("result").GetProperty("value").ToString();
            }

            using var bar = new PanelBar(host, session, config);
            bar.ShowAboveFirefox();
            WaitUntil(() => Enumerable.Range(0, 4).All(i => session.State(i) == PanelState.Ready),
                "all four tabs load at startup");
            Check(GetWindow(bar.Handle, 4) == IntPtr.Zero && bar.ShowInTaskbar, "PanelPilot has its own taskbar window");
            Check(bar.Bounds.Width == Screen.FromHandle(host.Window).Bounds.Width, "toolbar spans monitor");
            var geometry = Eval(0, "JSON.stringify([outerWidth, outerHeight, innerWidth, innerHeight, screen.width, screen.height, devicePixelRatio])");
            Console.WriteLine("Geometry " + geometry);
            Check(Eval(0, "String(outerWidth === screen.width && outerHeight === screen.height)") == "true", "fullscreen");
            Check(Eval(0, "String(Math.abs(outerHeight - innerHeight - 52) <= 2)") == "true",
                "52 CSS pixels clear for the toolbar");
            Check(Eval(0, "document.title") == "A" && Eval(1, "document.title") == "B", "both local sites ready");
            WaitUntil(() => Eval(0, "document.body.dataset.loaded || '-'") == "yes", "ordinary fetch allowed");
            Check(Eval(2, "String(!document.querySelector('#notes').hidden)") == "true", "offline notes");
            Check(Eval(3, "String(!document.querySelector('#clock').hidden)") == "true", "offline clock");
            using var feed = fixture ? new ClockFeed(host, session, config) : null;
            if (fixture)
            {
                WaitUntil(() => Eval(3, "document.getElementById('simUtc').textContent") == "01:02:03" &&
                    Eval(3, "document.getElementById('simLocal').textContent") == "09:02:03",
                    "native simulator samples reach both fields in the Firefox clock");
                Check(Eval(3, "document.querySelector('#simStatus').textContent") == "Verbunden", "connection state visible");
                WaitUntil(() => Eval(3, "String(document.querySelector('#utc').textContent === new Date().toISOString().slice(11,16))") == "true",
                    "real UTC remains independent");
                Check(Eval(3, "String(document.documentElement.scrollWidth <= innerWidth && document.documentElement.scrollHeight <= innerHeight)") == "true",
                    "dual clocks fit kiosk viewport");
                session.ReloadAsync(3).GetAwaiter().GetResult();
                WaitUntil(() => session.State(3) == PanelState.Ready &&
                    Eval(3, "document.getElementById('simUtc').textContent") == "01:02:03",
                    "clock reconnects after page reload");
            }
            Eval(3, "document.querySelector('#toggle').click(); 'started'");
            WaitUntil(() => Eval(3, "document.querySelector('#elapsed').textContent") != "00:00:00", "clock keeps running in background");
            Eval(2, "document.querySelector('textarea').value = 'note'");
            session.ReloadAsync(2).GetAwaiter().GetResult();
            WaitUntil(() => session.State(2) == PanelState.Ready &&
                Eval(2, "document.querySelector('textarea').value") == "", "reload resets offline panel");
            Eval(0, "document.querySelector('input').value = 'saved'");
            void Press(string title) => bar.Controls.OfType<Button>().Single(b => b.Text == title).PerformClick();
            Press("B");
            WaitUntil(() => Eval(1, "document.visibilityState") == "visible", "switch to B");
            Press("A");
            WaitUntil(() => Eval(0, "document.visibilityState") == "visible", "switch back to A");
            Check(Eval(0, "document.querySelector('input').value") == "saved", "form state retained");

            foreach (string target in new[] { "blocked", "redirect" })
            {
                Eval(0, $"location.href = '/{target}'");
                WaitUntil(() => session.State(0) == PanelState.Blocked, "block " + target);
                Press("Startseite des Panels neu laden");
                WaitUntil(() => session.State(0) == PanelState.Ready, "recover from " + target);
            }
            Check(server.Redirected && !server.ForbiddenHit, "redirect followed only to approved endpoint");
            Eval(0, "!!window.open('/blocked', '_blank') + ''");
            Thread.Sleep(500);
            var tree = host.Client.CallAsync("browsingContext.getTree", new { maxDepth = 0 }).GetAwaiter().GetResult();
            Check(tree.GetProperty("contexts").GetArrayLength() == 4 && !server.ForbiddenHit,
                "no extra popup or forbidden HTTP request");
            bar.Close();
        }
        Check(!Directory.Exists(profile), "temporary profile removed");
    }
}
