using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Orbit.Core;
using Orbit.Core.Settings;
using Orbit.Helper.Platform;

namespace Orbit.Helper.Ui;

/// <summary>
/// Settings, Premiere panel pairing, effect preset pinning, layouts and the log.
/// The wheel editor comes later; until then layouts are edited in settings.json and
/// reloaded automatically.
/// </summary>
public sealed class SettingsWindow : Window
{
    private static readonly (string Label, string Key)[] TriggerKeys =
    [
        ("1'in solundaki tuş (TR-Q: \"  US: `)", "VK:0xC0"),
        ("F8", "F8"),
        ("F13 (fare/klavye yazılımıyla atanır)", "F13"),
        ("Scroll Lock", "ScrollLock"),
        ("Pause", "Pause"),
    ];

    private readonly OrbitHost _host;
    private readonly TabControl _tabs = new();
    private readonly TextBlock _connection = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _code = new() { FontSize = 34, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.FromRgb(0x9D, 0xB2, 0xFF)) };
    private readonly TextBlock _bridgeError = new() { Foreground = Brushes.Salmon, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _layoutsText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly TextBlock _warnings = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Consolas, Menlo, monospace"), FontSize = 11 };
    private readonly StackPanel _presetList = new() { Spacing = 2 };
    private readonly TextBox _presetFilter = new() { PlaceholderText = "Ara…", MinWidth = 220 };
    private readonly TextBlock _presetInfo = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Brushes.LightGray };
    private readonly Dictionary<string, Control> _tabByName = [];
    private bool _loading;

    private ComboBox _trigger = null!;
    private CheckBox _rightClick = null!, _onlyPremiere = null!, _focusTimeline = null!, _resolveChars = null!, _autostart = null!;
    private Slider _hold = null!;
    private TextBlock _holdLabel = null!;

    public SettingsWindow(OrbitHost host)
    {
        _host = host;
        Title = "Orbit";
        Icon = AppIcon.Load();
        Width = 640;
        Height = 620;
        MinWidth = 520;
        MinHeight = 480;

        AddTab("general", "Genel", BuildGeneral());
        AddTab("panel", "Premiere paneli", BuildPanel());
        AddTab("presets", "Efekt presetleri", BuildPresets());
        AddTab("layouts", "Düzenler", BuildLayouts());
        AddTab("log", "Günlük", BuildLog());
        Content = _tabs;

        Refresh();
        _host.Settings.Changed += OnSettingsChanged;
        _host.Session.StatusChanged += OnSessionChanged;
        _host.Log.Line += OnLogLine;
        _tabs.SelectionChanged += (_, _) =>
        {
            if (_tabs.SelectedItem is TabItem { Tag: "presets" }) LoadPresets();
        };
        Closed += (_, _) =>
        {
            _host.Settings.Changed -= OnSettingsChanged;
            _host.Session.StatusChanged -= OnSessionChanged;
            _host.Log.Line -= OnLogLine;
        };
    }

    public void SelectTab(string name)
    {
        if (_tabByName.TryGetValue(name, out var tab)) _tabs.SelectedItem = tab;
    }

    private void OnSettingsChanged() => Refresh();
    private void OnSessionChanged() => Dispatcher.UIThread.Post(RefreshConnection);

    private void OnLogLine(string line)
    {
        _log.Text += line + Environment.NewLine;
        _log.CaretIndex = _log.Text?.Length ?? 0;
    }

    private void AddTab(string name, string header, Control content)
    {
        var tab = new TabItem { Header = header, FontSize = 15, Tag = name, Content = new ScrollViewer { Content = content, Padding = new Thickness(16, 12) } };
        _tabByName[name] = tab;
        _tabs.Items.Add(tab);
    }

    // ------------------------------------------------------------------ Genel

    private Control BuildGeneral()
    {
        _trigger = new ComboBox { MinWidth = 300 };
        _trigger.SelectionChanged += (_, _) =>
        {
            if (_loading || _trigger.SelectedIndex < 0 || _trigger.SelectedIndex >= TriggerKeys.Length) return;
            var key = TriggerKeys[_trigger.SelectedIndex].Key;
            _host.Settings.Update(s => s.Trigger.Key = key);
        };

        _holdLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 170 };
        _hold = new Slider { Minimum = 100, Maximum = 600, Width = 220, TickFrequency = 25, IsSnapToTickEnabled = true };
        _hold.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            _holdLabel.Text = $"Basılı tutma süresi: {(int)_hold.Value} ms";
            if (!_loading) _host.Settings.Update(s => s.Trigger.RightClickHoldMs = (int)_hold.Value);
        };

        _rightClick = Check("Sağ tuşu basılı tutunca da aç (kısa sağ tık normal çalışır)", v => _host.Settings.Update(s => s.Trigger.RightClick = v));
        _onlyPremiere = Check("Yalnız Premiere Pro öndeyken çalış", v => _host.Settings.Update(s => s.Trigger.OnlyWhenPremiereIsForeground = v));
        _focusTimeline = Check("Timeline araçlarından önce Timeline'a odaklan (Shift+3)", v => _host.Settings.Update(s => s.Keys.FocusTimelineFirst = v));
        _resolveChars = Check("Noktalama kısayollarını (; ' \\) etkin klavye düzeninde bul", v => _host.Settings.Update(s => s.Keys.ResolvePunctuationFromLayout = v));
        _autostart = Check("Windows açılınca Orbit'i başlat", v =>
        {
            var error = AutoStart.Set(v);
            if (error is not null) _host.Log.Write($"autostart: FAILED {error}");
        });
        _autostart.IsEnabled = AutoStart.IsSupported;

        var tryWheel = new Button { Content = "Tekerleği dene" };
        tryWheel.Click += (_, _) =>
        {
            var p = this.PointToScreen(new Point(Bounds.Width / 2, Bounds.Height / 2));
            _host.Wheel.OpenForMouseTest(p);
        };

        var mode = _host.Platform.Hook.IsSupported
            ? "Premiere öndeyken tetik tuşunu (veya sağ tıkı) basılı tutun, bir dilime kaydırıp bırakın. Fare tekerleği düzen değiştirir, Esc ya da ortada bırakmak iptal eder."
            : "Bu işletim sisteminde genel kısayol yok (yalnız Windows). Tekerleği 'Tekerleği dene' ile fareyle deneyebilirsiniz.";

        return Stack(
            Note(mode),
            Header("Tetikleme"),
            Row(new TextBlock { Text = "Tetik tuşu:", VerticalAlignment = VerticalAlignment.Center }, _trigger),
            _rightClick,
            Row(_holdLabel, _hold),
            _onlyPremiere,
            Header("Kısayol gönderme"),
            _focusTimeline,
            _resolveChars,
            Header("Başlangıç"),
            _autostart,
            Row(tryWheel));
    }

    // ------------------------------------------------------------------ Premiere paneli

    private readonly TextBlock _install = new() { TextWrapping = TextWrapping.Wrap };
    private Button _installButton = null!;

    private Control BuildPanel()
    {
        var reset = new Button { Content = "Eşleştirmeleri sıfırla" };
        reset.Click += (_, _) => _host.Session.ResetPairing();
        _installButton = new Button { Content = "Paneli Premiere'e kur" };
        _installButton.Click += async (_, _) => await InstallPanelAsync();
        var check = new Button { Content = "Kurulu mu?" };
        check.Click += async (_, _) => await CheckPanelAsync();
        var manifest = new Button { Content = "Manifest klasörünü aç" };
        manifest.Click += (_, _) =>
        {
            if (PanelInstaller.UnpackedManifest is { } m) Shell.Reveal(m);
            else
            {
                _install.Foreground = Brushes.Salmon;
                _install.Text = "Açılmış panel klasörü bulunamadı. Orbit'i son kurulum sihirbazıyla yeniden kurun ya da sürüm sayfasındaki Orbit-panel zip dosyasını kullanın.";
            }
        };
        return Stack(
            _connection,
            _bridgeError,
            Header("Panel kurulumu"),
            Note("Panel, Creative Cloud masaüstü uygulamasının eklenti yükleyicisiyle kurulur. Kurulduktan sonra " +
                 "Premiere'i yeniden başlatın ve Window > UXP Plugins > Orbit menüsünden açın (Premiere Pro 25.6 veya üstü gerekir)."),
            Row(_installButton, check, manifest),
            Note("Creative Cloud ile kurulmuyorsa: UXP Developer Tool > Add Plugin ile 'Manifest klasörünü aç'ın gösterdiği manifest.json'u seçip Load deyin " +
                 "(Premiere'de Settings > Plugins > Enable developer mode açık olmalı)."),
            _install,
            Header("Eşleştirme kodu"),
            _code,
            Note("Premiere'de Pencere > UXP Eklentileri > Orbit panelini açın, bu kodu yazıp Bağlan'a basın. " +
                 "Kod bir kez girilir; panel sonraki açılışlarda kendiliğinden bağlanır."),
            Header("Panel neden gerekli?"),
            Note("Kesme, marker, in/out gibi araçlar Premiere'in kendi kısayollarıyla çalışır ve panel gerektirmez. " +
                 "Efekt presetleri, resim içinde resim (PiP) ve ritim marker'ları kısayolu olmayan işlemlerdir; bunlar panel üzerinden çalışır."),
            Row(reset));
    }

    private async Task InstallPanelAsync()
    {
        _installButton.IsEnabled = false;
        _install.Foreground = Brushes.LightGray;
        _install.Text = "Kuruluyor… (Creative Cloud yönetici izni isteyebilir)";
        try
        {
            var r = await Task.Run(() => PanelInstaller.InstallAsync(_host.Log));
            _install.Text = r.Message;
            _install.Foreground = r.Ok ? Brushes.LightGreen : Brushes.Salmon;
        }
        finally
        {
            _installButton.IsEnabled = true;
        }
    }

    private async Task CheckPanelAsync()
    {
        _install.Foreground = Brushes.LightGray;
        _install.Text = "Denetleniyor…";
        var installed = await Task.Run(() => PanelInstaller.IsInstalledAsync(_host.Log));
        (_install.Text, _install.Foreground) = installed switch
        {
            true => ("Orbit paneli Creative Cloud'da kurulu görünüyor. Premiere'de Window > UXP Plugins > Orbit.", Brushes.LightGreen),
            false => ("Orbit paneli kurulu değil. 'Paneli Premiere'e kur' düğmesine basın.", Brushes.Orange),
            null => ("Denetlenemedi: Creative Cloud masaüstü uygulaması bulunamadı ya da yanıt vermedi (ayrıntı Günlük sekmesinde).", Brushes.Salmon),
        };
    }

    private void RefreshConnection()
    {
        _connection.Text = _host.Session.Status;
        _connection.Foreground = _host.Session.IsConnected ? Brushes.LightGreen : Brushes.Orange;
        _code.Text = _host.Session.PairingCode;
        _bridgeError.Text = _host.Bridge.Error ?? "";
        _bridgeError.IsVisible = _host.Bridge.Error is not null;
    }

    // ------------------------------------------------------------------ Efekt presetleri

    private Control BuildPresets()
    {
        var pick = new Button { Content = "Preset dosyası seç…" };
        pick.Click += async (_, _) =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Premiere preset dosyası (.prfpset)",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Premiere preset") { Patterns = ["*.prfpset"] }],
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (path is null) return;
            _host.Settings.Update(s => s.PresetFile = path);
            LoadPresets();
        };
        var auto = new Button { Content = "Premiere'in kendi dosyası" };
        auto.Click += (_, _) =>
        {
            _host.Settings.Update(s => s.PresetFile = null);
            LoadPresets();
        };
        var reload = new Button { Content = "Yenile" };
        reload.Click += (_, _) => LoadPresets();
        _presetFilter.TextChanged += (_, _) => LoadPresets();

        return Stack(
            Note("İşaretlediğiniz presetler tekerlekte 'Presetler' düzenine eklenir (en çok 12). " +
                 "Seçili kliplere panel üzerinden uygulanır. Lumetri eğrileri ve LUT gibi bazı değerler aktarılamaz; günlükte yazılır."),
            Row(pick, auto, reload),
            _presetInfo,
            _presetFilter,
            _presetList);
    }

    private void LoadPresets()
    {
        _presetList.Children.Clear();
        IReadOnlyList<Core.Presets.EffectPreset> all;
        try
        {
            all = _host.Presets.All;
        }
        catch (Exception ex)
        {
            _presetInfo.Text = ex.Message;
            return;
        }
        var pinned = new HashSet<string>(_host.Settings.Current.PinnedPresets, StringComparer.OrdinalIgnoreCase);
        var filter = _presetFilter.Text?.Trim() ?? "";
        var shown = all.Where(p => filter.Length == 0 || p.FullName.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        _presetInfo.Text = $"{all.Count} preset, {pinned.Count} sabitli · {_host.Presets.FilePath}";
        foreach (var p in shown.Take(300))
        {
            var unsupported = p.Components.Sum(c => c.UnsupportedCount);
            var text = p.FullName + (unsupported > 0 ? $"  ({unsupported} değer aktarılamaz)" : "");
            var name = p.FullName;
            var cb = new CheckBox { Content = text, IsChecked = pinned.Contains(name) };
            cb.IsCheckedChanged += (_, _) => _host.Settings.Update(s =>
            {
                s.PinnedPresets.RemoveAll(x => x.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (cb.IsChecked == true) s.PinnedPresets.Add(name);
            });
            _presetList.Children.Add(cb);
        }
        if (shown.Count > 300) _presetList.Children.Add(Note($"… ve {shown.Count - 300} preset daha; aramayı daraltın."));
    }

    // ------------------------------------------------------------------ Düzenler

    private Control BuildLayouts()
    {
        var open = new Button { Content = "settings.json'u aç" };
        open.Click += (_, _) => Shell.OpenFile(OrbitPaths.SettingsFile);
        var reveal = new Button { Content = "Klasörü göster" };
        reveal.Click += (_, _) => Shell.Reveal(OrbitPaths.SettingsFile);
        var reload = new Button { Content = "Yeniden yükle" };
        reload.Click += (_, _) => _host.Settings.Reload();
        var reset = new Button { Content = "Varsayılanlara dön" };
        reset.Click += (_, _) => _host.Settings.ResetToDefaults();

        return Stack(
            Note("Tekerlek düzenleyici sonraki sürümde geliyor. Şimdilik düzenler settings.json dosyasında; " +
                 "kaydettiğinizde Orbit değişikliği kendiliğinden yükler. Her düzende 2–12 dilim olur; dilim bir kısayol " +
                 "(\"shortcut\": \"Ctrl+K\"), bir efekt preseti (\"preset\": \"Klasör/Ad\") ya da bir panel komutu (\"command\": \"pip.apply\") çalıştırır. " +
                 "'Varsayılanlara dön' eski dosyayı .bak olarak saklar."),
            Row(open, reveal, reload, reset),
            _warnings,
            _layoutsText);
    }

    // ------------------------------------------------------------------ Günlük

    private Control BuildLog()
    {
        var open = new Button { Content = "Günlük dosyasını göster" };
        open.Click += (_, _) => Shell.Reveal(_host.Log.FilePath);
        _log.Text = string.Join(Environment.NewLine, _host.Log.Recent) + Environment.NewLine;
        _log.Height = 420;
        return Stack(
            Note("Sorun bildirirken bu dosyayı ekleyin. Kişisel veri içermez; yalnız Orbit'in ne yaptığını yazar."),
            Row(open),
            _log);
    }

    // ------------------------------------------------------------------ refresh

    private void Refresh()
    {
        _loading = true;
        try
        {
            var s = _host.Settings.Current;
            _trigger.ItemsSource = null;
            var items = TriggerKeys.Select(t => t.Label).ToList();
            var index = Array.FindIndex(TriggerKeys, t => t.Key.Equals(s.Trigger.Key, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                items.Add($"Özel: {s.Trigger.Key} (settings.json)");
                index = items.Count - 1;
            }
            _trigger.ItemsSource = items;
            _trigger.SelectedIndex = index;
            _rightClick.IsChecked = s.Trigger.RightClick;
            _hold.Value = s.Trigger.RightClickHoldMs;
            _holdLabel.Text = $"Basılı tutma süresi: {s.Trigger.RightClickHoldMs} ms";
            _onlyPremiere.IsChecked = s.Trigger.OnlyWhenPremiereIsForeground;
            _focusTimeline.IsChecked = s.Keys.FocusTimelineFirst;
            _resolveChars.IsChecked = s.Keys.ResolvePunctuationFromLayout;
            _autostart.IsChecked = AutoStart.IsEnabled;

            var problems = new List<string>();
            if (_host.Settings.LoadError is { } err) problems.Add($"HATA: {err}. Varsayılanlar kullanılıyor; dosyayı düzeltip kaydedin.");
            problems.AddRange(_host.Settings.Warnings);
            _warnings.Text = string.Join(Environment.NewLine, problems);
            _warnings.IsVisible = problems.Count > 0;
            _layoutsText.Text = string.Join(Environment.NewLine + Environment.NewLine,
                _host.Settings.Layouts.Select(l => $"{l.Name} ({l.Tools.Count})\n  " + string.Join(" · ", l.Tools.Select(t => $"{t.Label} [{t.Action}]"))));
            RefreshConnection();
        }
        finally
        {
            _loading = false;
        }
    }

    // ------------------------------------------------------------------ small builders

    private CheckBox Check(string text, Action<bool> onChange)
    {
        var cb = new CheckBox { Content = text };
        cb.IsCheckedChanged += (_, _) =>
        {
            if (!_loading) onChange(cb.IsChecked == true);
        };
        return cb;
    }

    private static TextBlock Header(string text) => new() { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 14, Margin = new Thickness(0, 10, 0, 0) };

    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Brushes.LightGray };

    private static StackPanel Stack(params Control[] children)
    {
        var s = new StackPanel { Spacing = 8 };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    private static StackPanel Row(params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var c in children) row.Children.Add(c);
        return row;
    }
}
