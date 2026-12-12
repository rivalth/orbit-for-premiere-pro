using Orbit.Beats.Audio;

namespace Orbit.Beats.Tests;

/// <summary>Deterministic synthetic music with known beat times, for testing the analysis.</summary>
internal static class Synth
{
    public const int Rate = 44100;

    public sealed record Song(PcmAudio Audio, double[] Beats, double[] Downbeats);

    /// <summary>
    /// Drum loop: kick on beats 1 and 3, snare on 2 and 4, closed hats on eighth notes,
    /// optional bass note and chord pad changing every bar, plus background noise.
    /// </summary>
    public static Song DrumLoop(double bpm, double seconds, double startOffset = 0.5, int beatsPerBar = 4,
        double noise = 0.02, bool pad = true, int seed = 1, double tempoDrift = 0, double swing = 0)
    {
        var rng = new Random(seed);
        var n = (int)(seconds * Rate);
        var y = new float[n];
        for (var i = 0; i < n; i++) y[i] = (float)((rng.NextDouble() * 2 - 1) * noise);

        var beats = new List<double>();
        var downbeats = new List<double>();
        var t = startOffset;
        var index = 0;
        while (t < seconds - 0.3)
        {
            var currentBpm = bpm * (1 + tempoDrift * (t / seconds));
            var period = 60 / currentBpm;
            beats.Add(t);
            var inBar = index % beatsPerBar;
            if (inBar == 0) downbeats.Add(t);
            if (inBar % 2 == 0) Kick(y, t, inBar == 0 ? 1.0 : 0.8);
            else Snare(y, t, rng, 0.5);
            Hat(y, t, rng, 0.12);
            Hat(y, t + period * (0.5 + swing), rng, 0.08);
            if (pad && inBar == 0) Chord(y, t, period * beatsPerBar, index / beatsPerBar);
            t += period;
            index++;
        }
        return new Song(new PcmAudio(y, Rate), beats.ToArray(), downbeats.ToArray());
    }

    public static void Kick(float[] y, double t, double gain)
    {
        var start = (int)(t * Rate);
        for (var i = 0; i < (int)(0.25 * Rate) && start + i < y.Length; i++)
        {
            var s = (double)i / Rate;
            var freq = 50 + 100 * Math.Exp(-s * 30);
            y[start + i] += (float)(gain * 0.8 * Math.Sin(2 * Math.PI * freq * s) * Math.Exp(-s * 12));
        }
    }

    public static void Snare(float[] y, double t, Random rng, double gain)
    {
        var start = (int)(t * Rate);
        for (var i = 0; i < (int)(0.18 * Rate) && start + i < y.Length; i++)
        {
            var s = (double)i / Rate;
            var tone = Math.Sin(2 * Math.PI * 190 * s) * 0.4;
            y[start + i] += (float)(gain * (tone + (rng.NextDouble() * 2 - 1)) * Math.Exp(-s * 22));
        }
    }

    public static void Hat(float[] y, double t, Random rng, double gain)
    {
        var start = (int)(t * Rate);
        double prev = 0;
        for (var i = 0; i < (int)(0.05 * Rate) && start + i < y.Length; i++)
        {
            var s = (double)i / Rate;
            var w = rng.NextDouble() * 2 - 1;
            var hp = w - prev; // crude high-pass
            prev = w;
            y[start + i] += (float)(gain * hp * Math.Exp(-s * 80));
        }
    }

    private static readonly double[][] Chords = [[220, 277.2, 329.6], [196, 246.9, 293.7], [174.6, 220, 261.6], [164.8, 207.7, 246.9]];

    public static void Chord(float[] y, double t, double length, int bar)
    {
        var notes = Chords[bar % Chords.Length];
        var start = (int)(t * Rate);
        var len = (int)(length * Rate);
        for (var i = 0; i < len && start + i < y.Length; i++)
        {
            var s = (double)i / Rate;
            var env = Math.Min(1, s / 0.01) * Math.Exp(-s * 0.8);
            double v = 0;
            foreach (var f in notes) v += Math.Sin(2 * Math.PI * f * s);
            v += Math.Sin(2 * Math.PI * notes[0] / 2 * s) * 1.5; // bass
            y[start + i] += (float)(0.06 * env * v);
        }
    }

    /// <summary>Fraction of reference beats that have a detected beat within ±tolerance (and vice versa): F-measure.</summary>
    public static double FMeasure(double[] reference, IEnumerable<double> detected, double tolerance = 0.07)
    {
        var d = detected.ToArray();
        if (reference.Length == 0 || d.Length == 0) return 0;
        var used = new bool[d.Length];
        var hits = 0;
        foreach (var r in reference)
        {
            var best = -1;
            var bestErr = tolerance;
            for (var i = 0; i < d.Length; i++)
            {
                if (used[i]) continue;
                var err = Math.Abs(d[i] - r);
                if (err <= bestErr) { bestErr = err; best = i; }
            }
            if (best >= 0) { used[best] = true; hits++; }
        }
        var precision = (double)hits / d.Length;
        var recall = (double)hits / reference.Length;
        return precision + recall > 0 ? 2 * precision * recall / (precision + recall) : 0;
    }

    /// <summary>Mean signed offset (detected − reference) of matched beats, in seconds.</summary>
    public static double MeanOffset(double[] reference, IEnumerable<double> detected, double tolerance = 0.07)
    {
        var d = detected.ToArray();
        var offsets = new List<double>();
        foreach (var r in reference)
        {
            var nearest = d.MinBy(x => Math.Abs(x - r));
            if (Math.Abs(nearest - r) <= tolerance) offsets.Add(nearest - r);
        }
        return offsets.Count > 0 ? offsets.Average() : double.NaN;
    }
}
