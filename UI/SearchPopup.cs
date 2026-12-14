using ImbotechConsulting.PiHotkeyFinder.Model;
using ImbotechConsulting.PiHotkeyFinder.Native;

namespace ImbotechConsulting.PiHotkeyFinder.UI;

/// <summary>Small borderless search window that pops up from the tray or the global hotkey.</summary>
internal sealed class SearchPopup : Form
{
    private readonly HotkeyStore _store;
    private readonly TextBox _search;
    private readonly Button _record;
    private readonly DataGridView _grid;
    private readonly Label _status;
    private readonly LinkLabel _addLink;
    private readonly KeyRecorder _recorder = new();
    private readonly ContextMenuStrip _fMenu = new() { ShowImageMargin = false };
    private DateTime _hiddenAt = DateTime.MinValue;
    private string _lastSearch = "";

    /// <summary>Asks the tray app to open the editor; the argument is a combination to add, or null.</summary>
    public event Action<string?>? EditRequested;

    public SearchPopup(HotkeyStore store)
    {
        _store = store;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = AppInfo.Name;
        Icon = Theme.WindowIcon;
        Font = Theme.UiFont;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        BackColor = Color.White;
        Size = new Size(720, 520);
        Padding = new Padding(1);

        // --- header: search box + record button
        _search = new TextBox
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 13f),
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Keys (ctrl+shift+c, win e) or words (clipboard)…",
        };
        _search.TextChanged += (_, _) => RefreshResults();
        _search.KeyDown += Search_KeyDown;

        _record = new Button
        {
            Dock = DockStyle.Right,
            Width = 150,
            Text = "⌨  Record keys",
            FlatStyle = FlatStyle.System,
        };
        _record.Click += (_, _) => ToggleRecording();

        var header = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(12, 12, 12, 6) };
        header.Controls.Add(_search);
        header.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        header.Controls.Add(_record);

        // --- key buttons: click Win, then Ctrl → "Win+Ctrl"
        var keyBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            Padding = new Padding(10, 2, 12, 6),
            WrapContents = false,
        };
        foreach (var key in new[] { "Win", "Ctrl", "Alt", "Shift" })
            keyBar.Controls.Add(KeyButton(key, () => InsertKey(key), $"Add {key}"));

        // F1–F12: one button that opens a small menu of function keys.
        for (int n = 1; n <= 12; n++)
        {
            var fKey = "F" + n;
            _fMenu.Items.Add(fKey, null, (_, _) => InsertKey(fKey));
        }
        Button? fButton = null;
        fButton = KeyButton("F1–12 ▾", () => _fMenu.Show(fButton!, new Point(0, fButton!.Height)), "Add a function key (F1–F12)");
        keyBar.Controls.Add(fButton);

        keyBar.Controls.Add(KeyButton("+", () => InsertText("+"), "Add a +"));
        keyBar.Controls.Add(new Label { Width = 8, Height = 1 });
        foreach (var (label, key) in new[] { ("PrtSc", "PrintScreen"), ("Space", "Space"), ("Enter", "Enter"), ("Esc", "Esc"), ("Tab", "Tab"), ("Del", "Delete") })
            keyBar.Controls.Add(KeyButton(label, () => InsertKey(key), $"Add {key}"));
        keyBar.Controls.Add(new Label { Width = 8, Height = 1 });
        keyBar.Controls.Add(KeyButton("✕", () => { _search.Clear(); _search.Focus(); }, "Clear the search"));

        // --- results grid
        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(235, 235, 235),
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            EnableHeadersVisualStyles = false,
            StandardTab = true,
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.White;
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 2, 0, 4);
        _grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Keys", HeaderText = "Keys", Width = 270, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "Action", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable });
        var category = new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "Category", Width = 170, SortMode = DataGridViewColumnSortMode.NotSortable };
        category.DefaultCellStyle.ForeColor = Theme.Muted;
        category.DefaultCellStyle.SelectionForeColor = Theme.Muted;
        _grid.Columns.Add(category);
        _grid.CellPainting += Grid_CellPainting;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) CopySelected(); };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { CopySelected(); e.Handled = true; }
        };
        _grid.KeyPress += (_, e) =>
        {
            // Typing while the list has focus goes to the search box.
            if (char.IsControl(e.KeyChar)) return;
            _search.Focus();
            _search.AppendText(e.KeyChar.ToString());
            e.Handled = true;
        };

        // --- footer: status + links
        _status = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        _addLink = new LinkLabel { Dock = DockStyle.Right, Text = "Add this", AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 7, 10, 0), Visible = false };
        _addLink.LinkClicked += (_, _) => RequestEdit(addCurrent: true);
        var editLink = new LinkLabel { Dock = DockStyle.Right, Text = "Edit hotkeys…", AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 7, 0, 0) };
        editLink.LinkClicked += (_, _) => RequestEdit(addCurrent: false);
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(12, 0, 12, 0), BackColor = Color.FromArgb(249, 249, 249) };
        footer.Controls.Add(_status);
        footer.Controls.Add(_addLink);
        footer.Controls.Add(editLink);

        Controls.Add(_grid);
        Controls.Add(keyBar);
        Controls.Add(header);
        Controls.Add(footer);
        ResumeLayout(true);

        _recorder.Recorded += combo =>
        {
            ResetRecordButton();
            _search.Text = combo;
            _search.SelectAll();
            _search.Focus();
        };
        _recorder.Cancelled += ResetRecordButton;
        _store.Changed += () => { if (Visible) RefreshResults(); };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int CS_DROPSHADOW = 0x20000;
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    // ------------------------------------------------------------- showing

    /// <summary>Shows the popup above the tray (fromTray) or centred near the top of the current screen.</summary>
    public void ShowPopup(bool fromTray)
    {
        // A click on the tray icon first deactivates (hides) the popup; don't reopen it right away.
        if (fromTray && (DateTime.Now - _hiddenAt).TotalMilliseconds < 300) return;

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (!Visible) Location = new Point(-32000, -32000);
        Show();
        int margin = LogicalToDeviceUnits(12);
        Location = fromTray
            ? new Point(area.Right - Width - margin, area.Bottom - Height - margin)
            : new Point(area.Left + (area.Width - Width) / 2, area.Top + area.Height / 5);

        Activate();
        NativeMethods.SetForegroundWindow(Handle);
        RefreshResults();
        _search.Focus();
        _search.SelectAll();
    }

    public void HidePopup()
    {
        if (_recorder.IsRecording) _recorder.Cancel();
        _hiddenAt = DateTime.Now;
        Hide();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (Visible && !_fMenu.Visible) HidePopup();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            HidePopup();
        }
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                if (_recorder.IsRecording) _recorder.Cancel();
                else if (_search.TextLength > 0) _search.Clear();
                else HidePopup();
                return true;
            case Keys.Control | Keys.E:
                RequestEdit(addCurrent: false);
                return true;
            case Keys.Control | Keys.R:
                ToggleRecording();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ------------------------------------------------------------- searching

    /// <summary>A few secret search words that turn up a joke "hotkey" at the top of the list.</summary>
    private static SearchItem? SearchEgg(string query, bool nothingFound)
    {
        var q = query.Trim().ToLowerInvariant();
        (string Keys, string Action)? egg = q switch
        {
            "π" or "pi" or "3.14" or "3,14" or "3.1415" => ("Ctrl+Alt+π", "Bakes a fresh pie. Sadly only in theory."),
            "konami" or "cheat" or "cheat code" => ("Up+Up+Down+Down+Left+Right+Left+Right+B+A", "30 extra lives. Sometimes the About box is listening…"),
            "42" => ("Ctrl+Alt+42", "Answers the ultimate question of life, the universe and keyboard shortcuts."),
            "any key" or "anykey" => ("Any", "Press any key to continue. Any of them. Really."),
            "coffee" or "kaffee" => ("Ctrl+Alt+☕", "Brews coffee. Works best if you get up and press the real button."),
            _ => null,
        };

        // Ctrl+Alt+Del: only when it is not in the user's own list
        if (egg == null && nothingFound && HotkeySearch.TryParseComboQuery(q) is { Key: "del" } c
            && c.Mods.SetEquals(new[] { "ctrl", "alt" }))
            egg = ("Ctrl+Alt+Delete", "Not in your list – but everybody knows this one.");

        if (egg is not { } e) return null;
        return new SearchItem
        {
            Keys = e.Keys, Action = e.Action, Category = "Easter egg",
            Combos = KeyCombo.ParseAll(e.Keys), Order = -1,
        };
    }

    private void RefreshResults()
    {
        var query = _search.Text;
        var results = HotkeySearch.Search(_store.Index, query);
        if (SearchEgg(query, results.Count == 0) is { } egg)
            results.Insert(0, new SearchResult(egg, 1)); // low score: does not count as "found"

        _grid.SuspendLayout();
        _grid.Rows.Clear();
        _grid.RowTemplate.Height = LogicalToDeviceUnits(34);
        foreach (var r in results)
        {
            int i = _grid.Rows.Add(r.Item.Keys, r.Item.Action, r.Item.Category);
            _grid.Rows[i].Tag = r.Item;
        }
        _grid.ResumeLayout();
        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
            _grid.CurrentCell = _grid.Rows[0].Cells[0];
        }

        var combo = HotkeySearch.TryParseComboQuery(query);
        bool exact = results.Count > 0 && results[0].Score >= 100;
        _addLink.Visible = combo?.Key != null && !exact;
        _addLink.Text = combo != null ? $"Add {combo}…" : "Add…";

        if (query.Trim().Length == 0)
            _status.Text = $"{results.Count} hotkeys  ·  Enter copies keys  ·  Ctrl+R record  ·  Ctrl+E edit";
        else if (results.Count == 0)
            _status.Text = combo != null ? $"{combo} is not in your list." : $"Nothing found for \"{query.Trim()}\".";
        else
            _status.Text = $"{results.Count} match{(results.Count == 1 ? "" : "es")}  ·  Enter copies keys";

        _lastSearch = query;
    }

    private void Search_KeyDown(object? sender, KeyEventArgs e)
    {
        int count = _grid.Rows.Count;
        if (count == 0) return;
        int current = _grid.CurrentCell?.RowIndex ?? 0;
        int target = e.KeyCode switch
        {
            Keys.Down => Math.Min(count - 1, current + 1),
            Keys.Up => Math.Max(0, current - 1),
            Keys.PageDown => Math.Min(count - 1, current + 8),
            Keys.PageUp => Math.Max(0, current - 8),
            _ => -1,
        };
        if (target >= 0)
        {
            _grid.CurrentCell = _grid.Rows[target].Cells[0];
            _grid.Rows[target].Selected = true;
            e.Handled = e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            CopySelected();
            e.Handled = e.SuppressKeyPress = true;
        }
    }

    private void CopySelected()
    {
        if (_grid.CurrentRow?.Tag is not SearchItem item) return;
        try
        {
            Clipboard.SetText(item.Keys);
            _status.Text = $"Copied \"{item.Keys}\" to the clipboard.";
        }
        catch (Exception ex)
        {
            _status.Text = "Could not copy: " + ex.Message;
        }
    }

    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0 || e.Graphics == null) return;
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        e.PaintBackground(e.CellBounds, selected);
        Theme.DrawKeys(e.Graphics, e.CellBounds, e.FormattedValue?.ToString() ?? "", _grid.Font, DeviceDpi / 96f);
        e.Handled = true;
    }

    // ------------------------------------------------------------- key buttons

    private static Button KeyButton(string text, Action onClick, string tooltip)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(30, 28),
            Padding = new Padding(0),
            Margin = new Padding(2, 0, 2, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.KeyFill,
            TabStop = false,
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = Theme.KeyBorder;
        b.FlatAppearance.MouseOverBackColor = Theme.Selection;
        b.FlatAppearance.MouseDownBackColor = Color.FromArgb(180, 210, 240);
        b.Click += (_, _) => onClick();
        new ToolTip().SetToolTip(b, tooltip);
        return b;
    }

    /// <summary>
    /// Adds a key to the combination in the search box: "" → "Win", "Win" → "Win+Ctrl", "Win+" → "Win+Ctrl".
    /// Plain words (not a combination) are replaced; a key already in the combination is not added twice.
    /// </summary>
    private void InsertKey(string key)
    {
        var text = _search.Text.Trim();
        bool isCombo = text.Contains('+') || HotkeySearch.TryParseComboQuery(text) != null;

        if (text.Length == 0 || !isCombo) text = key;
        else
        {
            var tokens = text.Split('+');
            var existing = tokens.Select(KeyCombo.Normalize);
            var last = KeyCombo.Normalize(tokens[^1]);
            if (existing.Contains(KeyCombo.Normalize(key)))
            {
                // already there: nothing to add
            }
            else if (!KeyCombo.IsModifier(KeyCombo.Normalize(key)) && last.Length > 0 && !KeyCombo.IsModifier(last))
                text = string.Join("+", tokens[..^1].Append(key)); // swap the last key: Win+F5 → Win+F6
            else if (KeyCombo.IsModifier(KeyCombo.Normalize(key)) && last.Length > 0 && !KeyCombo.IsModifier(last))
                text = string.Join("+", tokens[..^1].Append(key).Append(tokens[^1])); // modifier goes before the key: F11 → Win+F11
            else
                text = text.EndsWith('+') ? text + key : text + "+" + key;
        }
        SetSearch(text);
    }

    private void InsertText(string s)
    {
        var text = _search.Text.TrimEnd();
        if (s == "+" && text.EndsWith('+') && !text.EndsWith("++")) { SetSearch(text); return; }
        SetSearch(text + s);
    }

    private void SetSearch(string text)
    {
        _search.Text = text;
        _search.Focus();
        _search.SelectionStart = _search.TextLength;
        _search.SelectionLength = 0;
    }

    // ------------------------------------------------------------- recording / editing

    private void ToggleRecording()
    {
        if (_recorder.IsRecording)
        {
            _recorder.Cancel();
            return;
        }
        _record.Text = "Press keys…";
        _status.Text = "Press the key combination you want to look up (Esc cancels).";
        _recorder.Start();
    }

    private void ResetRecordButton()
    {
        _record.Text = "⌨  Record keys";
        if (!_recorder.IsRecording && _status.Text.StartsWith("Press the key")) RefreshResults();
    }

    private void RequestEdit(bool addCurrent)
    {
        string? keys = null;
        if (addCurrent && HotkeySearch.TryParseComboQuery(_lastSearch) is { Key: not null } combo)
            keys = combo.ToString();
        HidePopup();
        EditRequested?.Invoke(keys);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _recorder.Dispose();
            _fMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
