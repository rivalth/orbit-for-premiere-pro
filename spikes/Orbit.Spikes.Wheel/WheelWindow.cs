using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Orbit.Spikes.Wheel;

/// <summary>
/// Borderless, transparent, always-on-top window that hosts the wheel. Created
/// once and only shown/hidden, so it appears instantly.
/// In mock mode (no global hook) it handles the mouse itself.
/// </summary>
public sealed class WheelWindow : Window
{
    public WheelControl Wheel { get; } = new();

    /// <summary>Mock mode: pointer offset from centre in DIPs.</summary>
    public event Action<Point>? LocalMoved;
    public event Action? LocalReleased;
    public event Action? LocalCancelled;
    public event Action<int>? LocalScrolled;

    public bool InteractiveMode { get; set; }

    public WheelWindow()
    {
        var size = WheelControl.OuterRadius * 2 + 8;
        Width = Height = size;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Title = "Orbit wheel";
        Content = Wheel;

        PointerMoved += (_, e) =>
        {
            if (!InteractiveMode) return;
            var p = e.GetPosition(this);
            LocalMoved?.Invoke(new Point(p.X - Width / 2, p.Y - Height / 2));
        };
        PointerReleased += (_, _) => { if (InteractiveMode) LocalReleased?.Invoke(); };
        PointerWheelChanged += (_, e) => { if (InteractiveMode) LocalScrolled?.Invoke(e.Delta.Y > 0 ? -1 : 1); };
        KeyDown += (_, e) => { if (InteractiveMode && e.Key == Key.Escape) LocalCancelled?.Invoke(); };
    }
}
