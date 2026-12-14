using System.Runtime.InteropServices;
using ImbotechConsulting.PiHotkeyFinder.Model;
using static ImbotechConsulting.PiHotkeyFinder.Native.NativeMethods;

namespace ImbotechConsulting.PiHotkeyFinder.Native;

/// <summary>
/// Captures the next key combination the user presses, including the Win key, without letting
/// Windows act on it (so Win+X does not open the menu while recording). Uses a low-level keyboard
/// hook that is installed only while recording and removed as soon as all keys are released,
/// after a 10 s timeout, on bare Esc, or on Dispose.
/// </summary>
internal sealed class KeyRecorder : IDisposable
{
    private readonly LowLevelKeyboardProc _proc;
    private readonly SynchronizationContext _ui;
    private readonly System.Windows.Forms.Timer _timeout = new() { Interval = 10_000 };
    private IntPtr _hook;
    private readonly HashSet<string> _held = new();
    private readonly HashSet<string> _seen = new();
    private string? _key;
    private bool _finishing;

    /// <summary>Raised with the combination, e.g. "Win+Shift+S".</summary>
    public event Action<string>? Recorded;
    public event Action? Cancelled;

    public bool IsRecording => _hook != IntPtr.Zero;

    public KeyRecorder()
    {
        _proc = HookProc;
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _timeout.Tick += (_, _) => Stop(cancelled: true);
    }

    public void Start()
    {
        if (IsRecording) return;
        _held.Clear();
        _seen.Clear();
        _key = null;
        _finishing = false;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            Cancelled?.Invoke();
            return;
        }
        _timeout.Start();
    }

    public void Cancel() => Stop(cancelled: true);

    private void Stop(bool cancelled)
    {
        _timeout.Stop();
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        else return;

        if (cancelled) Cancelled?.Invoke();
        else
        {
            var mods = KeyCombo.ModifierOrder.Where(_seen.Contains).Select(KeyCombo.Display).ToList();
            if (_key != null) mods.Add(_key);
            Recorded?.Invoke(string.Join("+", mods));
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || _hook == IntPtr.Zero || _finishing)
            return CallNextHookEx(_hook, nCode, wParam, lParam);

        var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        var vk = (Keys)data.vkCode;
        int msg = (int)wParam;
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        bool up = msg is WM_KEYUP or WM_SYSKEYUP;
        var mod = ModifierName(vk);

        if (down)
        {
            if (mod != null) { _held.Add(mod); _seen.Add(mod); }
            else if (_key == null)
            {
                if (vk == Keys.Escape && _held.Count == 0)
                {
                    _finishing = true;
                    _ui.Post(_ => Stop(cancelled: true), null);
                    return (IntPtr)1;
                }
                _key = KeyName(vk);
            }
        }
        else if (up && mod != null) _held.Remove(mod);

        // Done once something was pressed and every modifier is released again.
        if (up && _held.Count == 0 && (_key != null || _seen.Count > 0))
        {
            _finishing = true;
            _ui.Post(_ => Stop(cancelled: false), null);
        }

        return (IntPtr)1; // swallow: Windows must not act on the keys while recording
    }

    private static string? ModifierName(Keys vk) => vk switch
    {
        Keys.LWin or Keys.RWin => "win",
        Keys.LControlKey or Keys.RControlKey or Keys.ControlKey => "ctrl",
        Keys.LMenu or Keys.RMenu or Keys.Menu => "alt",
        Keys.LShiftKey or Keys.RShiftKey or Keys.ShiftKey => "shift",
        _ => null,
    };

    /// <summary>Name of a non-modifier key as written in the markdown file.</summary>
    public static string KeyName(Keys vk)
    {
        if (vk is >= Keys.A and <= Keys.Z) return vk.ToString();
        if (vk is >= Keys.D0 and <= Keys.D9) return ((char)('0' + (vk - Keys.D0))).ToString();
        if (vk is >= Keys.NumPad0 and <= Keys.NumPad9) return "Num" + (vk - Keys.NumPad0);
        if (vk is >= Keys.F1 and <= Keys.F24) return vk.ToString();

        switch (vk)
        {
            case Keys.PrintScreen: return "PrintScreen";
            case Keys.Space: return "Space";
            case Keys.Tab: return "Tab";
            case Keys.Return: return "Enter";
            case Keys.Escape: return "Esc";
            case Keys.Back: return "Backspace";
            case Keys.Delete: return "Delete";
            case Keys.Insert: return "Insert";
            case Keys.Home: return "Home";
            case Keys.End: return "End";
            case Keys.PageUp: return "PageUp";
            case Keys.PageDown: return "PageDown";
            case Keys.Up: return "Up";
            case Keys.Down: return "Down";
            case Keys.Left: return "Left";
            case Keys.Right: return "Right";
            case Keys.Pause: return "Pause";
            case Keys.Apps: return "Menu";
            case Keys.CapsLock: return "CapsLock";
            case Keys.Multiply: return "Num*";
            case Keys.Add: return "NumPlus"; // "Num+" would clash with the "+" between keys
            case Keys.Subtract: return "Num-";
            case Keys.Divide: return "Num/";
            case Keys.Decimal: return "Num.";
        }

        // Punctuation keys: ask the current keyboard layout which character the key types.
        uint ch = MapVirtualKey((uint)vk, MAPVK_VK_TO_CHAR) & 0x7FFF;
        if (ch > 32) return char.ToUpperInvariant((char)ch).ToString();
        return vk.ToString();
    }

    public void Dispose()
    {
        _timeout.Stop();
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _timeout.Dispose();
    }
}
