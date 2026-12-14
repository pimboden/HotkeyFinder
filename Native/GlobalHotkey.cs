using ImbotechConsulting.PiHotkeyFinder.Model;
using static ImbotechConsulting.PiHotkeyFinder.Native.NativeMethods;

namespace ImbotechConsulting.PiHotkeyFinder.Native;

/// <summary>A system-wide hotkey (RegisterHotKey) that raises <see cref="Pressed"/>.</summary>
internal sealed class GlobalHotkey : NativeWindow, IDisposable
{
    private const int Id = 0x4B46;
    private bool _registered;

    public event Action? Pressed;

    public GlobalHotkey() => CreateHandle(new CreateParams());

    /// <summary>Registers e.g. "Ctrl+Alt+K". Returns false if the text is invalid or the combination is taken.</summary>
    public bool Register(string text)
    {
        Unregister();
        var combo = KeyCombo.Parse(text);
        if (combo.Key == null || !TryGetVirtualKey(combo.Key, out var vk)) return false;

        uint mods = MOD_NOREPEAT;
        if (combo.Mods.Contains("alt")) mods |= MOD_ALT;
        if (combo.Mods.Contains("ctrl")) mods |= MOD_CONTROL;
        if (combo.Mods.Contains("shift")) mods |= MOD_SHIFT;
        if (combo.Mods.Contains("win")) mods |= MOD_WIN;

        _registered = RegisterHotKey(Handle, Id, mods, (uint)vk);
        return _registered;
    }

    public void Unregister()
    {
        if (_registered) UnregisterHotKey(Handle, Id);
        _registered = false;
    }

    private static bool TryGetVirtualKey(string key, out Keys vk)
    {
        vk = Keys.None;
        if (key.Length == 1 && char.IsLetterOrDigit(key[0]))
        {
            vk = (Keys)char.ToUpperInvariant(key[0]);
            return true;
        }
        var name = key switch
        {
            "esc" => "Escape", "del" => "Delete", "ins" => "Insert", "backspace" => "Back",
            "printscreen" => "PrintScreen", "pageup" => "PageUp", "pagedown" => "PageDown",
            _ => KeyCombo.Display(key),
        };
        return Enum.TryParse(name, ignoreCase: true, out vk);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && (int)m.WParam == Id) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Unregister();
        DestroyHandle();
    }
}
