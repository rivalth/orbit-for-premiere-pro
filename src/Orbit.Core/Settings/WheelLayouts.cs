using System.Globalization;
using System.Text.Json.Nodes;
using Orbit.Core.Input;

namespace Orbit.Core.Settings;

/// <summary>What a slice does when it is picked.</summary>
public abstract record ToolAction;

/// <summary>Sends a Premiere keyboard shortcut.</summary>
public sealed record ShortcutAction(KeyChord Chord, bool NeedsTimeline) : ToolAction
{
    public override string ToString() => Chord.ToString();
}

/// <summary>Applies an effect preset through the Premiere panel.</summary>
public sealed record PresetAction(string PresetName) : ToolAction
{
    public override string ToString() => $"preset '{PresetName}'";
}

/// <summary>Runs a command in the Premiere panel (JSON-RPC method + params).</summary>
public sealed record CommandAction(string Method, JsonObject Args) : ToolAction
{
    public override string ToString() => Args.Count == 0 ? $"panel {Method}" : $"panel {Method} {Args.ToJsonString()}";
}

/// <param name="Color">Slice colour as 0xRRGGBB, or null for the default.</param>
public sealed record WheelTool(string Label, ToolAction Action, uint? Color = null);

public sealed record WheelLayout(string Name, IReadOnlyList<WheelTool> Tools);

/// <summary>Turns the settings file into ready-to-use layouts, skipping (and reporting) anything invalid.</summary>
public static class WheelLayouts
{
    public const int MinTools = 2;
    public const int MaxTools = 12;
    public const string PresetLayoutName = "Presetler";

    public static IReadOnlyList<WheelLayout> Build(OrbitSettings settings, List<string> warnings)
    {
        var layouts = new List<WheelLayout>();
        for (var li = 0; li < settings.Layouts.Count; li++)
        {
            var def = settings.Layouts[li];
            var name = string.IsNullOrWhiteSpace(def.Name) ? $"Düzen {li + 1}" : def.Name.Trim();
            var tools = new List<WheelTool>();
            foreach (var t in def.Tools ?? [])
            {
                var tool = BuildTool(t, out var problem);
                if (tool is null) warnings.Add($"'{name}' düzeni, '{t.Label}': {problem}");
                else tools.Add(tool);
            }
            if (tools.Count > MaxTools)
            {
                warnings.Add($"'{name}' düzeninde {tools.Count} araç var; ilk {MaxTools} tanesi kullanılıyor.");
                tools = tools.Take(MaxTools).ToList();
            }
            if (tools.Count < MinTools)
            {
                warnings.Add($"'{name}' düzeninde en az {MinTools} geçerli araç olmalı; düzen atlandı.");
                continue;
            }
            layouts.Add(new WheelLayout(name, tools));
        }

        var pins = settings.PinnedPresets
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (pins.Count > MaxTools)
        {
            warnings.Add($"{pins.Count} preset sabitlendi; tekerleğe ilk {MaxTools} tanesi sığıyor.");
            pins = pins.Take(MaxTools).ToList();
        }
        if (pins.Count > 0)
            layouts.Add(new WheelLayout(PresetLayoutName, pins.Select(p => new WheelTool(ShortName(p), new PresetAction(p))).ToList()));

        if (layouts.Count == 0)
        {
            warnings.Add("Kullanılabilir düzen yok; varsayılan düzenler kullanılıyor.");
            return Build(new OrbitSettings(), []);
        }
        return layouts;
    }

    public static WheelTool? BuildTool(ToolDefinition t, out string? problem)
    {
        problem = null;
        var label = (t.Label ?? "").Trim();
        var kinds = new[] { t.Shortcut, t.Preset, t.Command }.Count(v => !string.IsNullOrWhiteSpace(v));
        if (kinds != 1)
        {
            problem = kinds == 0 ? "shortcut, preset veya command alanlarından biri gerekli" : "shortcut, preset ve command alanlarından yalnız biri olmalı";
            return null;
        }

        uint? color = null;
        if (!string.IsNullOrWhiteSpace(t.Color))
        {
            var hex = t.Color.Trim().TrimStart('#');
            if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) color = rgb;
            else { problem = $"renk '{t.Color}' #RRGGBB biçiminde değil"; return null; }
        }

        ToolAction action;
        if (!string.IsNullOrWhiteSpace(t.Shortcut))
        {
            try { action = new ShortcutAction(KeyChord.Parse(t.Shortcut), t.NeedsTimeline); }
            catch (FormatException ex) { problem = ex.Message; return null; }
        }
        else if (!string.IsNullOrWhiteSpace(t.Preset))
        {
            action = new PresetAction(t.Preset.Trim());
            if (label.Length == 0) label = ShortName(t.Preset.Trim());
        }
        else
        {
            action = new CommandAction(t.Command!.Trim(), (JsonObject?)t.Args?.DeepClone() ?? []);
        }

        if (label.Length == 0) label = action.ToString() ?? "?";
        return new WheelTool(label, action, color);
    }

    private static string ShortName(string preset) => preset.Contains('/') ? preset[(preset.LastIndexOf('/') + 1)..] : preset;

    /// <summary>Virtual-key code of the trigger key, or null when the setting is not a plain key.</summary>
    public static int? TriggerVirtualKey(TriggerSettings trigger, out string? problem)
    {
        problem = null;
        try
        {
            var chord = KeyChord.Parse(trigger.Key);
            if (chord.Modifiers != KeyModifiers.None) { problem = "tetik tuşu değiştirici (Ctrl/Shift/Alt) içeremez"; return null; }
            if (chord.VirtualKey is null) { problem = $"'{trigger.Key}' için 'VK:0x..' biçimini kullanın"; return null; }
            return chord.VirtualKey;
        }
        catch (FormatException ex)
        {
            problem = ex.Message;
            return null;
        }
    }
}
