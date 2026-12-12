using Orbit.Beats.Analysis;
using Orbit.Beats.Markers;
using Xunit;

namespace Orbit.Beats.Tests;

public class PlannerTests
{
    /// <summary>16 beats at 120 BPM starting at 1.0 s, bars of 4 starting on the second beat (phase 1).</summary>
    private static BeatAnalysis Fake(int phase = 1)
    {
        var beats = Enumerable.Range(0, 16).Select(i =>
        {
            var rel = i - phase;
            return new BeatPoint(1.0 + i * 0.5, i % 2 == 0 ? 1.0 : 0.4, ((rel % 4) + 4) % 4 + 1, (int)Math.Floor(rel / 4.0) + 1);
        }).ToList();
        return new BeatAnalysis
        {
            DurationSeconds = 10,
            Bpm = 120,
            TempoConfidence = 1,
            TempoCandidates = [new TempoCandidate(120, 1)],
            Beats = beats,
            BeatsPerBar = 4,
            DownbeatPhase = phase,
            DownbeatConfidence = 1,
            Onsets = [new OnsetPoint(1.0, 1.0), new OnsetPoint(1.25, 0.2), new OnsetPoint(1.5, 0.6), new OnsetPoint(2.0, 0.95)],
            Options = new AnalysisOptions(),
        };
    }

    private static double[] Times(MarkerPlan p) => p.Markers.Select(m => m.Time).ToArray();

    [Fact]
    public void Default_is_one_marker_per_beat_with_bar_names()
    {
        var p = MarkerPlanner.Plan(Fake());
        Assert.Equal(16, p.Markers.Count);
        Assert.Equal("0.4", p.Markers[0].Name); // pickup beat before the first bar
        Assert.Equal("1.1", p.Markers[1].Name);
        Assert.Equal(MarkerKind.Downbeat, p.Markers[1].Kind);
        Assert.Equal(1, p.Markers[1].ColorIndex);
        Assert.Equal(0, p.Markers[2].ColorIndex);
        Assert.StartsWith(MarkerPlanner.Tag, p.Markers[0].Comment);
    }

    [Fact]
    public void Bars_mode_keeps_only_downbeats()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { Source = MarkerSource.Bars });
        Assert.Equal([1.5, 3.5, 5.5, 7.5], Times(p));
    }

    [Fact]
    public void Downbeat_shift_moves_the_bar_start()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { Source = MarkerSource.Bars, DownbeatShift = 1 });
        Assert.Equal([2.0, 4.0, 6.0, 8.0], Times(p));
    }

    [Fact]
    public void Every_n_with_start_index()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { EveryN = 4, StartIndex = 1 });
        Assert.Equal([1.5, 3.5, 5.5, 7.5], Times(p));
    }

    [Fact]
    public void Subdivision_adds_points_between_beats()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { Subdivision = 2 });
        Assert.Equal(32, p.Markers.Count);
        Assert.Equal(1.25, p.Markers[1].Time, 6);
        Assert.Equal(MarkerKind.Subdivision, p.Markers[1].Kind);
        Assert.Equal("0.4+", p.Markers[1].Name);
    }

    [Fact]
    public void Offset_and_min_strength()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { OffsetMs = -40, MinStrength = 0.5 });
        Assert.Equal(8, p.Markers.Count);
        Assert.Equal(0.96, p.Markers[0].Time, 6);
    }

    [Fact]
    public void Clip_timing_maps_media_time_to_the_timeline()
    {
        // Clip uses media 2.0..5.0 s, placed at 10 s on the timeline, at 200% speed.
        var clip = new ClipTiming(10, 2.0, 5.0, Speed: 2);
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings(), clip);
        Assert.Equal([10.0, 10.25, 10.5, 10.75, 11.0, 11.25], Times(p));
        Assert.Equal(2.0, p.Markers[0].MediaTime, 6);
    }

    [Fact]
    public void Reversed_clip_is_mirrored_and_sorted()
    {
        var clip = new ClipTiming(0, 1.0, 3.0, Reversed: true);
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings(), clip);
        Assert.Equal([0.5, 1.0, 1.5, 2.0], Times(p));
    }

    [Fact]
    public void Range_gap_and_cap()
    {
        var ranged = MarkerPlanner.Plan(Fake(), new MarkerSettings { RangeStart = 2, RangeEnd = 4 });
        Assert.Equal([2.0, 2.5, 3.0, 3.5], Times(ranged));

        var gapped = MarkerPlanner.Plan(Fake(), new MarkerSettings { MinGapMs = 900 });
        Assert.Equal(8, gapped.Markers.Count);

        var capped = MarkerPlanner.Plan(Fake(), new MarkerSettings { MaxMarkers = 3 });
        Assert.Equal(3, capped.Markers.Count);
        Assert.True(capped.Truncated);
    }

    [Theory]
    [InlineData(100, 4)]
    [InlineData(50, 3)]
    [InlineData(0, 2)]
    public void Onset_sensitivity(double sensitivity, int expected)
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { Source = MarkerSource.Onsets, Sensitivity = sensitivity });
        Assert.Equal(expected, p.Markers.Count);
        Assert.All(p.Markers, m => Assert.Equal(MarkerKind.Onset, m.Kind));
    }

    [Fact]
    public void Name_template_tokens()
    {
        var p = MarkerPlanner.Plan(Fake(), new MarkerSettings { NameTemplate = "{n} | {bar}.{beat} | {bpm} | {time}" });
        Assert.Equal("2 | 1.1 | 120 | 0:01.50", p.Markers[1].Name);
    }

    [Fact]
    public void Settings_are_clamped()
    {
        var s = new MarkerSettings { EveryN = 0, StartIndex = 9, Subdivision = 99, ColorIndex = 12, NameTemplate = " " }.Validate();
        Assert.Equal(1, s.EveryN);
        Assert.Equal(0, s.StartIndex);
        Assert.Equal(8, s.Subdivision);
        Assert.Equal(7, s.ColorIndex);
        Assert.Equal("{n}", s.NameTemplate);
    }
}
