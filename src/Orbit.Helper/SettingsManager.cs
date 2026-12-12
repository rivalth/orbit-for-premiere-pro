using Avalonia.Threading;
using Orbit.Core;
using Orbit.Core.Settings;

namespace Orbit.Helper;

/// <summary>
/// Owns the current settings and the layouts built from them. Reloads by itself when
/// settings.json is edited by hand, so users can change the wheel without restarting.
/// </summary>
public sealed class SettingsManager : IDisposable
{
    private readonly OrbitLog _log;
    private readonly FileSystemWatcher? _watcher;
    private DispatcherTimer? _debounce;
    private string _lastText = "";

    public SettingsManager(OrbitLog log)
    {
        _log = log;
        Reload(initial: true);
        try
        {
            _watcher = new FileSystemWatcher(OrbitPaths.ConfigFolder, Path.GetFileName(OrbitPaths.SettingsFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += (_, _) => Dispatcher.UIThread.Post(ScheduleReload);
            _watcher.Created += (_, _) => Dispatcher.UIThread.Post(ScheduleReload);
            _watcher.Renamed += (_, _) => Dispatcher.UIThread.Post(ScheduleReload);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException)
        {
            _log.Write($"settings: file watching unavailable ({ex.Message}); use 'Yeniden yükle'.");
        }
    }

    public OrbitSettings Current { get; private set; } = new();
    public IReadOnlyList<WheelLayout> Layouts { get; private set; } = [];
    public IReadOnlyList<string> Warnings { get; private set; } = [];
    public string? LoadError { get; private set; }
    public bool CreatedOnThisRun { get; private set; }

    /// <summary>Raised on the UI thread after the settings changed (file edit or <see cref="Update"/>).</summary>
    public event Action? Changed;

    public void Reload() => Reload(initial: false);

    private void Reload(bool initial)
    {
        var path = OrbitPaths.SettingsFile;
        var result = SettingsStore.Load(path);
        if (result.Created) CreatedOnThisRun = true;
        try { _lastText = File.ReadAllText(path); } catch (IOException) { /* keep last */ }
        Apply(result.Settings, result.Error);
        _log.Write(result.Created ? $"settings: created {path}"
            : result.Error is not null ? $"settings: ERROR {result.Error} (defaults in use, file left as is)"
            : $"settings: loaded {path}");
        if (!initial) Changed?.Invoke();
    }

    /// <summary>Changes settings from the UI and saves them.</summary>
    public void Update(Action<OrbitSettings> change)
    {
        if (LoadError is not null)
        {
            // Saving now would replace the user's broken-but-precious file with defaults.
            _log.Write("settings: not saved because settings.json has an error; fix the file first.");
            return;
        }
        change(Current);
        SettingsStore.Save(Current, OrbitPaths.SettingsFile);
        _lastText = SettingsStore.Serialize(Current);
        Apply(Current, null);
        Changed?.Invoke();
    }

    /// <summary>Renames the user's file to settings.json.bak-* and starts from the defaults.</summary>
    public void ResetToDefaults()
    {
        var path = OrbitPaths.SettingsFile;
        if (File.Exists(path)) File.Move(path, $"{path}.bak-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: true);
        Reload(initial: false);
    }

    private void Apply(OrbitSettings settings, string? error)
    {
        var warnings = new List<string>();
        Current = settings;
        LoadError = error;
        Layouts = WheelLayouts.Build(settings, warnings);
        if (WheelLayouts.TriggerVirtualKey(settings.Trigger, out var problem) is null)
            warnings.Add($"Tetik tuşu '{settings.Trigger.Key}' kullanılamıyor ({problem}); 1'in solundaki tuş kullanılıyor.");
        Warnings = warnings;
        foreach (var w in warnings) _log.Write($"settings: WARNING {w}");
    }

    private void ScheduleReload()
    {
        // Editors save in several steps; wait for the file to settle.
        _debounce?.Stop();
        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(300), DispatcherPriority.Background, (_, _) =>
        {
            _debounce?.Stop();
            string text;
            try { text = File.ReadAllText(OrbitPaths.SettingsFile); }
            catch (IOException) { return; }
            if (text == _lastText) return; // our own save
            Reload(initial: false);
        });
        _debounce.Start();
    }

    public void Dispose() => _watcher?.Dispose();
}
