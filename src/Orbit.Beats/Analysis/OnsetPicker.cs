namespace Orbit.Beats.Analysis;

/// <summary>Finds individual hits (transients) in the onset envelope by adaptive peak picking.</summary>
internal static class OnsetPicker
{
    public static List<OnsetPoint> Pick(float[] env, double fps)
    {
        var n = env.Length;
        var peakReach = Math.Max(1, (int)Math.Round(0.03 * fps));
        var meanReach = Math.Max(1, (int)Math.Round(0.1 * fps));
        var minGap = 0.03 * fps;
        var prefix = new double[n + 1];
        for (var i = 0; i < n; i++) prefix[i + 1] = prefix[i] + env[i];

        var raw = new List<(double frame, double value)>();
        var lastFrame = double.NegativeInfinity;
        for (var t = 1; t < n - 1; t++)
        {
            var v = env[t];
            if (v <= 0.3) continue; // below ~0.3 std: noise floor
            var isMax = true;
            for (var j = Math.Max(0, t - peakReach); j <= Math.Min(n - 1, t + peakReach) && isMax; j++)
                if (env[j] > v || (env[j] == v && j < t)) isMax = false;
            if (!isMax) continue;
            var a = Math.Max(0, t - meanReach);
            var b = Math.Min(n, t + meanReach + 1);
            var localMean = (prefix[b] - prefix[a]) / (b - a);
            if (v < localMean + 0.2) continue;
            if (t - lastFrame < minGap) continue;
            var (offset, _) = TempoEstimator.Parabola(env[t - 1], v, env[t + 1]);
            raw.Add((t + offset, v - localMean));
            lastFrame = t;
        }
        if (raw.Count == 0) return [];

        // Strength relative to the loud end of the song (98th percentile = 1.0).
        var sorted = raw.Select(r => r.value).OrderBy(v => v).ToArray();
        var reference = Math.Max(1e-9, sorted[(int)Math.Floor(0.98 * (sorted.Length - 1))]);
        return raw.Select(r => new OnsetPoint(r.frame / fps, Math.Round(Math.Min(1, r.value / reference), 3))).ToList();
    }
}
