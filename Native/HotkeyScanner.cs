using System.Diagnostics;
using System.Runtime.InteropServices;
using static ImbotechConsulting.PiHotkeyFinder.Native.NativeMethods;

namespace ImbotechConsulting.PiHotkeyFinder.Native;

/// <summary>
/// Finds key combinations that are already taken on this PC. Windows cannot list other programs'
/// hotkeys, but it refuses to register one that is taken. So every combination is registered for a
/// moment and released again right away; the refused ones are taken – by Windows or by some program.
/// Shortcuts that programs catch with a keyboard hook instead (or that only work inside one app)
/// cannot be seen this way.
/// </summary>
internal static class HotkeyScanner
{
    private const int ERROR_HOTKEY_ALREADY_REGISTERED = 1409;
    private const int ProbeId = 0x5C4E;

    public sealed record Result(List<string> Taken, int Tested, TimeSpan Duration);

    /// <summary>Keys tried with every modifier combination.</summary>
    private static IEnumerable<Keys> ComboKeys()
    {
        for (var k = Keys.A; k <= Keys.Z; k++) yield return k;
        for (var k = Keys.D0; k <= Keys.D9; k++) yield return k;
        for (var k = Keys.F1; k <= Keys.F24; k++) yield return k;
        for (var k = Keys.NumPad0; k <= Keys.NumPad9; k++) yield return k;
        foreach (var k in new[]
        {
            Keys.Space, Keys.Return, Keys.Tab, Keys.Escape, Keys.Back, Keys.Insert, Keys.Delete,
            Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Up, Keys.Down, Keys.Left, Keys.Right,
            Keys.PrintScreen, Keys.Pause, Keys.Apps,
            Keys.Multiply, Keys.Add, Keys.Subtract, Keys.Decimal, Keys.Divide,
            Keys.Oem1, Keys.Oemplus, Keys.Oemcomma, Keys.OemMinus, Keys.OemPeriod, Keys.Oem2, Keys.Oem3,
            Keys.Oem4, Keys.Oem5, Keys.Oem6, Keys.Oem7, Keys.Oem8, Keys.Oem102,
        })
            yield return k;
    }

    /// <summary>Keys that also make sense on their own, without a modifier.</summary>
    private static readonly Keys[] BareKeys =
    {
        Keys.F1, Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12,
        Keys.PrintScreen, Keys.Pause, Keys.Insert, Keys.Apps,
    };

    public static Result Scan()
    {
        var watch = Stopwatch.StartNew();
        var window = new NativeWindow();
        window.CreateHandle(new CreateParams());
        var taken = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int tested = 0;
        try
        {
            // punctuation keys that this keyboard layout does not have would only show up as "Oem…"
            var keys = ComboKeys()
                .Where(k => !k.ToString().StartsWith("Oem", StringComparison.Ordinal) || (MapVirtualKey((uint)k, MAPVK_VK_TO_CHAR) & 0x7FFF) > 32)
                .ToList();
            // mods: bit 0 Alt, 1 Ctrl, 2 Shift, 3 Win (the RegisterHotKey flags)
            for (uint mods = 0; mods < 16; mods++)
            {
                foreach (var key in mods == 0 ? (IEnumerable<Keys>)BareKeys : keys)
                {
                    var name = Name(mods, key);
                    if (!seen.Add(name)) continue; // two keys can type the same character
                    tested++;
                    if (RegisterHotKey(window.Handle, ProbeId, mods | MOD_NOREPEAT, (uint)key))
                        UnregisterHotKey(window.Handle, ProbeId); // free: give it back at once
                    else if (Marshal.GetLastPInvokeError() == ERROR_HOTKEY_ALREADY_REGISTERED)
                        taken.Add(name);
                }
            }
        }
        finally
        {
            window.DestroyHandle();
        }
        return new Result(taken, tested, watch.Elapsed);
    }

    /// <summary>"Win+Ctrl+Shift+S", in the same spelling the markdown file uses.</summary>
    private static string Name(uint mods, Keys key)
    {
        var parts = new List<string>();
        if ((mods & MOD_WIN) != 0) parts.Add("Win");
        if ((mods & MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((mods & MOD_ALT) != 0) parts.Add("Alt");
        if ((mods & MOD_SHIFT) != 0) parts.Add("Shift");
        parts.Add(KeyRecorder.KeyName(key));
        return string.Join("+", parts);
    }
}
