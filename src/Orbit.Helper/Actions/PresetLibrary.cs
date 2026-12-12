using System.Text.Json.Nodes;
using Orbit.Core.Presets;
using Orbit.Helper.Bridge;

namespace Orbit.Helper.Actions;

/// <summary>
/// Premiere's effect presets, read from its .prfpset file and re-read whenever the file
/// changes (Premiere rewrites it when a preset is saved or deleted).
///
/// Premiere has no shortcut and UXP has no call for presets, so the helper parses the file
/// and the panel re-creates the effects with their values (see Orbit.Core/Presets).
/// </summary>
public sealed class PresetLibrary(OrbitLog log, Func<string?> configuredPath)
{
    private string? _loadedPath;
    private DateTime _loadedStamp;
    private IReadOnlyList<EffectPreset> _presets = [];

    /// <summary>The file in use: the configured one, or Premiere's newest master preset file.</summary>
    public string? FilePath
    {
        get
        {
            var configured = configuredPath();
            return !string.IsNullOrWhiteSpace(configured) ? configured : EffectPresetFile.DefaultLocations().FirstOrDefault();
        }
    }

    public IReadOnlyList<EffectPreset> All
    {
        get
        {
            var path = FilePath ?? throw new InvalidOperationException(
                "Premiere'in preset dosyası bulunamadı (Belgeler\\Adobe\\Premiere Pro\\<sürüm>\\Profile-*\\). Ayarlardan bir .prfpset dosyası seçin.");
            if (!File.Exists(path)) throw new FileNotFoundException($"Preset dosyası yok: {path}", path);
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp != _loadedStamp || path != _loadedPath)
            {
                _presets = EffectPresetFile.Load(path);
                _loadedStamp = stamp;
                _loadedPath = path;
                log.Write($"presets: loaded {_presets.Count} from {path}");
            }
            return _presets;
        }
    }

    public EffectPreset Get(string query) =>
        EffectPresetFile.Find(All, query) ?? throw new ArgumentException($"'{query}' adında tek bir preset bulunamadı.");

    /// <summary>Applies a preset to the clips selected in Premiere. Returns a one-line summary for the user.</summary>
    public async Task<string> ApplyAsync(PluginSession session, string query)
    {
        var preset = Get(query);
        foreach (var w in preset.Warnings) log.Write($"presets: '{preset.FullName}': {w}");
        var r = await session.CallAsync("preset.apply", new JsonObject { ["preset"] = preset.ToJson() }, TimeSpan.FromSeconds(60));
        var skipped = r?["skipped"]?.AsArray().Select(s => (string?)s).ToList() ?? [];
        log.Write($"presets: '{preset.FullName}' applied: {(int?)r?["effectsAdded"]} added, {(int?)r?["effectsEdited"]} edited, " +
                  $"{(int?)r?["paramsSet"]} values, {(int?)r?["keyframes"]} keyframes, {(int?)r?["ms"]} ms");
        foreach (var s in skipped) log.Write($"presets:   not applied: {s}");
        return skipped.Count == 0 ? $"{preset.Name} uygulandı" : $"{preset.Name} uygulandı ({skipped.Count} değer aktarılamadı)";
    }
}
