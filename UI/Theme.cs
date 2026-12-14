using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace HotkeyFinder.UI;

internal static class Theme
{
    public static readonly Color Accent = Color.FromArgb(0, 103, 192);
    public static readonly Color Border = Color.FromArgb(200, 200, 200);
    public static readonly Color Muted = Color.FromArgb(110, 110, 110);
    public static readonly Color Selection = Color.FromArgb(204, 228, 247);
    public static readonly Color KeyFill = Color.FromArgb(246, 246, 246);
    public static readonly Color KeyBorder = Color.FromArgb(190, 190, 190);
    public static readonly Color KeyShadow = Color.FromArgb(160, 160, 160);

    public static Font UiFont => new("Segoe UI", 9.75f);

    private static Icon? _icon;

    /// <summary>The app icon, drawn at runtime: a small keyboard on a blue tile.</summary>
    public static Icon AppIcon => _icon ??= CreateIcon();

    private static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundedRect(new RectangleF(1, 4, 30, 24), 5))
            using (var fill = new SolidBrush(Accent))
                g.FillPath(fill, path);

            using var white = new SolidBrush(Color.White);
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 5; col++)
                    g.FillRectangle(white, 5 + col * 5, 8 + row * 5, 3, 3);
            g.FillRectangle(white, 9, 19, 14, 3);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // ------------------------------------------------------------- keycaps

    private enum Part { Key, Plus, Separator, Note }

    /// <summary>Splits "Win+M / Win+Shift+M (PT)" into keys, '+', separators and notes.</summary>
    private static List<(Part kind, string text)> Tokenize(string keys)
    {
        var parts = new List<(Part, string)>();
        var notes = Regex.Matches(keys, @"\(([^)]*)\)").Select(m => m.Groups[1].Value.Trim()).ToList();
        var text = Regex.Replace(keys, @"\s*\([^)]*\)", "").Trim();

        var pieces = Regex.Split(text, @"(\s+/\s+|,\s+)");
        foreach (var piece in pieces)
        {
            if (piece.Trim() is "/" or ",")
            {
                parts.Add((Part.Separator, piece.Trim()));
                continue;
            }
            if (piece.Length == 0) continue;

            var tokens = piece.Split('+').ToList();
            if (piece.EndsWith("++")) { tokens.RemoveRange(tokens.Count - 2, 2); tokens.Add("+"); }
            bool first = true;
            foreach (var t in tokens.Where(t => t.Length > 0))
            {
                if (!first) parts.Add((Part.Plus, "+"));
                parts.Add((Part.Key, t.Trim()));
                first = false;
            }
        }
        foreach (var n in notes) parts.Add((Part.Note, n));
        return parts;
    }

    /// <summary>Draws key combinations as little keycaps inside <paramref name="bounds"/>.</summary>
    public static void DrawKeys(Graphics g, Rectangle bounds, string keys, Font font, float scale)
    {
        var state = g.Save();
        g.SetClip(bounds);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int pad = (int)(5 * scale), gap = (int)(3 * scale);
        int capHeight = Math.Min(bounds.Height - (int)(6 * scale), font.Height + (int)(6 * scale));
        int top = bounds.Y + (bounds.Height - capHeight) / 2;
        int x = bounds.X + (int)(6 * scale);
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

        using var noteFont = new Font(font.FontFamily, font.Size * 0.8f, FontStyle.Bold);

        foreach (var (kind, text) in Tokenize(keys))
        {
            switch (kind)
            {
                case Part.Key:
                {
                    var size = TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
                    var rect = new Rectangle(x, top, size.Width + pad * 2, capHeight);
                    using (var shadow = RoundedRect(new RectangleF(rect.X, rect.Y + 1.5f * scale, rect.Width, rect.Height), 3 * scale))
                    using (var shadowBrush = new SolidBrush(KeyShadow))
                        g.FillPath(shadowBrush, shadow);
                    using (var cap = RoundedRect(rect, 3 * scale))
                    using (var fill = new SolidBrush(KeyFill))
                    using (var pen = new Pen(KeyBorder))
                    {
                        g.FillPath(fill, cap);
                        g.DrawPath(pen, cap);
                    }
                    TextRenderer.DrawText(g, text, font, rect, Color.FromArgb(30, 30, 30),
                        flags | TextFormatFlags.HorizontalCenter);
                    x = rect.Right + gap;
                    break;
                }
                case Part.Plus:
                case Part.Separator:
                {
                    var size = TextRenderer.MeasureText(g, text, font, Size.Empty, flags);
                    var rect = new Rectangle(x, top, size.Width, capHeight);
                    TextRenderer.DrawText(g, text, font, rect, Muted, flags);
                    x = rect.Right + gap + (kind == Part.Separator ? gap : 0);
                    break;
                }
                case Part.Note:
                {
                    var size = TextRenderer.MeasureText(g, text, noteFont, Size.Empty, flags);
                    int h = noteFont.Height + (int)(2 * scale);
                    var rect = new Rectangle(x + gap, bounds.Y + (bounds.Height - h) / 2, size.Width + pad * 2, h);
                    using (var pill = RoundedRect(rect, h / 2f))
                    using (var fill = new SolidBrush(Color.FromArgb(232, 240, 252)))
                        g.FillPath(fill, pill);
                    TextRenderer.DrawText(g, text, noteFont, rect, Accent, flags | TextFormatFlags.HorizontalCenter);
                    x = rect.Right + gap;
                    break;
                }
            }
        }
        g.Restore(state);
    }
}
