using Avalonia;
using Avalonia.Threading;
using Orbit.Spikes.Core;
using Orbit.Spikes.Wheel.Platform;

namespace Orbit.Spikes.Wheel;

/// <summary>
/// Open / track / release logic. Hook events arrive on the hook thread and are
/// posted to the UI thread here; the hook thread never waits for the UI.
/// </summary>
public sealed class WheelController
{
    private readonly SpikePlatform _platform;
    private readonly SpikeLog _log;
    private readonly PresetClient _presets;
    private IReadOnlyList<OrbitLayout> _layouts = SpikeLayouts.Default;
    private DateTime _pinsStamp;
    private WheelWindow? _window;
    private int _layoutIndex;
    private PixelPoint _centrePx;
    private double _scaling = 1;
    private ForegroundInfo? _focusAtOpen;
    private DateTime _openedAt;

    public bool FocusTimelineFirst { get; set; }
    public bool ResolvePunctuationFromLayout { get; set; } = true;
    public bool IsOpen { get; private set; }

    public WheelController(SpikePlatform platform, SpikeLog log)
    {
        _platform = platform;
        _log = log;
        _presets = new PresetClient(log);
        ReloadPinnedPresets();
        var hook = platform.Hook;
        hook.OpenRequested += (p, src) => Dispatcher.UIThread.Post(() => Open(p, src));
        hook.Moved += p => Dispatcher.UIThread.Post(() => MoveScreen(p));
        hook.Released += () => Dispatcher.UIThread.Post(Release);
        hook.Cancelled += () => Dispatcher.UIThread.Post(Cancel);
        hook.Scrolled += d => Dispatcher.UIThread.Post(() => Scroll(d));
    }

    /// <summary>Creates the hidden window up front so the first open is instant.</summary>
    public void Prepare()
    {
        _window = new WheelWindow { InteractiveMode = !_platform.Hook.IsSupported };
        _window.Wheel.Layout = _layouts[_layoutIndex];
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

    private OrbitLayout CurrentLayout => _layouts[_layoutIndex];

    /// <summary>Re-reads the pinned presets when the bridge's 'pin' command changed the file.</summary>
    private void ReloadPinnedPresets()
    {
        var path = SpikeFiles.PinnedPresetsFile;
        var stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : default;
        if (stamp == _pinsStamp) return;
        _pinsStamp = stamp;
        var pinned = SpikeFiles.ReadPinned();
        _layouts = SpikeLayouts.WithPresets(pinned);
        _layoutIndex = Math.Min(_layoutIndex, _layouts.Count - 1);
        _log.Write(pinned.Count == 0 ? "presets: none pinned (bridge: pin <name>)" : $"presets: {pinned.Count} pinned -> layout 'Presetler'");
    }

    public void Open(PixelPoint screenPoint, TriggerSource source)
    {
        if (_window is null || IsOpen) return;
        ReloadPinnedPresets();
        _focusAtOpen = _platform.Foreground.Current();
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
        _window.Wheel.Layout = CurrentLayout;

        IsOpen = true;
        _platform.Hook.WheelOpen = true;
        _window.Show();

        var after = _platform.Foreground.Current();
        var kept = after.Window == _focusAtOpen.Window;
        _log.Write($"wheel: OPEN via {source} at {screenPoint} (scale {_scaling:0.##}, centre {_centrePx}); " +
                   $"front before={_focusAtOpen.ProcessName}, after={after.ProcessName} -> focus {(kept ? "KEPT" : "STOLEN")}");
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
        if (!IsOpen || _window is null) return;
        _layoutIndex = (_layoutIndex + direction + _layouts.Count) % _layouts.Count;
        _window.Wheel.Layout = CurrentLayout;
        _log.Write($"wheel: layout -> {CurrentLayout.Name}");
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
        Close();
        if (index is null)
        {
            _log.Write($"wheel: released in centre after {heldMs:0} ms -> cancel");
            return;
        }

        var tool = CurrentLayout.Tools[index.Value];
        var front = _platform.Foreground.Current();
        _log.Write($"wheel: picked '{tool.Label}' ({tool}) after {heldMs:0} ms; front={front.ProcessName} [{front.Elevation}]");
        if (tool.PresetName is not null)
        {
            // No keys: the bridge and the UXP plugin apply it to the selected clips.
            _ = _presets.ApplyAsync(tool.PresetName);
            return;
        }
        if (tool.Chord is null) return;
        if (front.Elevation.StartsWith("ELEVATED") && !_platform.Foreground.OwnElevation.StartsWith("ELEVATED"))
            _log.Write("wheel: WARNING target runs as administrator and Orbit does not; Windows will block the keys (UIPI).");

        if (tool.NeedsTimeline && FocusTimelineFirst)
            _platform.Keys.Send(SpikeLayouts.FocusTimeline, ResolvePunctuationFromLayout);
        var report = _platform.Keys.Send(tool.Chord, ResolvePunctuationFromLayout);
        if (!_platform.Hook.IsSupported) _log.Write(report);
    }

    private void Close()
    {
        IsOpen = false;
        _platform.Hook.WheelOpen = false;
        _window?.Hide();
    }

    /// <summary>Mock mode: open at a given point and let the window track the mouse.</summary>
    public void OpenForMouseTest(PixelPoint p)
    {
        Open(p, TriggerSource.Mock);
        _window?.Activate();
    }
}
