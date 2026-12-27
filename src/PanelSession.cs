using System.Text.Json;

namespace PanelPilot;

internal enum PanelState { Loading, Ready, Blocked, Failed }

internal sealed class PanelSession(FirefoxHost host, Configuration config)
{
    readonly string[] tabs = new string[config.Panels.Length];
    // A site may open one dependent sign-in tab in this same kiosk window.
    // Its opener and its policy stay fixed through all redirects.
    readonly string?[] children = new string?[config.Panels.Length];
    readonly int[] status = new int[config.Panels.Length * 2];
    readonly string?[] origins = new string?[config.Panels.Length * 2];
    readonly string?[] denied = new string?[config.Panels.Length * 2];
    string? kioskWindow;
    readonly BidiClient client = host.Client;
    public volatile int Active;
    public volatile bool Closed;
    public volatile Exception? Error;
    internal string Context(int index) => tabs[index];
    internal string? Child(int index) => Volatile.Read(ref children[index]);
    int Slot(int index) => Child(index) == null ? index : index + tabs.Length;
    PanelState ReadStatus(int slot) => (PanelState)Volatile.Read(ref status[slot]);
    public PanelState State(int index) => ReadStatus(Slot(index));
    public string? Origin(int index) => Volatile.Read(ref origins[Slot(index)]);
    public string? DeniedOrigin(int index) => Volatile.Read(ref denied[Slot(index)]);

