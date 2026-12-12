using Avalonia;
using Orbit.Helper.Platform;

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
        // Installer's last page: install the Premiere panel, report the result, exit.
        // Runs beside a running Orbit, so it comes before the single-instance check.
        if (args.Contains("--install-panel")) return InstallPanel();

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

    private static int InstallPanel()
    {
        var log = new OrbitLog();
        var result = PanelInstaller.InstallAsync(log).GetAwaiter().GetResult();
        log.Write($"panel: {(result.Ok ? "installed" : "NOT installed")}: {result.Message}");
        if (OperatingSystem.IsWindows())
        {
            var text = result.Ok ? result.Message
                : result.Message + "\n\nPaneli daha sonra Orbit > Ayarlar > Premiere paneli > 'Paneli kur' ile yeniden deneyebilirsiniz.";
            Native.MessageBox(0, text, "Orbit", (result.Ok ? Native.MB_ICONINFORMATION : Native.MB_ICONERROR) | Native.MB_TOPMOST);
        }
        else
        {
            Console.WriteLine(result.Message);
        }
        return result.Ok ? 0 : 1;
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
