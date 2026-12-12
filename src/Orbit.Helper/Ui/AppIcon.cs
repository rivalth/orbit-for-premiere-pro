using Avalonia.Controls;

namespace Orbit.Helper.Ui;

/// <summary>Orbit's icon (assets/orbit.ico), embedded in the exe for the tray and windows.</summary>
public static class AppIcon
{
    public static WindowIcon Load()
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("orbit.ico")
            ?? throw new InvalidOperationException("orbit.ico resource missing");
        return new WindowIcon(stream);
    }
}
