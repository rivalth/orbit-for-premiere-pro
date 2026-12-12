using Avalonia;
using Avalonia.Controls;
using Orbit.Core.Input;

namespace Orbit.Helper.Platform;

/// <summary>Where a wheel open request came from.</summary>
public enum TriggerSource { Keyboard, RightMouse, Mock }

/// <summary>Global input capture. Events fire on a background thread.</summary>
public interface IInputHook : IDisposable
{
    bool IsSupported { get; }
    HookSettings Settings { get; }

    /// <summary>Set by the UI while the wheel is visible, so the hook knows to swallow scroll and Esc.</summary>
    bool WheelOpen { get; set; }

    event Action<PixelPoint, TriggerSource>? OpenRequested;
    event Action<PixelPoint>? Moved;
    event Action? Released;
    event Action? Cancelled;
    event Action<int>? Scrolled;

    void Start();
    void Reinstall(string reason);

    /// <summary>Returns a one-line health summary and reinstalls the hook if it looks dead.</summary>
    string CheckHealth();

}

/// <summary>Read by the hook thread on every event, written by the UI thread when settings change.</summary>
public sealed class HookSettings
{
    public volatile bool Paused;
    public volatile bool OnlyWhenPremiereIsForeground = true;
    public volatile bool RightClickEnabled = true;
    public volatile int TriggerVirtualKey = 0xC0; // key left of "1" (` on US, " on Turkish Q)
    public volatile int RightClickHoldMs = 200;
}

public interface IKeySender
{
    /// <summary>Sends the chord to the foreground app. Returns a human-readable report line.</summary>
    string Send(KeyChord chord, bool resolvePunctuationFromLayout);
}

public sealed record ForegroundInfo(string ProcessName, int ProcessId, string Elevation, bool IsPremiere, nint Window);

public interface IForegroundApp
{
    ForegroundInfo Current();
    string OwnElevation { get; }
}

public interface IWindowStyler
{
    /// <summary>Makes the window never take focus and stay out of Alt+Tab.</summary>
    void MakeNonActivating(Window window);
}

/// <summary>Bundle of the platform services; Windows gets the real ones, macOS/Linux get mocks so the UI can be developed there.</summary>
public sealed class OrbitPlatform(IInputHook hook, IKeySender keys, IForegroundApp foreground, IWindowStyler styler) : IDisposable
{
    public IInputHook Hook { get; } = hook;
    public IKeySender Keys { get; } = keys;
    public IForegroundApp Foreground { get; } = foreground;
    public IWindowStyler Styler { get; } = styler;
    public bool IsWindows => OperatingSystem.IsWindows();

    public static OrbitPlatform Create(OrbitLog log)
    {
        if (OperatingSystem.IsWindows())
        {
            var fg = new WindowsForeground();
            return new OrbitPlatform(new WindowsInputHook(log, fg), new WindowsKeySender(log), fg, new WindowsWindowStyler(log));
        }
        return new OrbitPlatform(new MockInputHook(), new MockKeySender(), new MockForeground(), new MockWindowStyler());
    }

    public void Dispose() => Hook.Dispose();
}
