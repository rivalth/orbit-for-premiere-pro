// orbit-beats: analyse a song and print / export the markers Orbit would add.
// Runs anywhere .NET 10 runs (macOS, Windows, Linux); no Premiere needed.
//
//   dotnet run --project src/Orbit.Beats.Cli -- song.mp3
//   dotnet run --project src/Orbit.Beats.Cli -- song.m4a --mode bars --click check.wav

using System.Globalization;
using System.Text.Json;
using Orbit.Beats.Analysis;
using Orbit.Beats.Audio;
using Orbit.Beats.Markers;
using Orbit.Beats.Service;

const string Usage = """
    orbit-beats <audio file> [options]

    Analysis (re-analyses the file):
      --bpm <n>            fixed tempo, skip tempo detection
      --min-bpm <n>        lowest tempo to consider (default 60)
      --max-bpm <n>        highest tempo to consider (default 200)
      --prefer-bpm <n>     tempo to lean towards when 70 vs 140 is ambiguous (default 120)
      --tightness <n>      how strictly beats follow the tempo (default 400; lower follows the music more, 1000+ = rigid)
      --grid               force a perfectly even grid (electronic / click-track music)
      --focus <f>          full | low (kick, bass) | high (snare, hats)   (default full)
      --beats-per-bar <n>  for bar detection (default 4)

    Markers (instant, no re-analysis):
      --mode <m>           beats | bars | onsets          (default beats)
      --every <n>          keep every Nth marker          (default 1)
      --start <k>          which of the N to keep, 0-based (default 0)
      --subdiv <n>         split each beat/bar into n parts (2 = eighths)
      --offset <ms>        shift all markers (negative = earlier)
      --downbeat-shift <n> move bar starts by n beats
      --min-strength <0-1> skip weak beats
      --sensitivity <0-100> onsets: higher finds quieter hits (default 50)
      --min-gap <ms>       minimum spacing between markers
      --from <s> --to <s>  only this part of the song
      --name <template>    {n} {bar} {beat} {bpm} {time}   (default "{bar}.{beat}")

    Output:
      --format <f>         text | csv | json             (default text)
      --click <out.wav>    write the song with a click on every marker (listen to check timing)
      --quiet              summary only
    """;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine(Usage);
    return args.Length == 0 ? 1 : 0;
}

string? path = null;
var analysis = new AnalysisOptions();
var markers = new MarkerSettings();
var format = "text";
string? clickPath = null;
var quiet = false;

try
{
    for (var i = 0; i < args.Length; i++)
    {
        var a = args[i];
        string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{a} needs a value");
        double Num() => double.Parse(Next(), CultureInfo.InvariantCulture);
        int Int() => int.Parse(Next(), CultureInfo.InvariantCulture);
        switch (a)
        {
            case "--bpm": analysis = analysis with { FixedBpm = Num() }; break;
            case "--min-bpm": analysis = analysis with { MinBpm = Num() }; break;
            case "--max-bpm": analysis = analysis with { MaxBpm = Num() }; break;
            case "--prefer-bpm": analysis = analysis with { PreferredBpm = Num() }; break;
            case "--tightness": analysis = analysis with { Tightness = Num() }; break;
            case "--grid": analysis = analysis with { ConstantTempo = true }; break;
            case "--focus": analysis = analysis with { Focus = Enum.Parse<OnsetFocus>(Next(), ignoreCase: true) }; break;
            case "--beats-per-bar": analysis = analysis with { BeatsPerBar = Int() }; break;
            case "--mode": markers = markers with { Source = Enum.Parse<MarkerSource>(Next(), ignoreCase: true) }; break;
            case "--every": markers = markers with { EveryN = Int() }; break;
            case "--start": markers = markers with { StartIndex = Int() }; break;
            case "--subdiv": markers = markers with { Subdivision = Int() }; break;
            case "--offset": markers = markers with { OffsetMs = Num() }; break;
            case "--downbeat-shift": markers = markers with { DownbeatShift = Int() }; break;
            case "--min-strength": markers = markers with { MinStrength = Num() }; break;
            case "--sensitivity": markers = markers with { Sensitivity = Num() }; break;
            case "--min-gap": markers = markers with { MinGapMs = Num() }; break;
            case "--from": markers = markers with { RangeStart = Num() }; break;
            case "--to": markers = markers with { RangeEnd = Num() }; break;
            case "--name": markers = markers with { NameTemplate = Next() }; break;
            case "--format": format = Next().ToLowerInvariant(); break;
            case "--click": clickPath = Next(); break;
            case "--quiet": quiet = true; break;
            default:
                if (a.StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Unknown option {a}");
                path = a;
                break;
        }
    }
    if (path is null) throw new ArgumentException("No audio file given.");
}
catch (Exception ex) when (ex is ArgumentException or FormatException)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine("Run with --help for options.");
    return 2;
}

