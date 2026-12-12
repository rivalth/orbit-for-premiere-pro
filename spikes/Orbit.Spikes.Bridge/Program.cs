// Spike 1 + 2 bridge: a localhost WebSocket server that the UXP test panel
// connects to. It answers three questions:
//   1. Can a UXP plugin open ws://127.0.0.1:<port> at all (Windows and Mac)?
//   2. Does the plugin keep running (heartbeats keep coming) when its panel is closed?
//   3. Which Premiere DOM calls work (driven from the console below)?
// It also answers "beats.plan" requests from the panel (beat markers, see src/Orbit.Beats).
//
// Run:  dotnet run --project spikes/Orbit.Spikes.Bridge [-- --port 52741 --no-pairing]

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Beats.Service;
using Orbit.Spikes.Bridge;
using Orbit.Spikes.Core;

var port = 52741;
var requirePairing = true;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--port" && i + 1 < args.Length) port = int.Parse(args[++i]);
    else if (args[i] == "--no-pairing") requirePairing = false;
}

var log = new BridgeLog();
var beats = new BeatService();
var session = new PluginSession(log, requirePairing, beats);

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
// Loopback only: nothing outside this machine can reach the bridge.
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

// Plain HTTP probe: tells us whether fetch() works even if WebSocket does not.
app.MapGet("/health", (HttpContext ctx) =>
{
    log.Info($"HTTP /health from {ctx.Connection.RemoteIpAddress} (origin: {ctx.Request.Headers.Origin})");
    return Results.Json(new { ok = true, app = "orbit-spike-bridge", time = DateTimeOffset.Now });
});

app.Map("/orbit", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = 400;
        return;
    }
    log.Info($"WebSocket upgrade from {ctx.Connection.RemoteIpAddress}, Origin='{ctx.Request.Headers.Origin}', UA='{ctx.Request.Headers.UserAgent}'");
    using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
    await session.RunAsync(ws, ctx.RequestAborted);
});

try
{
    await app.StartAsync();
}
catch (IOException ex)
{
    log.Error($"Could not listen on 127.0.0.1:{port} ({ex.InnerException?.Message ?? ex.Message}). Is another bridge running? Try --port <n>.");
    return 1;
}
log.Info($"Orbit spike bridge listening on ws://127.0.0.1:{port}/orbit and http://127.0.0.1:{port}/health");
if (requirePairing) log.Info($"Pairing code: {session.PairingCode}  (type it into the Orbit Spike panel)");
else log.Info("Pairing disabled (--no-pairing).");
log.Info($"Log file: {log.FilePath}");
log.Info("Type 'help' for commands.");

_ = Task.Run(() => session.WatchHeartbeatsAsync(app.Lifetime.ApplicationStopping));
await new Repl(session, log, beats).RunAsync(app.Lifetime.ApplicationStopping);
await app.StopAsync();
return 0;
