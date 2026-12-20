using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace BuildingHub.Deploy.Tests;

/// <summary>
/// Stands in for IIS over a folder of the FTPS server: 503 while <c>app_offline.htm</c> is there, otherwise ready
/// with the version of the package files in the folder.
/// </summary>
internal sealed class StubSite : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly string _root;

    public StubSite(string root)
    {
        _root = root;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Url = new Uri($"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/");
        }

        _listener.Prefixes.Add(Url.AbsoluteUri);
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    public Uri Url { get; }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var versionFile = Path.Combine(_root, Deploy.Package.VersionFile);
            var (status, body) = File.Exists(Path.Combine(_root, "app_offline.htm")) || !File.Exists(versionFile)
                ? (503, "offline")
                : context.Request.Url!.AbsolutePath switch
                {
                    "/health/ready" => (200, "ready"),
                    "/api/buildinghub/v1/system/info" => (200, JsonSerializer.Serialize(new
                    {
                        version = JsonDocument.Parse(File.ReadAllText(versionFile)).RootElement.GetProperty("version").GetString() + "+0abc",
                    })),
                    _ => (404, "not found"),
                };
            context.Response.StatusCode = status;
            var bytes = Encoding.UTF8.GetBytes(body);
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    public void Dispose() => _listener.Close();
}
