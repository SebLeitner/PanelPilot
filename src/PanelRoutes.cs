namespace PanelPilot;

// Route by service URL, never by a user-editable tab caption or a broad login allowance.
internal static class PanelRoutes
{
    internal const string Dispatch = "https://dispatch.simbrief.com/options/custom";
    internal const string Charts = "https://charts.navigraph.com";

    internal static int Destination(Configuration config, string url)
    {
        if (!PanelSpec.IsWebUrl(url)) return -1;
        var target = new Uri(url);
        if (target.Scheme != "https" || !target.IsDefaultPort) return -1;
        bool plan = target.IdnHost == "dispatch.simbrief.com" &&
                    target.AbsolutePath is "/options/custom" or "/options/custom/";
        if (!plan && target.IdnHost != "charts.navigraph.com") return -1;
        return Array.FindIndex(config.Panels, panel =>
        {
            if (panel.IsDemo || !panel.Permits(url)) return false;
            var home = new Uri(panel.Url);
            return home.Scheme == "https" && home.IsDefaultPort &&
                (plan ? home.IdnHost is "simbrief.com" or "www.simbrief.com" or "dispatch.simbrief.com"
                      : home.IdnHost == "charts.navigraph.com");
        });
    }
}
