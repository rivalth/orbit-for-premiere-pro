using Avalonia;

namespace Orbit.Helper;

// Orbit's helper: tray icon, global hold-to-open hotkey / held right click, the wheel
// window, shortcuts into Premiere Pro, and the loopback bridge for the Premiere panel.
//
//   Orbit.exe          start (or bring the running Orbit's settings to the front)
//   Orbit.exe --tray   start silently in the tray (used by "Start with Windows")
internal static class Program
{
    private const string MutexName = @"Local\OrbitForPremierePro.Helper";
    private const string ShowEventName = @"Local\OrbitForPremierePro.Show";

    public static string[] Args { get; private set; } = [];

    public static string? ArgValue(string name)
    {
        var i = Array.IndexOf(Args, name);
        return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null;
    }

    /// <summary>Another Orbit.exe was started while this one runs.</summary>
    public static event Action? ShowRequested;

    [STAThread]
    public static int Main(string[] args)
    {
        Args = args;
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var first);
        if (!first)
        {
            // Already running: ask it to show its window instead of starting a second hook.
            if (OperatingSystem.IsWindows() && !args.Contains("--tray") &&
                EventWaitHandle.TryOpenExisting(ShowEventName, out var show))
            {
                show.Set();
                show.Dispose();
            }
            return 0;
        }

        if (OperatingSystem.IsWindows()) ListenForShowRequests();

        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
    }

    private static void ListenForShowRequests()
    {
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var thread = new Thread(() =>
        {
            while (show.WaitOne()) ShowRequested?.Invoke();
        })
        { IsBackground = true, Name = "Orbit show listener" };
        thread.Start();
    }
}
