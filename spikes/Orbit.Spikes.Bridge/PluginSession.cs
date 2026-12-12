using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Beats.Service;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Bridge;

/// <summary>
/// Holds the (single) connected UXP plugin, does pairing, tracks heartbeats
/// and lets the console send JSON-RPC requests to the plugin.
/// </summary>
public sealed class PluginSession(BridgeLog log, bool requirePairing, BeatService beats)
{
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonRpc.Message>> _pending = new();
    private readonly HashSet<string> _tokens = [];
    private WebSocket? _socket;
    private bool _authenticated;
    private int _nextId;
    private DateTimeOffset _lastHeartbeat = DateTimeOffset.MinValue;
    private long _heartbeatCount;
    private TimeSpan _longestGap;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public string PairingCode { get; } = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    public bool IsConnected => _socket?.State == WebSocketState.Open && _authenticated;
    public string Status =>
        _socket?.State != WebSocketState.Open ? "no plugin connected"
        : !_authenticated ? "connected, waiting for pairing"
        : $"paired; heartbeats={_heartbeatCount}, last={(DateTimeOffset.Now - _lastHeartbeat).TotalSeconds:0.0}s ago, longest gap={_longestGap.TotalSeconds:0.0}s";

    public async Task RunAsync(WebSocket ws, CancellationToken ct)
    {
        if (_socket is { State: WebSocketState.Open })
        {
            log.Warn("A second plugin connection replaced the first one.");
            try { await _socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "replaced", ct); } catch { /* ignore */ }
        }
        _socket = ws;
        _authenticated = !requirePairing;
        var buffer = new byte[64 * 1024];
        var sb = new StringBuilder();
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close) break;
                sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                if (!result.EndOfMessage) continue;
                var text = sb.ToString();
                sb.Clear();
                await HandleAsync(text, ct);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            log.Warn($"Socket ended: {ex.Message}");
        }
        log.Warn($"Plugin disconnected ({ws.CloseStatus?.ToString() ?? ws.State.ToString()}). {Status}");
        foreach (var (_, tcs) in _pending) tcs.TrySetCanceled();
        _pending.Clear();
    }

    private async Task HandleAsync(string text, CancellationToken ct)
    {
        var msg = JsonRpc.Parse(text);
        switch (msg.Kind)
        {
            case JsonRpc.Kind.Response:
                if (msg.Id is not null && _pending.TryRemove((int)msg.Id, out var tcs)) tcs.TrySetResult(msg);
                return;

            case JsonRpc.Kind.Request when msg.Method == "hello":
                await HandleHelloAsync(msg, ct);
                return;

            case JsonRpc.Kind.Request or JsonRpc.Kind.Notification when !_authenticated:
                log.Warn($"Ignored '{msg.Method}' before pairing.");
                if (msg.Kind == JsonRpc.Kind.Request) await SendRawAsync(JsonRpc.Error(msg.Id, -32001, "not paired"), ct);
                return;

            case JsonRpc.Kind.Request when msg.Method == "beats.plan":
                // Analysis can take a few seconds: answer from a background task so heartbeats keep flowing.
                _ = Task.Run(() => HandleBeatsAsync(msg, ct), ct);
                return;

            case JsonRpc.Kind.Notification when msg.Method == "heartbeat":
                OnHeartbeat(msg.Params);
                return;

            case JsonRpc.Kind.Notification when msg.Method == "log":
                log.Info($"[panel] {(string?)msg.Params?["message"]}");
                return;

            case JsonRpc.Kind.Notification when msg.Method == "lifecycle":
                log.Info($"[lifecycle] {msg.Params?.ToJsonString()}");
                return;

            case JsonRpc.Kind.Notification when msg.Method == "probeResult":
                LogProbe(msg.Params);
                return;

            case JsonRpc.Kind.Invalid:
                log.Warn($"Invalid message: {msg.ErrorMessage}: {Truncate(text)}");
                return;

            default:
                log.Info($"Unhandled {msg.Kind} '{msg.Method}': {Truncate(msg.Params?.ToJsonString() ?? "")}");
                if (msg.Kind == JsonRpc.Kind.Request) await SendRawAsync(JsonRpc.Error(msg.Id, -32601, "method not found"), ct);
                return;
        }
    }

    private async Task HandleHelloAsync(JsonRpc.Message msg, CancellationToken ct)
    {
        var p = msg.Params;
        log.Info($"hello: host={(string?)p?["hostVersion"]} uxp={(string?)p?["uxpVersion"]} os={(string?)p?["platform"]} url={(string?)p?["url"]}");
        string? token = null;
        if (!_authenticated)
        {
            var given = (string?)p?["token"];
            var code = (string?)p?["pairingCode"];
            if (given is not null && _tokens.Contains(given))
            {
                _authenticated = true;
            }
            else if (code is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(PairingCode)))
            {
                token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                _tokens.Add(token);
                _authenticated = true;
            }
        }

        if (!_authenticated)
        {
            log.Warn("Pairing failed (wrong code or unknown token).");
            await SendRawAsync(JsonRpc.Error(msg.Id, -32001, "pairing required"), ct);
            return;
        }

        log.Good("Plugin paired and connected. Spike 1 question 1 answered: YES, UXP can reach the local WebSocket.");
        _lastHeartbeat = DateTimeOffset.Now;
        await SendRawAsync(JsonRpc.Result(msg.Id, new JsonObject
        {
            ["server"] = "orbit-spike-bridge",
            ["token"] = token,
            ["heartbeatSeconds"] = 2,
        }), ct);
    }

    private async Task HandleBeatsAsync(JsonRpc.Message msg, CancellationToken ct)
    {
        var path = (string?)msg.Params?["mediaPath"];
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await beats.HandleAsync(msg.Params, ct);
            var a = result?["analysis"];
            log.Good($"beats.plan {Path.GetFileName(path)}: {(double?)a?["bpm"]} BPM, {result?["markers"]?.AsArray().Count} markers, " +
                     $"{(bool?)a?["cached"] switch { true => "cached", _ => $"decode {(long?)a?["decodeMs"]} ms + analysis {(long?)a?["analysisMs"]} ms" }}, total {sw.ElapsedMilliseconds} ms");
            await SendRawAsync(JsonRpc.Result(msg.Id, result), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Error($"beats.plan {path}: {ex.Message}");
            await SendRawAsync(JsonRpc.Error(msg.Id, -32002, ex.Message), ct);
        }
    }

    private void OnHeartbeat(JsonNode? p)
    {
        var now = DateTimeOffset.Now;
        if (_heartbeatCount > 0)
        {
            var gap = now - _lastHeartbeat;
            if (gap > _longestGap) _longestGap = gap;
            if (gap > TimeSpan.FromSeconds(6))
                log.Warn($"Heartbeat gap of {gap.TotalSeconds:0.0}s (panelVisible={(bool?)p?["panelVisible"]}).");
        }
        _lastHeartbeat = now;
        _heartbeatCount++;
        if (_heartbeatCount % 30 == 0)
            log.Info($"heartbeat #{_heartbeatCount} seq={(long?)p?["seq"]} panelVisible={(bool?)p?["panelVisible"]}");
    }

    /// <summary>Warns when heartbeats stop while the socket is still open (e.g. panel closed, plugin suspended).</summary>
    public async Task WatchHeartbeatsAsync(CancellationToken ct)
    {
        var warned = false;
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1000, ct).ContinueWith(_ => { });
            if (!IsConnected || _heartbeatCount == 0) { warned = false; continue; }
            var silent = DateTimeOffset.Now - _lastHeartbeat;
            if (silent > TimeSpan.FromSeconds(10) && !warned)
            {
                log.Warn($"No heartbeat for {silent.TotalSeconds:0}s while the socket is open: the plugin may be suspended.");
                warned = true;
            }
            else if (silent < TimeSpan.FromSeconds(3)) warned = false;
        }
    }

    public async Task<JsonRpc.Message> CallAsync(string method, JsonNode? @params, TimeSpan timeout, CancellationToken ct)
    {
        if (!IsConnected) throw new InvalidOperationException("No paired plugin.");
        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonRpc.Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        var sw = Stopwatch.StartNew();
        await SendRawAsync(JsonRpc.Request(id, method, @params), ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        await using (cts.Token.Register(() => tcs.TrySetException(new TimeoutException($"{method} timed out after {timeout.TotalSeconds:0}s"))))
        {
            var result = await tcs.Task;
            log.Info($"{method} answered in {sw.ElapsedMilliseconds} ms (round trip).");
            return result;
        }
    }

    private async Task SendRawAsync(string json, CancellationToken ct)
    {
        var ws = _socket ?? throw new InvalidOperationException("No socket.");
        await _sendLock.WaitAsync(ct);
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct); }
        finally { _sendLock.Release(); }
    }

    private void LogProbe(JsonNode? p)
    {
        var ok = (bool?)p?["ok"] ?? false;
        var line = $"[probe] {(string?)p?["name"]}: {(string?)p?["detail"]}";
        if (ok) log.Good(line); else log.Error(line);
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "...";
}
