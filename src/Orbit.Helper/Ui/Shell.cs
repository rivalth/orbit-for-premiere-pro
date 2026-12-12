using System.Diagnostics;

namespace Orbit.Helper.Ui;

/// <summary>Opens files and folders with the system's own apps. Best effort, never throws.</summary>
public static class Shell
{
    public static void OpenFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch
        {
            // No app registered for .json on a fresh Windows: Notepad always exists.
            if (OperatingSystem.IsWindows()) TryStart("notepad.exe", path);
            else if (OperatingSystem.IsMacOS()) TryStart("open", "-t", path);
            else TryStart("xdg-open", path);
        }
    }

    public static void Reveal(string path)
    {
        if (OperatingSystem.IsWindows())
            TryStart("explorer.exe", File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"");
        else if (OperatingSystem.IsMacOS()) TryStart("open", "-R", path);
        else TryStart("xdg-open", File.Exists(path) ? Path.GetDirectoryName(path)! : path);
    }

    private static void TryStart(string file, params string[] args)
    {
        try
        {
            // explorer's /select needs the raw argument string, not per-argument quoting.
            if (file == "explorer.exe") Process.Start(file, args[0]);
            else Process.Start(file, args);
        }
        catch
        {
            // Nothing else to try.
        }
    }
}
