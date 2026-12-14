using System.ComponentModel;
using System.Diagnostics;
using ImbotechConsulting.PiHotkeyFinder.Model;
using ImbotechConsulting.PiHotkeyFinder.Native;

namespace ImbotechConsulting.PiHotkeyFinder.UI;

/// <summary>The bigger window for adding, changing, moving and removing hotkeys and categories.</summary>
internal sealed class EditorForm : Form
{
    private const string DefaultHint = "Double-click a cell or just start typing to edit. Delete removes the selected row. Ctrl+S saves.";

    private readonly HotkeyStore _store;
    private HotkeyDocument _doc;
    private bool _dirty, _loading, _saving;

    private readonly ListBox _categories;
    private readonly Label _title, _hint, _path;
    private readonly DataGridView _grid;
    private readonly TextBox _text;
    private readonly FlowLayoutPanel _rowTools;
    private readonly Button _record, _save, _moveTo;
    private readonly SplitContainer _split;
    private readonly ContextMenuStrip _moveMenu = new();
    private readonly KeyRecorder _recorder = new();
    private BindingList<HotkeyEntry>? _binding;

    private HotkeySection? Current => _categories.SelectedItem as HotkeySection;

    public bool HasUnsavedChanges => _dirty;

    public EditorForm(HotkeyStore store)
    {
        _store = store;
        _doc = store.Document.Clone();

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Icon = Theme.WindowIcon;
        Font = Theme.UiFont;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1080, 700);
        MinimumSize = new Size(780, 480);
        KeyPreview = true;
        BackColor = Color.White;

