using System.Text.Json;
using System.Text.Json.Serialization;

namespace PanelPilot;

internal sealed record Configuration(PanelSpec[] Panels, int? Monitor = null)
{
    internal static Configuration Parse(string json)
    {
        var config = JsonSerializer.Deserialize<Configuration>(json, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false
        });
        if (config?.Panels is not { Length: > 0 })
            throw new InvalidDataException("Mindestens ein Eintrag unter „panels“ ist erforderlich.");
        if (config.Monitor < 1)
            throw new InvalidDataException("„monitor“ muss eine positive Zahl sein.");

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < config.Panels.Length; i++)
        {
            var panel = config.Panels[i];
            if (panel is null || string.IsNullOrWhiteSpace(panel.Name) ||
                panel.Name != panel.Name.Trim() || panel.Name.Any(char.IsControl) ||
                !names.Add(panel.Name))
                throw new InvalidDataException($"Panel {i + 1} braucht einen eindeutigen Namen ohne Randabstände.");
            if ((!panel.IsDemo && !PanelSpec.IsWebUrl(panel.Url)) ||
                (panel.Allow ?? []).Any(url => !PanelSpec.IsWebUrl(url)))
                throw new InvalidDataException($"„{panel.Name}“ enthält eine ungültige Adresse. HTTP oder HTTPS ohne Anmeldedaten verwenden.");
        }
        return config;
    }
}

internal sealed record PanelSpec(string Name, string Url, string[]? Allow = null)
{
    public bool IsDemo => Url is "demo:clock" or "demo:notes";

    internal static bool IsWebUrl(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Contains('\\') &&
        !value.Any(char.IsControl) && value == value.Trim() &&
        Uri.TryCreate(value, UriKind.Absolute, out var u) &&
        (u.Scheme is "http" or "https") && u.Host.Length > 0 &&
        u.UserInfo.Length == 0 && u.IsWellFormedOriginalString();

    // Fragments identify a view within the same document. Path, port, scheme
    // and query stay part of the key, including case-sensitive query values.
    private static string Document(string url) => new Uri(url).GetLeftPart(UriPartial.Query);

    internal bool Permits(string url)
    {
        if (!IsWebUrl(url)) return false;
        string key = Document(url);
        return (!IsDemo && key == Document(Url)) ||
               (Allow ?? []).Any(candidate => key == Document(candidate));
    }
}
