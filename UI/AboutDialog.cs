using System.Diagnostics;
using System.Drawing.Drawing2D;
using ImbotechConsulting.PiHotkeyFinder.Model;

namespace ImbotechConsulting.PiHotkeyFinder.UI;

/// <summary>
/// The About box. Every time it opens, one small keyboard-and-π easter egg is hidden in it,
/// picked at random (on March 14 it is always π Day).
/// </summary>
internal sealed class AboutDialog : Form
{
    internal enum Egg { PiKey, Konami, SpeedRun, LuckyHotkey, PiDay }

    /// <summary>The first 50 decimals of π.</summary>
    private const string PiDecimals = "14159265358979323846264338327950288419716939937510";

    private const int ContentWidth = 540, IconSize = 104;

    private static readonly Keys[] KonamiCode =
        { Keys.Up, Keys.Up, Keys.Down, Keys.Down, Keys.Left, Keys.Right, Keys.Left, Keys.Right, Keys.B, Keys.A };
    private static readonly string[] KonamiLabels = { "↑", "↑", "↓", "↓", "←", "→", "←", "→", "B", "A" };

    private static readonly Color Pink = Color.FromArgb(214, 51, 132);
    private static readonly Color Good = Color.FromArgb(200, 240, 205);

    private readonly IReadOnlyList<SearchItem> _hotkeys;
    private readonly IconView _icon = new() { Size = new Size(IconSize, IconSize + 6), Margin = new Padding(0, 0, 16, 0) };
    private readonly Button _ok = new() { Text = "OK", DialogResult = DialogResult.OK, Size = new Size(90, 30) };
    private readonly List<System.Windows.Forms.Timer> _timers = new();
    private readonly List<IDisposable> _owned = new();
    private readonly Font _mono = new("Consolas", 10.5f);

    /// <summary>Key handlers of the active egg (null = the egg does not listen to the keyboard).</summary>
    private Func<Keys, bool>? _onKey;
    private Func<char, bool>? _onChar;

