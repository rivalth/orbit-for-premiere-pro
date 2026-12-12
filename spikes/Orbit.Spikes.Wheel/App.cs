using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Orbit.Spikes.Wheel.Platform;

namespace Orbit.Spikes.Wheel;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var log = new SpikeLog();
            var platform = SpikePlatform.Create(log);
            var controller = new WheelController(platform, log);
            desktop.MainWindow = new ControlWindow(platform, controller, log);
            desktop.Exit += (_, _) => platform.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
