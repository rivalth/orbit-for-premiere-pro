using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Orbit.Beats.Service;
using Orbit.Core;
using Orbit.Core.Bridge;

namespace Orbit.Helper.Bridge;

/// <summary>
/// The connected Orbit panel in Premiere (one at a time): pairing, heartbeats, and
/// JSON-RPC calls in both directions.
///
/// Pairing: the first time, the user types the 6-digit code shown by the helper into the
/// panel. The helper answers with a random token the panel keeps; the token is stored in
/// <see cref="OrbitPaths.PairedPanelsFile"/> so later connections need no code.
/// </summary>
public sealed class PluginSession(OrbitLog log, BeatService beats)
{
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonRpc.Message>> _pending = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly Lock _tokenGate = new();
    private HashSet<string>? _tokens;
    private WebSocket? _socket;
    private bool _authenticated;
    private int _nextId;
    private DateTimeOffset _lastHeartbeat = DateTimeOffset.MinValue;
    private int _failedPairings;

    public string PairingCode { get; private set; } = NewCode();
    public string? HostVersion { get; private set; }
    public bool IsConnected => _socket?.State == WebSocketState.Open && _authenticated;

    /// <summary>Raised (on a background thread) when the panel connects, pairs or disconnects.</summary>
    public event Action? StatusChanged;

    public string Status =>
        _socket?.State != WebSocketState.Open ? "Premiere paneli bağlı değil"
        : !_authenticated ? "Panel bağlandı, eşleştirme kodu bekleniyor"
        : $"Premiere paneli bağlı{(HostVersion is null ? "" : $" (Premiere {HostVersion})")}";

    /// <summary>Forgets every paired panel and makes a new code (panels must pair again).</summary>
    public void ResetPairing()
    {
        lock (_tokenGate)
        {
            _tokens = [];
            SaveTokens();
        }
        PairingCode = NewCode();
        log.Write("bridge: pairing reset; panels must enter the new code");
        StatusChanged?.Invoke();
    }

