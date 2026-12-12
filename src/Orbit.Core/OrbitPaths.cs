namespace Orbit.Core;

/// <summary>Where Orbit keeps its files. Settings roam with the user; logs stay on the machine.</summary>
public static class OrbitPaths
{
    /// <summary>Overrides every folder (tests, portable mode). Set before first use.</summary>
    public static string? RootOverride { get; set; }

    /// <summary>%APPDATA%\Orbit on Windows, ~/.config/Orbit elsewhere.</summary>
    public static string ConfigFolder => Ensure(RootOverride ?? Path.Combine(Special(Environment.SpecialFolder.ApplicationData), "Orbit"));

    /// <summary>%LOCALAPPDATA%\Orbit\logs on Windows.</summary>
    public static string LogFolder => Ensure(Path.Combine(RootOverride ?? Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "Orbit"), "logs"));

    // .NET returns "" when the folder cannot be determined (e.g. no HOME); never fall back to the working directory.
    private static string Special(Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder);
        if (Path.IsPathRooted(path)) return path;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(Path.IsPathRooted(home) ? home : Path.GetTempPath(), ".orbit");
    }

    public static string SettingsFile => Path.Combine(ConfigFolder, "settings.json");

    /// <summary>Tokens of Premiere panels that were paired once, so they reconnect without a code.</summary>
    public static string PairedPanelsFile => Path.Combine(ConfigFolder, "paired-panels.txt");

    private static string Ensure(string dir)
    {
        Directory.CreateDirectory(dir);
        return dir;
    }
}
