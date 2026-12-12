namespace Orbit.Beats.Markers;

public enum MarkerSource
{
    /// <summary>Every beat (quarter note in 4/4).</summary>
    Beats,
    /// <summary>Only the first beat of each bar.</summary>
    Bars,
    /// <summary>Individual hits (transients), not tied to the tempo grid.</summary>
    Onsets,
}

/// <summary>How the analysis turns into markers. Changing these never re-runs the analysis.</summary>
public sealed record MarkerSettings
{
    public MarkerSource Source { get; init; } = MarkerSource.Beats;
    /// <summary>Keep every Nth point (1 = all, 2 = every other, 4 = once per 4/4 bar...).</summary>
    public int EveryN { get; init; } = 1;
    /// <summary>Which of the N points to keep (0-based). E.g. EveryN=2, StartIndex=1 keeps the off-beats 2 and 4.</summary>
    public int StartIndex { get; init; }
    /// <summary>Split each beat or bar into this many equal parts (1 = none, 2 = eighths, 4 = sixteenths).</summary>
    public int Subdivision { get; init; } = 1;
    /// <summary>Shift every marker by this many milliseconds (negative = earlier). Useful to cut slightly before the hit.</summary>
    public double OffsetMs { get; init; }
    /// <summary>Move the bar start by this many beats when the detected "1" is wrong.</summary>
    public int DownbeatShift { get; init; }
    /// <summary>0..1. Beats/bars weaker than this are skipped (0 = keep all).</summary>
    public double MinStrength { get; init; }
    /// <summary>0..100, onsets only. Higher finds quieter hits.</summary>
    public double Sensitivity { get; init; } = 50;
    /// <summary>Drop a marker if it is closer than this to the previous one.</summary>
    public double MinGapMs { get; init; }
    /// <summary>Only place markers at or after this time (timeline seconds when a clip is given, otherwise media seconds).</summary>
    public double? RangeStart { get; init; }
    /// <summary>Only place markers before this time (same units as <see cref="RangeStart"/>).</summary>
    public double? RangeEnd { get; init; }
    /// <summary>Safety cap. Premiere slows down with thousands of markers.</summary>
    public int MaxMarkers { get; init; } = 3000;
    /// <summary>Tokens: {n} running number, {bar}, {beat}, {bpm}, {time} (m:ss.ff).</summary>
    public string NameTemplate { get; init; } = "{bar}.{beat}";
    /// <summary>Premiere marker color index (0 green, 1 red, 2 purple, 3 orange, 4 yellow, 5 white, 6 blue, 7 cyan).</summary>
    public int ColorIndex { get; init; } = 0;
    /// <summary>Color for bar starts; null = same as <see cref="ColorIndex"/>.</summary>
    public int? DownbeatColorIndex { get; init; } = 1;

    public MarkerSettings Validate() => this with
    {
        EveryN = Math.Clamp(EveryN, 1, 64),
        StartIndex = Math.Clamp(StartIndex, 0, Math.Clamp(EveryN, 1, 64) - 1),
        Subdivision = Math.Clamp(Subdivision, 1, 8),
        OffsetMs = double.IsFinite(OffsetMs) ? Math.Clamp(OffsetMs, -5000, 5000) : 0,
        DownbeatShift = DownbeatShift,
        MinStrength = double.IsFinite(MinStrength) ? Math.Clamp(MinStrength, 0, 1) : 0,
        Sensitivity = double.IsFinite(Sensitivity) ? Math.Clamp(Sensitivity, 0, 100) : 50,
        MinGapMs = double.IsFinite(MinGapMs) ? Math.Clamp(MinGapMs, 0, 60000) : 0,
        MaxMarkers = Math.Clamp(MaxMarkers, 1, 20000),
        NameTemplate = string.IsNullOrWhiteSpace(NameTemplate) ? "{n}" : NameTemplate,
        ColorIndex = Math.Clamp(ColorIndex, 0, 7),
        DownbeatColorIndex = DownbeatColorIndex is { } d ? Math.Clamp(d, 0, 7) : null,
    };
}

/// <summary>Where the music clip sits in the sequence. Times in seconds.</summary>
/// <param name="StartSeconds">Clip start on the timeline.</param>
/// <param name="InPointSeconds">First media second used by the clip.</param>
/// <param name="OutPointSeconds">Media second where the clip ends.</param>
/// <param name="Speed">Playback speed (1 = 100%). Absolute value.</param>
/// <param name="Reversed">Clip plays backwards.</param>
public sealed record ClipTiming(double StartSeconds, double InPointSeconds, double OutPointSeconds, double Speed = 1, bool Reversed = false)
{
    public double ToTimeline(double mediaSeconds)
    {
        var speed = Speed > 0 ? Speed : 1;
        return Reversed
            ? StartSeconds + (OutPointSeconds - mediaSeconds) / speed
            : StartSeconds + (mediaSeconds - InPointSeconds) / speed;
    }

    public bool Contains(double mediaSeconds) => mediaSeconds >= InPointSeconds && mediaSeconds < OutPointSeconds;
}

public enum MarkerKind { Beat, Downbeat, Subdivision, Onset }

/// <param name="Time">Where to put the marker: timeline seconds when a clip was given, otherwise media seconds.</param>
/// <param name="MediaTime">The same point in the media file.</param>
public sealed record PlannedMarker(double Time, double MediaTime, string Name, string Comment, int ColorIndex, MarkerKind Kind, double Strength);

public sealed record MarkerPlan(IReadOnlyList<PlannedMarker> Markers, bool Truncated, int Candidates);
