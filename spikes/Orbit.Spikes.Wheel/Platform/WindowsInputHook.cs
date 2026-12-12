using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;

namespace Orbit.Spikes.Wheel.Platform;

/// <summary>
/// WH_KEYBOARD_LL + WH_MOUSE_LL on a dedicated thread with its own message loop.
///
/// Rules from Microsoft's docs that this spike tests:
/// - Each callback must return fast. Past LowLevelHooksTimeout (about 1 s) Windows
///   silently removes the hook and never tells us. <see cref="CheckHealth"/>
///   detects that (cursor moved but no mouse event arrived) and reinstalls.
/// - Injected events (our own SendInput) carry an INJECTED flag and are ignored.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsInputHook(SpikeLog log, WindowsForeground foreground) : IInputHook
{
    private const uint WmReinstall = Native.WM_APP + 1;

    private readonly Lock _rightLock = new();
    private Native.HookProc? _keyboardProc;
    private Native.HookProc? _mouseProc;
    private nint _keyboardHook;
    private nint _mouseHook;
    private Thread? _thread;
    private uint _threadId;

    private bool _keyHeld;
    private bool _rightPending;
    private bool _rightHeld;
    private Timer? _rightTimer;
    private Native.POINT _rightDownPoint;

    private long _lastMouseEventTicks = Environment.TickCount64;
    private Native.POINT _lastHealthCursor;
    private long _keyboardEvents, _mouseEvents, _reinstalls;
    private double _maxCallbackMs;
    private long _slowNextCallbackMs;

    public bool IsSupported => true;
    public HookSettings Settings { get; } = new();
    public bool WheelOpen { get; set; }

    public event Action<PixelPoint, TriggerSource>? OpenRequested;
    public event Action<PixelPoint>? Moved;
    public event Action? Released;
    public event Action? Cancelled;
    public event Action<int>? Scrolled;

    public void Start()
    {
        if (_thread is not null) return;
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Orbit input hook" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(TimeSpan.FromSeconds(5));
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = Native.GetCurrentThreadId();
        // Keep delegates in fields: if the GC collects them, Windows calls freed memory.
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
        Install();
        ready.Set();

        while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
        {
            if (msg.message == WmReinstall)
            {
                Uninstall();
                Install();
            }
        }
        Uninstall();
    }

    private void Install()
    {
        var module = Native.GetModuleHandle(null);
        _keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc!, module, 0);
        var kbErr = Marshal.GetLastWin32Error();
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc!, module, 0);
        var msErr = Marshal.GetLastWin32Error();
        _lastMouseEventTicks = Environment.TickCount64;
        Native.GetCursorPos(out _lastHealthCursor);
        log.Write($"hook: installed keyboard={(_keyboardHook != 0 ? "ok" : $"FAIL {kbErr}")} mouse={(_mouseHook != 0 ? "ok" : $"FAIL {msErr}")}");
    }

    private void Uninstall()
    {
        if (_keyboardHook != 0) Native.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != 0) Native.UnhookWindowsHookEx(_mouseHook);
        _keyboardHook = _mouseHook = 0;
    }

    public void Reinstall(string reason)
    {
        Interlocked.Increment(ref _reinstalls);
        log.Write($"hook: reinstalling ({reason})");
        Native.PostThreadMessage(_threadId, WmReinstall, 0, 0);
    }

    public void SimulateSlowCallback(TimeSpan delay) => Interlocked.Exchange(ref _slowNextCallbackMs, (long)delay.TotalMilliseconds);

    public string CheckHealth()
    {
        Native.GetCursorPos(out var now);
        var moved = now.X != _lastHealthCursor.X || now.Y != _lastHealthCursor.Y;
        _lastHealthCursor = now;
        var silentMs = Environment.TickCount64 - Interlocked.Read(ref _lastMouseEventTicks);
        if (moved && silentMs > 1500)
            Reinstall($"cursor moved but no mouse event for {silentMs} ms: Windows probably removed the hook");

        var fg = foreground.Current();
        return $"kb events={_keyboardEvents}, mouse events={_mouseEvents}, slowest callback={_maxCallbackMs:0.00} ms, reinstalls={_reinstalls} | front: {fg.ProcessName} ({fg.Elevation}){(fg.IsPremiere ? " = PREMIERE" : "")}";
    }

    private bool GateOpen()
    {
        if (!Settings.OnlyWhenPremiereIsForeground) return true;
        return foreground.Current().IsPremiere;
    }

    private void MaybeStall()
    {
        var ms = Interlocked.Exchange(ref _slowNextCallbackMs, 0);
        if (ms > 0)
        {
            log.Write($"hook: deliberately blocking this callback for {ms} ms");
            Thread.Sleep((int)ms);
        }
    }

    private nint KeyboardCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode < 0) return Native.CallNextHookEx(0, nCode, wParam, lParam);
        var sw = Stopwatch.StartNew();
        var swallow = false;
        try
        {
            MaybeStall();
            Interlocked.Increment(ref _keyboardEvents);
            var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if ((data.flags & Native.LLKHF_INJECTED) != 0) return Native.CallNextHookEx(0, nCode, wParam, lParam);

            var msg = (int)wParam;
            var down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
            var up = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;
            var vk = (int)data.vkCode;

            if (vk == Settings.TriggerVirtualKey)
            {
                if (down)
                {
                    if (_keyHeld) swallow = true; // auto-repeat while held
                    else if (!WheelOpen && GateOpen())
                    {
                        _keyHeld = true;
                        swallow = true;
                        Native.GetCursorPos(out var p);
                        OpenRequested?.Invoke(new PixelPoint(p.X, p.Y), TriggerSource.Keyboard);
                    }
                }
                else if (up && _keyHeld)
                {
                    _keyHeld = false;
                    swallow = true;
                    Released?.Invoke();
                }
            }
            else if (vk == Native.VK_ESCAPE && WheelOpen)
            {
                swallow = true;
                if (down)
                {
                    _keyHeld = false;
                    lock (_rightLock) _rightHeld = false;
                    Cancelled?.Invoke();
                }
            }
        }
        finally
        {
            Track(sw);
        }
        return swallow ? 1 : Native.CallNextHookEx(0, nCode, wParam, lParam);
    }

    private nint MouseCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode < 0) return Native.CallNextHookEx(0, nCode, wParam, lParam);
        var sw = Stopwatch.StartNew();
        var swallow = false;
        try
        {
            MaybeStall();
            Interlocked.Increment(ref _mouseEvents);
            Interlocked.Exchange(ref _lastMouseEventTicks, Environment.TickCount64);
            var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
            if ((data.flags & Native.LLMHF_INJECTED) != 0) return Native.CallNextHookEx(0, nCode, wParam, lParam);

            switch ((int)wParam)
            {
                case Native.WM_MOUSEMOVE when WheelOpen:
                    Moved?.Invoke(new PixelPoint(data.pt.X, data.pt.Y));
                    break;

                case Native.WM_MOUSEWHEEL when WheelOpen:
                    swallow = true;
                    Scrolled?.Invoke((short)(data.mouseData >> 16) > 0 ? -1 : 1);
                    break;

                case Native.WM_RBUTTONDOWN when Settings.RightClickEnabled && !WheelOpen && GateOpen():
                    lock (_rightLock)
                    {
                        _rightPending = true;
                        _rightDownPoint = data.pt;
                        _rightTimer?.Dispose();
                        _rightTimer = new Timer(OnRightHoldElapsed, null, Settings.RightClickHoldMs, Timeout.Infinite);
                    }
                    swallow = true;
                    break;

                case Native.WM_RBUTTONUP:
                    lock (_rightLock)
                    {
                        if (_rightPending)
                        {
                            // Short click: give Premiere its normal right click back.
                            _rightPending = false;
                            _rightTimer?.Dispose();
                            swallow = true;
                            ThreadPool.QueueUserWorkItem(_ => WindowsKeySender.ReplayRightClick());
                        }
                        else if (_rightHeld)
                        {
                            _rightHeld = false;
                            swallow = true;
                            Released?.Invoke();
                        }
                    }
                    break;
            }
        }
        finally
        {
            Track(sw);
        }
        return swallow ? 1 : Native.CallNextHookEx(0, nCode, wParam, lParam);
    }

    private void OnRightHoldElapsed(object? _)
    {
        lock (_rightLock)
        {
            if (!_rightPending) return;
            _rightPending = false;
            _rightHeld = true;
        }
        OpenRequested?.Invoke(new PixelPoint(_rightDownPoint.X, _rightDownPoint.Y), TriggerSource.RightMouse);
    }

    private void Track(Stopwatch sw)
    {
        var ms = sw.Elapsed.TotalMilliseconds;
        if (ms > _maxCallbackMs) _maxCallbackMs = ms;
        if (ms > 50) log.Write($"hook: WARNING callback took {ms:0} ms");
    }

    public void Dispose()
    {
        if (_threadId != 0) Native.PostThreadMessage(_threadId, Native.WM_QUIT, 0, 0);
        _rightTimer?.Dispose();
    }
}