    /// <param name="hotkeys">The user's hotkeys (for the lucky-hotkey egg).</param>
    /// <param name="egg">Which egg to hide; null = today's choice (π Day on March 14, else random).</param>
    public AboutDialog(IReadOnlyList<SearchItem> hotkeys, Egg? egg = null)
    {
        _hotkeys = hotkeys;
        _owned.Add(_mono);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"About {AppInfo.Name}";
        Icon = Theme.WindowIcon;
        Font = Theme.UiFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = true;
        TopMost = true;
        KeyPreview = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        BackColor = Color.White;

        var page = Column();

        // --- header: icon + name, version, disclaimer, link
        _icon.Image = Theme.AppImage(256);
        if (_icon.Image != null) _owned.Add(_icon.Image);
        var text = Column();
        text.Controls.Add(MakeLabel(AppInfo.Name, ContentWidth - IconSize - 16, Own(new Font(Font.FontFamily, 15f, FontStyle.Bold))));
        text.Controls.Add(MakeLabel($"Version {Updater.Current.ToString(3)}", 400, color: Theme.Muted, bottom: 8));
        text.Controls.Add(MakeLabel(
            $"{AppInfo.Name} is a free hobby project, made just for fun.\n" +
            "It comes without any warranty and without support.\n" +
            "Feel free to use it, but use it at your own risk.", ContentWidth - IconSize - 16, bottom: 8));
        var link = new LinkLabel { Text = AppInfo.Url, AutoSize = true, Margin = Padding.Empty };
        link.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(AppInfo.Url) { UseShellExecute = true }); } catch { }
        };
        text.Controls.Add(link);

        var header = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        header.Controls.Add(_icon);
        header.Controls.Add(text);
        page.Controls.Add(header);

        page.Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, AutoSize = false, Size = new Size(ContentWidth, 2), Margin = new Padding(0, 16, 0, 16) });

        // --- today's egg
        page.Controls.Add((egg ?? Pick()) switch
        {
            Egg.PiKey => PiKeyEgg(),
            Egg.Konami => KonamiEgg(),
            Egg.SpeedRun => SpeedRunEgg(),
            Egg.LuckyHotkey => LuckyHotkeyEgg(),
            _ => PiDayEgg(),
        });

        // --- OK
        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, AutoSize = false, Size = new Size(ContentWidth, 36),
            Margin = new Padding(0, 16, 0, 0),
        };
        buttons.Controls.Add(_ok);
        page.Controls.Add(buttons);

        Controls.Add(page);
        AcceptButton = CancelButton = _ok;
        ResumeLayout(true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate(); // opened from the tray: make sure it is in front
    }

    private static Egg Pick() => DateTime.Today is { Month: 3, Day: 14 }
        ? Egg.PiDay
        : new[] { Egg.PiKey, Egg.Konami, Egg.SpeedRun, Egg.LuckyHotkey }[Random.Shared.Next(4)];

    // ================================================================ the eggs

    /// <summary>The π on the icon is a real key: every press types the next digit of π.</summary>
    private Control PiKeyEgg()
    {
        var p = Column();
        var hint = MakeLabel("Psst… the π key up there is a real key. Press it.", ContentWidth, color: Theme.Muted, bottom: 6);
        var digits = MakeLabel("", ContentWidth, _mono, bottom: 6);
        digits.MinimumSize = new Size(ContentWidth, 44);
        var note = MakeLabel("", ContentWidth);
        note.MinimumSize = new Size(ContentWidth, 40);
        p.Controls.AddRange(new Control[] { hint, digits, note });

        var presses = 0;
        var release = NewTimer(90, (t, _) => { ((System.Windows.Forms.Timer)t!).Stop(); _icon.Pressed = false; });
        _icon.Cursor = Cursors.Hand;
        _icon.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || presses > PiDecimals.Length) return;
            _icon.Pressed = true;
            release.Stop();
            release.Start();

            presses++;
            int decimals = presses - 1;
            digits.Text = presses == 1 ? "3" : Group("3." + PiDecimals[..decimals]);
            hint.Text = presses == 1 ? "Click. Keep going…" : $"{decimals} decimal{(decimals == 1 ? "" : "s")}";
            note.Text = decimals switch
            {
                15 => "3.141592653589793 – that's all the precision NASA's JPL uses to fly spacecraft. You can stop now.",
                25 => "Still pressing? A good key switch is rated for about 50 million presses. Only 49,999,975 to go.",
                40 => "Your mouse is starting to feel left out.",
                50 => "50 decimals. This π key is now officially worn out.",
                _ => note.Text,
            };
            if (decimals == 50) _icon.Cursor = Cursors.Default;
        };
        return p;
    }

    /// <summary>A famous 1980s cheat code, typed with the arrow keys. Reward: a shower of keycaps.</summary>
    private Control KonamiEgg()
    {
        var p = Column();
        p.Controls.Add(MakeLabel("Secret cheat code: press these keys on your keyboard, one after the other.",
            ContentWidth, color: Theme.Muted, bottom: 8));

        var caps = new CapsRow { Size = new Size(ContentWidth, 40), Margin = new Padding(0, 0, 0, 4) };
        var rain = new KeyRain { Size = new Size(ContentWidth, 110), Margin = Padding.Empty };
        var result = MakeLabel("", ContentWidth);
        result.MinimumSize = new Size(ContentWidth, 22);
        p.Controls.AddRange(new Control[] { caps, rain, result });

        // Keys still to press are grey; pressed ones turn green. A wrong key starts over.
        void Show(int typed) => caps.SetCaps(KonamiLabels.Select((label, i) =>
            i < typed ? new Cap(label, Good) : new Cap(label, null, TextColor: Color.FromArgb(150, 150, 150))).ToArray());
        Show(0);

        var pos = 0;
        _onKey = key =>
        {
            bool part = KonamiCode.Contains(key);
            if (pos >= KonamiCode.Length) return part;
            if (key == KonamiCode[pos]) pos++;
            else pos = key == KonamiCode[0] ? 1 : 0;
            Show(pos);
            if (pos == KonamiCode.Length)
            {
                result.Text = "+30 lives! Cheat mode on: all your hotkeys now work twice as fast.*   (*not really)";
                result.ForeColor = Pink;
                rain.Start(_timers);
            }
            return part; // swallow the arrows, so they do not move the focus
        };
        return p;
    }

    /// <summary>Type the digits of π as fast as you can; the clock starts with the first key.</summary>
    private Control SpeedRunEgg()
    {
        var p = Column();
        p.Controls.Add(MakeLabel("π speed run: type the digits of π as fast as you can, starting with 3.\nThe clock starts with your first key.",
            ContentWidth, color: Theme.Muted, bottom: 8));
        var typed = MakeLabel("_", ContentWidth, Own(new Font("Consolas", 14f, FontStyle.Bold)), bottom: 6);
        typed.MinimumSize = new Size(ContentWidth, 56);
        var status = MakeLabel("Time: 0.0 s", ContentWidth);
        status.MinimumSize = new Size(ContentWidth, 44);
        var again = new LinkLabel { Text = "Try again", AutoSize = true, Visible = false, Margin = new Padding(0, 4, 0, 0) };
        p.Controls.AddRange(new Control[] { typed, status, again });

        const string target = "3." + PiDecimals;
        var sofar = "";
        var watch = new Stopwatch();
        var finished = false;
        var clock = NewTimer(100, (_, _) => status.Text = $"Time: {watch.Elapsed.TotalSeconds:0.0} s  ·  {Math.Max(0, sofar.Length - 2)} decimals");

        void Reset()
        {
            sofar = "";
            finished = false;
            watch.Reset();
            clock.Stop();
            typed.Text = "_";
            typed.ForeColor = ForeColor;
            status.Text = "Time: 0.0 s";
            again.Visible = false;
        }

        void Finish(string message)
        {
            finished = true;
            watch.Stop();
            clock.Stop();
            status.Text = message;
            again.Visible = true;
        }

        again.LinkClicked += (_, _) => { Reset(); _ok.Focus(); };

        _onChar = ch =>
        {
            if (finished || !(char.IsDigit(ch) || ch is '.' or ',')) return false;
            if (ch == ',') ch = '.';
            if (sofar.Length == 0) { watch.Start(); clock.Start(); }
            if (sofar == "3" && ch != '.') sofar += "."; // the point is optional

            var expected = target[sofar.Length];
            if (ch != expected)
            {
                int n = Math.Max(0, sofar.Length - 2);
                double secs = watch.Elapsed.TotalSeconds;
                typed.Text = Group(sofar) + "✗";
                typed.ForeColor = Color.Firebrick;
                Finish($"Oops – the next digit was {expected}. {n} decimal{(n == 1 ? "" : "s")} in {secs:0.0} s. {Verdict(n, secs)}");
                return true;
            }

            sofar += ch;
            typed.Text = Group(sofar) + "_";
            if (sofar.Length == target.Length)
            {
                typed.ForeColor = Color.ForestGreen;
                Finish($"All 50 decimals in {watch.Elapsed.TotalSeconds:0.0} s. Flawless! Are you sure you are not a computer?");
            }
            return true;
        };
        return p;

        static string Verdict(int n, double secs) => n switch
        {
            < 3 => "Warm-up round.",
            < 10 => "Not bad at all!",
            < 20 => $"That is {n / Math.Max(secs, 0.1):0.0} digits per second. Impressive!",
            _ => "You could out-type a mathematician.",
        };
    }

    /// <summary>A fortune cookie that picks a "lucky hotkey of the day" from the user's own list.</summary>
    private Control LuckyHotkeyEgg()
    {
        string[] fortunes =
        {
            "A shortcut a day keeps the mouse away.",
            "Today your fingers will find the right keys on the first try.",
            "Beware of Caps Lock. It is not your friend.",
            "The keyboard is mightier than the mouse.",
            "Your clipboard holds more wisdom than you think.",
            "Alt+F4 is not the answer to every problem. Only to some.",
            "Great things come to those who press Ctrl+S.",
        };
        var candidates = _hotkeys.Where(h => !h.Action.StartsWith("(listed", StringComparison.Ordinal)).ToList();
        var today = DateTime.Today;
        var rnd = new Random(today.Year * 10000 + today.Month * 100 + today.Day);

        var p = Column();
        p.Controls.Add(MakeLabel("Your fortune cookie says… your lucky hotkey for today is:", ContentWidth, Own(new Font(Font, FontStyle.Bold)), bottom: 6));
        var keys = new KeysView { Size = new Size(ContentWidth, 40), Margin = new Padding(0, 0, 0, 2) };
        var action = MakeLabel("", ContentWidth, Own(new Font(Font.FontFamily, 11f)));
        var category = MakeLabel("", ContentWidth, color: Theme.Muted, bottom: 10);
        var fortune = MakeLabel("", ContentWidth, Own(new Font(Font, FontStyle.Italic)), bottom: 6);
        var another = new LinkLabel { Text = "Not happy with it? Draw another cookie", AutoSize = true, Margin = Padding.Empty };
        p.Controls.AddRange(new Control[] { keys, action, category, fortune, another });

        var draws = 0;
        void Draw(Random r)
        {
            fortune.Text = $"“{fortunes[r.Next(fortunes.Length)]}”";
            if (candidates.Count == 0)
            {
                action.Text = "Your hotkey list is empty – a perfect day to add one.";
                return;
            }
            var pick = candidates[r.Next(candidates.Count)];
            keys.Combo = pick.Keys;
            action.Text = pick.Action;
            category.Text = pick.Category;
        }

        Draw(rnd);
        another.LinkClicked += (_, _) =>
        {
            draws++;
            Draw(Random.Shared);
            if (draws == 3) another.Text = "Fortune cookies are not supposed to be refilled, you know…";
            if (draws == 6) { another.Text = "That's enough cookies for today."; another.Enabled = false; }
        };
        return p;
    }

    /// <summary>March 14: the keys 3 . 1 4 type themselves, over and over.</summary>
    private Control PiDayEgg()
    {
        var p = Column();
        var caps = new CapsRow { Size = new Size(ContentWidth, 64), CapWidth = 58, Centered = true, BigFont = Own(new Font("Segoe UI", 18f, FontStyle.Bold)) };
        var head = new Label
        {
            Text = "Happy π Day!", AutoSize = false, Size = new Size(ContentWidth, 44), TextAlign = ContentAlignment.MiddleCenter,
            Font = Own(new Font(Font.FontFamily, 20f, FontStyle.Bold)), ForeColor = Pink, Margin = new Padding(0, 8, 0, 0),
        };
        var sub = new Label
        {
            Text = "March 14 – the one day of the year when the π key is the most important key.",
            AutoSize = false, Size = new Size(ContentWidth, 24), TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty,
        };
        p.Controls.AddRange(new Control[] { caps, head, sub });

        string[] labels = { "3", ".", "1", "4" };
        var step = 0;
        void Show() => caps.SetCaps(labels.Select((l, i) =>
            new Cap(l, i < step % 6 ? Color.FromArgb(252, 214, 232) : null, Pressed: i == step % 6 - 1)).ToArray());
        Show();
        NewTimer(380, (_, _) => { step++; Show(); }).Start();
        return p;
    }

    // ================================================================ keyboard for the eggs

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_onKey != null && (keyData & Keys.Modifiers) == 0 && _onKey(keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (_onChar != null && _onChar(e.KeyChar)) e.Handled = true;
        base.OnKeyPress(e);
    }

    // ================================================================ helpers

    private static string Group(string number)
    {
        // "3.14159265358" → "3.14159 26535 8"
        if (number.Length <= 2) return number;
        var dec = number[2..];
        return number[..2] + string.Join(" ", Enumerable.Range(0, (dec.Length + 4) / 5)
            .Select(i => dec.Substring(i * 5, Math.Min(5, dec.Length - i * 5))));
    }

    private static FlowLayoutPanel Column() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty,
    };

    private T Own<T>(T item) where T : IDisposable { _owned.Add(item); return item; }

    private System.Windows.Forms.Timer NewTimer(int ms, EventHandler tick)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += tick;
        _timers.Add(t);
        return t;
    }

    /// <summary>A word-wrapping label at most <paramref name="width"/> wide.</summary>
    private static Label MakeLabel(string text, int width, Font? font = null, Color? color = null, int bottom = 0)
    {
        var l = new Label
        {
            Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(width, 0),
            Margin = new Padding(0, 0, 0, bottom),
        };
        if (font != null) l.Font = font;
        if (color != null) l.ForeColor = color.Value;
        return l;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        foreach (var t in _timers) { t.Stop(); t.Dispose(); }
        base.OnFormClosed(e);
        foreach (var d in _owned) d.Dispose();
    }

    // ================================================================ custom-drawn bits

    private readonly record struct Cap(string Text, Color? Fill, bool Pressed = false, Color? TextColor = null);

    /// <summary>The app icon; it goes down a little while <see cref="Pressed"/>, like a key.</summary>
    private sealed class IconView : Control
    {
        private bool _pressed;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Image? Image { get; set; }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Pressed { get => _pressed; set { _pressed = value; Invalidate(); } }

        public IconView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Image == null) return;
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            int s = Width, inset = _pressed ? s / 40 : 0, drop = _pressed ? Height - s : 0;
            g.DrawImage(Image, new Rectangle(inset, inset + drop, s - 2 * inset, s - 2 * inset));
        }
    }

    /// <summary>A row of keycaps.</summary>
    private sealed class CapsRow : Control
    {
        private Cap[] _caps = Array.Empty<Cap>();
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int CapWidth { get; set; } = 40;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Centered { get; set; }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Font? BigFont { get; set; }

        public CapsRow()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public void SetCaps(Cap[] caps)
        {
            _caps = caps;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float scale = DeviceDpi / 96f;
            int w = (int)(CapWidth * scale), gap = (int)(6 * scale);
            int total = _caps.Length * w + Math.Max(0, _caps.Length - 1) * gap;
            int x = Centered ? (Width - total) / 2 : 0;
            foreach (var cap in _caps)
            {
                Theme.DrawCap(e.Graphics, new Rectangle(x, 2, w, Height - 4), cap.Text, BigFont ?? Font, scale, cap.Fill, cap.TextColor, cap.Pressed);
                x += w + gap;
            }
        }
    }

    /// <summary>Shows one key combination as keycaps.</summary>
    private sealed class KeysView : Control
    {
        private string _keys = "";

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public string Combo { get => _keys; set { _keys = value; Invalidate(); } }

        public KeysView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var bounds = new Rectangle(-(int)(6 * DeviceDpi / 96f), 0, Width, Height);
            Theme.DrawKeys(e.Graphics, bounds, _keys, Font, DeviceDpi / 96f);
        }
    }

    /// <summary>Keycaps that fall from the top, bounce and come to rest.</summary>
    private sealed class KeyRain : Control
    {
        private sealed class Drop
        {
            public float X, Y, Vy;
            public required string Text;
            public required Color Fill;
        }

        private static readonly string[] Labels = { "π", "Win", "Ctrl", "Alt", "↑", "↓", "←", "→", "B", "A", "3", "1", "4", "Esc", "F1", "Tab" };
        private static readonly Color[] Fills =
        {
            Color.FromArgb(252, 214, 232), Color.FromArgb(255, 236, 179), Color.FromArgb(200, 240, 205),
            Color.FromArgb(204, 228, 247), Theme.KeyFill,
        };

        private readonly List<Drop> _drops = new();
        private System.Windows.Forms.Timer? _timer;
        private long _started;

        public KeyRain()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public void Start(List<System.Windows.Forms.Timer> owner)
        {
            var rnd = new Random();
            float scale = DeviceDpi / 96f;
            _drops.Clear();
            for (int i = 0; i < 26; i++)
                _drops.Add(new Drop
                {
                    X = rnd.Next(0, Math.Max(1, Width - (int)(46 * scale))),
                    Y = -rnd.Next(30, 400) * scale,
                    Vy = 0,
                    Text = Labels[rnd.Next(Labels.Length)],
                    Fill = Fills[rnd.Next(Fills.Length)],
                });
            _started = Environment.TickCount64;
            if (_timer == null)
            {
                _timer = new System.Windows.Forms.Timer { Interval = 16 };
                _timer.Tick += (_, _) => Step();
                owner.Add(_timer);
            }
            _timer.Start();
        }

        private void Step()
        {
            float scale = DeviceDpi / 96f, floor = Height - 30 * scale;
            foreach (var d in _drops)
            {
                d.Vy += 0.6f * scale;
                d.Y += d.Vy;
                if (d.Y > floor)
                {
                    d.Y = floor;
                    d.Vy = Math.Abs(d.Vy) > 2 * scale ? -d.Vy * 0.45f : 0; // bounce, then rest
                }
            }
            if (Environment.TickCount64 - _started > 5000) _timer?.Stop();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float scale = DeviceDpi / 96f;
            int w = (int)(42 * scale), h = (int)(28 * scale);
            foreach (var d in _drops.OrderBy(d => d.Y))
                Theme.DrawCap(e.Graphics, new Rectangle((int)d.X, (int)d.Y, w, h), d.Text, Font, scale, d.Fill);
        }
    }
}
