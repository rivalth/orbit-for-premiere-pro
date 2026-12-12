using System.Text.Json.Nodes;

namespace Orbit.Core.Settings;

/// <summary>
/// Everything the user can change, stored as settings.json in <see cref="OrbitPaths.ConfigFolder"/>.
/// The file is meant to be readable and hand-editable until the wheel editor exists:
/// unknown fields are ignored, comments and trailing commas are allowed.
/// </summary>
public sealed class OrbitSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public TriggerSettings Trigger { get; set; } = new();
    public KeySettings Keys { get; set; } = new();
    public BridgeSettings Bridge { get; set; } = new();

    /// <summary>Wheel layouts in scroll order. The mouse wheel switches between them while the wheel is open.</summary>
    public List<LayoutDefinition> Layouts { get; set; } = DefaultLayouts.Create();

    /// <summary>Effect presets ("Folder/Name") shown on an extra "Presetler" layout.</summary>
    public List<string> PinnedPresets { get; set; } = [];

    /// <summary>Optional path to a .prfpset file. Empty: Premiere's own preset file is found automatically.</summary>
    public string? PresetFile { get; set; }
}

public sealed class TriggerSettings
{
    /// <summary>Key held to open the wheel: a name ("F8", "ScrollLock") or "VK:0xC0" (the key left of 1).</summary>
    public string Key { get; set; } = "VK:0xC0";

    /// <summary>Holding the right mouse button opens the wheel; a short click stays a normal right click.</summary>
    public bool RightClick { get; set; } = true;

    public int RightClickHoldMs { get; set; } = 200;

    /// <summary>Only react while Premiere Pro is the foreground app.</summary>
    public bool OnlyWhenPremiereIsForeground { get; set; } = true;
}

public sealed class KeySettings
{
    /// <summary>Send <see cref="FocusTimelineShortcut"/> before tools marked needsTimeline.</summary>
    public bool FocusTimelineFirst { get; set; }

    /// <summary>Premiere's default shortcut that focuses the Timeline panel.</summary>
    public string FocusTimelineShortcut { get; set; } = "Shift+3";

    /// <summary>Find punctuation keys (; ' \) on the active keyboard layout instead of assuming US positions.</summary>
    public bool ResolvePunctuationFromLayout { get; set; } = true;
}

public sealed class BridgeSettings
{
    /// <summary>Loopback port the Premiere panel connects to. The panel's manifest allows this port only.</summary>
    public int Port { get; set; } = 52741;
}

public sealed class LayoutDefinition
{
    public string Name { get; set; } = "";
    public List<ToolDefinition> Tools { get; set; } = [];
}

/// <summary>
/// One slice. Exactly one of <see cref="Shortcut"/>, <see cref="Preset"/> or <see cref="Command"/> is set.
/// </summary>
public sealed class ToolDefinition
{
    public string Label { get; set; } = "";

    /// <summary>Premiere keyboard shortcut to send, e.g. "Ctrl+K" or ";".</summary>
    public string? Shortcut { get; set; }

    /// <summary>The shortcut only works while the Timeline panel has focus.</summary>
    public bool NeedsTimeline { get; set; }

    /// <summary>Effect preset ("Folder/Name") applied to the selected clips through the Premiere panel.</summary>
    public string? Preset { get; set; }

    /// <summary>Panel command (JSON-RPC method), e.g. "pip.apply", with optional <see cref="Args"/>.</summary>
    public string? Command { get; set; }

    public JsonObject? Args { get; set; }

    /// <summary>Optional slice colour, "#RRGGBB".</summary>
    public string? Color { get; set; }

    public static ToolDefinition Key(string label, string shortcut, bool timeline = false) =>
        new() { Label = label, Shortcut = shortcut, NeedsTimeline = timeline };

    public static ToolDefinition Panel(string label, string command, JsonObject? args = null) =>
        new() { Label = label, Command = command, Args = args };
}
