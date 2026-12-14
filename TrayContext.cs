using System.Diagnostics;
using ImbotechConsulting.PiHotkeyFinder.Native;
using ImbotechConsulting.PiHotkeyFinder.UI;

namespace ImbotechConsulting.PiHotkeyFinder;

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
        menu.Items.Add("Scan PC for taken hotkeys…", null, (_, _) => OpenScanner());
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
        menu.Items.Add("Check for updates…", null, async (_, _) => await CheckForUpdates(manual: true));
        menu.Items.Add($"About {AppInfo.Name}…", null, (_, _) => ShowAbout());
#if DEBUG
        // debug builds only: open the About box with a chosen easter egg (π Day works on any date here)
        var eggs = new ToolStripMenuItem("Easter eggs (debug)");
        foreach (var egg in Enum.GetValues<AboutDialog.Egg>())
        {
            var e = egg;
            eggs.DropDownItems.Add(e.ToString(), null, (_, _) => ShowAbout(e));
        }
        menu.Items.Add(eggs);
#endif
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon
        {
            Icon = Theme.AppIcon,
            Text = AppInfo.Name,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (_popup.Visible) _popup.HidePopup();
            else _popup.ShowPopup(fromTray: true);
        };
        _tray.BalloonTipClicked += async (_, _) =>
        {
            if (_offeredUpdate is not { } release) return;
            _offeredUpdate = null;
            await OfferInstall(release);
        };

        // Look for a new version shortly after start, quietly (no message when offline or up to date).
        var startupCheck = new System.Windows.Forms.Timer { Interval = 10_000 };
        startupCheck.Tick += async (_, _) =>
        {
            startupCheck.Stop();
            startupCheck.Dispose();
            await CheckForUpdates(manual: false);
        };
        startupCheck.Start();

        _store.Error += message => Balloon("Could not reload the hotkeys file", message, ToolTipIcon.Warning);

        _hotkey.Pressed += () => _popup.ShowPopup(fromTray: false);
        if (_hotkey.Register(_settings.Hotkey))
        {
            _searchItem.ShortcutKeyDisplayString = _settings.Hotkey;
            _tray.Text = $"{AppInfo.Name} ({_settings.Hotkey})";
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
                MessageBox.Show($"Could not open {path}:\n\n{ex.Message}", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void ChooseFile()
    {
        if (_editor != null)
        {
            MessageBox.Show("Close the editor before switching files.", AppInfo.Name);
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

    /// <param name="update">The release a click on this notification installs, if any.</param>
    private void Balloon(string title, string text, ToolTipIcon icon, Updater.Release? update = null)
    {
        _offeredUpdate = update;
        _tray.ShowBalloonTip(5000, title, text, icon);
    }

    // ---------------------------------------------------------------- scanner

    private ScanForm? _scanner;

    private void OpenScanner()
    {
        if (_store.Path.Length == 0)
        {
            ChooseFile();
            if (_store.Path.Length == 0) return;
        }
        if (_scanner == null || _scanner.IsDisposed)
        {
            _scanner = new ScanForm(_store, _settings.Hotkey, () => _editor?.HasUnsavedChanges == true);
            _scanner.FormClosed += (_, _) => { _scanner?.Dispose(); _scanner = null; };
            _scanner.Show();
        }
        if (_scanner.WindowState == FormWindowState.Minimized) _scanner.WindowState = FormWindowState.Normal;
        _scanner.Activate();
        NativeMethods.SetForegroundWindow(_scanner.Handle);
    }

    // ---------------------------------------------------------------- about

    private AboutDialog? _about;

    /// <param name="egg">Which easter egg to show; null = the normal choice (π Day on March 14, else random).</param>
    private void ShowAbout(AboutDialog.Egg? egg = null)
    {
        if (_about != null)
        {
            _about.Activate();
            return;
        }
        _popup.HidePopup();
        using var dialog = new AboutDialog(_store.Index, egg);
        _about = dialog;
        try { dialog.ShowDialog(); }
        finally { _about = null; }
    }

    // ---------------------------------------------------------------- updates

    private Updater.Release? _offeredUpdate;
    private bool _checking;

    /// <param name="manual">true = from the menu: ignore the skipped version and report every outcome.</param>
    private async Task CheckForUpdates(bool manual)
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var release = await Updater.CheckAsync();
            if (release == null)
            {
                if (manual)
                    MessageBox.Show($"You are using the latest version ({Updater.Current.ToString(3)}).", AppInfo.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (manual) await OfferInstall(release);
            else if (release.Tag != _settings.SkippedVersion)
                Balloon($"{AppInfo.Name} {release.Version.ToString(3)} is available", "Click here to install it.", ToolTipIcon.Info, release);
        }
        catch (Exception ex)
        {
            if (manual)
                MessageBox.Show($"Could not check for updates:\n{ex.Message}", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            // automatic check at startup: stay silent (offline etc.)
        }
        finally
        {
            _checking = false;
        }
    }

    private async Task OfferInstall(Updater.Release release)
    {
        var answer = MessageBox.Show(
            $"Version {release.Version.ToString(3)} is available (you have {Updater.Current.ToString(3)}).\n" +
            $"Download and install it now? {AppInfo.Name} will restart.",
            AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            _settings.SkippedVersion = release.Tag; // not offered again automatically
            _settings.Save();
            return;
        }

        if (_editor != null)
        {
            _editor.Close(); // asks about unsaved changes
            if (_editor != null) return; // the user kept the editor open
        }

        try
        {
            await Updater.InstallAsync(release);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not update:\n{ex.Message}", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings.SkippedVersion = "";
        _settings.Save();
        _tray.Visible = false;
        _tray.Dispose();
        _hotkey.Dispose(); // the new exe registers the hotkey again
        Environment.Exit(0);
    }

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
