namespace Orbit.Beats.Analysis;

/// <summary>Which part of the spectrum drives beat and onset detection.</summary>
public enum OnsetFocus
{
    /// <summary>Whole spectrum (default; works for most music).</summary>
    Full,
    /// <summary>Kick and bass (below ~250 Hz). Good for electronic, hip-hop, pop with a clear kick.</summary>
    Low,
    /// <summary>Snare, claps and hats (above ~2 kHz). Good when the low end is muddy.</summary>
    High,
}

/// <summary>Settings that change the analysis itself (anything here invalidates the cache).</summary>
public sealed record AnalysisOptions
{
    /// <summary>Lowest tempo considered by the automatic tempo search.</summary>
    public double MinBpm { get; init; } = 60;
    /// <summary>Highest tempo considered by the automatic tempo search.</summary>
    public double MaxBpm { get; init; } = 200;
    /// <summary>Tempo the search leans towards when two octaves look equally good (e.g. 70 vs 140).</summary>
    public double PreferredBpm { get; init; } = 120;
    /// <summary>Skip tempo detection and track beats at exactly this tempo.</summary>
    public double? FixedBpm { get; init; }
    /// <summary>How strictly beats follow the tempo (librosa-style tightness). Higher = steadier grid, lower = follows the music.</summary>
    public double Tightness { get; init; } = 400;
    /// <summary>Force a perfectly even grid fitted to the tracked beats (best for electronic / click-tracked music).</summary>
    public bool ConstantTempo { get; init; }
    public OnsetFocus Focus { get; init; } = OnsetFocus.Full;
    /// <summary>Beats per bar used to find bar starts (downbeats).</summary>
    public int BeatsPerBar { get; init; } = 4;

    public AnalysisOptions Validate()
    {
        static double Clamp(double v, double lo, double hi) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : lo;
        var min = Clamp(MinBpm, 30, 300);
        var max = Clamp(MaxBpm, 30, 300);
        if (max < min * 1.2)
        {
            max = Math.Min(300, min * 2);
            min = Math.Min(min, max / 2);
        }
        return this with
        {
            MinBpm = min,
            MaxBpm = max,
            PreferredBpm = Clamp(PreferredBpm, min, max),
            FixedBpm = FixedBpm is { } f && f > 0 ? Clamp(f, 20, 400) : null,
            Tightness = Clamp(Tightness, 1, 2000),
            BeatsPerBar = Math.Clamp(BeatsPerBar, 1, 16),
        };
    }
}
