namespace Orbit.Spikes.Core;

/// <summary>One slice on the wheel: a label and the Premiere shortcut it fires.</summary>
/// <param name="NeedsTimeline">The shortcut only works while the Timeline panel has focus.</param>
public sealed record OrbitTool(string Label, KeyChord Chord, bool NeedsTimeline = false);

public sealed record OrbitLayout(string Name, IReadOnlyList<OrbitTool> Tools);

/// <summary>
/// The hard-coded layouts used by Spike 3. Shortcuts are Premiere Pro's Windows
/// defaults; the real app will read the user's .kys file instead.
/// </summary>
public static class SpikeLayouts
{
    private static OrbitTool T(string label, string chord, bool timeline = false) =>
        new(label, KeyChord.Parse(chord), timeline);

    public static IReadOnlyList<OrbitLayout> Default { get; } =
    [
        new("Kurgu",
        [
            T("Kes", "Ctrl+K", timeline: true),
            T("Ripple delete", "Shift+Delete", timeline: true),
            T("Lift", ";", timeline: true),
            T("Extract", "'", timeline: true),
            T("Marker", "M"),
            T("In", "I"),
            T("Out", "O"),
            T("Kare dışa aktar", "Ctrl+Shift+E"),
        ]),
        new("Geçiş ve gezinme",
        [
            T("Video geçişi", "Ctrl+D", timeline: true),
            T("Ses geçişi", "Ctrl+Shift+D", timeline: true),
            T("Tüm izleri kes", "Ctrl+Shift+K", timeline: true),
            T("Geri al", "Ctrl+Z"),
            T("Oynat/durdur", "Space"),
            T("In'e git", "Shift+I"),
            T("Out'a git", "Shift+O"),
            T("Sekansa sığdır", "\\", timeline: true),
        ]),
    ];

    /// <summary>Premiere's default shortcut that focuses the Timeline panel.</summary>
    public static KeyChord FocusTimeline { get; } = KeyChord.Parse("Shift+3");
}
