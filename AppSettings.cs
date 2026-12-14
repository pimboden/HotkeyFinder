using System.Text.Json;
using Microsoft.Win32;

namespace ImbotechConsulting.PiHotkeyFinder;

/// <summary>Settings stored in %APPDATA%\PiHotkeyFinder\settings.json.</summary>
internal sealed class AppSettings
{
    public string MarkdownPath { get; set; } = @"C:\_Projects\Hotkeys\Laptop hotkeys.md";

    /// <summary>Global hotkey that opens the search popup.</summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+K";

    /// <summary>Release tag the user declined; not offered again automatically (only via "Check for updates").</summary>
    public string SkippedVersion { get; set; } = "";

    private static string AppData => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string Folder => Path.Combine(AppData, "PiHotkeyFinder");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static string OldFilePath => Path.Combine(AppData, "HotkeyFinder", "settings.json"); // before the rename
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            var path = File.Exists(FilePath) ? FilePath : OldFilePath;
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
        }
        catch { /* fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    // ----------------------------------------------------------- autostart

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "PiHotkeyFinder";
    private const string OldRunValue = "HotkeyFinder";

    public static bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string || key?.GetValue(OldRunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            key.DeleteValue(OldRunValue, throwOnMissingValue: false);
            if (value) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }

    /// <summary>At startup: an autostart entry from before the rename ("HotkeyFinder") now starts this exe.</summary>
    public static void MigrateAutostart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue(OldRunValue) is string) StartWithWindows = true;
        }
        catch { /* registry not writable: leave it */ }
    }
}
