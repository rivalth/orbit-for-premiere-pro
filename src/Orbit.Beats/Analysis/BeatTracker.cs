namespace Orbit.Beats.Analysis;

/// <summary>
/// Dynamic-programming beat tracker (Ellis 2007): finds the beat sequence that best balances
/// "land on strong onsets" against "keep the spacing close to the tempo period".
/// </summary>
internal static class BeatTracker
{
    /// <returns>Beat positions in (fractional) frames, plus the local score used to rate them.</returns>
    public static (double[] beats, float[] localScore) Track(float[] envelope, double period, double tightness)
    {
        var n = envelope.Length;
        var local = Smooth(envelope, period);
        if (n == 0) return ([], local);

        var cum = new double[n];
        var back = new int[n];
        var minStep = (int)Math.Round(period / 2);
        var maxStep = (int)Math.Round(period * 2);
        // Precompute the transition penalty for every step length.
        var penalty = new double[maxStep + 1];
        for (var d = 1; d <= maxStep; d++)
        {
            var l = Math.Log(d / period);
            penalty[d] = -tightness * l * l;
        }

        for (var t = 0; t < n; t++)
        {
            var best = double.NegativeInfinity;
            var arg = -1;
            for (var d = Math.Max(1, minStep); d <= maxStep && t - d >= 0; d++)
            {
                var v = cum[t - d] + penalty[d];
                if (v > best) { best = v; arg = t - d; }
            }
            // Starting a new chain is allowed only when nothing better exists (first beats).
            if (arg < 0 || best < 0) { cum[t] = local[t]; back[t] = -1; }
            else { cum[t] = local[t] + best; back[t] = arg; }
        }

        var last = LastBeat(cum);
        var frames = new List<int>();
        for (var t = last; t >= 0; t = back[t]) frames.Add(t);
        frames.Reverse();
        var trimmed = Trim(frames, local);

        // Sub-frame position from the local score around each beat.
        var beats = new double[trimmed.Count];
        for (var i = 0; i < trimmed.Count; i++)
        {
            var f = trimmed[i];
            if (f > 0 && f < n - 1)
            {
                var (offset, _) = TempoEstimator.Parabola(local[f - 1], local[f], local[f + 1]);
                beats[i] = f + offset;
            }
            else beats[i] = f;
        }
        return (beats, local);
    }

    /// <summary>Gaussian smoothing with width tied to the period (as in librosa).</summary>
    private static float[] Smooth(float[] e, double period)
    {
        var half = Math.Max(1, (int)Math.Round(period / 8));
        var sigma = period / 32;
        var kernel = new double[2 * half + 1];
        for (var i = -half; i <= half; i++) kernel[i + half] = Math.Exp(-0.5 * (i / sigma) * (i / sigma));
        var outp = new float[e.Length];
        for (var t = 0; t < e.Length; t++)
        {
            double s = 0;
            for (var i = -half; i <= half; i++)
            {
                var j = t + i;
                if (j >= 0 && j < e.Length) s += e[j] * kernel[i + half];
            }
            outp[t] = (float)s;
        }
        return outp;
    }

    /// <summary>The last frame whose cumulative score is a local maximum above half the median of such maxima.</summary>
    private static int LastBeat(double[] cum)
    {
        var maxima = new List<int>();
        for (var t = 1; t < cum.Length - 1; t++)
            if (cum[t] > cum[t - 1] && cum[t] >= cum[t + 1]) maxima.Add(t);
        if (maxima.Count == 0) return Array.IndexOf(cum, cum.Max());
        var values = maxima.Select(t => cum[t]).OrderBy(v => v).ToArray();
        var threshold = 0.5 * values[values.Length / 2];
        for (var i = maxima.Count - 1; i >= 0; i--)
            if (cum[maxima[i]] >= threshold) return maxima[i];
        return maxima[^1];
    }

    /// <summary>Drops weak beats at the very start and end (silence, fade in/out).</summary>
    private static List<int> Trim(List<int> frames, float[] local)
    {
        if (frames.Count < 3) return frames;
        double sq = 0;
        foreach (var f in frames) sq += local[f] * local[f];
        var threshold = 0.5 * Math.Sqrt(sq / frames.Count);
        var a = 0;
        var b = frames.Count - 1;
        while (a < b && local[frames[a]] < threshold) a++;
        while (b > a && local[frames[b]] < threshold) b--;
        return frames.GetRange(a, b - a + 1);
    }
}
