using System.Runtime.Versioning;
using Avalonia.Controls;

namespace Orbit.Spikes.Wheel.Platform;

/// <summary>
/// WS_EX_NOACTIVATE keeps keyboard focus in Premiere while the wheel is shown,
/// so the shortcut we send lands in the panel the user was working in.
/// WS_EX_TOOLWINDOW keeps the wheel out of Alt+Tab and the taskbar.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsWindowStyler(SpikeLog log) : IWindowStyler
{
    public void MakeNonActivating(Window window)
    {
        var hwnd = window.TryGetPlatformHandle()?.Handle ?? 0;
        if (hwnd == 0)
        {
            log.Write("styler: FAIL no native window handle");
            return;
        }
        var ex = (long)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        var updated = (ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST) & ~Native.WS_EX_APPWINDOW;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, (nint)updated);
        log.Write($"styler: exstyle 0x{ex:X8} -> 0x{(long)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE):X8}");
    }
}
