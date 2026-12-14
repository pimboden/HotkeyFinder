using ImbotechConsulting.PiHotkeyFinder.Model;
using ImbotechConsulting.PiHotkeyFinder.Native;

namespace ImbotechConsulting.PiHotkeyFinder.UI;

/// <summary>Scans the PC for key combinations that are taken and lets you add the unknown ones to your list.</summary>
internal sealed class ScanForm : Form
{
    private const string SectionTitle = "Unidentified";

    private readonly HotkeyStore _store;
    private readonly string _ownHotkey;
    private readonly Func<bool> _editorHasChanges;
    private readonly DataGridView _grid;
    private readonly CheckBox _onlyMissing;
    private readonly Label _status;
    private readonly Button _add;
    private List<string> _taken = new();

    /// <param name="ownHotkey">This app's own search hotkey, which of course shows up as taken.</param>
    /// <param name="editorHasChanges">True while the editor has unsaved changes (then we must not write the file).</param>
    public ScanForm(HotkeyStore store, string ownHotkey, Func<bool> editorHasChanges)
    {
        _store = store;
        _ownHotkey = ownHotkey;
        _editorHasChanges = editorHasChanges;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"{AppInfo.Name} – Taken hotkeys on this PC";
        Icon = Theme.WindowIcon;
        Font = Theme.UiFont;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(820, 640);
        MinimumSize = new Size(600, 400);
        BackColor = Color.White;

        var intro = new Label
        {
            Dock = DockStyle.Top, Height = 58, ForeColor = Theme.Muted, Padding = new Padding(0, 0, 0, 8),
            Text = "These key combinations are taken on this PC, by Windows or by a program. Windows does not say by which one.\n" +
                   "Shortcuts that a program catches in another way, or that only work inside one app, cannot be found.",
        };

        var rescan = new Button { Text = "Scan again", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 30), Padding = new Padding(6, 0, 6, 0) };
        rescan.Click += (_, _) => RunScan();
        _onlyMissing = new CheckBox { Text = "Only show hotkeys that are not in my list", Checked = true, AutoSize = true, Margin = new Padding(16, 7, 0, 0) };
        _onlyMissing.CheckedChanged += (_, _) => FillGrid();
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 8) };
        toolbar.Controls.Add(rescan);
        toolbar.Controls.Add(_onlyMissing);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            GridColor = Color.FromArgb(235, 235, 235),
            EnableHeadersVisualStyles = false,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        };
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(249, 249, 249);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
        _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(249, 249, 249);
        _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 4, 0, 4);
        _grid.DefaultCellStyle.SelectionBackColor = Theme.Selection;
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Add", HeaderText = "Add", Width = 50 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Keys", HeaderText = "Keys", Width = 300, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Known", HeaderText = "In your list", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
        _grid.CellPainting += Grid_CellPainting;
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, _) => UpdateAddButton();

        // bottom bar
        _add = new Button { Text = $"Add selected to “{SectionTitle}”", Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 0, 8, 0) };
        _add.Click += (_, _) => AddSelected();
        var close = new Button { Text = "Close", Dock = DockStyle.Right, Width = 100, DialogResult = DialogResult.Cancel };
        var all = new LinkLabel { Text = "Select all", AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(0, 8, 12, 0) };
        all.LinkClicked += (_, _) => SetAll(true);
        var none = new LinkLabel { Text = "Select none", AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(0, 8, 12, 0) };
        none.LinkClicked += (_, _) => SetAll(false);
        _status = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(0, 10, 0, 6) };
        bottom.Controls.Add(_status);
        bottom.Controls.Add(none);
        bottom.Controls.Add(all);
        bottom.Controls.Add(_add);
        bottom.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        bottom.Controls.Add(close);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 8) };
        body.Controls.Add(_grid);
        body.Controls.Add(toolbar);
        body.Controls.Add(intro);
        body.Controls.Add(bottom);
        Controls.Add(body);
        CancelButton = close;
        ResumeLayout(true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        RunScan();
    }

    private void RunScan()
    {
        UseWaitCursor = true;
        Cursor = Cursors.WaitCursor;
        _status.Text = "Scanning…";
        _status.Refresh();
        try
        {
            var result = HotkeyScanner.Scan();
            _taken = result.Taken;
            FillGrid();
            _status.Text = $"Tested {result.Tested:N0} combinations in {result.Duration.TotalSeconds:0.0} s: {_taken.Count} are taken, " +
                           $"{_taken.Count(c => Describe(c).Known == null)} of them are not in your list.";
        }
        finally
        {
            UseWaitCursor = false;
            Cursor = Cursors.Default;
        }
    }

    /// <summary>What the user's list says about a combination (null = not in the list).</summary>
    private (string? Known, bool Own) Describe(string combo)
    {
        var c = KeyCombo.Parse(combo);
        var own = KeyCombo.Parse(_ownHotkey);
        if (own.Key != null && c.Mods.SetEquals(own.Mods) && c.Key == own.Key)
            return ($"Opens {AppInfo.Name} (this app)", true);

        var hit = HotkeySearch.Search(_store.Index, combo).FirstOrDefault(r => r.Score >= 100);
        if (hit == null) return (null, false);
        return (hit.Item.Action.StartsWith("(listed", StringComparison.Ordinal)
            ? $"Listed under “{hit.Item.Category}”"
            : $"{hit.Item.Action}  ({hit.Item.Category})", false);
    }

    private void FillGrid()
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        _grid.RowTemplate.Height = LogicalToDeviceUnits(32);
        foreach (var combo in _taken)
        {
            var (known, _) = Describe(combo);
            if (_onlyMissing.Checked && known != null) continue;
            int i = _grid.Rows.Add(false, combo, known ?? "–  not in your list");
            var row = _grid.Rows[i];
            row.Tag = combo;
            if (known != null)
            {
                row.Cells[0].ReadOnly = true;
                row.Cells[0].Value = false;
                row.DefaultCellStyle.ForeColor = Theme.Muted;
            }
        }
        _grid.ResumeLayout();
        UpdateAddButton();
    }

    private IEnumerable<DataGridViewRow> SelectedRows() =>
        _grid.Rows.Cast<DataGridViewRow>().Where(r => r.Cells[0].Value is true && !r.Cells[0].ReadOnly);

    private void SetAll(bool on)
    {
        foreach (DataGridViewRow r in _grid.Rows)
            if (!r.Cells[0].ReadOnly) r.Cells[0].Value = on;
        UpdateAddButton();
    }

    private void UpdateAddButton()
    {
        int n = SelectedRows().Count();
        _add.Enabled = n > 0;
        _add.Text = n > 0 ? $"Add {n} to “{SectionTitle}”" : $"Add selected to “{SectionTitle}”";
    }

    /// <summary>Appends the selected combinations to the "Unidentified" section, as a comma-separated list.</summary>
    private void AddSelected()
    {
        var combos = SelectedRows().Select(r => (string)r.Tag!).ToList();
        if (combos.Count == 0) return;
        if (_editorHasChanges())
        {
            MessageBox.Show(this, "The editor has unsaved changes. Save or close it first, then add these hotkeys.",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var doc = _store.Document.Clone();
        var section = doc.Sections.FirstOrDefault(s => s.IsTextOnly && s.Title.Equals(SectionTitle, StringComparison.OrdinalIgnoreCase));
        if (section == null)
        {
            section = new HotkeySection { Title = SectionTitle, Entries = null };
            doc.Sections.Add(section);
        }
        var existing = section.Text.Trim().TrimEnd('.');
        var added = string.Join(", ", combos);
        section.Text = (existing.Length == 0 ? added : existing + ", " + added) + ".";

        try
        {
            _store.Save(doc);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not save the file:\n\n" + ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        FillGrid();
        _status.Text = $"Added {combos.Count} hotkey{(combos.Count == 1 ? "" : "s")} to “{SectionTitle}”. " +
                       "Once you know what one does, give it a description in the editor.";
    }

    private void Grid_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex != 1 || e.Graphics == null) return;
        bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
        e.PaintBackground(e.CellBounds, selected);
        Theme.DrawKeys(e.Graphics, e.CellBounds, e.FormattedValue?.ToString() ?? "", _grid.Font, DeviceDpi / 96f);
        e.Handled = true;
    }
}
