using System.Text;
using System.Text.RegularExpressions;

namespace ImbotechConsulting.PiHotkeyFinder.Model;

/// <summary>One row of a hotkey table: the keys and what they do.</summary>
public sealed class HotkeyEntry
{
    public string Keys { get; set; } = "";
    public string Action { get; set; } = "";

    public HotkeyEntry Clone() => new() { Keys = Keys, Action = Action };
}

/// <summary>
/// A "## Heading" block of the markdown file. A section either holds a table
/// (Entries != null) or only free text (Entries == null), such as "Unidentified".
/// Text around the table is kept verbatim so saving does not lose anything.
/// </summary>
public sealed class HotkeySection
{
    public string Title { get; set; } = "";

    /// <summary>Raw lines between the heading and the table (or all lines of a text-only section).</summary>
    public List<string> Before { get; set; } = new();

    /// <summary>Table rows, or null when the section has no table.</summary>
    public List<HotkeyEntry>? Entries { get; set; }

    /// <summary>Table header cells, e.g. "Keys" and "Action".</summary>
    public string[] Header { get; set; } = { "Keys", "Action" };

    /// <summary>Raw lines after the table.</summary>
    public List<string> After { get; set; } = new();

    public bool IsTextOnly => Entries == null;

    /// <summary>The free text of a text-only section, without leading/trailing blank lines.</summary>
    public string Text
    {
        get => string.Join(Environment.NewLine, Before).Trim('\r', '\n');
        set
        {
            Before = new List<string> { "" };
            Before.AddRange(value.Replace("\r\n", "\n").Trim('\n').Split('\n'));
            Before.Add("");
        }
    }

    public static HotkeySection NewTable(string title) => new()
    {
        Title = title,
        Before = new List<string> { "" },
        Entries = new List<HotkeyEntry>(),
        After = new List<string> { "" },
    };

    public HotkeySection Clone() => new()
    {
        Title = Title,
        Before = new List<string>(Before),
        Entries = Entries?.Select(e => e.Clone()).ToList(),
        Header = (string[])Header.Clone(),
        After = new List<string>(After),
    };
}

/// <summary>The whole hotkeys markdown file: a preamble plus "## " sections with tables.</summary>
public sealed class HotkeyDocument
{
    public List<string> Preamble { get; set; } = new();
    public List<HotkeySection> Sections { get; set; } = new();
    public string NewLine { get; set; } = "\n";

    public IEnumerable<HotkeySection> TableSections => Sections.Where(s => !s.IsTextOnly);

    public HotkeyDocument Clone() => new()
    {
        Preamble = new List<string>(Preamble),
        Sections = Sections.Select(s => s.Clone()).ToList(),
        NewLine = NewLine,
    };

    /// <summary>Index where a new table section goes: after the last table, before trailing text-only sections.</summary>
    public int InsertIndexForNewSection()
    {
        int i = Sections.Count;
        while (i > 0 && Sections[i - 1].IsTextOnly) i--;
        return i == 0 ? Sections.Count : i;
    }

    // ---------------------------------------------------------------- parsing

    public static HotkeyDocument Load(string path) => Parse(File.ReadAllText(path, Encoding.UTF8));

    public static HotkeyDocument Parse(string markdown)
    {
        var doc = new HotkeyDocument { NewLine = markdown.Contains("\r\n") ? "\r\n" : "\n" };
        var lines = markdown.Replace("\r\n", "\n").Split('\n');

        HotkeySection? current = null;
        var body = new List<string>();

        void Flush()
        {
            if (current == null) doc.Preamble.AddRange(body);
            else { FillSection(current, body); doc.Sections.Add(current); }
            body = new List<string>();
        }

        foreach (var line in lines)
        {
            if (line.StartsWith("## "))
            {
                Flush();
                current = new HotkeySection { Title = line[3..].Trim() };
            }
            else body.Add(line);
        }
        Flush();
        return doc;
    }

    private static void FillSection(HotkeySection section, List<string> lines)
    {
        // A table is a header row, a "| --- |" separator row, then rows starting with '|'.
        int start = -1;
        for (int i = 0; i + 1 < lines.Count; i++)
        {
            if (IsTableLine(lines[i]) && IsSeparatorLine(lines[i + 1])) { start = i; break; }
        }

        if (start < 0)
        {
            section.Before = lines;
            section.Entries = null;
            return;
        }

        int end = start + 2;
        while (end < lines.Count && IsTableLine(lines[end])) end++;

        section.Before = lines.Take(start).ToList();
        section.Header = SplitRow(lines[start]);
        section.Entries = new List<HotkeyEntry>();
        for (int i = start + 2; i < end; i++)
        {
            var cells = SplitRow(lines[i]);
            section.Entries.Add(new HotkeyEntry
            {
                Keys = cells.Length > 0 ? cells[0] : "",
                Action = cells.Length > 1 ? string.Join(" | ", cells.Skip(1)) : "",
            });
        }
        section.After = lines.Skip(end).ToList();
    }

    private static bool IsTableLine(string line) => line.TrimStart().StartsWith('|');

    private static bool IsSeparatorLine(string line) =>
        IsTableLine(line) && Regex.IsMatch(line, @"^\s*\|(\s*:?-{3,}:?\s*\|)+\s*$");

    /// <summary>Splits "| a | b |" into unescaped cells, honouring "\|" inside cells.</summary>
    private static string[] SplitRow(string line)
    {
        var s = line.Trim();
        if (s.StartsWith('|')) s = s[1..];
        if (s.EndsWith('|') && !s.EndsWith("\\|")) s = s[..^1];

        var cells = new List<string>();
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length && char.IsPunctuation(s[i + 1]) || c == '\\' && i + 1 < s.Length && char.IsSymbol(s[i + 1]))
            {
                sb.Append(s[i + 1]);
                i++;
            }
            else if (c == '|')
            {
                cells.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else sb.Append(c);
        }
        cells.Add(sb.ToString().Trim());
        return cells.ToArray();
    }

    // ---------------------------------------------------------------- writing

    public string ToMarkdown()
    {
        var lines = new List<string>(Preamble);
        for (int i = 0; i < Sections.Count; i++)
        {
            var s = Sections[i];

            // Keep a blank line before every heading.
            if (lines.Count > 0 && lines[^1].Length != 0) lines.Add("");

            lines.Add("## " + s.Title);
            lines.AddRange(s.Before);
            if (s.Entries != null)
            {
                if (lines[^1].Length != 0) lines.Add("");
                lines.Add("| " + string.Join(" | ", s.Header.Select(EscapeCell)) + " |");
                lines.Add("|" + string.Concat(s.Header.Select(_ => " --- |")));
                foreach (var e in s.Entries)
                    lines.Add($"| {EscapeCell(e.Keys)} | {EscapeCell(e.Action)} |");

                var after = s.After.Count == 0 ? new List<string> { "" } : s.After;
                lines.AddRange(after);
            }
        }
        return string.Join(NewLine, lines);
    }

    public void Save(string path)
    {
        if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
        File.WriteAllText(path, ToMarkdown(), new UTF8Encoding(false));
    }

    private static string EscapeCell(string text) =>
        text.Replace("\r", "").Replace("\n", " ")
            .Replace("\\", "\\\\").Replace("|", "\\|").Replace("`", "\\`").Trim();
}
