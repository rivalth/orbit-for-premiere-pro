using Avalonia;
using Orbit.Core.Input;
using Orbit.Core.Settings;
using Orbit.Helper.Bridge;
using Orbit.Helper.Platform;
using Orbit.Helper.Ui;

namespace Orbit.Helper.Actions;

/// <summary>Runs the tool picked on the wheel: a shortcut into Premiere, or a command through the panel.</summary>
public sealed class ActionRunner(OrbitPlatform platform, PluginSession session, PresetLibrary presets, SettingsManager settings, Toast toast, OrbitLog log)
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(30);
    // Beat analysis of a long song can take a while on first run (cached afterwards).
    private static readonly TimeSpan SlowCommandTimeout = TimeSpan.FromSeconds(200);

    public void Run(WheelTool tool, PixelPoint near)
    {
        switch (tool.Action)
        {
            case ShortcutAction s:
                SendShortcut(tool, s, near);
                break;
            case PresetAction p:
                _ = RunAsync(tool, near, () => presets.ApplyAsync(session, p.PresetName));
                break;
            case CommandAction c:
                _ = RunAsync(tool, near, async () =>
                {
                    var timeout = c.Method.StartsWith("beats.", StringComparison.Ordinal) ? SlowCommandTimeout : CommandTimeout;
                    var result = await session.CallAsync(c.Method, c.Args.DeepClone(), timeout);
                    return (string?)result?["message"] ?? tool.Label;
                });
                break;
        }
    }

    private void SendShortcut(WheelTool tool, ShortcutAction s, PixelPoint near)
    {
        var keys = settings.Current.Keys;
        var front = platform.Foreground.Current();
        if (platform.IsWindows && front.Elevation.StartsWith("ELEVATED", StringComparison.Ordinal) && !platform.Foreground.OwnElevation.StartsWith("ELEVATED", StringComparison.Ordinal))
        {
            log.Write($"keys: {front.ProcessName} runs as administrator and Orbit does not; Windows blocks the keys (UIPI)");
            toast.Show("Premiere yönetici olarak çalışıyor; Orbit tuş gönderemez. Premiere'i normal başlatın.", error: true, near);
            return;
        }
        if (s.NeedsTimeline && keys.FocusTimelineFirst)
        {
            try { platform.Keys.Send(KeyChord.Parse(keys.FocusTimelineShortcut), keys.ResolvePunctuationFromLayout); }
            catch (FormatException ex) { log.Write($"keys: focusTimelineShortcut invalid: {ex.Message}"); }
        }
        var report = platform.Keys.Send(s.Chord, keys.ResolvePunctuationFromLayout);
        if (!platform.IsWindows) log.Write(report);
        else if (report.StartsWith("FAIL", StringComparison.Ordinal)) toast.Show($"{tool.Label}: {report}", error: true, near);
    }

    private async Task RunAsync(WheelTool tool, PixelPoint near, Func<Task<string>> work)
    {
        try
        {
            var message = await work();
            toast.Show(message, error: false, near);
        }
        catch (Exception ex)
        {
            log.Write($"action: '{tool.Label}' FAILED: {ex.Message}");
            toast.Show($"{tool.Label}: {ex.Message}", error: true, near);
        }
    }
}
