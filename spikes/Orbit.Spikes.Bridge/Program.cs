// Spike 1 + 2 bridge: a localhost WebSocket server that the UXP test panel
// connects to. It answers three questions:
//   1. Can a UXP plugin open ws://127.0.0.1:<port> at all (Windows and Mac)?
//   2. Does the plugin keep running (heartbeats keep coming) when its panel is closed?
//   3. Which Premiere DOM calls work (driven from the console below)?
// It also answers "beats.plan" requests from the panel (beat markers, see src/Orbit.Beats).
//
// Run:  dotnet run --project spikes/Orbit.Spikes.Bridge [-- --port 52741 --no-pairing --presets <file.prfpset>]

using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Beats.Service;
using Orbit.Spikes.Bridge;
using Orbit.Spikes.Core;

var port = 52741;
var requirePairing = true;
string? presetFile = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--port" && i + 1 < args.Length) port = int.Parse(args[++i]);
    else if (args[i] == "--no-pairing") requirePairing = false;
    else if (args[i] == "--presets" && i + 1 < args.Length) presetFile = args[++i];
}

var log = new BridgeLog();
var beats = new BeatService();
var session = new PluginSession(log, requirePairing, beats);
var presets = new PresetLibrary(log, presetFile);

// The wheel (a separate program in the spikes) asks the bridge to apply presets over
// loopback HTTP. A random token in the user's app data folder keeps other local
// programs from doing the same.
var wheelToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
File.WriteAllText(SpikeFiles.BridgeTokenFile, $"{port}\n{wheelToken}\n");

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

// Wheel -> bridge: apply a pinned preset. Body: {"name": "Folder/Preset"}.
app.MapPost("/wheel/preset", async (HttpContext ctx) =>
{
    if (ctx.Request.Headers["X-Orbit-Token"] != wheelToken) return Results.StatusCode(403);
    var body = await JsonNode.ParseAsync(ctx.Request.Body);
    var name = (string?)body?["name"];
    if (string.IsNullOrWhiteSpace(name)) return Results.BadRequest(new { error = "name missing" });
    log.Info($"wheel asked for preset '{name}'");
    try
    {
        var result = await presets.ApplyAsync(session, name);
        return Results.Json(new { ok = true, result });
    }
    catch (Exception ex)
    {
        log.Error($"wheel preset '{name}': {ex.Message}");
        return Results.Json(new { ok = false, error = ex.Message }, statusCode: 502);
    }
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
try
{
    log.Info(presets.FilePath is { } pf ? $"Effect presets: {pf}" : "Effect presets: Premiere's preset file not found; use 'presetfile <path>'.");
}
catch (Exception ex)
{
    log.Warn($"Effect presets: {ex.Message}");
}
log.Info("Type 'help' for commands.");

_ = Task.Run(() => session.WatchHeartbeatsAsync(app.Lifetime.ApplicationStopping));
await new Repl(session, log, beats, presets).RunAsync(app.Lifetime.ApplicationStopping);
await app.StopAsync();
return 0;
