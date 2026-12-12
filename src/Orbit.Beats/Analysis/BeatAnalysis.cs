namespace Orbit.Beats.Analysis;

/// <param name="Time">Seconds from the start of the media file.</param>
/// <param name="Strength">0..1, how strong the music is on this beat compared with the rest of the song.</param>
/// <param name="BeatInBar">1-based position in the bar; 1 = downbeat.</param>
/// <param name="Bar">1-based bar number.</param>
public readonly record struct BeatPoint(double Time, double Strength, int BeatInBar, int Bar);

/// <param name="Time">Seconds from the start of the media file.</param>
/// <param name="Strength">0..1 relative to the loudest onsets in the song.</param>
public readonly record struct OnsetPoint(double Time, double Strength);

public readonly record struct TempoCandidate(double Bpm, double Score);

/// <summary>Everything the analysis found in one media file. Times are media (source) seconds.</summary>
public sealed record BeatAnalysis
{
    public required double DurationSeconds { get; init; }
    public required double Bpm { get; init; }
    /// <summary>0..1. Low values mean the tempo is ambiguous; try the candidates or a fixed BPM.</summary>
    public required double TempoConfidence { get; init; }
    public required IReadOnlyList<TempoCandidate> TempoCandidates { get; init; }
    public required IReadOnlyList<BeatPoint> Beats { get; init; }
    public required int BeatsPerBar { get; init; }
    /// <summary>Index (0..BeatsPerBar-1) of the first beat that starts a bar.</summary>
    public required int DownbeatPhase { get; init; }
    public required double DownbeatConfidence { get; init; }
    public required IReadOnlyList<OnsetPoint> Onsets { get; init; }
    public required AnalysisOptions Options { get; init; }
    public string Decoder { get; init; } = "";
    public long DecodeMs { get; init; }
    public long AnalysisMs { get; init; }
}
