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
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);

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

    // Verify management using only the unique dummy entry that this test just
    // created. Never reveal, copy or inspect the contents of a password field.
    static void RemoveTestEntry(string root, string marker, Action<bool, string> check)
    {
        using var owner = new BrowserProfile(true, root);
        // The standalone window has no WebDriver test defaults. Suppress the
        // first-run modal only for this disposable fixture. Never click through
        // a real user's privacy choices or enable telemetry for the test.
        File.AppendAllText(Path.Combine(owner.Folder, "user.js"), Environment.NewLine + """
            user_pref("browser.preonboarding.enabled", false);
            user_pref("datareporting.policy.dataSubmissionEnabled", false);
            user_pref("datareporting.healthreport.uploadEnabled", false);
            """ + Environment.NewLine);
        // Restrict the manager's list to this run's randomly named dummy entry.
        var options = FirefoxHost.LaunchOptions(owner.Folder, true);
        options.ArgumentList[^1] = "about:logins?filter=" + marker;
        using var launcher = Process.Start(options)!;
        try
        {
            IntPtr dialog = IntPtr.Zero;
            string lastStatus = "";
            void Status(string info)
            {
                if (info != lastStatus) Console.WriteLine(info);
                lastStatus = info;
            }
            bool IsFixture()
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || launcher.HasExited) return false;
                GetWindowThreadProcessId(foreground, out int pid);
                try
                {
                    using var process = Process.GetProcessById(pid);
                    if (!process.ProcessName.Equals("firefox", StringComparison.OrdinalIgnoreCase) ||
                        process.StartTime < launcher.StartTime)
                    {
                        Status("Waiting for the test browser to come forward");
                        return false;
                    }
                    var window = AutomationElement.FromHandle(foreground);
                    // Some Firefox builds expose the site and user as one accessible
                    // label rather than a separate ListItem or Text node.
                    bool page = window.Current.Name.Contains("Passwords") || window.Current.Name.Contains("Passwörter");
                    var labels = window.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition)
                        .Cast<AutomationElement>().Where(item => !item.Current.IsPassword).ToArray();
                    var names = labels.Select(item => item.Current.Name).ToArray();
                    bool own = names.Any(name => name.Contains(marker, StringComparison.OrdinalIgnoreCase));
                    bool loopback = names.Any(name => name.Contains("127.0.0.1"));
                    bool oneMatch = names.Any(name => name.Contains("1 of 1 password") || name.Contains("1 von 1 Passwort"));
                    var controls = labels.Where(item => item.Current.ControlType == ControlType.Button &&
                        !item.Current.IsOffscreen).Select(item => item.Current.Name);
                    Status($"Manager title={page}, local={loopback}, marker={own}, matched={oneMatch}, " +
                        $"actions={string.Join(", ", controls)}");
                    if (!page || !loopback || !(oneMatch || own)) return false;
                    dialog = foreground;
                    return true;
                }
                catch (Exception ex) when (ex is ElementNotAvailableException or ArgumentException or COMException)
                { return false; }
            }
            check(Eventually(IsFixture), "native management window displays the unique loopback fixture");
            bool ClickRemove(bool confirm)
            {
                if (dialog != GetForegroundWindow()) return false;
                var window = AutomationElement.FromHandle(dialog);
                var controls = window.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button))
                    .Cast<AutomationElement>().Where(item => !item.Current.IsOffscreen && item.Current.IsEnabled).ToList();
                bool HasLabel(params string[] labels) => controls.Any(item => labels.Contains(item.Current.Name));
                Status("Test profile actions: " + string.Join(", ", controls.Select(item => item.Current.Name)));
                if (confirm != HasLabel("Cancel", "Abbrechen")) return false;
                var buttons = controls.Where(item => item.Current.Name is "Remove" or "Delete" or "Entfernen" or "Löschen").ToList();
                if (buttons.Count != 1 || !buttons[0].TryGetCurrentPattern(InvokePattern.Pattern, out var pattern)) return false;
                ((InvokePattern)pattern).Invoke();
                return true;
            }
            check(Eventually(() => ClickRemove(false)), "native removal offered for synthetic entry");
            check(Eventually(() => ClickRemove(true)), "Firefox asks for confirmation before deleting fixture");
            Pump(1200);
            check(PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero) && launcher.WaitForExit(15000),
                "password management window closes normally");
        }
        finally
        {
            if (!launcher.HasExited)
            {
                launcher.Kill(entireProcessTree: true);
                launcher.WaitForExit(5000);
            }
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        using var site = new Fixture();
        var root = Directory.CreateTempSubdirectory("PanelPilot kiosk test ");
        try
        {
            var preset = new Configuration([new PanelSpec("Local", site.Url + "signin", Mode: "domain")],
                PersistSession: true, PasswordManager: true, AutoFillPasswords: true);
            string marker = "fixture" + Guid.NewGuid().ToString("N")[..12];
            foreach (string step in new[] { "save", "fill", "manual", "removed" })
            {
                if (step == "removed") RemoveTestEntry(root.FullName, marker, check);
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
                    var keys = (marker + "\uE004local-example-only\uE007").SelectMany(c => new[] {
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
                        step == "manual" ? "manual mode leaves both fields blank on the same form" :
                        "with autofill re-enabled the removed test login is gone");
                }
            }
        }
        finally
        {
            // Firefox's content processes can still be releasing file handles.
            for (int attempt = 0; ; attempt++)
            {
                try { root.Delete(true); break; }
                catch (IOException) when (attempt < 40) { Thread.Sleep(125); }
            }
        }
    }
}
