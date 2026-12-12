using Orbit.Beats.Analysis;
using Xunit;

namespace Orbit.Beats.Tests;

public class AnalysisTests
{
    [Theory]
    [InlineData(75)]
    [InlineData(90)]
    [InlineData(97)]
    [InlineData(120)]
    [InlineData(128)]
    [InlineData(140)]
    [InlineData(160)]
    public void Finds_tempo_and_beats(double bpm)
    {
        var song = Synth.DrumLoop(bpm, 40);
        var a = BeatAnalyzer.Analyze(song.Audio);

        Assert.InRange(a.Bpm, bpm * 0.99, bpm * 1.01);
        var times = a.Beats.Select(b => b.Time).ToArray();
        Assert.True(Synth.FMeasure(song.Beats, times) >= 0.97, $"F={Synth.FMeasure(song.Beats, times):0.000}");
        Assert.InRange(Synth.MeanOffset(song.Beats, times), -0.008, 0.008);
    }

    [Fact]
    public void Very_fast_tempo_is_found_or_halved_but_beats_still_line_up()
    {
        var song = Synth.DrumLoop(174, 40);
        var a = BeatAnalyzer.Analyze(song.Audio);
        Assert.True(Math.Abs(a.Bpm - 174) < 2 || Math.Abs(a.Bpm - 87) < 1, $"bpm {a.Bpm}");
        Assert.Contains(a.TempoCandidates, c => Math.Abs(c.Bpm - 174) < 2);
        // Every detected beat is a real beat, even when only every other one is found.
        var hits = a.Beats.Count(b => song.Beats.Any(r => Math.Abs(r - b.Time) < 0.03));
        Assert.True(hits >= a.Beats.Count * 0.95);
    }

    [Fact]
    public void Fixed_bpm_overrides_detection()
    {
        var song = Synth.DrumLoop(128, 30);
        var a = BeatAnalyzer.Analyze(song.Audio, new AnalysisOptions { FixedBpm = 64 });
        Assert.Equal(64, a.Bpm);
        var hits = a.Beats.Count(b => song.Beats.Any(r => Math.Abs(r - b.Time) < 0.03));
        Assert.True(hits >= a.Beats.Count * 0.95);
    }

    [Theory]
    [InlineData(0.2, 0.0, 0.0)]   // loud noise
    [InlineData(0.02, 0.04, 0.0)] // tempo drifts +4% over the song
    [InlineData(0.02, 0.0, 0.16)] // swung eighths
    public void Survives_noise_drift_and_swing(double noise, double drift, double swing)
    {
        var song = Synth.DrumLoop(118, 60, noise: noise, tempoDrift: drift, swing: swing);
        var a = BeatAnalyzer.Analyze(song.Audio);
        Assert.True(Synth.FMeasure(song.Beats, a.Beats.Select(b => b.Time)) >= 0.95);
    }

    [Theory]
    [InlineData(4, 120)]
    [InlineData(3, 105)]
    public void Finds_bar_starts(int beatsPerBar, double bpm)
    {
        var song = Synth.DrumLoop(bpm, 60, beatsPerBar: beatsPerBar);
        var a = BeatAnalyzer.Analyze(song.Audio, new AnalysisOptions { BeatsPerBar = beatsPerBar });
        var downbeats = a.Beats.Where(b => b.BeatInBar == 1).Select(b => b.Time);
        Assert.True(Synth.FMeasure(song.Downbeats, downbeats) >= 0.95);
    }

    [Fact]
    public void Constant_tempo_gives_an_even_grid()
    {
        var song = Synth.DrumLoop(123, 60, noise: 0.1);
        var a = BeatAnalyzer.Analyze(song.Audio, new AnalysisOptions { ConstantTempo = true });
        Assert.InRange(a.Bpm, 122.9, 123.1);
        var gaps = a.Beats.Zip(a.Beats.Skip(1), (x, y) => y.Time - x.Time).ToArray();
        Assert.True(gaps.Max() - gaps.Min() < 0.001);
        Assert.True(Synth.FMeasure(song.Beats, a.Beats.Select(b => b.Time), 0.02) >= 0.97);
    }

    [Fact]
    public void Focus_modes_all_track_a_full_mix()
    {
        var song = Synth.DrumLoop(110, 40);
        foreach (var focus in Enum.GetValues<OnsetFocus>())
        {
            var a = BeatAnalyzer.Analyze(song.Audio, new AnalysisOptions { Focus = focus });
            Assert.True(Synth.FMeasure(song.Beats, a.Beats.Select(b => b.Time)) >= 0.95, focus.ToString());
        }
    }

    [Fact]
    public void Onsets_include_every_drum_hit()
    {
        var song = Synth.DrumLoop(100, 30, pad: false);
        var a = BeatAnalyzer.Analyze(song.Audio);
        // Each beat has a kick or snare; all of them should be found as onsets.
        var found = song.Beats.Count(t => a.Onsets.Any(o => Math.Abs(o.Time - t) < 0.02));
        Assert.True(found >= song.Beats.Length * 0.97, $"{found}/{song.Beats.Length}");
        Assert.All(a.Onsets, o => Assert.InRange(o.Strength, 0, 1));
    }

    [Fact]
    public void Silence_does_not_crash()
    {
        var a = BeatAnalyzer.Analyze(new Audio.PcmAudio(new float[44100 * 5], 44100));
        Assert.True(a.Beats.Count < 20);
        Assert.Empty(a.Onsets);
    }

    [Fact]
    public void Options_are_clamped()
    {
        var o = new AnalysisOptions { MinBpm = 300, MaxBpm = 10, FixedBpm = -1, BeatsPerBar = 0, Tightness = double.NaN }.Validate();
        Assert.True(o.MaxBpm > o.MinBpm);
        Assert.Null(o.FixedBpm);
        Assert.Equal(1, o.BeatsPerBar);
        Assert.True(double.IsFinite(o.Tightness));
    }
}
