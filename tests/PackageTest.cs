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

                // Match SimulatorSeatControl: restore the root, then activate the last popup.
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
                check(Eventually(() => !IsIconic(kiosk) && !IsIconic(bar) && GetForegroundWindow() == kiosk && BarVisible()),
                    "reactivating PanelPilot brings its original Firefox window and toolbar forward");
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
        }
        finally { temp.Delete(true); }
    }
}
