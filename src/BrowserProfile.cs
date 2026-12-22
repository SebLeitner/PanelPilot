using System.Security.Cryptography;
using System.Text;

namespace PanelPilot;

// An installation owns its own Firefox profile. No path from panels.json can
// point Firefox at another browser profile or at a directory to be deleted.
internal sealed class BrowserProfile : IDisposable
{
    readonly FileStream? lease;
    public string Folder { get; }

    internal BrowserProfile(bool persistent, string? profileRoot = null)
    {
        if (!persistent)
        {
            Folder = Directory.CreateTempSubdirectory("PanelPilot-").FullName;
            return;
        }

        string root = profileRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PanelPilot", "Profiles");
        string installation = Path.GetFullPath(AppContext.BaseDirectory).ToUpperInvariant();
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(installation)))[..20];
        Folder = Directory.CreateDirectory(Path.Combine(root, key)).FullName;
        try
        {
            lease = File.Open(Path.Combine(Folder, "panelpilot.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            // After a crash Firefox may still be alive, even if PanelPilot is gone.
            using var check = File.Open(Path.Combine(Folder, "parent.lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            lease?.Dispose();
            throw new InvalidOperationException("Das PanelPilot-Profil ist bereits in Verwendung. Bitte zuerst die laufende Instanz schließen.", ex);
        }
        catch
        {
            lease?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (lease != null)
        {
            lease.Dispose();
            return;
        }
        try { Directory.Delete(Folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
