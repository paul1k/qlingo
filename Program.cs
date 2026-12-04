namespace QLingo;

static class Program
{
    const string ShowSettingsEventName = @"Local\qLingo.ShowSettings";

    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\qLingo.SingleInstance", out bool created);
        using var showSettings = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSettingsEventName);

        if (!created)
        {
            // Already running: ask that instance to show the settings window.
            showSettings.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        var app = new TrayApp(openSettings: args.Contains("--settings"));
#if DEBUG
        int preview = Array.IndexOf(args, "--preview");
        if (preview >= 0 && preview + 1 < args.Length)
            new WindowsFormsSynchronizationContext().Post(_ => app.Preview(args[preview + 1]), null);
#endif

        // Listen for requests from repeated launches.
        var sync = new WindowsFormsSynchronizationContext();
        var registration = ThreadPool.RegisterWaitForSingleObject(showSettings,
            (_, _) => sync.Post(_ => app.OpenSettings(), null), null, Timeout.Infinite, executeOnlyOnce: false);

        Application.Run(app);
        registration.Unregister(null);
    }
}
