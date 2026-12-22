namespace PanelPilot;

// Send only to the built-in clock. No extra local HTTP service and no simulator
// data in the scripts injected into ordinary web panels.
internal sealed class ClockFeed : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly Task worker;

    public ClockFeed(FirefoxHost host, PanelSession session, Configuration config)
    {
        int[] clocks = Enumerable.Range(0, config.Panels.Length)
            .Where(i => config.Panels[i].Url == "demo:clock").ToArray();
        worker = clocks.Length == 0 ? Task.CompletedTask :
            Task.Run(() => RunAsync(host, session, clocks, stop.Token));
    }

    static async Task RunAsync(FirefoxHost host, PanelSession session, int[] clocks, CancellationToken token)
    {
        using var sim = new SimConnectClock();
        ClockReading? sent = null;
        long refresh = 0;
        while (!token.IsCancellationRequested && host.Running && !session.Closed)
        {
            long now = Environment.TickCount64;
            var reading = sim.Poll(now);
            if (sent != reading || now >= refresh)
            {
                foreach (int i in clocks)
                {
                    if (session.State(i) != PanelState.Ready) continue;
                    try
                    {
                        await UpdateAsync(host, session.Context(i), reading).WaitAsync(token);
                    }
                    catch (InvalidOperationException) { /* Reload may replace the document mid-update. */ }
                    catch (TimeoutException) { /* Retry without interrupting the web panels. */ }
                }
                sent = reading;
                refresh = now + 1000;
            }
            await Task.Delay(180, token);
        }
    }

    internal static Task UpdateAsync(FirefoxHost host, string context, ClockReading reading) =>
        host.Client.CallAsync("script.callFunction", new
        {
            target = new { context, sandbox = "PanelPilot" },
            functionDeclaration = """
                (clockUrl, utc, local, status) => {
                    if (location.href !== clockUrl) return;
                    document.querySelector('#simUtc').textContent = utc;
                    document.querySelector('#simLocal').textContent = local;
                    document.querySelector('#simStatus').textContent = status;
                    document.querySelector('#simStatus').dataset.online = String(utc !== '--:--:--');
                    document.querySelector('#clock').dataset.sample = String(performance.now());
                }
                """,
            arguments = new[] { host.DemoUrl + "#clock", reading.Utc, reading.Local, reading.Status }
                .Select(value => new { type = "string", value }),
            awaitPromise = false
        });

    public void Dispose()
    {
        stop.Cancel();
        try { worker.Wait(TimeSpan.FromSeconds(1)); }
        catch (AggregateException) { /* Connection already closed during shutdown. */ }
        stop.Dispose();
    }
}
