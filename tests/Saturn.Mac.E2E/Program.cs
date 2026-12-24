using System.Net;
using System.Net.Sockets;
using Saturn.Core.Models;
using Saturn.Core.Platform;
using Saturn.Core.Toml;
using Saturn.Desktop;
using Saturn.Platform.Mac;

static int FreePort()
{
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    listener.Stop();
    return port;
}

if (args.Length < 3)
{
    Console.Error.WriteLine("usage: Saturn.Mac.E2E <tt-link-file-or-value> <engine-dir> <target-url>");
    return 2;
}

var link = args[0].StartsWith("saturn://") || args[0].StartsWith("tt://") || args[0].StartsWith("saturn://")
    ? args[0].Trim()
    : File.ReadAllText(args[0]).Trim();
var imported = ProfileImporter.Import(link);
var profile = imported.Profile;
var root = Path.Combine(Path.GetTempPath(), "st-mac-e2e-" + Guid.NewGuid().ToString("N"));
var paths = new AppPaths(root, args[1]);
paths.EnsureRoot();
var platform = new MacEnginePlatform();
var engineManager = new ProcessEngineManager(paths, platform);
var settings = new AppSettings
{
    Mode = ConnectionMode.Proxy,
    EngineSocksPort = FreePort(),
    ProxyPort = FreePort(),
    KillSwitch = false,
    LogLevel = "info",
};
var backend = new DesktopVpnBackend(
    paths,
    engineManager,
    platform,
    new MacProcessResolver(),
    new MacTrafficMeter(),
    new MacPrivilegeService());
await using var session = backend.CreateSession(new VpnSessionRequest
{
    Profile = profile,
    Settings = settings,
    Mode = ConnectionMode.Proxy,
    Rules = [],
    Routing = new RoutingSettings(),
});
session.StateChanged += state => Console.WriteLine("STATE " + state);
try
{
    await session.StartAsync();
    if (session.State != VpnSessionState.Connected)
        throw new InvalidOperationException("Session did not reach Connected: " + session.State);
    using var http = new HttpClient(new HttpClientHandler
    {
        Proxy = new WebProxy($"http://127.0.0.1:{settings.ProxyPort}"),
        UseProxy = true,
    }) { Timeout = TimeSpan.FromSeconds(15) };
    var body = await http.GetStringAsync(args[2]);
    Console.WriteLine("HTTP BODY: " + body);
    if (body != "st-e2e-target-ok")
        throw new InvalidOperationException("Unexpected tunneled response: " + body);
    await Task.Delay(500);
    var traffic = session.Traffic;
    Console.WriteLine($"Traffic: up={traffic.BytesUp}; down={traffic.BytesDown}; active={traffic.ActiveConnections}; proxyHits={traffic.RuleHitsProxy}");
    if (traffic.BytesDown <= 0)
        throw new InvalidOperationException("Traffic counters were not updated");
    Console.WriteLine("MACOS E2E OK");
}
finally
{
    await session.StopAsync();
    try { Directory.Delete(root, true); } catch { }
}
return 0;
