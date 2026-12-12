namespace Orbit.Spikes.Core;

/// <summary>
/// Small files the bridge and the wheel share while they are separate spike programs
/// (the real app will be one process). Kept in the user's own app data folder.
/// </summary>
public static class SpikeFiles
{
    public static string Folder
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OrbitSpike");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>Random secret the bridge writes at start; the wheel sends it with every HTTP call.</summary>
    public static string BridgeTokenFile => Path.Combine(Folder, "bridge-token.txt");

    /// <summary>Effect presets pinned to the wheel, one "Folder/Name" per line.</summary>
    public static string PinnedPresetsFile => Path.Combine(Folder, "pinned-presets.txt");

    public static IReadOnlyList<string> ReadPinned(string? path = null)
    {
        path ??= PinnedPresetsFile;
        if (!File.Exists(path)) return [];
        return File.ReadAllLines(path)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static void WritePinned(IEnumerable<string> names, string? path = null) =>
        File.WriteAllLines(path ?? PinnedPresetsFile, names.Distinct(StringComparer.OrdinalIgnoreCase));
}
