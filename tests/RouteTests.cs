using PanelPilot;

internal static class RouteTests
{
    internal static void Run(Action<bool,string> check)
    {
        var config = Configuration.Parse("""
            {"panels":[
                {"name":"WorldTourPilot","url":"http://127.0.0.1:18766/"},
                {"name":"SimBrief","url":"https://other.test/","mode":"free"},
                {"name":"Charts","url":"https://charts.navigraph.com/","mode":"domain"},
                {"name":"Meine Planung","url":"https://www.simbrief.com/home/","mode":"domain",
                 "domains":["https://*.simbrief.com","https://*.navigraph.com"]}]}
            """);
        string free = PanelRoutes.Dispatch + "?type=337364_1631550522735&reg=D-ASTI&units=KGS&addedfuel_units=wgt&addedfuel_label=extra&addedfuel=2.0";
        check(PanelRoutes.Destination(config, free) == 3, "Free flight by service, not by caption");
        check(PanelRoutes.Destination(config, free+"&orig=EDDM&dest=LIPZ") == 3, "Planned leg");
        check(PanelRoutes.Destination(config, PanelRoutes.Charts+"/airports/LIPZ") == 2, "Dedicated charts panel");
        check(!config.Panels[0].Permits(free), "Source remains strict");
        foreach (var url in new[]{"http://dispatch.simbrief.com/options/custom",
            "https://dispatch.simbrief.com.evil.test/options/custom", "https://identity.navigraph.com/login",
            "https://dispatch.simbrief.com:8443/options/custom", "https://dispatch.simbrief.com/options/other",
            "https://user@dispatch.simbrief.com/options/custom"})
            check(PanelRoutes.Destination(config,url) == -1, "Do not route " + url);
        check(PanelRoutes.Destination(new Configuration([config.Panels[0]]),free)==-1, "No target");
        check(PanelRoutes.Destination(new Configuration([new PanelSpec("Plan","https://www.simbrief.com/")]),free)==-1,
            "Do not bypass target restrictions");
    }
}
