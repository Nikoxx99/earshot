namespace Earshot;

internal static class Program
{
    private const string MutexName = @"Local\Earshot.SingleInstance";
    private const string ShowEventName = @"Local\Earshot.ShowFlyout";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out var first);
        if (!first)
        {
            // Already running: ask that instance to open its panel.
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); } catch { }
            return;
        }

        ApplicationConfiguration.Initialize();
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var settings = Settings.Load();
        Earshot.Core.Lang.Set(settings.Language);
        var app = new TrayApp(settings);

        var ui = SynchronizationContext.Current!;
        var waiter = ThreadPool.RegisterWaitForSingleObject(showEvent,
            (_, _) => ui.Post(_ => app.ShowFlyout(), null), null, Timeout.Infinite, executeOnlyOnce: false);

        Application.Run(app);
        waiter.Unregister(null);
    }
}
