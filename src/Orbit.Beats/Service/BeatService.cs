using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Orbit.Beats.Analysis;
using Orbit.Beats.Markers;

namespace Orbit.Beats.Service;

/// <summary>What the Premiere panel sends: which file, how to analyse it, how to place markers.</summary>
public sealed record BeatRequest
{
    public required string MediaPath { get; init; }
    public AnalysisOptions Analysis { get; init; } = new();
    public MarkerSettings Markers { get; init; } = new();
    /// <summary>Clip placement on the timeline. Null = markers in media time (clip / source markers).</summary>
    public ClipTiming? Clip { get; init; }
}

public sealed record AnalysisSummary(
    double Bpm,
    double TempoConfidence,
    IReadOnlyList<TempoCandidate> TempoCandidates,
    double DurationSeconds,
    int BeatCount,
    int OnsetCount,
    int BeatsPerBar,
    int DownbeatPhase,
    double DownbeatConfidence,
    string Decoder,
    long DecodeMs,
    long AnalysisMs,
    bool Cached);

public sealed record MarkerDto(double T, string Name, string Comment, int Color, MarkerKind Kind);

public sealed record BeatResponse(AnalysisSummary Analysis, IReadOnlyList<MarkerDto> Markers, bool Truncated, int Candidates);

/// <summary>Shared by the helper (JSON-RPC from the panel) and the command line tool.</summary>
public sealed class BeatService(AnalysisCache? cache = null)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    private readonly AnalysisCache _cache = cache ?? new AnalysisCache();

    public async Task<BeatResponse> PlanAsync(BeatRequest request, CancellationToken ct = default)
    {
        var (analysis, cached) = await _cache.GetAsync(request.MediaPath, request.Analysis, ct);
        var plan = MarkerPlanner.Plan(analysis, request.Markers, request.Clip);
        return new BeatResponse(
            Summarize(analysis, cached),
            plan.Markers.Select(m => new MarkerDto(m.Time, m.Name, m.Comment, m.ColorIndex, m.Kind)).ToList(),
            plan.Truncated,
            plan.Candidates);
    }

    public static AnalysisSummary Summarize(BeatAnalysis a, bool cached) => new(
        a.Bpm, a.TempoConfidence, a.TempoCandidates, Math.Round(a.DurationSeconds, 3), a.Beats.Count, a.Onsets.Count,
        a.BeatsPerBar, a.DownbeatPhase, a.DownbeatConfidence, a.Decoder, a.DecodeMs, a.AnalysisMs, cached);

    /// <summary>JSON-RPC entry point: params in, result out (both JSON).</summary>
    public async Task<JsonNode?> HandleAsync(JsonNode? @params, CancellationToken ct = default)
    {
        var request = @params?.Deserialize<BeatRequest>(Json) ?? throw new ArgumentException("missing params");
        if (string.IsNullOrWhiteSpace(request.MediaPath)) throw new ArgumentException("mediaPath is required");
        var response = await PlanAsync(request, ct);
        return JsonSerializer.SerializeToNode(response, Json);
    }
}
