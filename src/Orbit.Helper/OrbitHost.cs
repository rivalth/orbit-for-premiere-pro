using Avalonia.Threading;
using Orbit.Beats.Service;
using Orbit.Core.Settings;
using Orbit.Helper.Actions;
using Orbit.Helper.Bridge;
using Orbit.Helper.Platform;
using Orbit.Helper.Ui;
using Orbit.Helper.Wheel;

namespace Orbit.Helper;

/// <summary>Creates and wires every part of the helper. One per process.</summary>
public sealed class OrbitHost : IAsyncDisposable
{
    private DispatcherTimer? _healthTimer;
    private SettingsWindow? _settingsWindow;

    public OrbitHost()
    {
        Log = new OrbitLog();
        Settings = new SettingsManager(Log);
        Platform = OrbitPlatform.Create(Log);
        Session = new PluginSession(Log, new BeatService());
        Bridge = new BridgeServer(Log, Session);
        Presets = new PresetLibrary(Log, () => Settings.Current.PresetFile);
        Toast = new Toast(Platform);
        Actions = new ActionRunner(Platform, Session, Presets, Settings, Toast, Log);
        Wheel = new WheelController(Platform, Settings, Actions, Log);
        Settings.Changed += ApplyHookSettings;
    }

    public OrbitLog Log { get; }
    public SettingsManager Settings { get; }
    public OrbitPlatform Platform { get; }
    public PluginSession Session { get; }
    public BridgeServer Bridge { get; }
    public PresetLibrary Presets { get; }
    public Toast Toast { get; }
    public ActionRunner Actions { get; }
    public WheelController Wheel { get; }

    public bool Paused
    {
        get => Platform.Hook.Settings.Paused;
        set
        {
            Platform.Hook.Settings.Paused = value;
            Log.Write(value ? "wheel: paused" : "wheel: resumed");
        }
    }

    public async Task StartAsync()
    {
        var version = typeof(OrbitHost).Assembly.GetName().Version?.ToString(3);
        Log.Write($"orbit {version} starting on {Environment.OSVersion}, .NET {Environment.Version}; elevation {Platform.Foreground.OwnElevation}");
        ApplyHookSettings();
        Wheel.Prepare();
        Platform.Hook.Start();
        await Bridge.StartAsync(Settings.Current.Bridge.Port);

        // Record in the log whether the Premiere panel is installed: the first thing to check when it is missing.
        if (PanelInstaller.AgentPath is null && Platform.IsWindows)
            Log.Write("panel: Creative Cloud's plugin installer was not found; the panel cannot be installed from Orbit");
        else if (Platform.IsWindows)
            _ = Task.Run(async () => Log.Write($"panel: installed in Creative Cloud = {(await PanelInstaller.IsInstalledAsync(Log))?.ToString() ?? "unknown"}"));

        // Windows silently drops a low-level hook that was too slow once; this notices and reinstalls it.
        _healthTimer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Platform.Hook.CheckHealth());
        _healthTimer.Start();
    }

    private void ApplyHookSettings()
    {
        var t = Settings.Current.Trigger;
        var hook = Platform.Hook.Settings;
        hook.TriggerVirtualKey = WheelLayouts.TriggerVirtualKey(t, out _) ?? 0xC0;
        hook.RightClickEnabled = t.RightClick;
        hook.RightClickHoldMs = t.RightClickHoldMs;
        hook.OnlyWhenPremiereIsForeground = t.OnlyWhenPremiereIsForeground;
    }

    public void ShowSettings(string? tab = null)
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.Show();
        if (tab is not null) _settingsWindow.SelectTab(tab);
        _settingsWindow.Activate();
    }

    public async ValueTask DisposeAsync()
    {
        _healthTimer?.Stop();
        Platform.Dispose();
        Settings.Dispose();
        await Bridge.DisposeAsync();
    }
}
