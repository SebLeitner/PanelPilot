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

    static bool IsSimBrief(PanelSpec panel)
    {
        if (panel.IsDemo) return false;
        var url = new Uri(panel.Url);
        return url.IsDefaultPort && (url.IdnHost.Equals("simbrief.com", StringComparison.OrdinalIgnoreCase) ||
            url.IdnHost.EndsWith(".simbrief.com", StringComparison.OrdinalIgnoreCase));
    }

    // Only the explicit setup command writes configuration. Keep existing
    // names, URLs, order, additional permissions and monitor selection.
    internal static string? Apply(string file)
    {
        using var resource = typeof(SimBriefSetup).Assembly.GetManifestResourceStream("PanelPilot.SimBrief.json")!;
        using var reader = new StreamReader(resource);
        string template = reader.ReadToEnd();
        var preset = Configuration.Parse(template).Panels[0];
        string? input = File.Exists(file) ? File.ReadAllText(file) : null;
        var current = Configuration.Parse(input ?? template);
        var root = JsonNode.Parse(input ?? template)!.AsObject();
        var panels = root["panels"]!.AsArray();
        root["persistSession"] = true;
        bool found = false;
        for (int i = 0; i < current.Panels.Length; i++)
        {
            var spec = current.Panels[i];
            if (!IsSimBrief(spec)) continue;
            found = true;
            var target = panels[i]!.AsObject();
            if (new Uri(spec.Url).Scheme == "http")
                target["url"] = new UriBuilder(spec.Url) { Scheme = "https", Port = -1 }.Uri.AbsoluteUri;
            target["mode"] = "domain";
            target["domains"] = JsonSerializer.SerializeToNode((spec.Domains ?? [])
                .Concat(preset.Domains!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        }
        if (!found)
        {
            var extra = JsonNode.Parse(template)!["panels"]![0]!.DeepClone();
            string name = preset.Name;
            for (int suffix = 2; current.Panels.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)); suffix++)
                name = $"{preset.Name} {suffix}";
            extra["name"] = name;
            panels.Add(extra);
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
