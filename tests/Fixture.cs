using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class Fixture : IDisposable
{
    readonly TcpListener listener = new(IPAddress.Loopback, 0);
    public string Url { get; }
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
                while (await reader.ReadLineAsync() is { Length: > 0 }) { }
                if (path == "/blocked") ForbiddenHit = true;
                if (path == "/redirect") Redirected = true;
                string status = path == "/redirect" ? "302 Found\r\nLocation: /blocked" : "200 OK";
                string body = path switch
                {
                    "/a" => "<title>A</title><input><script>fetch('/data').then(r=>r.text()).then(t=>document.body.dataset.loaded=t)</script>",
                    "/b" => "<title>B</title>",
                    "/data" => "yes",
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
