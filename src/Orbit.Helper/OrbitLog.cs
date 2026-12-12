using Avalonia.Threading;
using Orbit.Core;

namespace Orbit.Helper;

/// <summary>
/// Thread-safe log: one file per day in %LOCALAPPDATA%\Orbit\logs (the last 7 are kept)
/// plus the most recent lines in memory for the settings window.
/// </summary>
public sealed class OrbitLog
{
    private const int KeepLines = 400;
    private readonly Lock _gate = new();
    private readonly LinkedList<string> _recent = new();

    public OrbitLog()
    {
        FilePath = Path.Combine(OrbitPaths.LogFolder, $"orbit-{DateTime.Now:yyyyMMdd}.log");
        try
        {
            foreach (var old in new DirectoryInfo(OrbitPaths.LogFolder).GetFiles("orbit-*.log").OrderByDescending(f => f.Name).Skip(7))
                old.Delete();
        }
        catch (IOException)
        {
            // Another Orbit process may hold a file; cleanup is best effort.
        }
    }

    public string FilePath { get; }

    /// <summary>Raised on the UI thread.</summary>
    public event Action<string>? Line;

    public IReadOnlyList<string> Recent
    {
        get { lock (_gate) return _recent.ToList(); }
    }

    public void Write(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {message}";
        lock (_gate)
        {
            _recent.AddLast(line);
            if (_recent.Count > KeepLines) _recent.RemoveFirst();
            try { File.AppendAllText(FilePath, line + Environment.NewLine); }
            catch (IOException) { /* never let logging take the app down */ }
        }
        // No listener before the UI exists (e.g. Orbit.exe --install-panel runs without a window).
        if (Line is not null) Dispatcher.UIThread.Post(() => Line?.Invoke(line));
    }
}
