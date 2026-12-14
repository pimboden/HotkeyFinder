using ImbotechConsulting.PiHotkeyFinder.Model;

namespace ImbotechConsulting.PiHotkeyFinder;

/// <summary>
/// Holds the loaded markdown document and its search index, saves edits,
/// and reloads when the file is changed by another program.
/// </summary>
internal sealed class HotkeyStore : IDisposable
{
    private FileSystemWatcher? _watcher;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 400 };
    private string _lastText = "";

    public string Path { get; private set; } = "";
    public HotkeyDocument Document { get; private set; } = new();
    public List<SearchItem> Index { get; private set; } = new();

    /// <summary>Raised on the UI thread after the document was (re)loaded or saved.</summary>
    public event Action? Changed;
    public event Action<string>? Error;

    public HotkeyStore() => _debounce.Tick += (_, _) => { _debounce.Stop(); ReloadIfChanged(); };

    public void Open(string path)
    {
        Path = System.IO.Path.GetFullPath(path);
        Load();
        Watch();
    }

    public void Load()
    {
        _lastText = File.ReadAllText(Path);
        Apply(HotkeyDocument.Parse(_lastText));
    }

    public void Save(HotkeyDocument doc)
    {
        doc.Save(Path);
        _lastText = File.ReadAllText(Path);
        Apply(doc.Clone());
    }

    private void Apply(HotkeyDocument doc)
    {
        Document = doc;
        Index = HotkeySearch.BuildIndex(doc);
        Changed?.Invoke();
    }

    private void Watch()
    {
        _watcher?.Dispose();
        var dir = System.IO.Path.GetDirectoryName(Path)!;
        _watcher = new FileSystemWatcher(dir, System.IO.Path.GetFileName(Path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        // Events come on a worker thread: restart the UI-thread debounce timer via the sync context.
        var ui = SynchronizationContext.Current;
        void Kick(object? _, FileSystemEventArgs __) => ui?.Post(_ => { _debounce.Stop(); _debounce.Start(); }, null);
        _watcher.Changed += Kick;
        _watcher.Created += Kick;
        _watcher.Renamed += (s, e) => Kick(s, e);
    }

    private void ReloadIfChanged()
    {
        try
        {
            if (!File.Exists(Path)) return;
            var text = File.ReadAllText(Path);
            if (text == _lastText) return; // our own save, or no real change
            _lastText = text;
            Apply(HotkeyDocument.Parse(text));
        }
        catch (IOException)
        {
            _debounce.Start(); // file still being written: try again shortly
        }
        catch (Exception ex)
        {
            Error?.Invoke(ex.Message);
        }
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce.Dispose();
    }
}
