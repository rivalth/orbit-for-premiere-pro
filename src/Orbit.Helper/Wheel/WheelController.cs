using Avalonia;
using Avalonia.Threading;
using Orbit.Core.Settings;
using Orbit.Core.Wheel;
using Orbit.Helper.Actions;
using Orbit.Helper.Platform;

namespace Orbit.Helper.Wheel;

/// <summary>
/// Open / track / release logic. Hook events arrive on the hook thread and are posted to
/// the UI thread here; the hook thread never waits for the UI.
/// </summary>
public sealed class WheelController
{
    private readonly OrbitPlatform _platform;
    private readonly SettingsManager _settings;
    private readonly ActionRunner _actions;
    private readonly OrbitLog _log;
    private WheelWindow? _window;
    private int _layoutIndex;
    private PixelPoint _centrePx;
    private double _scaling = 1;
    private DateTime _openedAt;

    public bool IsOpen { get; private set; }

    public WheelController(OrbitPlatform platform, SettingsManager settings, ActionRunner actions, OrbitLog log)
    {
        _platform = platform;
        _settings = settings;
        _actions = actions;
        _log = log;
        var hook = platform.Hook;
        hook.OpenRequested += (p, src) => Dispatcher.UIThread.Post(() => Open(p, src));
        hook.Moved += p => Dispatcher.UIThread.Post(() => MoveScreen(p));
        hook.Released += () => Dispatcher.UIThread.Post(Release);
        hook.Cancelled += () => Dispatcher.UIThread.Post(Cancel);
        hook.Scrolled += d => Dispatcher.UIThread.Post(() => Scroll(d));
        settings.Changed += () =>
        {
            if (IsOpen) Cancel();
            _layoutIndex = Math.Min(_layoutIndex, Layouts.Count - 1);
        };
    }

    private IReadOnlyList<WheelLayout> Layouts => _settings.Layouts;
    private WheelLayout CurrentLayout => Layouts[Math.Clamp(_layoutIndex, 0, Layouts.Count - 1)];

    /// <summary>Creates the hidden window up front so the first open is instant.</summary>
    public void Prepare()
    {
        _window = new WheelWindow { InteractiveMode = !_platform.Hook.IsSupported };
        _window.Wheel.Hint = "Esc: iptal";
        _window.LocalMoved += off => _window.Wheel.Highlight = WheelGeometry.HitTest(off.X, off.Y, CurrentLayout.Tools.Count, WheelControl.DeadZone);
        _window.LocalReleased += Release;
        _window.LocalCancelled += Cancel;
        _window.LocalScrolled += Scroll;

        // Show once off-screen so the native window exists, style it, then hide.
        _window.Position = new PixelPoint(-10000, -10000);
        _window.Show();
        _platform.Styler.MakeNonActivating(_window);
        _window.Hide();
    }

    public void Open(PixelPoint screenPoint, TriggerSource source)
    {
        if (_window is null || IsOpen) return;
        _openedAt = DateTime.UtcNow;

        var screen = _window.Screens.ScreenFromPoint(screenPoint) ?? _window.Screens.Primary;
        _scaling = screen?.Scaling ?? 1;
        var radiusPx = (_window.Width / 2) * _scaling;
        var (cx, cy) = (screenPoint.X * 1.0, screenPoint.Y * 1.0);
        if (screen is not null)
        {
            var b = screen.Bounds;
            (cx, cy) = WheelGeometry.ClampCentre(cx, cy, radiusPx, b.X, b.Y, b.Right, b.Bottom);
        }
        _centrePx = new PixelPoint((int)cx, (int)cy);
        _window.Position = new PixelPoint((int)(cx - radiusPx), (int)(cy - radiusPx));
        _window.Wheel.Highlight = null;
        ShowLayout();

        IsOpen = true;
        _platform.Hook.WheelOpen = true;
        _window.Show();
        _log.Write($"wheel: open via {source} at {screenPoint} (scale {_scaling:0.##}), layout '{CurrentLayout.Name}'");
    }

    public void MoveScreen(PixelPoint p)
    {
        if (!IsOpen || _window is null) return;
        var dx = (p.X - _centrePx.X) / _scaling;
        var dy = (p.Y - _centrePx.Y) / _scaling;
        _window.Wheel.Highlight = WheelGeometry.HitTest(dx, dy, CurrentLayout.Tools.Count, WheelControl.DeadZone);
    }

    public void Scroll(int direction)
    {
        if (!IsOpen || _window is null || Layouts.Count < 2) return;
        _layoutIndex = (_layoutIndex + direction + Layouts.Count) % Layouts.Count;
        ShowLayout();
    }

    private void ShowLayout()
    {
        if (_window is null) return;
        _window.Wheel.Page = (Math.Clamp(_layoutIndex, 0, Layouts.Count - 1), Layouts.Count);
        _window.Wheel.Layout = CurrentLayout;
        // The highlighted slice index may not exist on the new layout.
        if (_window.Wheel.Highlight >= CurrentLayout.Tools.Count) _window.Wheel.Highlight = null;
    }

    public void Cancel()
    {
        if (!IsOpen) return;
        Close();
        _log.Write("wheel: cancelled");
    }

    public void Release()
    {
        if (!IsOpen || _window is null) return;
        var index = _window.Wheel.Highlight;
        var heldMs = (DateTime.UtcNow - _openedAt).TotalMilliseconds;
        var layout = CurrentLayout;
        Close();
        if (index is null || index >= layout.Tools.Count)
        {
            _log.Write($"wheel: released in centre after {heldMs:0} ms -> cancel");
            return;
        }
        var tool = layout.Tools[index.Value];
        _log.Write($"wheel: picked '{tool.Label}' ({tool.Action}) after {heldMs:0} ms");
        _actions.Run(tool, _centrePx);
    }

    private void Close()
    {
        IsOpen = false;
        _platform.Hook.WheelOpen = false;
        if (_window is not null) _window.InteractiveMode = !_platform.Hook.IsSupported;
        _window?.Hide();
    }

    /// <summary>Opens the wheel in the middle of the primary screen with a slice highlighted (--demo-wheel).</summary>
    public void OpenDemo(string? layout)
    {
        if (_window is null) return;
        if (int.TryParse(layout, out var i)) _layoutIndex = Math.Clamp(i, 0, Layouts.Count - 1);
        var b = _window.Screens.Primary?.Bounds ?? new PixelRect(0, 0, 1280, 800);
        var centre = new PixelPoint(b.X + b.Width / 2, b.Y + b.Height / 2);
        Open(centre, TriggerSource.Mock);
        MoveScreen(new PixelPoint(centre.X + 90, centre.Y - 60));
    }

    /// <summary>Opens the wheel at a point and lets it follow the mouse itself (the "try it" button, and macOS/Linux).</summary>
    public void OpenForMouseTest(PixelPoint p)
    {
        Open(p, TriggerSource.Mock);
        if (_window is null) return;
        _window.InteractiveMode = true;
        _window.Activate();
    }
}
