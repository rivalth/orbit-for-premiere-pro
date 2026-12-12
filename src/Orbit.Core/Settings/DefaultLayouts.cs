using System.Text.Json.Nodes;

namespace Orbit.Core.Settings;

/// <summary>
/// The layouts Orbit ships with. Shortcuts are Premiere Pro's Windows defaults
/// (Edit > Keyboard Shortcuts); users who changed them edit settings.json.
/// </summary>
public static class DefaultLayouts
{
    private static ToolDefinition K(string label, string shortcut, bool timeline = false) => ToolDefinition.Key(label, shortcut, timeline);

    public static List<LayoutDefinition> Create() =>
    [
        new()
        {
            Name = "Kurgu",
            Tools =
            [
                K("Kes", "Ctrl+K", timeline: true),
                K("Ripple delete", "Shift+Delete", timeline: true),
                K("Lift", ";", timeline: true),
                K("Extract", "'", timeline: true),
                K("Marker", "M"),
                K("In", "I"),
                K("Out", "O"),
                K("Kare dışa aktar", "Ctrl+Shift+E"),
            ],
        },
        new()
        {
            Name = "Geçiş ve gezinme",
            Tools =
            [
                K("Video geçişi", "Ctrl+D", timeline: true),
                K("Ses geçişi", "Ctrl+Shift+D", timeline: true),
                K("Tüm izleri kes", "Ctrl+Shift+K", timeline: true),
                K("Geri al", "Ctrl+Z"),
                K("Oynat/durdur", "Space"),
                K("In'e git", "Shift+I"),
                K("Out'a git", "Shift+O"),
                K("Sekansa sığdır", "\\", timeline: true),
            ],
        },
        new()
        {
            // These need the Orbit panel in Premiere (Window > UXP Plugins > Orbit) to be connected.
            Name = "Panel",
            Tools =
            [
                // Slice 0 is at 12 o'clock and slices run clockwise, so each PiP slice points at its corner.
                ToolDefinition.Panel("Ritim marker", "beats.applyToSelection"),
                ToolDefinition.Panel("PiP sağ üst", "pip.apply", new JsonObject { ["corner"] = "tr" }),
                ToolDefinition.Panel("PiP sağ alt", "pip.apply", new JsonObject { ["corner"] = "br" }),
                ToolDefinition.Panel("PiP sıfırla", "pip.apply", new JsonObject { ["corner"] = "reset" }),
                ToolDefinition.Panel("PiP sol alt", "pip.apply", new JsonObject { ["corner"] = "bl" }),
                ToolDefinition.Panel("PiP sol üst", "pip.apply", new JsonObject { ["corner"] = "tl" }),
            ],
        },
    ];
}
