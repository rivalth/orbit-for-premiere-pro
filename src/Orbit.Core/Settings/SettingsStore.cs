using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Orbit.Core.Settings;

/// <summary>Loads and saves settings.json. A broken file is never overwritten: the user's edits stay.</summary>
public static class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        // Keep Turkish letters readable in the file.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public sealed record LoadResult(OrbitSettings Settings, string? Error, bool Created);

    /// <summary>
    /// Reads the file. Missing: defaults are written and returned. Unreadable: defaults are
    /// returned with <see cref="LoadResult.Error"/> set, and the file is left untouched.
    /// </summary>
    public static LoadResult Load(string path)
    {
        if (!File.Exists(path))
        {
            var fresh = new OrbitSettings();
            Save(fresh, path);
            return new LoadResult(fresh, null, true);
        }
        try
        {
            var settings = Parse(File.ReadAllText(path));
            return new LoadResult(settings, null, false);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new LoadResult(new OrbitSettings(), $"{Path.GetFileName(path)} okunamadı: {ex.Message}", false);
        }
    }

    public static OrbitSettings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<OrbitSettings>(json, Json) ?? new OrbitSettings();
        // Null sections (e.g. "trigger": null) fall back to defaults instead of crashing later.
        s.Trigger ??= new();
        s.Keys ??= new();
        s.Bridge ??= new();
        s.Layouts ??= DefaultLayouts.Create();
        s.PinnedPresets ??= [];
        s.Trigger.RightClickHoldMs = Math.Clamp(s.Trigger.RightClickHoldMs, 80, 1500);
        return s;
    }

    public static string Serialize(OrbitSettings settings) => JsonSerializer.Serialize(settings, Json);

    /// <summary>Writes through a temporary file so a crash never leaves half a settings file.</summary>
    public static void Save(OrbitSettings settings, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(settings));
        File.Move(tmp, path, overwrite: true);
    }
}
