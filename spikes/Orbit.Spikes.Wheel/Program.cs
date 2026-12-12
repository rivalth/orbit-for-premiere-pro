using Avalonia;

namespace Orbit.Spikes.Wheel;

// Spike 3: global hold-to-open hotkey / held right click, a wheel window that
// never takes focus, and SendInput into Premiere Pro.
// On macOS/Linux the Windows parts are replaced by mocks so the wheel UI can
// still be tried with the mouse.
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
}
