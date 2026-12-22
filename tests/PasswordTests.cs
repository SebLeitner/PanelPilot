using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using PanelPilot;

// Only the disposable Firefox process started for this test and a loopback
// form are used. No access to existing profiles or stored credential values.
internal static class PasswordTests
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out int processId);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);

    static void Pump(int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(25); } while (clock.ElapsedMilliseconds < milliseconds);
    }

    static bool Eventually(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 12)
        {
            Pump(100);
            if (done()) return true;
        }
        return false;
    }

    static bool SaveTestEntry(int pid, int belowBar)
    {
        var owned = new PropertyCondition(AutomationElement.ProcessIdProperty, pid);
        var button = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
        var seen = new HashSet<string>();
        return Eventually(() =>
        {
            try
            {
                foreach (AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children, owned))
                {
                    foreach (AutomationElement item in window.FindAll(TreeScope.Descendants, button))
                    {
                        var info = item.Current;
                        if (info.IsOffscreen) continue;
                        if (seen.Add(info.Name)) Console.WriteLine($"Firefox test button: {info.Name}");
                        if (info.Name is not ("Save" or "Save password" or "Speichern" or "Passwort speichern")) continue;
                        var r = info.BoundingRectangle;
                        if (r.IsEmpty || !info.IsEnabled || r.Top < belowBar) continue;
                        var point = new Point((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
                        GetWindowThreadProcessId(WindowFromPoint(point), out int owner);
                        if (owner != pid) continue;
                        if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var pattern))
                        {
                            ((InvokePattern)pattern).Invoke();
                            return true;
                        }
                    }
                }
            }
            catch (ElementNotAvailableException) { }
            return false;
        });
    }

    internal static void Run(Action<bool, string> check)
    {
        using var site = new Fixture();
        var root = Directory.CreateTempSubdirectory("PanelPilot kiosk test ");
        try
        {
            var preset = new Configuration([new PanelSpec("Local", site.Url + "signin", Mode: "domain")],
                PersistSession: true, PasswordManager: true, AutoFillPasswords: true);
            foreach (string step in new[] { "save", "fill", "manual" })
            {
                var config = preset with { AutoFillPasswords = step != "manual" };
                using var host = new FirefoxHost(config, root.FullName);
                var session = new PanelSession(host, config);
                Task.Run(async () => { await host.StartAsync(); await session.OpenAsync(); }).GetAwaiter().GetResult();
                using var bar = new PanelBar(host, session, config);
                bar.ShowAboveFirefox();
                check(Eventually(() => session.State(0) == PanelState.Ready), $"loopback form ready for {step}");
                string context = session.Context(0);
                bool Test(string expression)
                {
                    var reply = host.Client.CallAsync("script.evaluate", new {
                        expression, target = new { context }, awaitPromise = false
                    }).GetAwaiter().GetResult();
                    return reply.GetProperty("type").GetString() == "success" &&
                        reply.GetProperty("result").GetProperty("value").GetBoolean();
                }
                bool Filled() => Test("document.querySelectorAll('input:autofill').length === 2");
                check(Test("isSecureContext && outerHeight === screen.height"), "trustworthy local form in full screen");
                if (step == "save")
                {
                    var options = FirefoxHost.LaunchOptions(host.Profile, true).ArgumentList;
                    check(options.Contains("about:logins") && options.Contains(host.Profile) &&
                        !options.Contains("--remote-debugging-port"), "management launches only native Firefox without WebDriver");
                    Pump(1000);
                    check(!Filled() && Test("document.querySelector('#user').focus(); document.activeElement.id === 'user'"),
                        "isolated profile starts with blank local form");
                    // Type synthetic test data through Firefox's normal user input path.
                    var keys = "sample\uE004local-example-only\uE007".SelectMany(c => new[] {
                        new { type = "keyDown", value = c.ToString() }, new { type = "keyUp", value = c.ToString() }
                    }).ToArray();
                    host.Client.CallAsync("input.performActions", new {
                        context, actions = new[] { new { type = "key", id = "fixture", actions = keys } }
                    }).GetAwaiter().GetResult();
                    check(Eventually(() => session.State(0) == PanelState.Ready && Test("document.title === 'Local result'")),
                        "local form submission completed");
                    Pump(1800);
                    GetWindowThreadProcessId(host.Window, out int pid);
                    check(SaveTestEntry(pid, bar.Bottom), "native Firefox save prompt accessible below the panel bar");
                    Pump(1400);
                }
                else if (step == "fill")
                    check(Eventually(Filled), "Firefox autofills both fields after kiosk restart");
                else
                {
                    Pump(2000);
                    check(Test("document.querySelectorAll('input:autofill').length === 0"),
                        "manual mode leaves both fields blank on the same form");
                }
            }
        }
        finally { root.Delete(true); }
    }
}
