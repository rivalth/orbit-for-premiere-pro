using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Orbit.Spikes.Core;
using Orbit.Spikes.Wheel.Platform;

namespace Orbit.Spikes.Wheel;

/// <summary>Small test console: settings, health line, test buttons and the log.</summary>
public sealed class ControlWindow : Window
{
    private static readonly (string Label, int Vk)[] TriggerKeys =
    [
        ("1'in solundaki tuş (US: `  TR-Q: \")", 0xC0),
        ("F8", 0x77),
        ("F13", 0x7C),
        ("Scroll Lock", 0x91),
        ("Pause", 0x13),
    ];

    private readonly SpikePlatform _platform;
    private readonly WheelController _controller;
    private readonly SpikeLog _log;
    private readonly TextBox _logBox = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = 11 };
    private readonly TextBlock _health = new() { TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brushes.LightGray };

    public ControlWindow(SpikePlatform platform, WheelController controller, SpikeLog log)
    {
        _platform = platform;
        _controller = controller;
        _log = log;
        Title = "Orbit Spike 3: tekerlek ve kısayol";
        Width = 620;
        Height = 640;

        var settings = _platform.Hook.Settings;
        var mode = _platform.Hook.IsSupported
            ? $"Windows modu: genel kanca etkin. Orbit yetkisi: {_platform.Foreground.OwnElevation}"
            : "Sahte mod (Mac/Linux): genel kanca yok. 'Tekerleği fare ile dene' ile arayüzü deneyin.";

        var onlyPremiere = Check("Yalnız Premiere öndeyken çalış", settings.OnlyWhenPremiereIsForeground, v => settings.OnlyWhenPremiereIsForeground = v);
        var rightClick = Check("Sağ tuşu basılı tutunca aç", settings.RightClickEnabled, v => settings.RightClickEnabled = v);
        var focusTimeline = Check("Timeline gerektiren araçlardan önce Shift+3 gönder", _controller.FocusTimelineFirst, v => _controller.FocusTimelineFirst = v);
        var resolveChars = Check("Noktalama tuşlarını (; ' \\) etkin klavye düzeninden çöz", _controller.ResolvePunctuationFromLayout, v => _controller.ResolvePunctuationFromLayout = v);

        var trigger = new ComboBox { ItemsSource = TriggerKeys.Select(t => t.Label).ToList(), SelectedIndex = 0, MinWidth = 260 };
        trigger.SelectionChanged += (_, _) =>
        {
            settings.TriggerVirtualKey = TriggerKeys[Math.Max(0, trigger.SelectedIndex)].Vk;
            _log.Write($"settings: trigger key VK 0x{settings.TriggerVirtualKey:X2}");
        };

        var holdLabel = new TextBlock { Text = $"Sağ tık eşiği: {settings.RightClickHoldMs} ms", VerticalAlignment = VerticalAlignment.Center };
        var hold = new Slider { Minimum = 100, Maximum = 500, Value = settings.RightClickHoldMs, Width = 180, TickFrequency = 25, IsSnapToTickEnabled = true };
        hold.PropertyChanged += (_, e) =>
        {
            if (e.Property != Avalonia.Controls.Primitives.RangeBase.ValueProperty) return;
            settings.RightClickHoldMs = (int)hold.Value;
            holdLabel.Text = $"Sağ tık eşiği: {settings.RightClickHoldMs} ms";
        };

        var tryWheel = Button("Tekerleği fare ile dene", () =>
        {
            var p = this.PointToScreen(new Point(Bounds.Width / 2, Bounds.Height / 2));
            _controller.OpenForMouseTest(p);
        });
        var typeTest = Button("Tuş testi: 3 sn sonra ; ' \\ M gönder", async () =>
        {
            _log.Write("keys: focus a text editor (e.g. Notepad); sending in 3 s...");
            await Task.Delay(3000);
            foreach (var k in new[] { ";", "'", "\\", "M" })
                _log.Write(_platform.Keys.Send(KeyChord.Parse(k), _controller.ResolvePunctuationFromLayout));
        });
        var reinstall = Button("Kancayı yeniden kur", () => _platform.Hook.Reinstall("manual"));
        var slow = Button("Yavaş kanca testi (1,5 sn)", () =>
        {
            _platform.Hook.SimulateSlowCallback(TimeSpan.FromMilliseconds(1500));
            _log.Write("hook: next callback will block 1.5 s; move the mouse, then watch for an automatic reinstall.");
        });
        var openLog = Button("Günlük dosyasını göster", () => OpenFolder(_log.FilePath));

        var layout = new StackPanel { Spacing = 8, Margin = new Thickness(12) };
        layout.Children.Add(new TextBlock { Text = mode, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        layout.Children.Add(Row(new TextBlock { Text = "Tetik tuşu:", VerticalAlignment = VerticalAlignment.Center }, trigger));
        layout.Children.Add(Row(holdLabel, hold));
        layout.Children.Add(onlyPremiere);
        layout.Children.Add(rightClick);
        layout.Children.Add(focusTimeline);
        layout.Children.Add(resolveChars);
        layout.Children.Add(Row(tryWheel, typeTest));
        layout.Children.Add(Row(reinstall, slow, openLog));
        layout.Children.Add(_health);

        var dock = new DockPanel();
        DockPanel.SetDock(layout, Dock.Top);
        dock.Children.Add(layout);
        dock.Children.Add(new Border { Margin = new Thickness(12, 0, 12, 12), Child = _logBox });
        Content = dock;

        _log.Line += line =>
        {
            _logBox.Text += line + Environment.NewLine;
            _logBox.CaretIndex = _logBox.Text?.Length ?? 0;
        };

        Opened += (_, _) =>
        {
            _log.Write($"spike3: started on {Environment.OSVersion}, .NET {Environment.Version}, log {_log.FilePath}");
            _controller.Prepare();
            _platform.Hook.Start();
            if (Environment.GetCommandLineArgs().Contains("--demo"))
            {
                // Opens the wheel by itself (for screenshots and quick design checks).
                var p = this.PointToScreen(new Point(Bounds.Width / 2, Bounds.Height / 2));
                _controller.Open(p, TriggerSource.Mock);
                _controller.MoveScreen(new PixelPoint(p.X + 80, p.Y - 80));
            }
            DispatcherTimer.Run(() =>
            {
                _health.Text = _platform.Hook.CheckHealth();
                return true;
            }, TimeSpan.FromSeconds(2));
        };
    }

    private static CheckBox Check(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value };
        cb.IsCheckedChanged += (_, _) => set(cb.IsChecked == true);
        return cb;
    }

    private static Button Button(string text, Action onClick)
    {
        var b = new Button { Content = text };
        b.Click += (_, _) => onClick();
        return b;
    }

    private static Button Button(string text, Func<Task> onClick)
    {
        var b = new Button { Content = text };
        b.Click += async (_, _) => await onClick();
        return b;
    }

    private static StackPanel Row(params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var c in children) row.Children.Add(c);
        return row;
    }

    private static void OpenFolder(string file)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start("explorer.exe", $"/select,\"{file}\"");
            else if (OperatingSystem.IsMacOS()) Process.Start("open", ["-R", file]);
            else Process.Start("xdg-open", Path.GetDirectoryName(file)!);
        }
        catch
        {
            // Best effort; the path is also in the log.
        }
    }
}
