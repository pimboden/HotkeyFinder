using System.Text.RegularExpressions;

namespace ImbotechConsulting.PiHotkeyFinder.Model;

/// <summary>A searchable row: a table entry, or a combination listed in a text-only section.</summary>
public sealed class SearchItem
{
    public required string Keys { get; init; }
    public required string Action { get; init; }
    public required string Category { get; init; }
    public required List<KeyCombo> Combos { get; init; }
    public int Order { get; init; }
}

public sealed record SearchResult(SearchItem Item, int Score);

public static class HotkeySearch
{
    public static List<SearchItem> BuildIndex(HotkeyDocument doc)
    {
        var items = new List<SearchItem>();
        foreach (var section in doc.Sections)
        {
            if (section.Entries != null)
            {
                foreach (var e in section.Entries)
                    items.Add(new SearchItem
                    {
                        Keys = e.Keys, Action = e.Action, Category = section.Title,
                        Combos = KeyCombo.ParseAll(e.Keys), Order = items.Count,
                    });
            }
            else
            {
                // Text-only sections (e.g. "Unidentified") often list combinations separated by commas.
                var text = string.Join(" ", section.Before).Trim().TrimEnd('.');
                foreach (var piece in text.Split(','))
                {
                    var p = piece.Trim();
                    if (p.Length == 0 || p.Length > 40) continue;
                    var combo = KeyCombo.Parse(p);
                    if (combo.Mods.Count == 0 || combo.Key == null || !KeyCombo.IsKeyName(combo.Key)) continue;
                    items.Add(new SearchItem
                    {
                        Keys = p, Action = $"(listed under \"{section.Title}\")", Category = section.Title,
                        Combos = new List<KeyCombo> { combo }, Order = items.Count,
                    });
                }
            }
        }
        return items;
    }

    /// <summary>
    /// Finds items by key combination ("ctrl+shift+c", "win e", a recorded combo)
    /// and/or by words in the action or category. Best matches first.
    /// </summary>
    public static List<SearchResult> Search(IEnumerable<SearchItem> items, string query)
    {
        query = query.Trim();
        if (query.Length == 0)
            return items.Select(i => new SearchResult(i, 0)).ToList();

        var comboQuery = TryParseComboQuery(query);
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var phrase = query.ToLowerInvariant();

        var results = new List<SearchResult>();
        foreach (var item in items)
        {
            int score = 0;

            if (comboQuery != null)
            {
                foreach (var c in item.Combos)
                {
                    if (c.Mods.SetEquals(comboQuery.Mods) && c.KeyMatches(comboQuery.Key))
                        score = Math.Max(score, 100);
                    else if (comboQuery.Mods.IsSubsetOf(c.Mods) && (comboQuery.Key == null || c.KeyMatches(comboQuery.Key)))
                        score = Math.Max(score, 70 - 5 * (c.Mods.Count - comboQuery.Mods.Count));
                }
            }

            var main = (item.Keys + " " + item.Action).ToLowerInvariant();
            var all = main + " " + item.Category.ToLowerInvariant();
            // For combo-like queries ("win shift s") single letters would match almost everything,
            // so only the whole phrase counts as text there.
            bool textHit = comboQuery == null ? words.All(main.Contains) : main.Contains(phrase);
            if (textHit)
            {
                int s = 40;
                var action = item.Action.ToLowerInvariant();
                if (action.Contains(phrase)) s += 5;
                if (action.StartsWith(phrase) || Regex.IsMatch(action, @"\b" + Regex.Escape(phrase))) s += 5;
                score = Math.Max(score, s);
            }
            else if (comboQuery == null && words.All(all.Contains))
                score = Math.Max(score, 15);

            if (score > 0) results.Add(new SearchResult(item, score));
        }

        return results.OrderByDescending(r => r.Score).ThenBy(r => r.Item.Order).ToList();
    }

    /// <summary>
    /// Treats the query as a key combination when it contains '+' or every word is a key name
    /// ("win shift s", "ctrl c", "f11"). Returns null for plain text like "screenshot".
    /// </summary>
    public static KeyCombo? TryParseComboQuery(string query)
    {
        if (query.Contains('+'))
        {
            var c = KeyCombo.Parse(query);
            return c.Key == null || KeyCombo.IsKeyName(c.Key) ? c : null;
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(KeyCombo.Normalize).ToList();
        if (tokens.Count == 0 || !tokens.All(KeyCombo.IsKeyName)) return null;
        if (tokens.Count(t => !KeyCombo.IsModifier(t)) > 1) return null;
        return KeyCombo.Parse(string.Join("+", tokens));
    }
}