AudioDecoder.Result decoded;
BeatAnalysis result;
try
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    decoded = AudioDecoder.Decode(path);
    var decodeMs = sw.ElapsedMilliseconds;
    result = BeatAnalyzer.Analyze(decoded.Audio, analysis) with { Decoder = decoded.Decoder, DecodeMs = decodeMs };
}
catch (Exception ex) when (ex is FileNotFoundException or NotSupportedException or InvalidDataException)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}

var plan = MarkerPlanner.Plan(result, markers);

switch (format)
{
    case "json":
        var response = new BeatResponse(
            BeatService.Summarize(result, cached: false),
            plan.Markers.Select(m => new MarkerDto(m.Time, m.Name, m.Comment, m.ColorIndex, m.Kind)).ToList(),
            plan.Truncated, plan.Candidates);
        Console.WriteLine(JsonSerializer.Serialize(response, new JsonSerializerOptions(BeatService.Json) { WriteIndented = true }));
        break;
    case "csv":
        Console.WriteLine("seconds,name,kind,strength");
        foreach (var m in plan.Markers)
            Console.WriteLine(FormattableString.Invariant($"{m.Time:0.0000},\"{m.Name.Replace("\"", "\"\"")}\",{m.Kind},{m.Strength:0.000}"));
        break;
    default:
        var inv = CultureInfo.InvariantCulture;
        Console.WriteLine($"File      : {Path.GetFileName(path)} ({result.DurationSeconds.ToString("0.0", inv)} s, decoder {result.Decoder})");
        Console.WriteLine($"Tempo     : {result.Bpm.ToString("0.00", inv)} BPM  (confidence {result.TempoConfidence.ToString("0.00", inv)}; candidates {string.Join(", ", result.TempoCandidates.Select(c => c.Bpm.ToString("0.#", inv)))})");
        Console.WriteLine($"Beats     : {result.Beats.Count}, bars of {result.BeatsPerBar} start at beat {result.DownbeatPhase + 1} (confidence {result.DownbeatConfidence.ToString("0.00", inv)})");
        Console.WriteLine($"Onsets    : {result.Onsets.Count}");
        Console.WriteLine($"Time      : decode {result.DecodeMs} ms, analysis {result.AnalysisMs} ms");
        Console.WriteLine($"Markers   : {plan.Markers.Count}{(plan.Truncated ? " (capped)" : "")} of {plan.Candidates} candidates");
        if (!quiet)
        {
            Console.WriteLine();
            foreach (var m in plan.Markers)
                Console.WriteLine(FormattableString.Invariant($"{m.Time,10:0.000}  {m.Name,-10} {m.Kind,-12} {m.Strength:0.00}"));
        }
        break;
}

if (clickPath is not null)
{
    ClickTrack.Write(clickPath, decoded.Audio, plan.Markers);
    Console.Error.WriteLine($"Click track written to {clickPath}");
}
return 0;

static class ClickTrack
{
    /// <summary>Mixes the song (quieter) with short clicks: high pitch on bar starts, lower on other markers.</summary>
    public static void Write(string path, PcmAudio audio, IReadOnlyList<PlannedMarker> markers)
    {
        var rate = audio.SampleRate;
        var mix = new float[audio.Samples.Length];
        for (var i = 0; i < mix.Length; i++) mix[i] = audio.Samples[i] * 0.6f;
        foreach (var m in markers)
        {
            var freq = m.Kind switch { MarkerKind.Downbeat => 1760.0, MarkerKind.Subdivision => 660.0, _ => 1100.0 };
            var start = (int)Math.Round(m.MediaTime * rate);
            var length = (int)(0.03 * rate);
            for (var i = 0; i < length && start + i < mix.Length; i++)
            {
                if (start + i < 0) continue;
                var t = (double)i / rate;
                mix[start + i] += (float)(0.5 * Math.Sin(2 * Math.PI * freq * t) * Math.Exp(-t * 120));
            }
        }
        WavFile.Write16(path, rate, mix);
    }
}
