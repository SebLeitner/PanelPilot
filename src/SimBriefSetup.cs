using System.Text.Unicode;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PanelPilot;

internal static class SimBriefSetup
{
    internal static void Show(string file)
    {
        const string title = "PanelPilot · SimBrief einrichten";
        var choice = MessageBox.Show(
            "SimBrief für die Anmeldung über Navigraph einrichten?\n\n" +
            "SimBrief-Panels erlauben danach HTTPS auf simbrief.com, navigraph.com und deren Subdomains. " +
            "Falls noch kein SimBrief-Panel existiert, wird eines hinzugefügt.\n\n" +
            "Firefox behält Cookies und Websitedaten für alle Panels dieses Ordners im eigenen PanelPilot-Profil. " +
            "Eine vorhandene Konfiguration wird vor der Änderung gesichert.",
            title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (choice != DialogResult.Yes) return;

        var backup = Apply(file);
        MessageBox.Show("SimBrief ist eingerichtet. Starte PanelPilot neu und melde dich im SimBrief-Panel an." +
            (backup == null ? "" : "\n\nSicherung im Programmordner\n" + Path.GetFileName(backup)),
            "PanelPilot · SimBrief eingerichtet", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal static void ShowNavigraph(string file)
    {
        var choice = MessageBox.Show(
            "SimBrief und Navigraph Charts einrichten und Anmeldungen im eigenen Firefox-Profil behalten?\n\n" +
            "Fehlende Panels werden ergänzt. Vor Änderungen wird die bisherige panels.json gesichert. " +
            "Die Einstellungen gelten für alle Panels dieses Ordners.\n\n" +
            "Ja – Firefox fragt beim Anmelden nach dem Speichern und füllt gespeicherte Zugangsdaten automatisch aus.\n" +
            "Nein – Nur Sitzungen behalten. Speichern und automatisches Ausfüllen ausschalten.\n" +
            "Abbrechen – Keine Änderungen.",
            "PanelPilot · Navigraph einrichten", MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
        if (choice is not (DialogResult.Yes or DialogResult.No)) return;
        var backup = Apply(file, choice == DialogResult.Yes ? Setup.WithPasswords : Setup.SessionsOnly);
        string hint = choice == DialogResult.Yes
            ? "Bestätige die Speicherabfrage beim Anmelden in Firefox. Zum Verwalten oder Löschen schließe PanelPilot und starte Passwoerter-verwalten.cmd."
            : "Die Passwortverwaltung ist ausgeschaltet. Bereits gespeicherte Zugangsdaten bleiben erhalten.";
        MessageBox.Show("Öffne PanelPilot und melde dich bei SimBrief oder Navigraph Charts an.\n\n" + hint +
            (backup == null ? "" : "\n\nSicherung im Programmordner\n" + Path.GetFileName(backup)),
            "PanelPilot · Navigraph eingerichtet", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    internal enum Setup { SimBriefOnly, SessionsOnly, WithPasswords }

    static bool Matches(PanelSpec panel, bool charts)
    {
        if (panel.IsDemo) return false;
        var url = new Uri(panel.Url);
        if (!url.IsDefaultPort) return false;
        string host = url.IdnHost;
        return charts ? host.Equals("charts.navigraph.com", StringComparison.OrdinalIgnoreCase) :
            host.Equals("simbrief.com", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".simbrief.com", StringComparison.OrdinalIgnoreCase);
    }

    static void MergePanel(JsonArray panels, Configuration current, PanelSpec preset, bool charts)
    {
        bool found = false;
        for (int i = 0; i < current.Panels.Length; i++)
        {
            var spec = current.Panels[i];
            if (!Matches(spec, charts)) continue;
            found = true;
            var target = panels[i]!.AsObject();
            if (new Uri(spec.Url).Scheme == "http")
                target["url"] = new UriBuilder(spec.Url) { Scheme = "https", Port = -1 }.Uri.AbsoluteUri;
            target["mode"] = "domain";
            target["domains"] = JsonSerializer.SerializeToNode((spec.Domains ?? [])
                .Concat(preset.Domains!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }
        if (found) return;
        string name = preset.Name;
        for (int suffix = 2; panels.Any(p => string.Equals((string?)p!["name"], name, StringComparison.OrdinalIgnoreCase)); suffix++)
            name = $"{preset.Name} {suffix}";
        panels.Add(new JsonObject
        {
            ["name"] = name, ["url"] = preset.Url, ["mode"] = preset.Mode,
            ["domains"] = JsonSerializer.SerializeToNode(preset.Domains)
        });
    }

    // Only the explicit setup commands write configuration. The old SimBrief
    // shortcut must not opt users into password storage or change that choice.
    internal static string? Apply(string file, Setup setup = Setup.SimBriefOnly)
    {
        string resourceName = setup == Setup.SimBriefOnly ? "PanelPilot.SimBrief.json" : "PanelPilot.Navigraph.json";
        using var resource = typeof(SimBriefSetup).Assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(resource);
        string template = reader.ReadToEnd();
        var presets = Configuration.Parse(template).Panels;
        string? input = File.Exists(file) ? File.ReadAllText(file) : null;
        var current = Configuration.Parse(input ?? template);
        var root = JsonNode.Parse(input ?? template)!.AsObject();
        var panels = root["panels"]!.AsArray();
        root["persistSession"] = true;
        MergePanel(panels, current, presets[0], charts: false);
        if (setup != Setup.SimBriefOnly)
        {
            MergePanel(panels, current, presets[1], charts: true);
            root["passwordManager"] = setup == Setup.WithPasswords;
            root["autoFillPasswords"] = setup == Setup.WithPasswords;
        }

        if (input != null && JsonNode.DeepEquals(root, JsonNode.Parse(input))) return null;
        string output = root.ToJsonString(new JsonSerializerOptions(JsonSerializerOptions.Default)
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Latin1Supplement)
        }) + Environment.NewLine;
        Configuration.Parse(output);
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, output);
            if (input == null)
            {
                File.Move(temporary, file);
                return null;
            }
            if (File.ReadAllText(file) != input)
                throw new IOException("Die Konfiguration wurde zwischenzeitlich geändert. Bitte erneut versuchen.");
            string backup = file + $".{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak";
            File.Replace(temporary, file, backup);
            return backup;
        }
        finally { File.Delete(temporary); }
    }
}