    int FindSlot(string? context)
    {
        if (context == null) return -1;
        int i = Array.IndexOf(tabs, context);
        if (i >= 0) return i;
        i = Array.IndexOf(children, context);
        return i < 0 ? -1 : i + tabs.Length;
    }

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
        kioskWindow = contexts[0].GetProperty("clientWindow").GetString();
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
        await InstallRouteAsync(PanelRoutes.Dispatch);
        await InstallRouteAsync(PanelRoutes.Charts + "/");
        var flexible = tabs.Where((_, i) => config.Panels[i].Mode != "strict").ToArray();
        if (flexible.Length > 0)
        {
            // Ordinary new-tab links have no opener by default. Keep normal
            // link and form submissions (including POST bodies) in this panel.
            await client.CallAsync("script.addPreloadScript", new
            {
                contexts = flexible,
                sandbox = "PanelPilot",
                functionDeclaration = """
                    () => {
                        if (window !== window.top) return;
                        addEventListener("click", e => {
                            const a = e.composedPath().find(n => n instanceof HTMLAnchorElement);
                            if (!e.defaultPrevented && a?.target.toLowerCase() === "_blank") a.target = "_self";
                        }, true);
                        addEventListener("submit", e => {
                            if (e.target.target?.toLowerCase() === "_blank") e.target.target = "_self";
                            if (e.submitter?.formTarget?.toLowerCase() === "_blank") e.submitter.formTarget = "_self";
                        }, true);
                    }
                    """
            });
        }
        await Task.WhenAll(Enumerable.Range(0, tabs.Length).Select(i => LoadAsync(i, false)));
        await SelectAsync(0);
    }

    async Task InstallRouteAsync(string address)
    {
        int destination = PanelRoutes.Destination(config, address);
        if (destination < 0 || tabs.Length < 2) return;
        // Only intercept explicit user actions in other top-level panels.
        // Leave sign-in popups, redirects, forms and programmatic clicks alone.
        await client.CallAsync("script.addPreloadScript", new
        {
            contexts = tabs.Where((_, i) => i != destination).ToArray(),
            sandbox = "PanelPilot",
            arguments = new object[] {
                new { type = "channel", value = new { channel = "panel-link" } },
            },
            functionDeclaration = """
                (send) => {
                    if (window !== window.top) return;
                    const dest = new URL(ROUTE_URL);
                    addEventListener("click", e => {
                        if (!e.isTrusted || e.defaultPrevented || e.button !== 0 ||
                            e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
                        const a = e.composedPath().find(n => n instanceof HTMLAnchorElement);
                        if (!a?.href || a.hasAttribute("download")) return;
                        const url = new URL(a.href);
                        if (url.origin !== dest.origin || url.username || url.password) return;
                        if (dest.pathname === "/") {
                            if (a.target.toLowerCase() !== "_blank") return;
                        } else if (url.pathname !== dest.pathname && url.pathname !== dest.pathname + "/") return;
                        e.preventDefault();
                        send(url.href);
                    }, true);
                }
                """.Replace("ROUTE_URL", JsonSerializer.Serialize(address))
        });
    }

    int routing;
    async Task RouteAsync(int source, string url)
    {
        int target = PanelRoutes.Destination(config, url);
        if (target < 0 || source == target || source != Active ||
            Interlocked.Exchange(ref routing, 1) != 0) return;
        try
        {
            // Let the user finish a pending login before retrying the link.
            if (Child(target) == null)
            {
                Update(target, PanelState.Loading);
                await client.CallAsync("browsingContext.navigate",
                    new { context = tabs[target], url, wait = "none" });
            }
            await SelectAsync(target);
        }
        catch (Exception) when (host.Running)
        {
            if (State(target) != PanelState.Blocked) Update(target, PanelState.Failed);
        }
        finally { Volatile.Write(ref routing, 0); }
    }

    public async Task SelectAsync(int index)
    {
        var child = Child(index);
        try { await client.CallAsync("browsingContext.activate", new { context = child ?? tabs[index] }); }
        catch (InvalidOperationException) when (child != null && Child(index) == null)
        {
            await client.CallAsync("browsingContext.activate", new { context = tabs[index] });
        }
        Active = index;
    }

    public Task ReloadAsync(int index)
    {
        var child = Child(index);
        return child == null ? LoadAsync(index, true)
            : HandleAsync("browsingContext.close", new { context = child });
    }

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

    void Update(int slot, PanelState state, string? blockedUrl = null)
    {
        Volatile.Write(ref denied[slot], blockedUrl == null ? null : PanelSpec.DisplayOrigin(blockedUrl));
        Volatile.Write(ref status[slot], (int)state);
    }

    void NewTab(JsonElement data, string context)
    {
        string? opener = data.GetProperty("originalOpener").GetString();
        int i = Array.IndexOf(tabs, opener);
        if (i < 0 || config.Panels[i].Mode == "strict" || Child(i) != null ||
            kioskWindow == null || data.GetProperty("clientWindow").GetString() != kioskWindow)
        {
            _ = HandleAsync("browsingContext.close", new { context });
            return;
        }
        int slot = i + tabs.Length;
        Volatile.Write(ref origins[slot], null);
        Update(slot, PanelState.Loading);
        Volatile.Write(ref children[i], context);
    }

    void OnEvent(string method, JsonElement data)
    {
        if (method == "script.message")
        {
            int visible = FindSlot(data.GetProperty("source").GetProperty("context").GetString());
            string? channel = data.GetProperty("channel").GetString();
            if (channel == "panels" && visible >= 0) Active = visible % tabs.Length;
            if (channel == "panel-link" && visible >= 0 && visible < tabs.Length &&
                data.GetProperty("data").GetProperty("value").GetString() is string url)
                _ = RouteAsync(visible, url);
            return;
        }

        string? context = data.GetProperty("context").GetString();
        int slot = FindSlot(context);
        int i = slot < 0 ? -1 : slot % tabs.Length;
        bool child = slot >= tabs.Length;
        if (method == "network.beforeRequestSent" && data.GetProperty("isBlocked").GetBoolean())
        {
            var req = data.GetProperty("request");
            var destination = req.GetProperty("destination").GetString();
            bool topLevel = destination == "document" ||
                (i >= 0 && data.GetProperty("navigation").ValueKind == JsonValueKind.String);
            string requested = req.GetProperty("url").GetString()!;
            bool block = topLevel && !Permitted(i, requested);
            if (block && slot >= 0) Update(slot, PanelState.Blocked, requested);
            _ = HandleAsync(block ? "network.failRequest" : "network.continueRequest",
                new { request = req.GetProperty("request").GetString() });
            return;
        }

        if (i < 0)
        {
            if (method == "browsingContext.contextCreated" &&
                data.GetProperty("parent").ValueKind == JsonValueKind.Null && context != null)
                NewTab(data, context);
            return;
        }
        switch (method)
        {
            case "browsingContext.contextDestroyed":
                if (child)
                {
                    Volatile.Write(ref children[i], null);
                    if (Active == i && !Closed)
                        _ = HandleAsync("browsingContext.activate", new { context = tabs[i] });
                }
                else Closed = true;
                break;
            case "browsingContext.navigationStarted":
                Update(slot, PanelState.Loading);
                break;
            case "browsingContext.navigationCommitted":
                // Also recover from non-network replacements such as a blob URL.
                var url = data.GetProperty("url").GetString()!;
                if (child && url == "about:blank") break;
                Volatile.Write(ref origins[slot], PanelSpec.DisplayOrigin(url));
                if (!Permitted(i, url) && !url.StartsWith("about:neterror") &&
                    !url.StartsWith("about:certerror"))
                {
                    Update(slot, PanelState.Blocked, url);
                    _ = child ? HandleAsync("browsingContext.close", new { context }) :
                        HandleAsync("browsingContext.navigate", new { context, url = StartUrl(i), wait = "none" });
                }
                break;
            case "browsingContext.navigationFailed" when ReadStatus(slot) != PanelState.Blocked:
                Update(slot, PanelState.Failed);
                break;
            case "browsingContext.load" when ReadStatus(slot) == PanelState.Loading:
                Update(slot, PanelState.Ready);
                break;
        }
    }

    async Task HandleAsync(string method, object parameters)
    {
        try { await client.CallAsync(method, parameters); }
        catch (InvalidOperationException ex) when (ex.Message.Contains("no such request") ||
            ex.Message.Contains("no such frame") || ex.Message.Contains("no such window")) { /* Page or request already gone. */ }
        catch (Exception ex) { Error = ex; }
    }
}
