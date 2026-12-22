using System.Text.Json;

namespace PanelPilot;

internal enum PanelState { Loading, Ready, Blocked, Failed }

internal sealed class PanelSession(FirefoxHost host, Configuration config)
{
    readonly string[] tabs = new string[config.Panels.Length];
    readonly int[] status = new int[config.Panels.Length];
    readonly BidiClient client = host.Client;
    public volatile int Active;
    public volatile bool Closed;
    public volatile Exception? Error;
    public PanelState State(int index) => (PanelState)Volatile.Read(ref status[index]);
    internal string Context(int index) => tabs[index];

    string StartUrl(int index)
    {
        var spec = config.Panels[index];
        return spec.IsDemo ? host.DemoUrl + "#" + spec.Url[5..] : spec.Url;
    }

    bool Permitted(int index, string url)
    {
        if (index < 0) return false;
        return (config.Panels[index].IsDemo && url.Split('#')[0] == host.DemoUrl)
            || config.Panels[index].Permits(url);
    }

    public async Task OpenAsync()
    {
        var tree = await client.CallAsync("browsingContext.getTree", new { maxDepth = 0 });
        var contexts = tree.GetProperty("contexts");
        tabs[0] = contexts[0].GetProperty("context").GetString()!;
        foreach (var extra in contexts.EnumerateArray().Skip(1))
            await client.CallAsync("browsingContext.close", new { context = extra.GetProperty("context") });
        for (int i = 1; i < tabs.Length; i++)
        {
            var created = await client.CallAsync("browsingContext.create", new
            {
                type = "tab", referenceContext = tabs[0], background = true
            });
            tabs[i] = created.GetProperty("context").GetString()!;
        }

        // Configure the gate before any user-supplied address is opened.
        client.EventReceived = OnEvent;
        await client.CallAsync("session.subscribe", new
        {
            events = new[] { "network.beforeRequestSent", "browsingContext.contextCreated",
                "browsingContext.contextDestroyed", "browsingContext.navigationStarted",
                "browsingContext.navigationFailed", "browsingContext.navigationCommitted",
                "browsingContext.load", "script.message" }
        });
        await client.CallAsync("network.addIntercept", new { phases = new[] { "beforeRequestSent" } });
        await client.CallAsync("browser.setDownloadBehavior", new { downloadBehavior = new { type = "denied" } });
        await client.CallAsync("script.addPreloadScript", new
        {
            functionDeclaration = """
                (notify) => {
                    if (window !== window.top) return;
                    const active = () => { if (!document.hidden) notify("visible"); };
                    document.addEventListener("visibilitychange", active);
                    active();
                    addEventListener("dragover", e => e.preventDefault(), true);
                    addEventListener("drop", e => e.preventDefault(), true);
                    addEventListener("click", e => {
                        const link = e.composedPath().find(node => node instanceof HTMLAnchorElement);
                        if (link?.href && !["https:", "http:"].includes(link.protocol)) {
                            e.preventDefault();
                        }
                    }, true);
                }
                """,
            sandbox = "PanelPilot",
            arguments = new[] { new { type = "channel", value = new { channel = "panels" } } }
        });
        await Task.WhenAll(Enumerable.Range(0, tabs.Length).Select(i => LoadAsync(i, false)));
        await SelectAsync(0);
    }

    public async Task SelectAsync(int index)
    {
        await client.CallAsync("browsingContext.activate", new { context = tabs[index] });
        Active = index;
    }

    public Task ReloadAsync(int index) => LoadAsync(index, true);

    async Task LoadAsync(int index, bool retry)
    {
        string context = tabs[index], url = StartUrl(index);
        Update(index, PanelState.Loading);
        try
        {
            if (retry)
            {
                // A navigation to the same fragment may leave the existing document intact.
                var tree = await client.CallAsync("browsingContext.getTree", new { root = context, maxDepth = 0 });
                if (tree.GetProperty("contexts")[0].GetProperty("url").GetString() == url)
                {
                    await client.CallAsync("browsingContext.reload", new { context, wait = "none" });
                    return;
                }
            }
            await client.CallAsync("browsingContext.navigate", new { context, url, wait = "none" });
        }
        catch (InvalidOperationException) when (host.Running)
        {
            if (State(index) != PanelState.Blocked) Update(index, PanelState.Failed);
        }
    }

    void Update(int index, PanelState state)
    {
        Volatile.Write(ref status[index], (int)state);
    }

    void OnEvent(string method, JsonElement data)
    {
        if (method == "script.message")
        {
            int visible = Array.IndexOf(tabs, data.GetProperty("source").GetProperty("context").GetString());
            if (visible >= 0)
            {
                Active = visible;
            }
            return;
        }

        string? context = data.GetProperty("context").GetString();
        int i = Array.IndexOf(tabs, context);
        if (method == "network.beforeRequestSent" && data.GetProperty("isBlocked").GetBoolean())
        {
            var req = data.GetProperty("request");
            var destination = req.GetProperty("destination").GetString();
            bool topLevel = destination == "document" ||
                (i >= 0 && data.GetProperty("navigation").ValueKind == JsonValueKind.String);
            bool block = topLevel && !Permitted(i, req.GetProperty("url").GetString()!);
            if (block && i >= 0) Update(i, PanelState.Blocked);
            _ = HandleAsync(block ? "network.failRequest" : "network.continueRequest",
                new { request = req.GetProperty("request").GetString() });
            return;
        }

        if (i < 0)
        {
            if (method == "browsingContext.contextCreated" &&
                data.GetProperty("parent").ValueKind == JsonValueKind.Null)
                _ = HandleAsync("browsingContext.close", new { context });
            return;
        }
        switch (method)
        {
            case "browsingContext.contextDestroyed":
                Closed = true;
                break;
            case "browsingContext.navigationStarted":
                Update(i, PanelState.Loading);
                break;
            case "browsingContext.navigationCommitted":
                // Also recover from non-network replacements such as a blob URL.
                var url = data.GetProperty("url").GetString()!;
                if (!Permitted(i, url) && !url.StartsWith("about:neterror") &&
                    !url.StartsWith("about:certerror"))
                {
                    Update(i, PanelState.Blocked);
                    _ = HandleAsync("browsingContext.navigate", new { context, url = StartUrl(i), wait = "none" });
                }
                break;
            case "browsingContext.navigationFailed" when State(i) != PanelState.Blocked:
                Update(i, PanelState.Failed);
                break;
            case "browsingContext.load" when State(i) == PanelState.Loading:
                Update(i, PanelState.Ready);
                break;
        }
    }

    async Task HandleAsync(string method, object parameters)
    {
        try { await client.CallAsync(method, parameters); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("no such request") ||
            ex.Message.Contains("no such frame")) { /* Page or request already gone. */ }
        catch (Exception ex) { Error = ex; }
    }
}
