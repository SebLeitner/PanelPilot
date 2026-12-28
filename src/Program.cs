namespace PanelPilot;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "panels.json");
            if (args is ["--setup-simbrief"])
            {
                SimBriefSetup.Show(path);
                return;
            }
            if (args is ["--setup-navigraph"])
            {
                SimBriefSetup.ShowNavigraph(path);
                return;
            }
            if (args is ["--manage-passwords"])
            {
                FirefoxHost.ManagePasswords();
                return;
            }
            var config = Configuration.Parse(File.ReadAllText(path));
            using var host = new FirefoxHost(config);
            var session = new PanelSession(host, config);
            Task.Run(async () =>
            {
                await host.StartAsync();
                await session.OpenAsync();
            }).GetAwaiter().GetResult();

            using var clock = new ClockFeed(host, session, config);
            using var bar = new PanelBar(host, session, config);
            bar.ShowAboveFirefox();
            using var remote = new PanelRemote(config.Panels.Select(p => p.Name).ToArray(),
                () => session.Active, bar.SelectRemoteAsync);
            Application.Run(bar);
            if (session.Error is not null) throw session.Error;
            if (host.Client.Reader.IsFaulted && !session.Closed)
                throw host.Client.Reader.Exception!.GetBaseException();
        }
        catch (Exception ex)
        {
            string message = ex switch
            {
                OperationCanceledException => "Firefox konnte nicht rechtzeitig starten. Bitte Firefox aktualisieren und die lokale WebDriver-Verbindung prüfen.",
                System.Text.Json.JsonException error => $"Fehler in panels.json (Zeile {error.LineNumber + 1}).\n{error.Message}",
                FileNotFoundException { FileName: not null } error => $"Datei nicht gefunden:\n{error.FileName}",
                InvalidDataException error => $"Bitte panels.json prüfen.\n{error.Message}",
                _ => ex.Message
            };
            MessageBox.Show(message, "PanelPilot", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
