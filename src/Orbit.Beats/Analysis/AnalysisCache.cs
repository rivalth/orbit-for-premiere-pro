using System.Diagnostics;
using Orbit.Beats.Audio;

namespace Orbit.Beats.Analysis;

/// <summary>
/// Keeps recent decoded audio and analyses in memory, so moving a slider in the panel only
/// re-plans markers. Entries are keyed by path, size and modification time, so an edited
/// file is analysed again.
/// </summary>
public sealed class AnalysisCache(int maxAnalyses = 16, int maxAudio = 2)
{
    private readonly Lock _gate = new();
    private readonly LinkedList<(string key, BeatAnalysis value)> _analyses = new();
    private readonly LinkedList<(string key, AudioDecoder.Result value)> _audio = new();
    private readonly Dictionary<string, Lazy<Task<BeatAnalysis>>> _running = new();

    public async Task<(BeatAnalysis analysis, bool cached)> GetAsync(string path, AnalysisOptions options, CancellationToken ct = default)
    {
        var o = options.Validate();
        var fileKey = FileKey(path);
        var key = $"{fileKey}|{o}";
        Lazy<Task<BeatAnalysis>> job;
        lock (_gate)
        {
            if (Find(_analyses, key) is { } hit) return (hit, true);
            if (!_running.TryGetValue(key, out job!))
            {
                job = new Lazy<Task<BeatAnalysis>>(() => Task.Run(() => Compute(path, fileKey, o, ct), ct));
                _running[key] = job;
            }
        }
        try
        {
            var result = await job.Value;
            lock (_gate) Put(_analyses, key, result, maxAnalyses);
            return (result, false);
        }
        finally
        {
            lock (_gate) _running.Remove(key);
        }
    }

    private BeatAnalysis Compute(string path, string fileKey, AnalysisOptions o, CancellationToken ct)
    {
        AudioDecoder.Result? decoded;
        long decodeMs = 0;
        lock (_gate) decoded = Find(_audio, fileKey);
        if (decoded is null)
        {
            var sw = Stopwatch.StartNew();
            decoded = AudioDecoder.Decode(path, ct);
            decodeMs = sw.ElapsedMilliseconds;
            lock (_gate) Put(_audio, fileKey, decoded, maxAudio);
        }
        return BeatAnalyzer.Analyze(decoded.Audio, o, ct) with { Decoder = decoded.Decoder, DecodeMs = decodeMs };
    }

    private static string FileKey(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException($"Media file not found: {path}", path);
        return $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}";
    }

    private static T? Find<T>(LinkedList<(string key, T value)> list, string key) where T : class
    {
        for (var node = list.First; node is not null; node = node.Next)
        {
            if (node.Value.key != key) continue;
            list.Remove(node);
            list.AddFirst(node);
            return node.Value.value;
        }
        return null;
    }

    private static void Put<T>(LinkedList<(string key, T value)> list, string key, T value, int max)
    {
        for (var node = list.First; node is not null; node = node.Next)
            if (node.Value.key == key) { list.Remove(node); break; }
        list.AddFirst((key, value));
        while (list.Count > max) list.RemoveLast();
    }
}
