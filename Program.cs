namespace HotkeyFinder;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // One tray icon is enough: a second start just exits.
        using var mutex = new Mutex(true, @"Local\HotkeyFinder.SingleInstance", out bool first);
        if (!first) return;

        ApplicationConfiguration.Initialize();
        var path = args.Length > 0 && File.Exists(args[0]) ? args[0] : null;
        Application.Run(new TrayContext(path));
    }
}
