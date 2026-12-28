using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace PanelPilot;

internal sealed class PanelRemote : IDisposable
{
    internal static string Name => $"PanelPilot.v1.{WindowsIdentity.GetCurrent().User!.Value}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
    readonly CancellationTokenSource stop = new();
    readonly Task loop;
    readonly string[] names;
    readonly Func<int> active;
    readonly Func<int, Task> select;

    public PanelRemote(string[] names, Func<int> active, Func<int, Task> select, string? pipeName = null)
    {
        this.names = names;
        this.active = active;
        this.select = select;
        string endpoint = pipeName ?? Name;
        loop = Task.Run(() => ServeAsync(endpoint, stop.Token));
    }

    static string Error(string error) => JsonSerializer.Serialize(new { ok = false, error });

    internal async Task<string> ExecuteAsync(string command)
    {
        int current = active();
        int index;
        switch (command)
        {
            case "status": case "list": index = current; break;
            case "next": index = (current + 1) % names.Length; break;
            case "previous": index = (current + names.Length - 1) % names.Length; break;
            default:
                if (command.StartsWith("select ", StringComparison.Ordinal))
                {
                    if (!int.TryParse(command.AsSpan(7), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out int number) ||
                        number < 1 || number > names.Length) return Error("invalid_index");
                    index = number - 1;
                }
                else if (command.StartsWith("name ", StringComparison.Ordinal))
                {
                    var matches = Enumerable.Range(0, names.Length).Where(i =>
                        string.Equals(names[i], command[5..], StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matches.Length == 0) return Error("unknown_name");
                    if (matches.Length != 1) return Error("ambiguous_name");
                    index = matches[0];
                }
                else return Error("unknown_command");
                break;
        }
        if (command is not ("status" or "list")) await select(index);
        int actual = active();
        return JsonSerializer.Serialize(new { ok = true, active = actual + 1, name = names[actual],
            panels = command == "list" ? names : null });
    }

    static async Task<string?> ReadAsync(Stream stream, CancellationToken token)
    {
        byte[] buffer = new byte[1025];
        int used = 0;
        while (used < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(used), token);
            if (read == 0) return null;
            int end = Array.IndexOf(buffer, (byte)10, used, read);
            if (end >= 0)
            {
                try { return new UTF8Encoding(false, true).GetString(buffer, 0, end).TrimEnd('\r'); }
                catch (DecoderFallbackException) { return null; }
            }
            used += read;
        }
        return null;
    }

    async Task ServeAsync(string endpoint, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(endpoint, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(2000);
                string? command = await ReadAsync(pipe, timeout.Token);
                string result;
                try { result = command == null ? Error("invalid_request") : await ExecuteAsync(command); }
                catch (Exception) { result = Error("selection_failed"); }
                timeout.CancelAfter(2000);
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(result + "\n"), timeout.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (!token.IsCancellationRequested) await Task.Delay(100);
            }
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        _ = loop.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
