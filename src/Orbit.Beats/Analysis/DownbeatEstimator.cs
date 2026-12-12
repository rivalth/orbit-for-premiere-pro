namespace Orbit.Beats.Analysis;

/// <summary>
/// Picks which beat in each group of <c>beatsPerBar</c> starts the bar. Bar lines tend to carry
/// the strongest kick / bass hits and the biggest harmonic changes (new chord), so each phase is
/// scored by the average low-band onset strength and spectral change on its beats.
/// </summary>
internal static class DownbeatEstimator
{
    public static (int phase, double confidence) Estimate(double[] beatFrames, OnsetFeatures f, int beatsPerBar)
    {
        if (beatsPerBar <= 1 || beatFrames.Length < beatsPerBar * 2) return (0, 0);
        var n = beatFrames.Length;
        var reach = (int)Math.Round(f.FrameRate * 0.05);

        var low = new double[n];
        for (var i = 0; i < n; i++)
        {
            var c = (int)Math.Round(beatFrames[i]);
            double m = 0;
            for (var t = Math.Max(0, c - reach); t <= Math.Min(f.FrameCount - 1, c + reach); t++) m = Math.Max(m, f.LowEnvelope[t]);
            low[i] = m;
        }

        // Mean band spectrum of each inter-beat segment, then distance to the previous one.
        var means = new double[n][];
        for (var i = 0; i < n; i++)
        {
            var a = (int)Math.Round(beatFrames[i]);
            var b = i + 1 < n ? (int)Math.Round(beatFrames[i + 1]) : Math.Min(f.FrameCount, a + (int)Math.Round(beatFrames[i] - beatFrames[Math.Max(0, i - 1)]));
            b = Math.Clamp(b, a + 1, f.FrameCount);
            var m = new double[OnsetFeatures.BandCount];
            for (var t = a; t < b; t++)
                for (var k = 0; k < m.Length; k++) m[k] += f.Bands[t][k];
            for (var k = 0; k < m.Length; k++) m[k] /= b - a;
            means[i] = m;
        }
        var change = new double[n];
        for (var i = 1; i < n; i++) change[i] = 1 - Cosine(means[i], means[i - 1]);

        Standardize(low);
        Standardize(change);

        var scores = new double[beatsPerBar];
        var counts = new int[beatsPerBar];
        for (var i = 0; i < n; i++)
        {
            scores[i % beatsPerBar] += low[i] + change[i];
            counts[i % beatsPerBar]++;
        }
        for (var p = 0; p < beatsPerBar; p++) scores[p] /= Math.Max(1, counts[p]);
        var order = Enumerable.Range(0, beatsPerBar).OrderByDescending(p => scores[p]).ToArray();
        var gap = scores[order[0]] - scores[order[1]];
        return (order[0], Math.Clamp(gap, 0, 1));
    }

    private static double Cosine(double[] a, double[] b)
    {
        double ab = 0, aa = 0, bb = 0;
        for (var i = 0; i < a.Length; i++) { ab += a[i] * b[i]; aa += a[i] * a[i]; bb += b[i] * b[i]; }
        return aa > 0 && bb > 0 ? ab / Math.Sqrt(aa * bb) : 1;
    }

    private static void Standardize(double[] v)
    {
        var mean = v.Average();
        var std = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Length);
        for (var i = 0; i < v.Length; i++) v[i] = std > 1e-9 ? (v[i] - mean) / std : 0;
    }
}
