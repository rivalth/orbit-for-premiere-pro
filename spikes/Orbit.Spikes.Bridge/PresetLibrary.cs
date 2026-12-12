using System.Text.Json.Nodes;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Bridge;

/// <summary>
/// Premiere's effect presets as read from a .prfpset file, re-read whenever the file
/// changes (Premiere rewrites its master file when a preset is saved or deleted).
/// </summary>
public sealed class PresetLibrary(BridgeLog log, string? explicitPath)
{
    private string? _path = explicitPath;
    private DateTime _loadedStamp;
    private IReadOnlyList<EffectPreset> _presets = [];

    public string? FilePath => _path ??= EffectPresetFile.DefaultLocations().FirstOrDefault();

    public void UseFile(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Preset file not found", path);
        _path = path;
        _loadedStamp = default;
    }

    public IReadOnlyList<EffectPreset> All
    {
        get
        {
            var path = FilePath ?? throw new InvalidOperationException(
                "No preset file found under Documents/Adobe/Premiere Pro/<version>/Profile-*/. Use 'presetfile <path>' (an exported .prfpset works too).");
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp != _loadedStamp)
            {
                _presets = EffectPresetFile.Load(path);
                _loadedStamp = stamp;
                log.Info($"Loaded {_presets.Count} effect preset(s) from {path}");
            }
            return _presets;
        }
    }

    public EffectPreset Get(string query) =>
        EffectPresetFile.Find(All, query) ?? throw new ArgumentException($"No single preset matches '{query}'. Type 'presets' to list them.");

    /// <summary>Applies a preset to the clips selected in Premiere and logs what could not be carried over.</summary>
    public async Task<JsonNode?> ApplyAsync(PluginSession session, string query)
    {
        var preset = Get(query);
        foreach (var w in preset.Warnings) log.Warn($"preset '{preset.FullName}': {w}");
        var msg = await session.CallAsync("preset.apply", new JsonObject { ["preset"] = preset.ToJson() }, TimeSpan.FromSeconds(60), CancellationToken.None);
        if (msg.ErrorMessage is not null) throw new InvalidOperationException($"preset.apply failed: {msg.ErrorMessage}");
        var r = msg.Result;
        var skipped = r?["skipped"]?.AsArray().Select(s => (string?)s).ToList() ?? [];
        log.Good($"Preset '{preset.FullName}' applied: {(int?)r?["effectsAdded"]} added, {(int?)r?["effectsEdited"]} edited, " +
                 $"{(int?)r?["paramsSet"]} values, {(int?)r?["keyframes"]} keyframes, {(int?)r?["undoSteps"]} undo step(s), " +
                 $"points={(string?)r?["pointUnits"] ?? "-"}, {(int?)r?["ms"]} ms");
        foreach (var s in skipped) log.Warn($"  not applied: {s}");
        return r;
    }
}
