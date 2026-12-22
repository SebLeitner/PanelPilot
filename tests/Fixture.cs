using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class Fixture : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    public string Url { get; }
    public string? Partner { get; set; }
    public volatile bool ForbiddenHit, Redirected;

    public Fixture()
    {
        listener.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
        _ = Task.Run(ServeAsync);
    }

    async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                _ = RespondAsync(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { }
    }

    async Task RespondAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream);
                var path = (await reader.ReadLineAsync())?.Split(' ').ElementAtOrDefault(1);
                if (path is null) return;
                bool remembered = false;
                while (await reader.ReadLineAsync() is { Length: > 0 } header)
                    if (header.StartsWith("Cookie:") && header.Contains("pp_theme=dark")) remembered = true;
                if (path.StartsWith("/blocked")) ForbiddenHit = true;
                if (path == "/redirect") Redirected = true;
                string status = path switch
                {
                    "/redirect" => "302 Found\r\nLocation: /blocked",
                    "/begin?step=1" => $"302 Found\r\nLocation: {Partner}consent?step=2&return=%2Fcallback",
                    "/callback?step=3" => "200 OK\r\nSet-Cookie: pp_theme=dark; Path=/; Max-Age=3600; HttpOnly; SameSite=Lax",
                    _ => "200 OK"
                };
                string body = path switch
                {
                    "/a" => "<title>A</title><input><script>fetch('/data').then(r=>r.text()).then(t=>document.body.dataset.loaded=t)</script>",
                    "/signin" => """
                        <!doctype html><title>Local form</title>
                        <form method="post" action="/done">
                            <label>Test user<input id="user" name="user" autocomplete="username"></label>
                            <label>Test field<input type="password" name="password" autocomplete="current-password"></label>
                            <button>Continue</button>
                        </form>
                        """,
                    "/done" => "<title>Local result</title><p>Done</p>",
                    "/b" => "<title>B</title>",
                    "/data" => "yes",
                    "/home" => $"<title>{(remembered ? "Restored" : "First visit")}</title>" +
                        "<a id='signin' target='_blank' href='/begin?step=1'>Continue</a>",
                    "/consent?step=2&return=%2Fcallback" => "<title>Consent</title>" +
                        $"<form action='{Partner}callback' target='_blank'><input name='step' value='3'></form>",
                    "/callback?step=3" => "<title>Complete</title><script>localStorage.setItem('test-view','dark')</script>",
                    "/popup" => "<title>Popup</title>",
                    "/opener" => $"<button style='position:fixed;inset:0;width:180px;height:70px' onclick=\"window.open('{Partner}popup','auth','width=600,height=480')\">Open</button>",
                    _ => ""
                };
                await stream.WriteAsync(Encoding.ASCII.GetBytes(
                    $"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\n\r\n{body}"));
            }
            catch (IOException) { }
        }
    }

    public void Dispose() => listener.Stop();
}
