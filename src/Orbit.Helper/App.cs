using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Orbit.Core;
using Orbit.Helper.Platform;
using Orbit.Helper.Ui;

namespace Orbit.Helper;

/// <summary>Tray app: no main window. The tray menu opens settings; the wheel lives in its own window.</summary>
public sealed class App : Application
{
    private OrbitHost? _host;
    private TrayIcon? _tray;
    private NativeMenuItem? _status;
    private NativeMenuItem? _code;

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        Name = "Orbit";
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _host = new OrbitHost();
            CreateTray(desktop);
            _host.Session.StatusChanged += () => Dispatcher.UIThread.Post(RefreshTray);
            desktop.Exit += (_, _) => _host.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
            Dispatcher.UIThread.Post(async () =>
            {
                await _host.StartAsync();
                RefreshTray();
                // Started by hand (not from the Run key): show the window so the user sees Orbit is running.
                var silent = Program.Args.Contains("--tray");
                var tab = Program.ArgValue("--tab");
                if (!silent || _host.Settings.CreatedOnThisRun || tab is not null) _host.ShowSettings(tab ?? (_host.Session.IsConnected ? null : "panel"));
                // Development aid (design checks and screenshots): open the wheel by itself.
                if (Program.Args.Contains("--demo-wheel")) _host.Wheel.OpenDemo(Program.ArgValue("--layout"));
            });
            Program.ShowRequested += () => Dispatcher.UIThread.Post(() => _host.ShowSettings());
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void CreateTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var host = _host!;
        var menu = new NativeMenu();

        _status = new NativeMenuItem("Premiere paneli bağlı değil") { IsEnabled = false };
        _code = new NativeMenuItem("Eşleştirme kodu: …") { IsEnabled = false };
        var settings = new NativeMenuItem("Ayarlar…");
        settings.Click += (_, _) => host.ShowSettings();
        var pair = new NativeMenuItem("Premiere paneli…");
        pair.Click += (_, _) => host.ShowSettings("panel");
        var presets = new NativeMenuItem("Efekt presetleri…");
        presets.Click += (_, _) => host.ShowSettings("presets");

        var pause = new NativeMenuItem("Duraklat") { ToggleType = MenuItemToggleType.CheckBox };
        pause.Click += (_, _) =>
        {
            host.Paused = !host.Paused;
            pause.IsChecked = host.Paused;
            RefreshTray();
        };

        var autostart = new NativeMenuItem("Windows ile başlat") { ToggleType = MenuItemToggleType.CheckBox, IsChecked = AutoStart.IsEnabled, IsEnabled = AutoStart.IsSupported };
        autostart.Click += (_, _) =>
        {
            var error = AutoStart.Set(!AutoStart.IsEnabled);
            if (error is not null) host.Log.Write($"autostart: FAILED {error}");
            autostart.IsChecked = AutoStart.IsEnabled;
        };

        var editFile = new NativeMenuItem("settings.json'u aç");
        editFile.Click += (_, _) => Shell.OpenFile(OrbitPaths.SettingsFile);
        var logs = new NativeMenuItem("Günlük klasörü");
        logs.Click += (_, _) => Shell.Reveal(host.Log.FilePath);
        var quit = new NativeMenuItem("Çıkış");
        quit.Click += (_, _) => desktop.Shutdown();

        foreach (var item in new NativeMenuItemBase[]
                 {
                     _status, _code, new NativeMenuItemSeparator(),
                     settings, pair, presets, new NativeMenuItemSeparator(),
                     pause, autostart, new NativeMenuItemSeparator(),
                     editFile, logs, new NativeMenuItemSeparator(),
                     quit,
                 })
            menu.Items.Add(item);

        _tray = new TrayIcon { Icon = AppIcon.Load(), ToolTipText = "Orbit", Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => host.ShowSettings();
        TrayIcon.SetIcons(this, [_tray]);
    }

    private void RefreshTray()
    {
        if (_host is null || _tray is null) return;
        _status!.Header = _host.Session.Status;
        _code!.Header = $"Eşleştirme kodu: {_host.Session.PairingCode}";
        _tray.ToolTipText = _host.Paused ? "Orbit (duraklatıldı)" : $"Orbit · {_host.Session.Status}";
    }
}
