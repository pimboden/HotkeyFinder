using System.Diagnostics;
using HotkeyFinder.Native;
using HotkeyFinder.UI;

namespace HotkeyFinder;

/// <summary>The tray icon and everything hanging off it.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly AppSettings _settings;
    private readonly HotkeyStore _store = new();
    private readonly NotifyIcon _tray;
    private readonly SearchPopup _popup;
    private readonly GlobalHotkey _hotkey = new();
    private readonly ToolStripMenuItem _searchItem;
    private EditorForm? _editor;

    public TrayContext(string? pathArgument)
    {
        _settings = AppSettings.Load();
        if (pathArgument != null) _settings.MarkdownPath = pathArgument;

        _popup = new SearchPopup(_store);
        _popup.EditRequested += OpenEditor;
        _ = _popup.Handle; // create the window now so it can be shown instantly later

        var menu = new ContextMenuStrip();
        _searchItem = new ToolStripMenuItem("Search hotkeys", null, (_, _) => _popup.ShowPopup(fromTray: false))
        {
            Font = new Font(menu.Font, FontStyle.Bold),
        };
        menu.Items.Add(_searchItem);
        menu.Items.Add("Edit hotkeys…", null, (_, _) => OpenEditor(null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open file in text editor", null, (_, _) => OpenInTextEditor());
        menu.Items.Add("Choose hotkeys file…", null, (_, _) => ChooseFile());
        menu.Items.Add("Reload", null, (_, _) => LoadFile(_settings.MarkdownPath, showErrors: true));
        menu.Items.Add(new ToolStripSeparator());
        var autostart = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        menu.Opening += (_, _) => autostart.Checked = AppSettings.StartWithWindows;
        autostart.CheckedChanged += (_, _) =>
        {
            if (autostart.Checked != AppSettings.StartWithWindows) AppSettings.StartWithWindows = autostart.Checked;
        };
        menu.Items.Add(autostart);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon
        {
            Icon = Theme.AppIcon,
            Text = "Hotkey Finder",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (_popup.Visible) _popup.HidePopup();
            else _popup.ShowPopup(fromTray: true);
        };

        _store.Error += message => Balloon("Could not reload the hotkeys file", message, ToolTipIcon.Warning);

        _hotkey.Pressed += () => _popup.ShowPopup(fromTray: false);
        if (_hotkey.Register(_settings.Hotkey))
        {
            _searchItem.ShortcutKeyDisplayString = _settings.Hotkey;
            _tray.Text = $"Hotkey Finder ({_settings.Hotkey})";
        }
        else
        {
            Balloon("Hotkey not available",
                $"{_settings.Hotkey} is used by another program. Click the tray icon to search, or change \"Hotkey\" in settings.json.",
                ToolTipIcon.Warning);
        }

        if (!LoadFile(_settings.MarkdownPath, showErrors: false))
        {
            Balloon("Hotkeys file not found", $"{_settings.MarkdownPath}\nRight-click the tray icon → Choose hotkeys file…", ToolTipIcon.Warning);
        }
    }

    private bool LoadFile(string path, bool showErrors)
    {
        try
        {
            _store.Open(path);
            _settings.MarkdownPath = _store.Path;
            _settings.Save();
            return true;
        }
        catch (Exception ex)
        {
            if (showErrors)
                MessageBox.Show($"Could not open {path}:\n\n{ex.Message}", "Hotkey Finder", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void ChooseFile()
    {
        if (_editor != null)
        {
            MessageBox.Show("Close the editor before switching files.", "Hotkey Finder");
            return;
        }
        using var dialog = new OpenFileDialog
        {
            Title = "Choose your hotkeys markdown file",
            Filter = "Markdown (*.md)|*.md|All files (*.*)|*.*",
        };
        if (File.Exists(_settings.MarkdownPath))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(_settings.MarkdownPath);
            dialog.FileName = Path.GetFileName(_settings.MarkdownPath);
        }
        if (dialog.ShowDialog() == DialogResult.OK)
            LoadFile(dialog.FileName, showErrors: true);
    }

    private void OpenInTextEditor()
    {
        if (File.Exists(_store.Path))
            Process.Start(new ProcessStartInfo(_store.Path) { UseShellExecute = true });
    }

    private void OpenEditor(string? keysToAdd)
    {
        if (_store.Path.Length == 0)
        {
            ChooseFile();
            if (_store.Path.Length == 0) return;
        }

        if (_editor == null || _editor.IsDisposed)
        {
            _editor = new EditorForm(_store);
            _editor.FormClosed += (_, _) => { _editor?.Dispose(); _editor = null; };
            _editor.Show();
        }
        if (_editor.WindowState == FormWindowState.Minimized) _editor.WindowState = FormWindowState.Normal;
        _editor.Activate();
        NativeMethods.SetForegroundWindow(_editor.Handle);
        if (keysToAdd != null) _editor.AddShortcut(keysToAdd);
    }

    private void Balloon(string title, string text, ToolTipIcon icon) =>
        _tray.ShowBalloonTip(5000, title, text, icon);

    protected override void ExitThreadCore()
    {
        if (_editor != null)
        {
            _editor.Close();
            if (_editor != null && !_editor.IsDisposed) return; // user cancelled closing (unsaved changes)
        }
        _tray.Visible = false;
        _tray.Dispose();
        _hotkey.Dispose();
        _store.Dispose();
        _popup.Dispose();
        base.ExitThreadCore();
    }
}
