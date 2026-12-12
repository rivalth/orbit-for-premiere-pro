using System.Globalization;
using Orbit.Beats.Analysis;

namespace Orbit.Beats.Markers;

/// <summary>Turns a <see cref="BeatAnalysis"/> into the list of markers to add, following <see cref="MarkerSettings"/>.</summary>
public static class MarkerPlanner
{
    /// <summary>First line of every marker comment. Lets Orbit find (and remove) its own markers.</summary>
    public const string Tag = "orbit:beat";

    private readonly record struct Point(double Time, double Strength, MarkerKind Kind, int Bar, string Beat);

    public static MarkerPlan Plan(BeatAnalysis analysis, MarkerSettings? settings = null, ClipTiming? clip = null)
    {
        var s = (settings ?? new MarkerSettings()).Validate();
        var points = s.Source == MarkerSource.Onsets ? OnsetPoints(analysis, s) : GridPoints(analysis, s);
        var candidates = points.Count;

        // Every Nth, starting at StartIndex.
        if (s.EveryN > 1)
            points = points.Where((_, i) => i >= s.StartIndex && (i - s.StartIndex) % s.EveryN == 0).ToList();

        var offset = s.OffsetMs / 1000.0;
        var placed = new List<(double time, double media, Point point)>();
        foreach (var p in points)
        {
            var media = p.Time + offset;
            if (media < 0 || media > analysis.DurationSeconds) continue;
            if (clip is not null && !clip.Contains(media)) continue;
            var time = clip?.ToTimeline(media) ?? media;
            if (s.RangeStart is { } a && time < a) continue;
            if (s.RangeEnd is { } b && time >= b) continue;
            placed.Add((time, media, p));
        }
        // A reversed clip walks the media backwards; markers must be in timeline order.
        placed.Sort((x, y) => x.time.CompareTo(y.time));

        var result = new List<PlannedMarker>();
        var lastTime = double.NegativeInfinity;
        var truncated = false;
        var bpmText = analysis.Bpm.ToString("0.##", CultureInfo.InvariantCulture);
        foreach (var (time, media, p) in placed)
        {
            if (time - lastTime < s.MinGapMs / 1000.0) continue;
            if (result.Count >= s.MaxMarkers) { truncated = true; break; }

            var n = result.Count + 1;
            var name = s.NameTemplate
                .Replace("{n}", n.ToString(CultureInfo.InvariantCulture))
                .Replace("{bar}", p.Bar.ToString(CultureInfo.InvariantCulture))
                .Replace("{beat}", p.Beat)
                .Replace("{bpm}", bpmText)
                .Replace("{time}", FormatTime(time));
            var color = p.Kind == MarkerKind.Downbeat && s.DownbeatColorIndex is { } dc ? dc : s.ColorIndex;
            var comment = $"{Tag}\n{KindName(p.Kind)} · {bpmText} BPM · güç {p.Strength.ToString("0.00", CultureInfo.InvariantCulture)}";
            result.Add(new PlannedMarker(Math.Round(time, 5), Math.Round(media, 5), name, comment, color, p.Kind, p.Strength));
            lastTime = time;
        }
        return new MarkerPlan(result, truncated, candidates);
    }

    private static List<Point> GridPoints(BeatAnalysis a, MarkerSettings s)
    {
        var perBar = Math.Max(1, a.BeatsPerBar);
        var phase = ((a.DownbeatPhase + s.DownbeatShift) % perBar + perBar) % perBar;
        var beats = a.Beats;
        var main = new List<(int index, BeatPoint beat, int bar, int inBar)>();
        for (var i = 0; i < beats.Count; i++)
        {
            var rel = i - phase;
            var bar = (int)Math.Floor((double)rel / perBar) + 1;
            var inBar = ((rel % perBar) + perBar) % perBar + 1;
            if (s.Source == MarkerSource.Bars && inBar != 1) continue;
            main.Add((i, beats[i], bar, inBar));
        }

        var points = new List<Point>();
        for (var m = 0; m < main.Count; m++)
        {
            var (index, beat, bar, inBar) = main[m];
            var isDown = inBar == 1 && perBar > 1;
            if (beat.Strength >= s.MinStrength)
                points.Add(new Point(beat.Time, beat.Strength, isDown ? MarkerKind.Downbeat : MarkerKind.Beat, bar, inBar.ToString(CultureInfo.InvariantCulture)));
            if (s.Subdivision <= 1) continue;

            // Interval to the next main point; the last one reuses the previous interval.
            double span;
            if (m + 1 < main.Count) span = main[m + 1].beat.Time - beat.Time;
            else if (m > 0) span = beat.Time - main[m - 1].beat.Time;
            else continue;
            // Do not bridge gaps (e.g. a break where tracking dropped out).
            var expected = 60.0 / Math.Max(1, a.Bpm) * (s.Source == MarkerSource.Bars ? perBar : 1);
            if (span > expected * 1.6) continue;
            for (var k = 1; k < s.Subdivision; k++)
            {
                var label = s.Subdivision == 2 ? $"{inBar}+" : $"{inBar}:{k + 1}";
                points.Add(new Point(beat.Time + span * k / s.Subdivision, beat.Strength, MarkerKind.Subdivision, bar, label));
            }
        }
        return points;
    }

    private static List<Point> OnsetPoints(BeatAnalysis a, MarkerSettings s)
    {
        // Sensitivity 100 keeps every detected hit; 0 keeps only the loudest.
        var threshold = 0.9 * (1 - s.Sensitivity / 100.0);
        var points = new List<Point>();
        var beatIndex = 0;
        foreach (var o in a.Onsets)
        {
            if (o.Strength < threshold) continue;
            // Bar number of the nearest preceding beat, for naming.
            while (beatIndex + 1 < a.Beats.Count && a.Beats[beatIndex + 1].Time <= o.Time) beatIndex++;
            var bar = a.Beats.Count > 0 ? a.Beats[beatIndex].Bar : 0;
            var inBar = a.Beats.Count > 0 ? a.Beats[beatIndex].BeatInBar : 0;
            points.Add(new Point(o.Time, o.Strength, MarkerKind.Onset, bar, inBar.ToString(CultureInfo.InvariantCulture)));
        }
        return points;
    }

    private static string KindName(MarkerKind kind) => kind switch
    {
        MarkerKind.Downbeat => "ölçü başı",
        MarkerKind.Subdivision => "ara vuruş",
        MarkerKind.Onset => "vuruş (transient)",
        _ => "vuruş",
    };

    private static string FormatTime(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}";
    }
}
