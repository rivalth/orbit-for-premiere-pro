using System.Text;

namespace Orbit.Core.Input;

[Flags]
public enum KeyModifiers
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Win = 8,
}

/// <summary>
/// A keyboard shortcut such as "Ctrl+Shift+K".
///
/// The key is stored one of two ways:
/// <list type="bullet">
/// <item><see cref="VirtualKey"/>: a fixed Windows virtual-key code (letters, digits, F-keys, Delete...).</item>
/// <item><see cref="Character"/>: a punctuation character (";", "'", "\\"...) whose physical key
/// depends on the active keyboard layout and is resolved at send time.</item>
/// </list>
/// Punctuation is resolved from the active layout so Turkish and other layouts work.
/// </summary>
public sealed record KeyChord(KeyModifiers Modifiers, int? VirtualKey, char? Character)
{
    private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Backspace"] = 0x08, ["Tab"] = 0x09, ["Enter"] = 0x0D, ["Return"] = 0x0D,
        ["Pause"] = 0x13, ["CapsLock"] = 0x14, ["ScrollLock"] = 0x91, ["PrintScreen"] = 0x2C, ["Apps"] = 0x5D, ["Esc"] = 0x1B, ["Escape"] = 0x1B,
        ["Space"] = 0x20, ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23,
        ["Home"] = 0x24, ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E, ["Del"] = 0x2E,
        ["Num0"] = 0x60, ["Num1"] = 0x61, ["Num2"] = 0x62, ["Num3"] = 0x63, ["Num4"] = 0x64,
        ["Num5"] = 0x65, ["Num6"] = 0x66, ["Num7"] = 0x67, ["Num8"] = 0x68, ["Num9"] = 0x69,
        ["NumMultiply"] = 0x6A, ["NumAdd"] = 0x6B, ["NumSubtract"] = 0x6D,
        ["NumDecimal"] = 0x6E, ["NumDivide"] = 0x6F,
    };

    public static KeyChord Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException("Empty shortcut.");

        var parts = SplitTokens(text.Trim());
        var mods = KeyModifiers.None;
        for (var i = 0; i < parts.Count - 1; i++)
        {
            mods |= parts[i].ToLowerInvariant() switch
            {
                "ctrl" or "control" => KeyModifiers.Ctrl,
                "shift" => KeyModifiers.Shift,
                "alt" => KeyModifiers.Alt,
                "win" or "meta" => KeyModifiers.Win,
                _ => throw new FormatException($"Unknown modifier '{parts[i]}' in '{text}'."),
            };
        }

        var key = parts[^1];
        if (key.StartsWith("VK:", StringComparison.OrdinalIgnoreCase))
        {
            var hex = key[3..];
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex[2..];
            return new KeyChord(mods, Convert.ToInt32(hex, 16), null);
        }
        if (NamedKeys.TryGetValue(key, out var vk)) return new KeyChord(mods, vk, null);
        if (key.Length >= 2 && (key[0] is 'F' or 'f') && int.TryParse(key[1..], out var f) && f is >= 1 and <= 24)
            return new KeyChord(mods, 0x70 + f - 1, null);
        if (key.Length == 1)
        {
            var c = key[0];
            if (c is >= 'a' and <= 'z') c = char.ToUpperInvariant(c);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return new KeyChord(mods, c, null);
            return new KeyChord(mods, null, c);
        }
        throw new FormatException($"Unknown key '{key}' in '{text}'.");
    }

    // "Ctrl++" means Ctrl and the plus key; a plain split would lose it.
    private static List<string> SplitTokens(string text)
    {
        var tokens = new List<string>();
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '+' && sb.Length > 0)
            {
                tokens.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        if (sb.Length > 0) tokens.Add(sb.ToString().Trim());
        return tokens;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        if (Modifiers.HasFlag(KeyModifiers.Ctrl)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(KeyModifiers.Shift)) sb.Append("Shift+");
        if (Modifiers.HasFlag(KeyModifiers.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(KeyModifiers.Win)) sb.Append("Win+");
        if (Character is { } ch) sb.Append(ch);
        else if (VirtualKey is { } vk) sb.Append(NameOf(vk));
        return sb.ToString();
    }

    private static string NameOf(int vk)
    {
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9') return ((char)vk).ToString();
        if (vk is >= 0x70 and <= 0x87) return "F" + (vk - 0x70 + 1);
        foreach (var (name, code) in NamedKeys)
            if (code == vk) return name;
        return $"VK:0x{vk:X2}";
    }
}
