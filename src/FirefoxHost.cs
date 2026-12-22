using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace PanelPilot;

internal sealed class FirefoxHost(Configuration config, string? profileRoot = null) : IDisposable
{
    internal const int BarHeight = 52;
    readonly BrowserProfile profile = new(config.PersistSession, profileRoot);
    public string Profile => profile.Folder;
    public BidiClient Client { get; } = new();
    public IntPtr Window { get; private set; }
    public bool Running => browser is { HasExited: false } && !Client.Reader.IsCompleted;
    public string DemoUrl => new Uri(Path.Combine(Profile, "demo.html")).AbsoluteUri;
    Process? launcher, browser;

    static string FindFirefox()
    {
        const string key = @"\Software\Microsoft\Windows\CurrentVersion\App Paths\firefox.exe";
        string?[] paths = [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Mozilla Firefox\firefox.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Mozilla Firefox\firefox.exe"),
            Registry.GetValue(@"HKEY_LOCAL_MACHINE" + key, "", null) as string,
            Registry.GetValue(@"HKEY_CURRENT_USER" + key, "", null) as string
        ];
        return paths.FirstOrDefault(File.Exists) ??
            throw new FileNotFoundException("Mozilla Firefox wurde nicht gefunden. Bitte die aktuelle Firefox-Desktopversion installieren.");
    }

    // Explicitly set both preferences on every run. Firefox's remote mode has
    // its own defaults and the persistent profile may have an older setting.
    internal void PrepareProfile()
    {
        // Never reconnect to the previous run's port, including after a crash.
        File.Delete(Path.Combine(Profile, "WebDriverBiDiServer.json"));
        bool remember = config.PersistSession && config.PasswordManager;
        bool fill = remember && config.AutoFillPasswords;
        File.WriteAllText(Path.Combine(Profile, "user.js"), $$"""
            user_pref("browser.shell.checkDefaultBrowser", false);
            user_pref("browser.startup.page", 0);
            user_pref("browser.startup.homepage", "about:blank");
            user_pref("browser.startup.homepage_override.mstone", "ignore");
            user_pref("browser.aboutwelcome.enabled", false);
            user_pref("browser.newtabpage.enabled", false);
            user_pref("browser.tabs.warnOnClose", false);
            user_pref("browser.warnOnQuitShortcut", false);
            user_pref("browser.sessionstore.resume_from_crash", false);
            user_pref("browser.sessionstore.resume_session_once", false);
            user_pref("browser.link.open_newwindow", 3);
            user_pref("browser.link.open_newwindow.restriction", 0);
            user_pref("browser.formfill.enable", false);
            user_pref("browser.tabs.unloadOnLowMemory", false);
            user_pref("browser.tabs.allowTabDetach", false);
            user_pref("browser.translations.automaticallyPopup", false);
            user_pref("signon.rememberSignons", {{JsonSerializer.Serialize(remember)}});
            user_pref("signon.autofillForms", {{JsonSerializer.Serialize(fill)}});
            user_pref("signon.autofillForms.http", false);
            user_pref("dom.serviceWorkers.enabled", false);
            user_pref("dom.disable_beforeunload", true);
            user_pref("dom.webnotifications.enabled", false);
            user_pref("full-screen-api.enabled", false);
            user_pref("toolkit.legacyUserProfileCustomizations.stylesheets", true);
            """);
        // Reserve real browser layout space. No HTML injection or iframe
        // wrapper, so fixed-position controls cannot disappear behind the bar.
        string chrome = Directory.CreateDirectory(Path.Combine(Profile, "chrome")).FullName;
        File.WriteAllText(Path.Combine(chrome, "userChrome.css"), $$"""
            @-moz-document url("chrome://browser/content/browser.xhtml") {
              #browser { margin-top: {{BarHeight}}px !important; }
              #navigator-toolbox { visibility: collapse !important; }
              #notification-popup { margin-top: {{BarHeight}}px !important; }
              :root { background-color: #101923 !important; }
            }
            """);
        using var demo = typeof(FirefoxHost).Assembly.GetManifestResourceStream("PanelPilot.Demo.html")!;
        using var file = File.Create(Path.Combine(Profile, "demo.html"));
        demo.CopyTo(file);
    }

    internal static ProcessStartInfo LaunchOptions(string folder, bool managePasswords)
    {
        var info = new ProcessStartInfo(FindFirefox()) { UseShellExecute = false };
        foreach (var arg in new[] { "--no-remote", "--new-instance", "--wait-for-browser",
                 "--profile", folder })
            info.ArgumentList.Add(arg);
        if (!managePasswords)
        {
            info.ArgumentList.Add("--remote-debugging-port");
            info.ArgumentList.Add("0");
        }
        info.ArgumentList.Add("--kiosk");
        info.ArgumentList.Add(managePasswords ? "about:logins" : "about:blank");
        return info;
    }

    // Only the explicit local shortcut can enter the native management UI.
    // No remote connection, page scripts or changes to panel navigation rules.
    public static void ManagePasswords()
    {
        using var owner = new BrowserProfile(true);
        using var process = Process.Start(LaunchOptions(owner.Folder, true))
            ?? throw new InvalidOperationException("Die Firefox-Passwortverwaltung konnte nicht starten.");
        process.WaitForExit();
    }

    public async Task StartAsync()
    {
        PrepareProfile();
        launcher = Process.Start(LaunchOptions(Profile, false)) ?? throw new InvalidOperationException("Firefox konnte nicht starten.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var port = await ReadPortAsync(timeout.Token);
        await Client.ConnectAsync(port, timeout.Token);
        var session = await Client.CallAsync("session.new", new { capabilities = new { } });
        var caps = session.GetProperty("capabilities");
        if (!string.Equals(Path.GetFullPath(caps.GetProperty("moz:profile").GetString()!),
            Profile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Firefox hat ein anderes Profil geöffnet. Start abgebrochen.");

        // On Windows, firefox.exe may be a launcher. Use the actual browser PID.
        browser = Process.GetProcessById(caps.GetProperty("moz:processID").GetInt32());
        while (true)
        {
            browser.Refresh();
            if (browser.HasExited) throw new InvalidOperationException("Firefox wurde beim Start beendet.");
            Window = browser.MainWindowHandle;
            if (Window != IntPtr.Zero) break;
            await Task.Delay(100, timeout.Token);
        }
    }

    async Task<int> ReadPortAsync(CancellationToken token)
    {
        string path = Path.Combine(Profile, "WebDriverBiDiServer.json");
        while (true)
        {
            if (File.Exists(path))
            {
                try
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(path));
                    int port = json.RootElement.GetProperty("ws_port").GetInt32();
                    if (port is > 0 and <= 65535) return port;
                }
                catch (Exception ex) when (ex is IOException or JsonException) { }
            }
            await Task.Delay(80, token);
        }
    }

    public void Dispose()
    {
        Client.EventReceived = null;
        if (Running)
        {
            try { Client.CallAsync("browser.close", new { }).Wait(TimeSpan.FromSeconds(2)); }
            catch (Exception) { /* Firefox may close the socket before its reply. */ }
        }
        Client.Dispose();
        // Only terminate the instance started for this PanelPilot profile.
        foreach (Process? process in new[] { browser, launcher })
        {
            if (process is null) continue;
            try
            {
                if (!process.WaitForExit(3000))
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(3000);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }
        profile.Dispose();
    }
}
