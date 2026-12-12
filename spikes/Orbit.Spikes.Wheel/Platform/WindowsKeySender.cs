using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Orbit.Spikes.Core;

namespace Orbit.Spikes.Wheel.Platform;

/// <summary>
/// Sends a shortcut with SendInput, like a real keyboard: virtual-key code plus
/// the scan code of the active layout. Releases any modifier the user is still
/// holding first, so Ctrl/Alt from the trigger do not leak into the shortcut.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsKeySender(SpikeLog log) : IKeySender
{
    // US-layout VK codes for punctuation, used when layout resolution is off.
    private static readonly Dictionary<char, int> UsPunctuation = new()
    {
        [';'] = 0xBA, ['='] = 0xBB, [','] = 0xBC, ['-'] = 0xBD, ['.'] = 0xBE, ['/'] = 0xBF,
        ['`'] = 0xC0, ['['] = 0xDB, ['\\'] = 0xDC, [']'] = 0xDD, ['\''] = 0xDE, ['+'] = 0xBB,
    };

    private static readonly int[] HeldModifiers =
    [
        Native.VK_LSHIFT, Native.VK_RSHIFT, Native.VK_LCONTROL, Native.VK_RCONTROL,
        Native.VK_LMENU, Native.VK_RMENU, Native.VK_LWIN, Native.VK_RWIN,
    ];

    public string Send(KeyChord chord, bool resolvePunctuationFromLayout)
    {
        var fg = Native.GetForegroundWindow();
        var thread = Native.GetWindowThreadProcessId(fg, out _);
        var hkl = Native.GetKeyboardLayout(thread);
        var layout = $"0x{(long)hkl & 0xFFFF:X4}";

        var mods = chord.Modifiers;
        int vk;
        var how = "";
        if (chord.VirtualKey is { } fixedVk)
        {
            vk = fixedVk;
        }
        else if (chord.Character is { } ch && resolvePunctuationFromLayout)
        {
            var r = Native.VkKeyScanEx(ch, hkl);
            if (r == -1) return $"FAIL '{ch}' does not exist on keyboard layout {layout}";
            vk = r & 0xFF;
            var shiftState = (r >> 8) & 0xFF;
            if ((shiftState & 1) != 0) mods |= KeyModifiers.Shift;
            if ((shiftState & 2) != 0) mods |= KeyModifiers.Ctrl;
            if ((shiftState & 4) != 0) mods |= KeyModifiers.Alt;
            how = $" ('{ch}' on layout {layout} = VK 0x{vk:X2}{(shiftState != 0 ? $" + shiftState {shiftState}" : "")})";
        }
        else if (chord.Character is { } ch2 && UsPunctuation.TryGetValue(ch2, out var usVk))
        {
            vk = usVk;
            how = $" ('{ch2}' as US VK 0x{vk:X2}, layout {layout} ignored)";
        }
        else
        {
            return $"FAIL no key for {chord}";
        }

        var inputs = new List<Native.INPUT>();

        // 1. Release modifiers the user is physically holding.
        var released = new List<string>();
        foreach (var m in HeldModifiers)
        {
            if ((Native.GetAsyncKeyState(m) & 0x8000) == 0) continue;
            inputs.Add(Key(m, up: true, hkl));
            released.Add($"0x{m:X2}");
        }

        // 2. Press modifiers, tap the key, release modifiers (reverse order).
        var modVks = new List<int>();
        if (mods.HasFlag(KeyModifiers.Ctrl)) modVks.Add(Native.VK_CONTROL);
        if (mods.HasFlag(KeyModifiers.Shift)) modVks.Add(Native.VK_SHIFT);
        if (mods.HasFlag(KeyModifiers.Alt)) modVks.Add(Native.VK_MENU);
        if (mods.HasFlag(KeyModifiers.Win)) modVks.Add(Native.VK_LWIN);
        foreach (var m in modVks) inputs.Add(Key(m, up: false, hkl));
        inputs.Add(Key(vk, up: false, hkl));
        inputs.Add(Key(vk, up: true, hkl));
        for (var i = modVks.Count - 1; i >= 0; i--) inputs.Add(Key(modVks[i], up: true, hkl));

        var arr = inputs.ToArray();
        var sent = Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf<Native.INPUT>());
        var err = sent == arr.Length ? 0 : Marshal.GetLastWin32Error();
        var report = sent == arr.Length
            ? $"OK sent {chord}{how}"
            : $"FAIL SendInput sent {sent}/{arr.Length} events, error {err}{(err == 5 ? " (ACCESS DENIED: target is elevated, UIPI)" : "")}";
        if (released.Count > 0) report += $"; released held modifiers {string.Join(",", released)}";
        log.Write($"keys: {report}");
        return report;
    }

    /// <summary>Replays a normal right click (used when the right button was not held long enough).</summary>
    public static void ReplayRightClick()
    {
        var down = new Native.INPUT { type = Native.INPUT_MOUSE };
        down.u.mi.dwFlags = Native.MOUSEEVENTF_RIGHTDOWN;
        var up = new Native.INPUT { type = Native.INPUT_MOUSE };
        up.u.mi.dwFlags = Native.MOUSEEVENTF_RIGHTUP;
        Native.SendInput(2, [down, up], Marshal.SizeOf<Native.INPUT>());
    }

    private static Native.INPUT Key(int vk, bool up, nint hkl)
    {
        var scan = Native.MapVirtualKeyEx((uint)vk, Native.MAPVK_VK_TO_VSC_EX, hkl);
        var flags = up ? Native.KEYEVENTF_KEYUP : 0;
        if ((scan & 0xFF00) == 0xE000 || IsExtended(vk)) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        var input = new Native.INPUT { type = Native.INPUT_KEYBOARD };
        input.u.ki.wVk = (ushort)vk;
        input.u.ki.wScan = (ushort)(scan & 0xFF);
        input.u.ki.dwFlags = flags;
        return input;
    }

    private static bool IsExtended(int vk) => vk is
        0x21 or 0x22 or 0x23 or 0x24 or 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E or
        Native.VK_RCONTROL or Native.VK_RMENU or Native.VK_LWIN or Native.VK_RWIN;
}
