namespace Orbit.Spikes.Bridge;

/// <summary>Writes to the console and to a log file the tester can send back.</summary>
public sealed class BridgeLog
{
    private readonly Lock _gate = new();
    public string FilePath { get; } = Path.Combine(Path.GetTempPath(), $"orbit-spike-bridge-{DateTime.Now:yyyyMMdd-HHmmss}.log");

    public void Info(string message) => Write("INFO", message, ConsoleColor.Gray);
    public void Good(string message) => Write("OK  ", message, ConsoleColor.Green);
    public void Warn(string message) => Write("WARN", message, ConsoleColor.Yellow);
    public void Error(string message) => Write("FAIL", message, ConsoleColor.Red);

    private void Write(string level, string message, ConsoleColor color)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} {level} {message}";
        lock (_gate)
        {
            var old = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine(line);
            Console.ForegroundColor = old;
            File.AppendAllText(FilePath, line + Environment.NewLine);
        }
    }
}
