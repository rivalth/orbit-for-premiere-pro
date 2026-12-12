using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Text;

namespace Orbit.Spikes.Wheel.Platform;

/// <summary>
/// Which app is in front, and is it elevated. Called from the hook callback, so
/// the per-process lookup is cached by process id.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsForeground : IForegroundApp
{
    private readonly ConcurrentDictionary<uint, (string Name, string Elevation)> _cache = new();

    public string OwnElevation { get; } = ElevationOf(Native.GetCurrentProcess(), ownHandle: true);

    public ForegroundInfo Current()
    {
        var hwnd = Native.GetForegroundWindow();
        if (hwnd == 0) return new ForegroundInfo("(none)", 0, "n/a", false, 0);
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        var (name, elevation) = _cache.GetOrAdd(pid, Lookup);
        var isPremiere = name.StartsWith("Adobe Premiere Pro", StringComparison.OrdinalIgnoreCase);
        return new ForegroundInfo(name, (int)pid, elevation, isPremiere, hwnd);
    }

    private static (string, string) Lookup(uint pid)
    {
        var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == 0) return ($"pid {pid} (access denied)", "unknown");
        try
        {
            var sb = new StringBuilder(1024);
            var size = (uint)sb.Capacity;
            var name = Native.QueryFullProcessImageName(h, 0, sb, ref size)
                ? Path.GetFileName(sb.ToString())
                : $"pid {pid}";
            return (name, ElevationOf(h, ownHandle: false));
        }
        finally
        {
            Native.CloseHandle(h);
        }
    }

    private static string ElevationOf(nint process, bool ownHandle)
    {
        if (!Native.OpenProcessToken(process, Native.TOKEN_QUERY, out var token))
            return ownHandle ? "unknown" : "unknown (token denied, likely elevated)";
        try
        {
            return Native.GetTokenInformation(token, Native.TokenElevation, out var elevated, sizeof(int), out _)
                ? (elevated != 0 ? "ELEVATED (admin)" : "normal")
                : "unknown";
        }
        finally
        {
            Native.CloseHandle(token);
        }
    }
}
