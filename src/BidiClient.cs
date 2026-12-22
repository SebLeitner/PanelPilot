using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;

namespace PanelPilot;

// One WebSocket reader. Never await another command from the reader itself:
// a suspended Firefox request needs its own reply while a navigation is pending.
internal sealed class BidiClient : IDisposable
{
    readonly ClientWebSocket socket = new();
    readonly SemaphoreSlim writer = new(1, 1);
    readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> pending = new();
    long nextId;
    public Action<string, JsonElement>? EventReceived { get; set; }
    public Task Reader { get; private set; } = Task.CompletedTask;

    public async Task ConnectAsync(int port, CancellationToken token)
    {
        socket.Options.Proxy = null;
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/session"), token);
        Reader = ReadUntilClosedAsync();
    }

    public async Task<JsonElement> CallAsync(string method, object parameters)
    {
        long id = Interlocked.Increment(ref nextId);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        pending[id] = completion;
        try
        {
            await writer.WaitAsync(timeout.Token).ConfigureAwait(false);
            try
            {
                await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, timeout.Token)
                    .ConfigureAwait(false);
            }
            finally { writer.Release(); }
            return await completion.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Firefox antwortet nicht auf {method}.");
        }
        finally { pending.TryRemove(id, out _); }
    }

    async Task ReadUntilClosedAsync()
    {
        try { await ReadLoopAsync().ConfigureAwait(false); }
        finally
        {
            foreach (var reply in pending.Values)
                reply.TrySetException(new IOException("Die Verbindung zu Firefox wurde beendet."));
        }
    }

    async Task ReadLoopAsync()
    {
        byte[] buffer = new byte[16384];
        while (socket.State == WebSocketState.Open)
        {
            using var message = new MemoryStream();
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(), CancellationToken.None).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, part.Count);
                if (message.Length > 16 * 1024 * 1024)
                    throw new InvalidDataException("Unerwartet große Firefox-Nachricht.");
            } while (!part.EndOfMessage);

            using var doc = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
            var item = doc.RootElement;
            if (item.TryGetProperty("id", out var id))
            {
                if (!pending.TryGetValue(id.GetInt64(), out var reply)) continue;
                if (item.TryGetProperty("result", out var result)) reply.TrySetResult(result.Clone());
                else reply.TrySetException(new InvalidOperationException(
                    $"Firefox: {item.GetProperty("error").GetString()} – {item.GetProperty("message").GetString()}"));
            }
            else if (item.TryGetProperty("method", out var method))
                EventReceived?.Invoke(method.GetString()!, item.GetProperty("params"));
        }
    }

    public void Dispose()
    {
        socket.Dispose();
        foreach (var reply in pending.Values) reply.TrySetCanceled();
    }
}