        // ---------------- left: categories
        _categories = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 30,
        };
        _categories.DrawItem += Categories_DrawItem;
        _categories.SelectedIndexChanged += (_, _) => ShowSection();

        var catTools = Toolbar(DockStyle.Bottom);
        catTools.Controls.Add(MakeButton("New…", AddCategory, "Add a category (a new ## section with a table)"));
        catTools.Controls.Add(MakeButton("Rename…", RenameCategory, "Rename the selected category"));
        catTools.Controls.Add(MakeButton("Delete", DeleteCategory, "Delete the selected category"));
        catTools.Controls.Add(MakeButton("▲", () => MoveCategory(-1), "Move category up"));
        catTools.Controls.Add(MakeButton("▼", () => MoveCategory(+1), "Move category down"));

        var left = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 6, 6) };
        left.Controls.Add(_categories);
        left.Controls.Add(new Label { Text = "Categories", Dock = DockStyle.Top, Height = 30, Font = new Font(Font, FontStyle.Bold) });
        left.Controls.Add(catTools);

        // ---------------- right: entries of the selected category
        _title = new Label { Dock = DockStyle.Top, Height = 34, Font = new Font("Segoe UI Semibold", 13f), AutoEllipsis = true };

        _rowTools = Toolbar(DockStyle.Top);
        _rowTools.Controls.Add(MakeButton("+ Add shortcut", () => AddRow(""), "Add a row (Ctrl+N)"));
        _record = MakeButton("⌨ Record keys", ToggleRecording, "Press a key combination to add it (Ctrl+R). Win-key combos work too.");
        _rowTools.Controls.Add(_record);
        _rowTools.Controls.Add(MakeButton("Delete", DeleteRow, "Delete the selected row (Del)"));
        _rowTools.Controls.Add(MakeButton("▲", () => MoveRow(-1), "Move row up"));
        _rowTools.Controls.Add(MakeButton("▼", () => MoveRow(+1), "Move row down"));
        _moveTo = MakeButton("Move to ▸", ShowMoveMenu, "Move the selected row to another category");
        _rowTools.Controls.Add(_moveTo);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AutoGenerateColumns = false,
            AllowUserToAddRows = true,
            AllowUserToDeleteRows = true,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            GridColor = Color.FromArgb(230, 230, 230),
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles = false,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing,
            RowHeadersWidth = 26,
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 4, 0, 4);
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(249, 249, 249);
        _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
        _grid.RowHeadersDefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
        _grid.RowHeadersDefaultCellStyle.SelectionBackColor = Theme.Selection;
        _grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(HotkeyEntry.Keys), HeaderText = "Keys", Width = 320, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(HotkeyEntry.Action), HeaderText = "Action", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable });
        _grid.CellPainting += Grid_CellPainting;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && e.ColumnIndex >= 0) _grid.BeginEdit(true); };
        _grid.CellValueChanged += (_, e) => { if (!_loading && e.RowIndex >= 0) MarkDirty(); };
        _grid.CellEndEdit += (_, e) =>
        {
            if (e.ColumnIndex == 0 && e.RowIndex >= 0 && e.RowIndex < (_binding?.Count ?? 0))
                ShowConflicts(_binding![e.RowIndex]);
        };
        _grid.DataError += (_, e) => e.ThrowException = false;

        _text = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            Visible = false,
            BorderStyle = BorderStyle.FixedSingle,
        };
        _text.TextChanged += (_, _) =>
        {
            if (_loading || Current is not { IsTextOnly: true } s) return;
            s.Text = _text.Text;
            MarkDirty();
        };

        _hint = new Label { Dock = DockStyle.Bottom, Height = 44, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, Text = DefaultHint };

        var right = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 12, 12, 0) };
        right.Controls.Add(_grid);
        right.Controls.Add(_text);
        right.Controls.Add(_rowTools);
        right.Controls.Add(_title);
        right.Controls.Add(_hint);

        _split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, SplitterWidth = 6 };
        _split.Panel1.Controls.Add(left);
        _split.Panel2.Controls.Add(right);

        // ---------------- bottom bar
        _save = new Button { Text = "Save", Dock = DockStyle.Right, Width = 110, Enabled = false };
        _save.Click += (_, _) => Save();
        var close = new Button { Text = "Close", Dock = DockStyle.Right, Width = 110 };
        close.Click += (_, _) => Close();
        var openFile = new LinkLabel { Text = "Open in text editor", Dock = DockStyle.Right, AutoSize = true, TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 8, 16, 0) };
        openFile.LinkClicked += (_, _) => Process.Start(new ProcessStartInfo(_store.Path) { UseShellExecute = true });
        _path = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(12, 10, 12, 10), BackColor = Color.FromArgb(249, 249, 249) };
        bottom.Controls.Add(_path);
        bottom.Controls.Add(openFile);
        bottom.Controls.Add(_save);
        bottom.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        bottom.Controls.Add(close);

        Controls.Add(_split);
        Controls.Add(bottom);
        AcceptButton = null;
        ResumeLayout(true);

        _recorder.Recorded += OnRecorded;
        _recorder.Cancelled += () => { _record.Text = "⌨ Record keys"; _hint.Text = DefaultHint; };
        _store.Changed += Store_Changed;

        UpdateTitle();
        RefreshCategories(null);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _categories.ItemHeight = Math.Min(255, LogicalToDeviceUnits(30));
        _split.SplitterDistance = LogicalToDeviceUnits(300);
        ShowSection();
    }

    private static FlowLayoutPanel Toolbar(DockStyle dock) => new()
    {
        Dock = dock,
        AutoSize = true,
        WrapContents = true,
        Padding = new Padding(0, 6, 0, 6),
    };

    private Button MakeButton(string text, Action onClick, string tooltip)
    {
        var b = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(34, 30),
            Padding = new Padding(6, 0, 6, 0),
            Margin = new Padding(0, 0, 6, 6),
        };
        b.Click += (_, _) => onClick();
        new ToolTip().SetToolTip(b, tooltip);
        return b;
    }

    // ------------------------------------------------------------ state

    private void MarkDirty()
    {
        if (_loading) return;
        _dirty = true;
        _save.Enabled = true;
        UpdateTitle();
        _categories.Invalidate();
    }

    private void UpdateTitle()
    {
        Text = $"{AppInfo.Name} – Edit hotkeys{(_dirty ? " *" : "")}";
        _path.Text = _store.Path;
    }

    private void Store_Changed()
    {
        if (_saving || IsDisposed) return;
        if (_dirty)
        {
            _hint.Text = "The file was changed by another program. Saving here will overwrite those changes.";
            return;
        }
        var title = Current?.Title;
        _doc = _store.Document.Clone();
        RefreshCategories(_doc.Sections.FirstOrDefault(s => s.Title == title));
        _hint.Text = "Reloaded: the file was changed by another program.";
    }

    // ------------------------------------------------------------ categories

    private void RefreshCategories(HotkeySection? select)
    {
        _categories.BeginUpdate();
        _categories.Items.Clear();
        foreach (var s in _doc.Sections) _categories.Items.Add(s);
        _categories.EndUpdate();
        if (_categories.Items.Count > 0)
            _categories.SelectedItem = select != null && _categories.Items.Contains(select) ? select : _categories.Items[0];
        ShowSection();
    }

    private void Categories_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _categories.Items.Count) return;
        var s = (HotkeySection)_categories.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Theme.Selection : Color.White))
            e.Graphics.FillRectangle(back, e.Bounds);

        int pad = LogicalToDeviceUnits(8);
        var count = s.IsTextOnly ? "text" : s.Entries!.Count.ToString();
        var countSize = TextRenderer.MeasureText(e.Graphics, count, Font);
        var textRect = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, e.Bounds.Width - countSize.Width - pad * 3, e.Bounds.Height);
        var countRect = new Rectangle(e.Bounds.Right - countSize.Width - pad, e.Bounds.Y, countSize.Width, e.Bounds.Height);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics, s.Title, Font, textRect, Color.Black, flags | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, count, Font, countRect, Theme.Muted, flags | TextFormatFlags.Right);
    }

    private void ShowSection()
    {
        if (_recorder.IsRecording) _recorder.Cancel();
        _grid.EndEdit();
        var s = Current;
        _loading = true;
        try
        {
            _binding = null;
            _grid.DataSource = null;
            if (s == null)
            {
                _title.Text = "";
                _grid.Visible = _text.Visible = false;
                _rowTools.Enabled = false;
                return;
            }

            _title.Text = s.Title;
            if (s.IsTextOnly)
            {
                _grid.Visible = false;
                _text.Visible = true;
                _text.Text = s.Text;
                _rowTools.Enabled = false;
                _hint.Text = "This section has no table; its text is saved exactly as written here.";
            }
            else
            {
                _text.Visible = false;
                _grid.Visible = true;
                _rowTools.Enabled = true;
                _grid.RowTemplate.Height = LogicalToDeviceUnits(32);
                _binding = new BindingList<HotkeyEntry>(s.Entries!);
                _binding.ListChanged += (_, e) =>
                {
                    if (e.ListChangedType is ListChangedType.ItemAdded or ListChangedType.ItemDeleted) MarkDirty();
                };
                _grid.DataSource = _binding;
                _hint.Text = DefaultHint;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void AddCategory()
    {
        var name = InputDialog.Ask(this, "New category", "Name of the new category:");
        if (name == null) return;
        var section = HotkeySection.NewTable(name);
        _doc.Sections.Insert(_doc.InsertIndexForNewSection(), section);
        MarkDirty();
        RefreshCategories(section);
    }

    private void RenameCategory()
    {
        if (Current is not { } s) return;
        var name = InputDialog.Ask(this, "Rename category", "New name:", s.Title);
        if (name == null || name == s.Title) return;
        s.Title = name;
        _title.Text = name;
        MarkDirty();
    }

    private void DeleteCategory()
    {
        if (Current is not { } s) return;
        int count = s.Entries?.Count ?? 0;
        var question = count > 0
            ? $"Delete the category \"{s.Title}\" and its {count} shortcut{(count == 1 ? "" : "s")}?"
            : $"Delete the category \"{s.Title}\"?";
        if (MessageBox.Show(this, question, "Delete category", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        int index = _doc.Sections.IndexOf(s);
        _doc.Sections.Remove(s);
        MarkDirty();
        RefreshCategories(_doc.Sections.Count == 0 ? null : _doc.Sections[Math.Min(index, _doc.Sections.Count - 1)]);
    }

    private void MoveCategory(int delta)
    {
        if (Current is not { } s) return;
        int i = _doc.Sections.IndexOf(s), j = i + delta;
        if (j < 0 || j >= _doc.Sections.Count) return;
        _doc.Sections.RemoveAt(i);
        _doc.Sections.Insert(j, s);
        MarkDirty();
        RefreshCategories(s);
    }

    // ------------------------------------------------------------ rows

    private void CommitGrid()
    {
        _grid.EndEdit();
        if (_binding != null && BindingContext != null) BindingContext[_binding].EndCurrentEdit();
    }

    private int CurrentEntryIndex()
    {
        var row = _grid.CurrentRow;
        return row == null || row.IsNewRow || _binding == null || row.Index >= _binding.Count ? -1 : row.Index;
    }

    private void SelectRow(int index, int column = 0, bool edit = false)
    {
        if (index < 0 || index >= _grid.Rows.Count) return;
        _grid.CurrentCell = _grid.Rows[index].Cells[column];
        _grid.Rows[index].Selected = true;
        if (edit)
        {
            _grid.Focus();
            _grid.BeginEdit(true);
        }
    }

    /// <summary>Makes sure a table category is selected (needed to add rows).</summary>
    private bool EnsureTableSection()
    {
        if (Current is { IsTextOnly: false }) return true;
        var first = _doc.Sections.FirstOrDefault(s => !s.IsTextOnly);
        if (first == null)
        {
            first = HotkeySection.NewTable("Hotkeys");
            _doc.Sections.Insert(0, first);
            MarkDirty();
            RefreshCategories(first);
        }
        else _categories.SelectedItem = first;
        return _binding != null;
    }

    private HotkeyEntry? AddRow(string keys)
    {
        if (!EnsureTableSection()) return null;
        CommitGrid();
        var entry = new HotkeyEntry { Keys = keys };
        _binding!.Add(entry);
        SelectRow(_binding.Count - 1, keys.Length == 0 ? 0 : 1, edit: true);
        return entry;
    }

    /// <summary>Called from the search popup: adds a prefilled row and starts editing its action.</summary>
    public void AddShortcut(string keys)
    {
        var entry = AddRow(keys);
        if (entry == null) return;
        var conflicts = ShowConflicts(entry);
        if (!conflicts)
            _hint.Text = $"Added {keys} to \"{Current?.Title}\". Type what it does; use \"Move to ▸\" for another category.";
    }

    private void DeleteRow()
    {
        CommitGrid();
        int i = CurrentEntryIndex();
        if (i < 0) return;
        _binding!.RemoveAt(i);
        SelectRow(Math.Min(i, _binding.Count - 1));
    }

    private void MoveRow(int delta)
    {
        CommitGrid();
        int i = CurrentEntryIndex(), j = i + delta;
        if (i < 0 || j < 0 || j >= _binding!.Count) return;
        var entry = _binding[i];
        _binding.RaiseListChangedEvents = false;
        _binding.RemoveAt(i);
        _binding.Insert(j, entry);
        _binding.RaiseListChangedEvents = true;
        _binding.ResetBindings();
        MarkDirty();
        SelectRow(j);
    }

    private void ShowMoveMenu()
    {
        CommitGrid();
        if (CurrentEntryIndex() < 0 || Current is not { } from) return;
        _moveMenu.Items.Clear();
        foreach (var target in _doc.Sections.Where(s => !s.IsTextOnly && s != from))
        {
            var t = target;
            _moveMenu.Items.Add(t.Title, null, (_, _) => MoveRowTo(t));
        }
        _moveMenu.Show(_moveTo, new Point(0, _moveTo.Height));
    }

    private void MoveRowTo(HotkeySection target)
    {
        int i = CurrentEntryIndex();
        if (i < 0) return;
        var entry = _binding![i];
        _binding.RemoveAt(i);
        target.Entries!.Add(entry);
        MarkDirty();
        _hint.Text = $"Moved \"{entry.Keys}\" to \"{target.Title}\".";
    }

    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 0 || e.Graphics == null) return;
        var text = e.FormattedValue?.ToString() ?? "";
        if (text.Length == 0 || _grid.Rows[e.RowIndex].IsNewRow) return;
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        e.PaintBackground(e.CellBounds, selected);
        Theme.DrawKeys(e.Graphics, e.CellBounds, text, _grid.Font, DeviceDpi / 96f);
        e.Handled = true;
    }

    /// <summary>Warns when the keys of <paramref name="self"/> are already used elsewhere. Returns true if so.</summary>
    private bool ShowConflicts(HotkeyEntry self)
    {
        var combos = KeyCombo.ParseAll(self.Keys).Where(c => c.Key != null).ToList();
        if (combos.Count == 0) return false;

        var hits = new List<string>();
        foreach (var section in _doc.Sections)
        {
            if (section.Entries != null)
            {
                foreach (var other in section.Entries)
                {
                    if (ReferenceEquals(other, self)) continue;
                    if (KeyCombo.ParseAll(other.Keys).Any(o => combos.Any(c => Same(c, o))))
                        hits.Add($"{other.Keys} = {other.Action} ({section.Title})");
                }
            }
            else
            {
                var probe = new HotkeyDocument { Sections = { section } };
                foreach (var item in HotkeySearch.BuildIndex(probe))
                    if (item.Combos.Any(o => combos.Any(c => Same(c, o))))
                        hits.Add($"{item.Keys} is listed under \"{section.Title}\"");
            }
        }

        if (hits.Count == 0) return false;
        _hint.Text = "Already used: " + string.Join("; ", hits.Take(3)) + (hits.Count > 3 ? " …" : "");
        return true;

        static bool Same(KeyCombo a, KeyCombo b) =>
            a.Mods.SetEquals(b.Mods) && (a.KeyMatches(b.Key) || b.KeyMatches(a.Key));
    }

    // ------------------------------------------------------------ recording

    private void ToggleRecording()
    {
        if (_recorder.IsRecording)
        {
            _recorder.Cancel();
            return;
        }
        CommitGrid();
        _record.Text = "Press keys…";
        _hint.Text = "Press the key combination now (Win-key combos work too). Esc cancels.";
        _recorder.Start();
    }

    private void OnRecorded(string combo)
    {
        _record.Text = "⌨ Record keys";
        _hint.Text = DefaultHint;

        // Fill the selected row if its keys are still empty, otherwise add a new row.
        int i = CurrentEntryIndex();
        HotkeyEntry? entry;
        if (i >= 0 && Current is { IsTextOnly: false } && string.IsNullOrWhiteSpace(_binding![i].Keys))
        {
            entry = _binding[i];
            entry.Keys = combo;
            _binding.ResetItem(i);
            MarkDirty();
            SelectRow(i, 1, edit: true);
        }
        else entry = AddRow(combo);

        if (entry != null) ShowConflicts(entry);
    }

    // ------------------------------------------------------------ saving / closing

    private bool Save()
    {
        CommitGrid();
        foreach (var s in _doc.Sections.Where(s => s.Entries != null))
        {
            s.Entries!.RemoveAll(e => string.IsNullOrWhiteSpace(e.Keys) && string.IsNullOrWhiteSpace(e.Action));
            foreach (var e in s.Entries) { e.Keys = e.Keys.Trim(); e.Action = e.Action.Trim(); }
        }

        try
        {
            _saving = true;
            _store.Save(_doc);
            _dirty = false;
            _save.Enabled = false;
            UpdateTitle();
            _binding?.ResetBindings();
            _categories.Invalidate();
            _hint.Text = $"Saved {DateTime.Now:HH:mm:ss}. The previous version is kept as \"{Path.GetFileName(_store.Path)}.bak\".";
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not save the file:\n\n" + ex.Message, "Save failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally
        {
            _saving = false;
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.S: Save(); return true;
            case Keys.Control | Keys.N: AddRow(""); return true;
            case Keys.Control | Keys.R: ToggleRecording(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        CommitGrid();
        if (_dirty && e.CloseReason != CloseReason.WindowsShutDown)
        {
            var answer = MessageBox.Show(this, "Save your changes to the hotkeys file?", AppInfo.Name,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel || (answer == DialogResult.Yes && !Save()))
            {
                e.Cancel = true;
                return;
            }
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _store.Changed -= Store_Changed;
            _recorder.Dispose();
            _moveMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
