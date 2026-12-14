using System.Text.RegularExpressions;

namespace ImbotechConsulting.PiHotkeyFinder.Model;

/// <summary>A normalised key combination such as {ctrl, shift} + "c".</summary>
public sealed class KeyCombo
{
    public static readonly string[] ModifierOrder = { "win", "ctrl", "alt", "shift" };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["control"] = "ctrl", ["strg"] = "ctrl", ["ctl"] = "ctrl", ["lctrl"] = "ctrl", ["rctrl"] = "ctrl",
        ["windows"] = "win", ["meta"] = "win", ["super"] = "win", ["cmd"] = "win", ["lwin"] = "win", ["rwin"] = "win",
        ["altgr"] = "alt", ["option"] = "alt", ["lalt"] = "alt", ["ralt"] = "alt",
        ["umschalt"] = "shift", ["lshift"] = "shift", ["rshift"] = "shift",
        ["prtsc"] = "printscreen", ["prtscn"] = "printscreen", ["prtscr"] = "printscreen", ["print"] = "printscreen",
        ["print screen"] = "printscreen", ["druck"] = "printscreen", ["snapshot"] = "printscreen",
        ["escape"] = "esc", ["delete"] = "del", ["entf"] = "del", ["insert"] = "ins", ["einfg"] = "ins",
        ["pgup"] = "pageup", ["page up"] = "pageup", ["prior"] = "pageup", ["bildauf"] = "pageup",
        ["pgdn"] = "pagedown", ["page down"] = "pagedown", ["next"] = "pagedown", ["bildab"] = "pagedown",
        ["return"] = "enter", ["spacebar"] = "space", ["leertaste"] = "space", ["back"] = "backspace",
        ["arrowup"] = "up", ["arrowdown"] = "down", ["arrowleft"] = "left", ["arrowright"] = "right",
        ["pos1"] = "home", ["ende"] = "end",
    };

    private static readonly HashSet<string> Modifiers = new(ModifierOrder);

    private static readonly HashSet<string> NamedKeys = new()
    {
        "printscreen", "esc", "del", "ins", "pageup", "pagedown", "enter", "space", "tab", "backspace",
        "up", "down", "left", "right", "home", "end", "pause", "capslock", "numlock", "scrolllock", "menu", "apps",
    };

    public HashSet<string> Mods { get; private set; } = new();
    public string? Key { get; private set; }
    private char _rangeFrom, _rangeTo;
    public bool IsRange => _rangeFrom != '\0';

    public static string Normalize(string token)
    {
        var t = token.Trim().ToLowerInvariant();
        return Aliases.TryGetValue(t, out var a) ? a : t;
    }

    public static bool IsModifier(string normalized) => Modifiers.Contains(normalized);

    /// <summary>True when the (normalised) token is something you would press: a modifier or a key name.</summary>
    public static bool IsKeyName(string normalized) =>
        Modifiers.Contains(normalized) || NamedKeys.Contains(normalized) || normalized.Length == 1 ||
        Regex.IsMatch(normalized, @"^f([1-9]|1[0-9]|2[0-4])$") || IsRangeText(normalized, out _, out _);

    private static bool IsRangeText(string t, out char from, out char to)
    {
        var m = Regex.Match(t, @"^([0-9a-z])\s*[-–—]\s*([0-9a-z])$");
        from = m.Success ? m.Groups[1].Value[0] : '\0';
        to = m.Success ? m.Groups[2].Value[0] : '\0';
        return m.Success;
    }

    /// <summary>Parses one combination like "Win+Shift+S" or "Ctrl++".</summary>
    public static KeyCombo Parse(string text)
    {
        var combo = new KeyCombo();
        text = text.Trim();
        var tokens = text.Split('+').ToList();
        if (text.EndsWith("++")) { tokens.RemoveRange(tokens.Count - 2, 2); tokens.Add("+"); }
        else if (text == "+") tokens = new List<string> { "+" };

        foreach (var raw in tokens)
        {
            if (raw.Trim().Length == 0) continue;
            var t = Normalize(raw);
            if (Modifiers.Contains(t)) combo.Mods.Add(t);
            else if (IsRangeText(t, out var from, out var to))
            {
                combo.Key = $"{from}-{to}";
                combo._rangeFrom = from;
                combo._rangeTo = to;
            }
            else combo.Key = combo.Key == null ? t : combo.Key + " " + t;
        }
        return combo;
    }

    /// <summary>
    /// Parses a table cell such as "Win+M / Win+Shift+M", "Win+Q, Win+S" or "Win+PageUp / PageDown (PT)".
    /// Annotations in brackets are dropped; a bare key after a slash inherits the previous modifiers.
    /// </summary>
    public static List<KeyCombo> ParseAll(string keysCell)
    {
        var text = Regex.Replace(keysCell, @"\([^)]*\)", " ");
        var parts = Regex.Split(text, @"\s+/\s+|,\s+");
        var list = new List<KeyCombo>();
        KeyCombo? prev = null;
        foreach (var part in parts)
        {
            if (part.Trim().Length == 0) continue;
            var c = Parse(part);
            if (c.Mods.Count == 0 && c.Key != null && prev != null && prev.Mods.Count > 0)
                c.Mods = new HashSet<string>(prev.Mods);
            list.Add(c);
            prev = c;
        }
        return list;
    }

    public bool KeyMatches(string? key)
    {
        if (key == null) return Key == null;
        if (Key == key) return true;
        return IsRange && key.Length == 1 && key[0] >= _rangeFrom && key[0] <= _rangeTo;
    }

    public override string ToString()
    {
        var parts = ModifierOrder.Where(Mods.Contains).Select(Display).ToList();
        if (Key != null) parts.Add(Display(Key));
        return string.Join("+", parts);
    }

    /// <summary>Display spelling used in the markdown file, e.g. "win" → "Win", "pageup" → "PageUp".</summary>
    public static string Display(string normalized) => normalized switch
    {
        "win" => "Win", "ctrl" => "Ctrl", "alt" => "Alt", "shift" => "Shift",
        "printscreen" => "PrintScreen", "esc" => "Esc", "del" => "Delete", "ins" => "Insert",
        "pageup" => "PageUp", "pagedown" => "PageDown", "enter" => "Enter", "space" => "Space",
        "tab" => "Tab", "backspace" => "Backspace", "up" => "Up", "down" => "Down", "left" => "Left",
        "right" => "Right", "home" => "Home", "end" => "End", "pause" => "Pause", "capslock" => "CapsLock",
        "numlock" => "NumLock", "scrolllock" => "ScrollLock", "apps" => "Menu", "menu" => "Menu",
        _ when normalized.Length == 1 => normalized.ToUpperInvariant(),
        _ when Regex.IsMatch(normalized, @"^f\d+$") => normalized.ToUpperInvariant(),
        _ => normalized,
    };
}
