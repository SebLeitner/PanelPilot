using System.Runtime.InteropServices;
using System.Globalization;

namespace PanelPilot;

internal sealed record ClockReading(string Utc, string Local, string Status)
{
    internal static ClockReading Unavailable(string status) => new("--:--:--", "--:--:--", status);

    internal static ClockReading? FromSeconds(double utc, double local)
    {
        static bool Valid(double seconds) => seconds is >= 0 and <= 86400;
        static string Format(double seconds) => TimeSpan.FromSeconds((int)seconds % 86400)
            .ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        return Valid(utc) && Valid(local) ? new(Format(utc), Format(local), "Verbunden") : null;
    }
}

// One read-only SimConnect client per session, used sequentially on a worker.
// Never load a native library from a panel URL, the working directory or PATH.
internal sealed class SimConnectClock : IDisposable
{
    const string Library = "SimConnect.dll";
    const uint Request = 1, Definition = 1, Float64 = 4, PerSecond = 4;
    const int ExceptionId = 1, QuitId = 3, ObjectData = 8;
    const int PacketBytes = 40 + 2 * sizeof(double);
    const long TimeoutMs = 6000, RetryMs = 5000;
    nint handle;
    long nextAttempt, lastSample;
    ClockReading reading = ClockReading.Unavailable("Warte auf MSFS");

    static SimConnectClock()
    {
        NativeLibrary.SetDllImportResolver(typeof(SimConnectClock).Assembly, (name, assembly, _) =>
        {
            if (name != Library) return IntPtr.Zero;
            string dll = FindLibrary() ?? throw new DllNotFoundException(Library);
            return NativeLibrary.Load(dll, assembly,
                DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
        });
    }

    static string? FindLibrary()
    {
        string local = Path.Combine(AppContext.BaseDirectory, Library);
        if (File.Exists(local)) return local;
        string? sdk = Environment.GetEnvironmentVariable("MSFS_SDK");
        foreach (var root in new[] { sdk, @"C:\MSFS SDK" })
        {
            if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\"))
                continue;
            var path = Path.Combine(root, "SimConnect SDK", "lib", Library);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    [DllImport(Library, ExactSpelling = true, CharSet = CharSet.Ansi)]
    static extern int SimConnect_Open(out nint h, string name, nint window, uint message, nint signal, uint config);
    [DllImport(Library, ExactSpelling = true)]
    static extern int SimConnect_Close(nint h);
    [DllImport(Library, ExactSpelling = true, CharSet = CharSet.Ansi)]
    static extern int SimConnect_AddToDataDefinition(nint h, uint definition, string name, string units,
        uint type, float epsilon, uint datumId);
    [DllImport(Library, ExactSpelling = true)]
    static extern int SimConnect_RequestDataOnSimObject(nint h, uint request, uint definition,
        uint obj, uint period, uint flags, uint origin, uint interval, uint limit);
    [DllImport(Library, ExactSpelling = true)]
    static extern int SimConnect_GetNextDispatch(nint h, out nint message, out uint size);

    void Connect()
    {
        if (SimConnect_Open(out var connection, "PanelPilot", 0, 0, 0, 0) < 0 || connection == 0)
            throw new IOException("Warte auf MSFS");
        handle = connection;
        foreach (string variable in new[] { "ZULU TIME", "LOCAL TIME" })
            if (SimConnect_AddToDataDefinition(handle, Definition, variable, "seconds",
                Float64, 0, uint.MaxValue) < 0)
                throw new IOException("Zeitdaten nicht verfügbar");
        if (SimConnect_RequestDataOnSimObject(handle, Request, Definition, 0, PerSecond, 0, 0, 0, 0) < 0)
            throw new IOException("Zeitabfrage fehlgeschlagen");
        reading = ClockReading.Unavailable("Warte auf Zeitdaten");
    }

    internal ClockReading Poll(long now)
    {
        if (handle == 0 && now < nextAttempt) return reading;
        try
        {
            if (handle == 0)
            {
                Connect();
                lastSample = now;
            }
            // The packet memory belongs to SimConnect until the next dispatch.
            for (int i = 0; i < 64; i++)
            {
                if (SimConnect_GetNextDispatch(handle, out var data, out var size) < 0 ||
                    data == 0 || size < 12) break;
                switch (Marshal.ReadInt32(data, 8))
                {
                    case QuitId: return Reset(now, "Warte auf MSFS");
                    case ExceptionId: return Reset(now, "SimConnect meldet einen Fehler");
                    case ObjectData:
                        if (size < PacketBytes || Marshal.ReadInt32(data, 12) != Request ||
                            Marshal.ReadInt32(data, 20) != Definition || Marshal.ReadInt32(data, 36) != 2)
                            continue;
                        var sample = ClockReading.FromSeconds(
                            BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data, 40)),
                            BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data, 48)));
                        if (sample is null) return Reset(now, "Ungültige Zeitdaten");
                        reading = sample;
                        lastSample = now;
                        break;
                }
            }
            return now - lastSample >= TimeoutMs ? Reset(now, "Keine aktuellen Zeitdaten") : reading;
        }
        catch (DllNotFoundException) { return Reset(now, "SimConnect.dll fehlt"); }
        catch (Exception ex) when (ex is BadImageFormatException or EntryPointNotFoundException)
        { return Reset(now, "SimConnect.dll prüfen (x64)"); }
        catch (IOException ex) { return Reset(now, ex.Message); }
    }

    ClockReading Reset(long now, string reason)
    {
        Close();
        nextAttempt = now + RetryMs;
        return reading = ClockReading.Unavailable(reason);
    }

    void Close()
    {
        if (handle == 0) return;
        try { SimConnect_Close(handle); }
        catch (EntryPointNotFoundException) { }
        finally { handle = 0; }
    }

    public void Dispose() => Close();
}
