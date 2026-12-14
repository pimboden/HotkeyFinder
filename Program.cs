namespace ImbotechConsulting.PiHotkeyFinder;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // One tray icon is enough: a second start just exits.
        // Right after an update the old exe may still be quitting, so wait for it a moment.
        using var mutex = new Mutex(true, @"Local\ImbotechConsulting.PiHotkeyFinder.SingleInstance", out bool first);
        if (!first && !(args.Contains(Updater.AfterUpdateArg) && WaitFor(mutex))) return;

        Updater.Cleanup();
        AppSettings.MigrateAutostart();
        ApplicationConfiguration.Initialize();
        var path = args.FirstOrDefault(a => a != Updater.AfterUpdateArg && File.Exists(a));
        Application.Run(new TrayContext(path));
    }

    private static bool WaitFor(Mutex mutex)
    {
        try { return mutex.WaitOne(TimeSpan.FromSeconds(15)); }
        catch (AbandonedMutexException) { return true; } // the old process ended without releasing it: ours now
    }
}
