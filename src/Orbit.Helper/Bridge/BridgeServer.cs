using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Orbit.Helper.Bridge;

/// <summary>
/// Loopback-only server the Premiere panel connects to: ws://127.0.0.1:&lt;port&gt;/orbit
/// (JSON-RPC) and http://127.0.0.1:&lt;port&gt;/health. Nothing outside this computer can reach it.
/// </summary>
public sealed class BridgeServer(OrbitLog log, PluginSession session) : IAsyncDisposable
{
    private WebApplication? _app;

    public int Port { get; private set; }
    public string? Error { get; private set; }

    public async Task StartAsync(int port)
    {
        Port = port;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

        app.MapGet("/health", () => Results.Json(new { ok = true, app = "orbit", connected = session.IsConnected }));

        app.Map("/orbit", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            log.Write($"bridge: panel connecting (origin '{ctx.Request.Headers.Origin}')");
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            await session.RunAsync(ws, ctx.RequestAborted);
        });

        try
        {
            await app.StartAsync();
            _app = app;
            Error = null;
            log.Write($"bridge: listening on ws://127.0.0.1:{port}/orbit, pairing code {session.PairingCode}");
        }
        catch (IOException ex)
        {
            Error = $"127.0.0.1:{port} kullanılamıyor ({ex.InnerException?.Message ?? ex.Message}). Başka bir Orbit ya da deneme köprüsü açık olabilir.";
            log.Write($"bridge: FAILED {Error}");
            await app.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await _app.StopAsync(cts.Token);
        } catch { /* shutting down anyway */ }
        await _app.DisposeAsync();
        _app = null;
    }
}
