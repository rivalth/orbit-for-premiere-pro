namespace Orbit.Beats.Analysis;

/// <summary>
/// Global tempo from the autocorrelation of the onset envelope. Each lag is scored together with
/// its multiples (a real beat period repeats at 2x, 3x, 4x) and weighted by a log-normal prior
/// around the preferred tempo, which settles octave ambiguity (70 vs 140 BPM).
/// </summary>
internal static class TempoEstimator
{
    private static readonly double[] HarmonicWeights = [1.0, 0.5];
    private const double PriorOctaves = 0.6;

    public sealed record Result(double PeriodFrames, double Bpm, double Confidence, IReadOnlyList<TempoCandidate> Candidates);

    public static Result Estimate(float[] envelope, double fps, AnalysisOptions o)
    {
        var minLag = Math.Max(2, (int)Math.Floor(fps * 60 / o.MaxBpm));
        var maxLag = (int)Math.Ceiling(fps * 60 / o.MinBpm);
        var acLen = maxLag * HarmonicWeights.Length + 2;
        var ac = Autocorrelation(envelope, acLen);

        var score = new double[maxLag + 2];
        for (var lag = minLag; lag <= maxLag + 1; lag++)
        {
            double s = 0;
            for (var h = 0; h < HarmonicWeights.Length; h++)
                s += HarmonicWeights[h] * Interp(ac, lag * (h + 1));
            var bpm = fps * 60 / lag;
            var octaves = Math.Log2(bpm / o.PreferredBpm);
            score[lag] = s * Math.Exp(-0.5 * octaves * octaves / (PriorOctaves * PriorOctaves));
        }

        // Local maxima, best first.
        var peaks = new List<(double lag, double value)>();
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            var left = lag > minLag ? score[lag - 1] : double.NegativeInfinity;
            var right = score[lag + 1];
            if (score[lag] > 0 && score[lag] >= left && score[lag] > right)
            {
                var (offset, value) = Parabola(lag > minLag ? score[lag - 1] : score[lag], score[lag], right);
                peaks.Add((lag + offset, value));
            }
        }
        if (peaks.Count == 0)
        {
            var fallback = fps * 60 / o.PreferredBpm;
            return new Result(fallback, o.PreferredBpm, 0, [new TempoCandidate(o.PreferredBpm, 0)]);
        }
        peaks.Sort((a, b) => b.value.CompareTo(a.value));
        var best = peaks[0];

        // Confidence: how much the winner stands out from the strongest competitor that is not
        // simply the same tempo (within 3%).
        var rival = peaks.Skip(1).FirstOrDefault(p => Math.Abs(p.lag / best.lag - 1) > 0.03);
        var confidence = rival.value > 0 ? Math.Clamp(1 - rival.value / best.value, 0, 1) : 1;

        var candidates = new List<TempoCandidate>();
        foreach (var p in peaks)
        {
            var bpm = fps * 60 / p.lag;
            if (candidates.Any(c => Math.Abs(c.Bpm / bpm - 1) < 0.03)) continue;
            candidates.Add(new TempoCandidate(Math.Round(bpm, 2), Math.Round(p.value / best.value, 3)));
            if (candidates.Count == 4) break;
        }
        return new Result(best.lag, fps * 60 / best.lag, confidence, candidates);
    }

    private static double[] Autocorrelation(float[] x, int maxLag)
    {
        // Direct O(N * maxLag); N ~ 30k frames for 3 minutes, maxLag ~ 700: fast enough and exact.
        var n = x.Length;
        var ac = new double[maxLag + 1];
        Parallel.For(0, maxLag + 1, lag =>
        {
            double s = 0;
            for (var i = lag; i < n; i++) s += x[i] * x[i - lag];
            ac[lag] = n > lag ? s / (n - lag) : 0;
        });
        return ac;
    }

    private static double Interp(double[] a, double i)
    {
        var lo = (int)Math.Floor(i);
        if (lo + 1 >= a.Length) return lo < a.Length ? a[lo] : 0;
        var f = i - lo;
        return a[lo] * (1 - f) + a[lo + 1] * f;
    }

    /// <summary>Vertex of the parabola through three equally spaced points: (offset in -0.5..0.5, value).</summary>
    internal static (double offset, double value) Parabola(double a, double b, double c)
    {
        var denom = a - 2 * b + c;
        if (Math.Abs(denom) < 1e-12) return (0, b);
        var offset = Math.Clamp(0.5 * (a - c) / denom, -0.5, 0.5);
        return (offset, b - 0.25 * (a - c) * offset);
    }
}
