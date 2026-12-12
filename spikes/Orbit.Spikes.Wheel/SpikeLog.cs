using Avalonia.Threading;

namespace Orbit.Spikes.Wheel;

/// <summary>Thread-safe log to a file the tester can send back, plus a UI feed.</summary>
public sealed class SpikeLog
{
    private readonly Lock _gate = new();
    public string FilePath { get; } = Path.Combine(Path.GetTempPath(), $"orbit-spike3-{DateTime.Now:yyyyMMdd-HHmmss}.log");
    public event Action<string>? Line;

    public void Write(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {message}";
        lock (_gate) File.AppendAllText(FilePath, line + Environment.NewLine);
        Dispatcher.UIThread.Post(() => Line?.Invoke(line));
    }
}
