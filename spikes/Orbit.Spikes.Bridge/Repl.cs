using System.Text.Json;
using System.Text.Json.Nodes;
using Orbit.Beats.Service;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Bridge;

/// <summary>Console commands that drive the UXP plugin (Spike 2 probes).</summary>
public sealed class Repl(PluginSession session, BridgeLog log, BeatService beats, PresetLibrary presets)
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private const string Help = """
        Commands (the selected clip / playhead in Premiere is used):
          status                    connection and heartbeat statistics
          info                      Premiere / UXP version, active project and sequence
          probe                     run every read-only probe and print a pass/fail table
          effects                   list installed video effects (saved to a JSON file)
          apply <matchName>         append that effect to the selected video clip(s)
          transitions               list video transitions
          transition <matchName>    add that transition to the end of the selected clip
          marker [name]             add a sequence marker at the playhead
          markers <count> <seconds> add <count> markers every <seconds> in ONE undo step (beat marker load test)
          motion                    print the Motion parameters of the selected clip
          pip <tl|tr|bl|br|reset>   picture-in-picture: scale 50% and move the selected clip to a corner
          frame                     export the frame at the playhead as PNG, without a dialog
          selection                 selected clips: media path, start, in point, speed (for beat markers)
          beats <file>              analyse a song locally (no Premiere needed) and print tempo + first markers
          presets [filter]          list effect presets from Premiere's preset file
          presetinfo <name>         show what a preset contains and what cannot be applied
          preset <name>             apply an effect preset to the selected video clip(s)
          presetfile <path>         read presets from another .prfpset (e.g. an exported one)
          pin <name> / unpin <name> add / remove a preset on the wheel's "Presetler" layout
          pins                      list the pinned presets
          raw <method> [json]       send any method to the plugin
          quit
        """;

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var line = await Task.Run(Console.ReadLine, ct);
            if (line is null) { await Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => { }); return; }
            line = line.Trim();
            if (line.Length == 0) continue;
            var space = line.IndexOf(' ');
            var cmd = (space < 0 ? line : line[..space]).ToLowerInvariant();
            var rest = space < 0 ? "" : line[(space + 1)..].Trim();
            if (cmd is "quit" or "exit") return;
            try
            {
                await ExecuteAsync(cmd, rest, ct);
            }
            catch (Exception ex)
            {
                log.Error($"{cmd}: {ex.Message}");
            }
        }
    }

    private async Task ExecuteAsync(string cmd, string rest, CancellationToken ct)
    {
        switch (cmd)
        {
            case "help" or "?": Console.WriteLine(Help); break;
            case "status": log.Info(session.Status); break;
            case "info": await Call("env.info"); break;
            case "probe": await Call("probe.all", timeoutSeconds: 120); break;
            case "effects": await SaveList("effects.list", "effects"); break;
            case "transitions": await SaveList("transitions.list", "transitions"); break;
            case "apply": await Call("effects.apply", new JsonObject { ["matchName"] = Require(rest, "matchName") }); break;
            case "transition": await Call("transitions.apply", new JsonObject { ["matchName"] = Require(rest, "matchName") }); break;
            case "marker": await Call("markers.addAtPlayhead", new JsonObject { ["name"] = rest.Length > 0 ? rest : "Orbit" }); break;
            case "markers":
            {
                var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var count = parts.Length > 0 ? int.Parse(parts[0]) : 200;
                var every = parts.Length > 1 ? double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) : 0.5;
                await Call("markers.addMany", new JsonObject { ["count"] = count, ["intervalSeconds"] = every }, timeoutSeconds: 300);
                break;
            }
            case "motion": await Call("motion.inspect"); break;
            case "pip": await Call("pip.apply", new JsonObject { ["corner"] = rest.Length > 0 ? rest : "tr" }); break;
            case "frame": await Call("export.frame", timeoutSeconds: 60); break;
            case "selection": await Call("selection.info"); break;
            case "beats":
            {
                var request = new JsonObject { ["mediaPath"] = Require(rest.Trim('"'), "file path") };
                var result = await beats.HandleAsync(request, CancellationToken.None);
                var a = result!["analysis"]!;
                var markers = result["markers"]!.AsArray();
                log.Good($"{a["bpm"]} BPM (confidence {a["tempoConfidence"]}), {a["beatCount"]} beats, {markers.Count} markers, decoder {a["decoder"]}, decode {a["decodeMs"]} ms, analysis {a["analysisMs"]} ms");
                foreach (var m in markers.Take(16)) Console.WriteLine($"  {(double)m!["t"]!,9:0.000}  {m["name"]}");
                break;
            }
            case "presets": ListPresets(rest); break;
            case "presetinfo": ShowPreset(presets.Get(Require(rest, "preset name"))); break;
            case "preset": await presets.ApplyAsync(session, Require(rest, "preset name")); break;
            case "presetfile": presets.UseFile(Require(rest, "path").Trim('"')); ListPresets(""); break;
            case "pins": ShowPins(); break;
            case "pin":
            {
                var preset = presets.Get(Require(rest, "preset name"));
                var pins = SpikeFiles.ReadPinned().ToList();
                if (!pins.Contains(preset.FullName, StringComparer.OrdinalIgnoreCase)) pins.Add(preset.FullName);
                if (pins.Count > 12) log.Warn("Only the first 12 pinned presets fit on the wheel.");
                SpikeFiles.WritePinned(pins);
                ShowPins();
                break;
            }
            case "unpin":
            {
                var name = Require(rest, "preset name");
                SpikeFiles.WritePinned(SpikeFiles.ReadPinned().Where(p => !p.Equals(name, StringComparison.OrdinalIgnoreCase) && !p.EndsWith("/" + name, StringComparison.OrdinalIgnoreCase)));
                ShowPins();
                break;
            }
            case "raw":
            {
                var space = rest.IndexOf(' ');
                var method = space < 0 ? rest : rest[..space];
                var json = space < 0 ? null : JsonNode.Parse(rest[(space + 1)..]);
                await Call(Require(method, "method"), json);
                break;
            }
            default: log.Warn($"Unknown command '{cmd}'. Type 'help'."); break;
        }
    }

    private async Task<JsonNode?> Call(string method, JsonNode? @params = null, int timeoutSeconds = 30)
    {
        var msg = await session.CallAsync(method, @params, TimeSpan.FromSeconds(timeoutSeconds), CancellationToken.None);
        if (msg.ErrorMessage is not null)
        {
            log.Error($"{method} failed: {msg.ErrorMessage}");
            return null;
        }
        var text = msg.Result?.ToJsonString(Pretty) ?? "null";
        Console.WriteLine(text.Length > 4000 ? text[..4000] + "\n... (truncated, see log file)" : text);
        File.AppendAllText(log.FilePath, text + Environment.NewLine);
        return msg.Result;
    }

    private async Task SaveList(string method, string name)
    {
        var result = await Call(method, timeoutSeconds: 120);
        if (result is null) return;
        var path = Path.Combine(Path.GetTempPath(), $"orbit-{name}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        await File.WriteAllTextAsync(path, result.ToJsonString(Pretty));
        log.Good($"Saved full {name} list to {path}");
    }

    private void ListPresets(string filter)
    {
        var all = presets.All;
        var shown = all.Where(p => filter.Length == 0 || p.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var p in shown)
        {
            var unsupported = p.Components.Sum(c => c.UnsupportedCount);
            Console.WriteLine($"  {p.FullName}  [{string.Join(" + ", p.Components.Select(c => c.DisplayName))}]{(unsupported > 0 ? $"  ({unsupported} value(s) cannot be applied)" : "")}");
        }
        log.Info($"{shown.Count} of {all.Count} preset(s) from {presets.FilePath}");
    }

    private static void ShowPreset(EffectPreset p)
    {
        Console.WriteLine($"{p.FullName}");
        foreach (var c in p.Components)
        {
            Console.WriteLine($"  {c.DisplayName} ({c.MatchName}){(c.Intrinsic ? " [built-in, edited in place]" : "")}");
            foreach (var x in c.Params.Where(x => x.Value is not null || x.Unsupported is not null))
            {
                var name = x.Name.Trim().Length > 0 ? x.Name.Trim() : $"#{x.Index}";
                var detail = x.Unsupported is not null ? $"NOT APPLIED: {x.Unsupported}"
                    : x.IsAnimated ? $"{x.Keyframes.Count} keyframes" : x.Value!.ToString();
                Console.WriteLine($"    {name} = {detail}");
            }
        }
        foreach (var w in p.Warnings) Console.WriteLine($"  ! {w}");
    }

    private void ShowPins()
    {
        var pins = SpikeFiles.ReadPinned();
        log.Info(pins.Count == 0 ? "No presets pinned. Use 'pin <name>'." : $"Pinned ({SpikeFiles.PinnedPresetsFile}): {string.Join(", ", pins)}");
    }

    private static string Require(string value, string what) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"missing {what}") : value;
}
