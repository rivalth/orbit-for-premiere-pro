using Microsoft.Win32;

namespace Orbit.Helper.Platform;

/// <summary>
/// "Start with Windows": the same HKCU Run value the installer writes, so the tray
/// toggle and the installer checkbox stay in sync. No admin rights needed.
/// </summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Orbit";

    public static bool IsSupported => OperatingSystem.IsWindows();

    public static bool IsEnabled
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string s && s.Length > 0;
        }
    }

    /// <summary>Turns autostart on or off. Returns an error message, or null on success.</summary>
    public static string? Set(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return "Yalnız Windows'ta";
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled)
            {
                var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Program yolu bulunamadı");
                key.SetValue(ValueName, $"\"{exe}\" --tray");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            return null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException or System.Security.SecurityException)
        {
            return ex.Message;
        }
    }
}
