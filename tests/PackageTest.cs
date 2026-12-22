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

    static IntPtr FindBar(int pid)
    {
        IntPtr hwnd = IntPtr.Zero;
        while ((hwnd = FindWindowEx(IntPtr.Zero, hwnd, null, "PanelPilot")) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(hwnd, out int owner);
            if (owner == pid && IsWindowVisible(hwnd) && GetWindow(hwnd, 4) != IntPtr.Zero) return hwnd;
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
                check(bar != IntPtr.Zero, "packaged EXE opens a visible bar with Firefox owner");
                Thread.Sleep(700);
                check(FindWindowEx(bar, IntPtr.Zero, null, "Borduhr") != IntPtr.Zero &&
                    FindWindowEx(bar, IntPtr.Zero, null, "Notizblock") != IntPtr.Zero,
                    "both default tab controls are present");
                GetWindowThreadProcessId(GetWindow(bar, 4), out int browserPid);
                using var browser = Process.GetProcessById(browserPid);
                check(browser.ProcessName.Equals("firefox", StringComparison.OrdinalIgnoreCase), "owned by Firefox");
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
