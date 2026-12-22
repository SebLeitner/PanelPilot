using System.Text.Json;
using System.Text.Json.Serialization;

namespace PanelPilot;

internal sealed record Configuration(PanelSpec[] Panels, int? Monitor = null, bool PersistSession = false,
    bool PasswordManager = false, bool AutoFillPasswords = false)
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
        if (config.PasswordManager && !config.PersistSession)
            throw new InvalidDataException("Für die Firefox-Passwortverwaltung bitte auch „persistSession“ auf true setzen.");
        if (config.AutoFillPasswords && !config.PasswordManager)
            throw new InvalidDataException("Zum automatischen Ausfüllen bitte „passwordManager“ aktivieren oder „autoFillPasswords“ ausschalten.");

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
            if (panel.Mode is not ("strict" or "domain" or "free"))
                throw new InvalidDataException($"„{panel.Name}“ braucht als mode strict, domain oder free.");
            if (panel.IsDemo && panel.Mode != "strict")
                throw new InvalidDataException("Borduhr und Notizblock verwenden den Modus strict.");
            if (panel.Domains is { Length: > 0 } && panel.Mode != "domain")
                throw new InvalidDataException($"„domains“ ist nur im Modus domain möglich (Panel „{panel.Name}“).");
            if ((panel.Domains ?? []).Any(rule => !PanelSpec.IsDomainRule(rule)))
                throw new InvalidDataException($"„{panel.Name}“ enthält eine ungültige Domain. Beispiel: https://*.navigraph.com");
        }
        return config;
    }
}

internal sealed record PanelSpec(string Name, string Url, string[]? Allow = null,
    string Mode = "strict", string[]? Domains = null)
{
    [JsonIgnore]
    public bool IsDemo => Url is "demo:clock" or "demo:notes";

    internal static bool IsWebUrl(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !value.Contains('\\') &&
        !value.Any(char.IsControl) && value == value.Trim() &&
        Uri.TryCreate(value, UriKind.Absolute, out var u) &&
        (u.Scheme is "http" or "https") && u.Host.Length > 0 &&
        u.UserInfo.Length == 0 && u.IsWellFormedOriginalString();

    // Wildcards match subdomains at a dot boundary. The apex is a separate rule.
    internal static bool IsDomainRule(string? rule)
    {
        if (string.IsNullOrEmpty(rule)) return false;
        bool wildcard = rule.Contains("://*.", StringComparison.Ordinal);
        string literal = wildcard ? rule.Replace("://*.", "://") : rule;
        if (!IsWebUrl(literal) || literal.Contains('*')) return false;
        var origin = new Uri(literal);
        string authority = literal[(literal.IndexOf("://", StringComparison.Ordinal) + 3)..];
        if (authority.EndsWith('/')) authority = authority[..^1];
        if (authority.IndexOfAny(['/', '?', '#', '@']) >= 0) return false;
        return !wildcard || (origin.HostNameType == UriHostNameType.Dns && origin.IdnHost.Contains('.'));
    }

    private static bool SameOrigin(Uri target, Uri origin) =>
        target.Scheme == origin.Scheme && target.Port == origin.Port &&
        target.IdnHost.Equals(origin.IdnHost, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(Uri target, string rule)
    {
        bool wildcard = rule.Contains("://*.", StringComparison.Ordinal);
        var origin = new Uri(wildcard ? rule.Replace("://*.", "://") : rule);
        if (!wildcard) return SameOrigin(target, origin);
        return origin.Scheme == target.Scheme && origin.Port == target.Port &&
            target.IdnHost.EndsWith("." + origin.IdnHost, StringComparison.OrdinalIgnoreCase);
    }

    internal static string? DisplayOrigin(string url) => IsWebUrl(url)
        ? new Uri(url).GetLeftPart(UriPartial.Authority) : null;

    // Fragments identify a view within the same document. Path, port, scheme
    // and query stay part of the key, including case-sensitive query values.
    private static string Document(string url) => new Uri(url).GetLeftPart(UriPartial.Query);

    internal bool Permits(string url)
    {
        if (!IsWebUrl(url)) return false;
        if (Mode == "free") return true;
        if (Mode == "domain")
        {
            var target = new Uri(url);
            if (SameOrigin(target, new Uri(Url)) || (Domains ?? []).Any(rule => Matches(target, rule)))
                return true;
        }
        string key = Document(url);
        return (!IsDemo && key == Document(Url)) ||
               (Allow ?? []).Any(candidate => key == Document(candidate));
    }
}
