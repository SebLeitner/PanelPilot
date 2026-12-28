using System.Diagnostics;
using System.Runtime.InteropServices;

// Exercise the actual single-file WinExe, including its entry point, resources,
// working directory independence and shutdown, with only the packaged files.
internal static class PackageTest
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? windowClass, string? title);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr handle, out int processId);

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr handle, uint cmd);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    static extern IntPtr GetDlgItem(IntPtr dialog, int id);

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle, int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr handle, uint flags);

    static bool Eventually(Func<bool> done)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < 6)
        {
            Application.DoEvents();
            if (done()) return true;
            Thread.Sleep(80);
        }
        return false;
    }

    static IntPtr FindBar(int pid)
    {
        IntPtr hwnd = IntPtr.Zero;
        while ((hwnd = FindWindowEx(IntPtr.Zero, hwnd, null, "PanelPilot")) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(hwnd, out int owner);
            if (owner == pid && IsWindowVisible(hwnd) && GetWindow(hwnd, 4) == IntPtr.Zero) return hwnd;
        }
        return IntPtr.Zero;
    }

    static void CheckSetup(string output, string exe, Action<bool, string> check, bool charts)
    {
        string folder = Path.GetDirectoryName(exe)!;
        string path = Path.Combine(folder, "panels.json");
        string original = File.ReadAllText(path);
        string option = charts ? "--setup-navigraph" : "--setup-simbrief";
        string name = charts ? "Navigraph" : "SimBrief";
        check(File.ReadAllText(Path.Combine(output, $"{name}-einrichten.cmd")).Contains(option) &&
            File.Exists(Path.Combine(output, $"panels.{name.ToLowerInvariant()}.json")), $"{name} shortcut and example included");
        var backups = Directory.GetFiles(folder, "panels.json.*.bak");

        // Test an in-place upgrade with just the EXE, without a separate template file.
        using var setup = Process.Start(new ProcessStartInfo(exe, option) { UseShellExecute = false })!;
        try
        {
            bool Reply(string title, bool accept)
            {
                IntPtr dialog = IntPtr.Zero;
                while ((dialog = FindWindowEx(IntPtr.Zero, dialog, "#32770", title)) != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(dialog, out int owner);
                    if (owner != setup.Id || !IsWindowVisible(dialog)) continue;
                    // A background runner may have no focused dialog. Send the
                    // dialog the same command as the Yes button (BN_CLICKED).
                    if (!accept) return PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    var yes = GetDlgItem(dialog, 6);
                    if (yes != IntPtr.Zero && IsWindowVisible(yes))
                        return PostMessage(dialog, 0x0111, (IntPtr)6, yes);
                }
                return false;
            }
            check(Eventually(() => Reply($"PanelPilot · {name} einrichten", true)), "packaged setup asks before editing");
            bool written = Eventually(() => Directory.GetFiles(folder, "panels.json.*.bak").Length == backups.Length + 1);
            setup.Refresh();
            Console.WriteLine($"Setup window: {setup.MainWindowTitle}, finished: {setup.HasExited}");
            check(written, "setup persisted changes before confirmation");
            // The backup appears before the writer has closed panels.json.
            check(Eventually(() => Reply($"PanelPilot · {name} eingerichtet", false)), "packaged setup confirms success");
            check(setup.WaitForExit(5000) && setup.ExitCode == 0, "packaged setup exits on dismissal");
            var result = PanelPilot.Configuration.Parse(File.ReadAllText(path));
            check(result.PersistSession && result.PasswordManager == charts && result.AutoFillPasswords == charts &&
                result.Panels.Length == (charts ? 4 : 3) && result.Panels[^1].Mode == "domain" &&
                File.ReadAllText(Directory.GetFiles(folder, "panels.json.*.bak").Except(backups).Single()) == original,
                $"packaged setup adds {name} and keeps a backup");

        }
        finally
        {
            if (!setup.HasExited)
            {
                setup.Kill(entireProcessTree: true);
                setup.WaitForExit(5000);
            }
        }
    }

    public static void Run(string output, Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("PanelPilot Test ");
        try
        {
            var exe = Path.Combine(temp.FullName, "PanelPilot.exe");
            File.Copy(Path.Combine(output, "PanelPilot.exe"), exe);
            File.Copy(Path.Combine(output, "panels.json"), Path.Combine(temp.FullName, "panels.json"));
            using var app = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })!;
            try
            {
                var timer = Stopwatch.StartNew();
                IntPtr bar = IntPtr.Zero;
                while (timer.Elapsed.TotalSeconds < 50 && !app.HasExited)
                {
                    bar = FindBar(app.Id);
                    if (bar != IntPtr.Zero) break;
                    Thread.Sleep(150);
                }
                check(bar != IntPtr.Zero, "packaged EXE opens its own visible window");
                Thread.Sleep(700);
                check(FindWindowEx(bar, IntPtr.Zero, null, "Borduhr") != IntPtr.Zero &&
                    FindWindowEx(bar, IntPtr.Zero, null, "Notizblock") != IntPtr.Zero,
                    "both default tab controls are present");
                app.Refresh();
                check(app.MainWindowHandle == bar, "SimulatorSeatControl can find the packaged main window");
                IntPtr kiosk = GetForegroundWindow();
                GetWindowThreadProcessId(kiosk, out int browserPid);
                using var browser = Process.GetProcessById(browserPid);
                check(browser.ProcessName.Equals("firefox", StringComparison.OrdinalIgnoreCase), "Firefox receives initial keyboard focus");
                Point inside = Screen.FromHandle(bar).Bounds.Location + new Size(10, 10);
                bool BarVisible() => GetAncestor(WindowFromPoint(inside), 2) == bar;
                bool visible = Eventually(BarVisible);
                Console.WriteLine($"At {inside} root={GetAncestor(WindowFromPoint(inside), 2)} bar={bar} browser={kiosk} fg={GetForegroundWindow()}");
                check(visible, "toolbar remains clickable above Firefox");

                using (var other = new Form { Text = "Remote focus test" })
                {
                    other.Show();
                    other.Activate();
                    check(Eventually(() => GetForegroundWindow() == other.Handle), "external app active");
                    void Remote(string file, string args, string expected)
                    {
                        using var proc = Process.Start(new ProcessStartInfo(Path.Combine(output, file), args)
                            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true })!;
                        check(Eventually(() => proc.HasExited) && proc.ExitCode == 0 &&
                            proc.StandardOutput.ReadToEnd().Contains(expected), "remote " + file + " " + args);
                    }
                    Remote("PanelPilotCtl.exe", "select 2", "\"active\":2");
                    check(Eventually(() => GetForegroundWindow() == other.Handle), "CLI preserves foreground");
                    Remote(@"Tasten\01 Borduhr.exe", "", "");
                    Remote("PanelPilotCtl.exe", "status", "\"active\":1");
                    check(Eventually(() => GetForegroundWindow() == other.Handle), "remote preserves foreground");
                    SetForegroundWindow(kiosk);
                    check(Eventually(() => GetForegroundWindow() == kiosk), "back to kiosk");
                }

                // Match SimulatorSeatControl: restore the root, then activate the last popup.
                for (int pass = 1; pass <= 3; pass++)
                {
                    ShowWindowAsync(bar, 6);
                    check(Eventually(() => IsIconic(bar) && IsIconic(kiosk)), "minimize both kiosk and switcher");
                    using var launcher = new Form { Text = "Focus test", Size = new Size(320, 160) };
                    launcher.Show();
                    launcher.Activate();
                    check(Eventually(() => GetForegroundWindow() == launcher.Handle), "switch to another foreground application");
                    app.Refresh();
                    var target = app.MainWindowHandle;
                    check(target == bar, "main window still discoverable while minimized");
                    if (IsIconic(target)) ShowWindowAsync(target, 9);
                    var popup = GetLastActivePopup(target);
                    if (popup != IntPtr.Zero && IsWindowVisible(popup)) target = popup;
                    check(SetForegroundWindow(target), "launcher's foreground request accepted");
                    bool restored = Eventually(() => !IsIconic(kiosk) && !IsIconic(bar) && GetForegroundWindow() == kiosk && BarVisible());
                    if (!restored)
                        Console.WriteLine($"Foreground {GetForegroundWindow()}, bar minimized {IsIconic(bar)}, Firefox minimized {IsIconic(kiosk)}, covering window {GetAncestor(WindowFromPoint(inside), 2)}");
                    check(restored, $"reactivating PanelPilot brings its original Firefox window and toolbar forward (pass {pass})");
                }
                check(FindBar(app.Id) == bar && PostMessage(bar, 0x0010, IntPtr.Zero, IntPtr.Zero) &&
                    app.WaitForExit(15000) && app.ExitCode == 0, "packaged application closes normally");
                check(browser.WaitForExit(5000), "kiosk process exits with packaged application");
            }
            finally
            {
                if (!app.HasExited)
                {
                    app.Kill(entireProcessTree: true);
                    app.WaitForExit(5000);
                }
            }
            CheckSetup(output, exe, check, charts: false);
            CheckSetup(output, exe, check, charts: true);
            check(File.ReadAllText(Path.Combine(output, "Passwoerter-verwalten.cmd")).Contains("--manage-passwords"),
                "native management shortcut included");
        }
        finally { temp.Delete(true); }
    }
}
