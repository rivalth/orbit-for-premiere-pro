using Avalonia;
using Avalonia.Controls;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Wheel.Platform;

// Used on macOS/Linux so the wheel can be designed and tried with the mouse.

public sealed class MockInputHook : IInputHook
{
    public bool IsSupported => false;
    public HookSettings Settings { get; } = new();
    public bool WheelOpen { get; set; }
#pragma warning disable CS0067 // events are part of the interface; the mock never raises them
    public event Action<PixelPoint, TriggerSource>? OpenRequested;
    public event Action<PixelPoint>? Moved;
    public event Action? Released;
    public event Action? Cancelled;
    public event Action<int>? Scrolled;
#pragma warning restore CS0067
    public void Start() { }
    public void Reinstall(string reason) { }
    public string CheckHealth() => "global hook not available on this OS (mock mode)";
    public void SimulateSlowCallback(TimeSpan delay) { }
    public void Dispose() { }
}

public sealed class MockKeySender : IKeySender
{
    public string Send(KeyChord chord, bool resolvePunctuationFromLayout) => $"[mock] would send {chord}";
}

public sealed class MockForeground : IForegroundApp
{
    public ForegroundInfo Current() => new("(mock)", 0, "n/a", false, 0);
    public string OwnElevation => "n/a";
}

public sealed class MockWindowStyler : IWindowStyler
{
    public void MakeNonActivating(Window window) { }
}