    public async Task RunAsync(WebSocket ws, CancellationToken ct)
    {
        if (_socket is { State: WebSocketState.Open } old)
        {
            log.Write("bridge: a new panel connection replaced the previous one");
            try { await old.CloseAsync(WebSocketCloseStatus.PolicyViolation, "replaced", ct); } catch { /* already gone */ }
        }
        _socket = ws;
        _authenticated = false;
        StatusChanged?.Invoke();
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
                await HandleAsync(ws, text, ct);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
            log.Write($"bridge: socket ended: {ex.Message}");
        }
        if (ReferenceEquals(_socket, ws))
        {
            _authenticated = false;
            foreach (var (_, tcs) in _pending) tcs.TrySetCanceled();
            _pending.Clear();
            log.Write("bridge: panel disconnected");
            StatusChanged?.Invoke();
        }
    }

    private async Task HandleAsync(WebSocket ws, string text, CancellationToken ct)
    {
        var msg = JsonRpc.Parse(text);
        switch (msg.Kind)
        {
            case JsonRpc.Kind.Response:
                if (msg.Id is not null && _pending.TryRemove((int)msg.Id, out var tcs)) tcs.TrySetResult(msg);
                return;

            case JsonRpc.Kind.Request when msg.Method == "hello":
                await HelloAsync(ws, msg, ct);
                return;

            case JsonRpc.Kind.Request or JsonRpc.Kind.Notification when !_authenticated:
                if (msg.Kind == JsonRpc.Kind.Request) await SendAsync(ws, JsonRpc.Error(msg.Id, -32001, "not paired"), ct);
                return;

            case JsonRpc.Kind.Request when msg.Method == "beats.plan":
                // Analysis can take seconds: answer from a background task so heartbeats keep flowing.
                _ = Task.Run(() => BeatsAsync(ws, msg, ct), ct);
                return;

            case JsonRpc.Kind.Notification when msg.Method == "heartbeat":
                _lastHeartbeat = DateTimeOffset.Now;
                return;

            case JsonRpc.Kind.Notification when msg.Method == "log":
                log.Write($"panel: {(string?)msg.Params?["message"]}");
                return;

            case JsonRpc.Kind.Notification when msg.Method is "lifecycle" or "probeResult":
                log.Write($"panel {msg.Method}: {Truncate(msg.Params?.ToJsonString() ?? "")}");
                return;

            case JsonRpc.Kind.Invalid:
                log.Write($"bridge: invalid message: {msg.ErrorMessage}");
                return;

            default:
                if (msg.Kind == JsonRpc.Kind.Request) await SendAsync(ws, JsonRpc.Error(msg.Id, -32601, "method not found"), ct);
                return;
        }
    }

    private async Task HelloAsync(WebSocket ws, JsonRpc.Message msg, CancellationToken ct)
    {
        var p = msg.Params;
        HostVersion = (string?)p?["hostVersion"];
        string? newToken = null;
        var given = (string?)p?["token"];
        var code = (string?)p?["pairingCode"];
        if (given is not null && KnownTokens().Contains(given))
        {
            _authenticated = true;
        }
        else if (code is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code.Trim()), Encoding.UTF8.GetBytes(PairingCode)))
        {
            newToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            lock (_tokenGate)
            {
                KnownTokens().Add(newToken);
                SaveTokens();
            }
            _authenticated = true;
        }

        if (!_authenticated)
        {
            log.Write("bridge: pairing failed (wrong code or unknown token)");
            if (code is not null && ++_failedPairings >= 5)
            {
                // Another local program guessing the code: make a new one.
                _failedPairings = 0;
                PairingCode = NewCode();
                log.Write("bridge: 5 wrong pairing codes; a new code was generated");
            }
            await SendAsync(ws, JsonRpc.Error(msg.Id, -32001, "pairing required"), ct);
            StatusChanged?.Invoke();
            return;
        }

        log.Write($"bridge: panel paired{(newToken is null ? " (saved token)" : " (new code)")}; Premiere {HostVersion}, UXP {(string?)p?["uxpVersion"]}");
        _lastHeartbeat = DateTimeOffset.Now;
        await SendAsync(ws, JsonRpc.Result(msg.Id, new JsonObject
        {
            ["server"] = "orbit",
            ["version"] = typeof(PluginSession).Assembly.GetName().Version?.ToString(3),
            ["token"] = newToken,
            ["heartbeatSeconds"] = 2,
        }), ct);
        StatusChanged?.Invoke();
    }

    private async Task BeatsAsync(WebSocket ws, JsonRpc.Message msg, CancellationToken ct)
    {
        var path = (string?)msg.Params?["mediaPath"];
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await beats.HandleAsync(msg.Params, ct);
            var a = result?["analysis"];
            log.Write($"beats: {Path.GetFileName(path)} {(double?)a?["bpm"]} BPM, {result?["markers"]?.AsArray().Count} markers, {sw.ElapsedMilliseconds} ms{((bool?)a?["cached"] == true ? " (cached)" : "")}");
            await SendAsync(ws, JsonRpc.Result(msg.Id, result), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Write($"beats: {path}: FAILED {ex.Message}");
            await SendAsync(ws, JsonRpc.Error(msg.Id, -32002, ex.Message), ct);
        }
    }

    /// <summary>Calls a method in the panel and returns its result, or throws with the panel's error.</summary>
    public async Task<JsonNode?> CallAsync(string method, JsonNode? @params, TimeSpan timeout, CancellationToken ct = default)
    {
        var ws = _socket;
        if (ws is null || !IsConnected)
            throw new InvalidOperationException("Premiere paneli bağlı değil. Premiere'de Pencere > UXP Eklentileri > Orbit panelini açın.");
        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonRpc.Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        var sw = Stopwatch.StartNew();
        await SendAsync(ws, JsonRpc.Request(id, method, @params), ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        await using (cts.Token.Register(() =>
        {
            _pending.TryRemove(id, out _);
            tcs.TrySetException(new TimeoutException($"Panel {timeout.TotalSeconds:0} sn içinde yanıt vermedi ({method})."));
        }))
        {
            var msg = await tcs.Task;
            log.Write($"bridge: {method} answered in {sw.ElapsedMilliseconds} ms{(msg.ErrorMessage is null ? "" : $" with error: {msg.ErrorMessage}")}");
            if (msg.ErrorMessage is not null) throw new InvalidOperationException(msg.ErrorMessage);
            return msg.Result;
        }
    }

    private async Task SendAsync(WebSocket ws, string json, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct);
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct); }
        finally { _sendLock.Release(); }
    }

    private HashSet<string> KnownTokens()
    {
        lock (_tokenGate)
        {
            if (_tokens is not null) return _tokens;
            _tokens = [];
            try
            {
                if (File.Exists(OrbitPaths.PairedPanelsFile))
                    foreach (var line in File.ReadAllLines(OrbitPaths.PairedPanelsFile))
                        if (line.Trim().Length == 32) _tokens.Add(line.Trim());
            }
            catch (IOException ex)
            {
                log.Write($"bridge: could not read paired panels: {ex.Message}");
            }
            return _tokens;
        }
    }

    private void SaveTokens()
    {
        try { File.WriteAllLines(OrbitPaths.PairedPanelsFile, _tokens ?? []); }
        catch (IOException ex) { log.Write($"bridge: could not save paired panels: {ex.Message}"); }
    }

    private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300] + "...";
}
