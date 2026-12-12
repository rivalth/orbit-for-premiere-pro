using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Orbit.Helper.Platform;

namespace Orbit.Helper.Ui;

/// <summary>
/// A short message next to where the wheel was, e.g. "Premiere paneli bağlı değil".
/// It never takes focus, so Premiere keeps the keyboard.
/// </summary>
public sealed class Toast(OrbitPlatform platform)
{
    private Window? _window;
    private TextBlock? _text;
    private Border? _border;
    private DispatcherTimer? _timer;

    public void Show(string message, bool error, PixelPoint near) =>
        Dispatcher.UIThread.Post(() => ShowOnUi(message, error, near));

    private void ShowOnUi(string message, bool error, PixelPoint near)
    {
        EnsureWindow();
        _text!.Text = message;
        _border!.BorderBrush = new SolidColorBrush(error ? Color.FromRgb(0xF0, 0x6A, 0x5C) : Color.FromRgb(0x7A, 0x96, 0xFF));
        var scaling = _window!.Screens.ScreenFromPoint(near)?.Scaling ?? 1;
        _window.Position = new PixelPoint(near.X - (int)(170 * scaling), near.Y + (int)(40 * scaling));
        _window.Show();
        _timer?.Stop();
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(error ? 5 : 2), DispatcherPriority.Normal, (_, _) =>
        {
            _timer?.Stop();
            _window.Hide();
        });
        _timer.Start();
    }

    private void EnsureWindow()
    {
        if (_window is not null) return;
        _text = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, FontSize = 13, MaxWidth = 320 };
        _border = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x16, 0x1A, 0x26)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Child = _text,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _window = new Window
        {
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            Topmost = true,
            ShowActivated = false,
            WindowDecorations = WindowDecorations.None,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Title = "Orbit",
            Content = _border,
            Position = new PixelPoint(-10000, -10000),
        };
        _window.Show();
        platform.Styler.MakeNonActivating(_window);
        _window.Hide();
    }
}
