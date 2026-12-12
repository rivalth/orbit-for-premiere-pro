using System.Diagnostics;
using Orbit.Beats.Audio;

namespace Orbit.Beats.Analysis;

/// <summary>Runs the full analysis: features → tempo → beats → bars → onsets.</summary>
public static class BeatAnalyzer
{
    /// <summary>
    /// Constant delay of the onset envelope relative to the true attack (window centring and
    /// SuperFlux lag), measured on synthetic click tracks. Subtracted from every time.
    /// </summary>
    internal const double LatencySeconds = -0.005;

    public static BeatAnalysis AnalyzeFile(string path, AnalysisOptions? options = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var decoded = AudioDecoder.Decode(path, ct);
        var decodeMs = sw.ElapsedMilliseconds;
        return Analyze(decoded.Audio, options, ct) with { Decoder = decoded.Decoder, DecodeMs = decodeMs };
    }

    public static BeatAnalysis Analyze(PcmAudio audio, AnalysisOptions? options = null, CancellationToken ct = default)
    {
        var o = (options ?? new AnalysisOptions()).Validate();
        var sw = Stopwatch.StartNew();
        var f = OnsetFeatures.Compute(audio, o.Focus, ct);
        var fps = f.FrameRate;

        var tempo = TempoEstimator.Estimate(f.Envelope, fps, o);
        var period = o.FixedBpm is { } fixedBpm ? fps * 60 / fixedBpm : tempo.PeriodFrames;
        var tightness = o.FixedBpm is null ? o.Tightness : Math.Max(o.Tightness, 1000);
        ct.ThrowIfCancellationRequested();

        var (beatFrames, local) = BeatTracker.Track(f.Envelope, period, tightness);
        var bpm = o.FixedBpm ?? MedianBpm(beatFrames, fps) ?? tempo.Bpm;
        if (o.ConstantTempo && beatFrames.Length >= 4)
        {
            (beatFrames, var fittedPeriod) = FitGrid(beatFrames, period, f.FrameCount, o.FixedBpm is not null);
            bpm = fps * 60 / fittedPeriod;
        }

        var (phase, downbeatConfidence) = DownbeatEstimator.Estimate(beatFrames, f, o.BeatsPerBar);
        var beats = BuildBeats(beatFrames, local, fps, phase, o.BeatsPerBar, f.DurationSeconds);
        var onsets = OnsetPicker.Pick(f.Envelope, fps)
            .Select(p => p with { Time = Math.Round(Math.Max(0, p.Time - LatencySeconds), 4) })
            .ToList();

        return new BeatAnalysis
        {
            DurationSeconds = f.DurationSeconds,
            Bpm = Math.Round(bpm, 2),
            TempoConfidence = Math.Round(tempo.Confidence, 3),
            TempoCandidates = tempo.Candidates,
            Beats = beats,
            BeatsPerBar = o.BeatsPerBar,
            DownbeatPhase = phase,
            DownbeatConfidence = Math.Round(downbeatConfidence, 3),
            Onsets = onsets,
            Options = o,
            AnalysisMs = sw.ElapsedMilliseconds,
        };
    }

    private static double? MedianBpm(double[] beats, double fps)
    {
        if (beats.Length < 3) return null;
        var d = new double[beats.Length - 1];
        for (var i = 1; i < beats.Length; i++) d[i - 1] = beats[i] - beats[i - 1];
        Array.Sort(d);
        return fps * 60 / d[d.Length / 2];
    }

    /// <summary>
    /// Least-squares fit of an even grid (t = a + k·p) to the tracked beats, ignoring outliers,
    /// then extends the grid across the whole song.
    /// </summary>
    internal static (double[] beats, double period) FitGrid(double[] beats, double period, int frameCount, bool keepPeriod)
    {
        var k = new double[beats.Length];
        for (var i = 1; i < beats.Length; i++) k[i] = k[i - 1] + Math.Max(1, Math.Round((beats[i] - beats[i - 1]) / period));
        var use = Enumerable.Repeat(true, beats.Length).ToArray();
        double a = beats[0], p = period;
        for (var iteration = 0; iteration < 3; iteration++)
        {
            double sk = 0, st = 0, skk = 0, skt = 0, cnt = 0;
            for (var i = 0; i < beats.Length; i++)
            {
                if (!use[i]) continue;
                sk += k[i]; st += beats[i]; skk += k[i] * k[i]; skt += k[i] * beats[i]; cnt++;
            }
            if (cnt < 2) break;
            if (keepPeriod) a = (st - p * sk) / cnt;
            else
            {
                var denom = cnt * skk - sk * sk;
                if (Math.Abs(denom) < 1e-9) break;
                p = (cnt * skt - sk * st) / denom;
                a = (st - p * sk) / cnt;
            }
            for (var i = 0; i < beats.Length; i++) use[i] = Math.Abs(beats[i] - (a + p * k[i])) < p * 0.15;
        }
        // First grid point at or after the first tracked beat's neighbourhood, last before the end.
        var startK = Math.Ceiling((beats[0] - a) / p - 0.5);
        var endK = Math.Floor((beats[^1] - a) / p + 0.5);
        var grid = new List<double>();
        for (var kk = startK; kk <= endK; kk++)
        {
            var t = a + kk * p;
            if (t >= 0 && t < frameCount) grid.Add(t);
        }
        return (grid.ToArray(), p);
    }

    private static List<BeatPoint> BuildBeats(double[] frames, float[] local, double fps, int phase, int perBar, double duration)
    {
        var values = new double[frames.Length];
        for (var i = 0; i < frames.Length; i++)
        {
            var f = Math.Clamp((int)Math.Round(frames[i]), 0, local.Length - 1);
            values[i] = local.Length > 0 ? local[f] : 0;
        }
        var sorted = values.OrderBy(v => v).ToArray();
        var reference = sorted.Length > 0 ? Math.Max(1e-9, sorted[(int)Math.Floor(0.95 * (sorted.Length - 1))]) : 1;

        var beats = new List<BeatPoint>(frames.Length);
        for (var i = 0; i < frames.Length; i++)
        {
            var time = Math.Round(Math.Clamp(frames[i] / fps - LatencySeconds, 0, duration), 4);
            // Beats before the first downbeat belong to bar 0 (pickup / anacrusis).
            var rel = i - phase;
            var bar = (int)Math.Floor((double)rel / perBar) + 1;
            var inBar = ((rel % perBar) + perBar) % perBar + 1;
            beats.Add(new BeatPoint(time, Math.Round(Math.Min(1, values[i] / reference), 3), inBar, bar));
        }
        return beats;
    }
}
