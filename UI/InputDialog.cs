namespace ImbotechConsulting.PiHotkeyFinder.UI;

/// <summary>Minimal "enter a value" dialog.</summary>
internal static class InputDialog
{
    public static string? Ask(IWin32Window owner, string title, string prompt, string initial = "")
    {
        using var form = new Form
        {
            AutoScaleDimensions = new SizeF(96F, 96F),
            AutoScaleMode = AutoScaleMode.Dpi,
            Text = title,
            Font = Theme.UiFont,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            ClientSize = new Size(420, 130),
        };
        var label = new Label { Text = prompt, Left = 14, Top = 14, Width = 390, AutoSize = false, Height = 22 };
        var box = new TextBox { Text = initial, Left = 14, Top = 40, Width = 390 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Left = 228, Top = 84, Width = 84, Height = 30 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 320, Top = 84, Width = 84, Height = 30 };
        form.Controls.AddRange(new Control[] { label, box, ok, cancel });
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        form.Shown += (_, _) => { box.Focus(); box.SelectAll(); };

        return form.ShowDialog(owner) == DialogResult.OK && box.Text.Trim().Length > 0 ? box.Text.Trim() : null;
    }
}
