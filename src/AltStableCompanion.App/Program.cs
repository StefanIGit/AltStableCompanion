using System.Runtime.Versioning;
using AltStableCompanion.App.Platform;
using AltStableCompanion.Core;
using Avalonia;
using Avalonia.Controls;

namespace AltStableCompanion.App;

internal static class Program
{
    private const string Title = "AltStable Companion";

    [STAThread]
    public static int Main(string[] args)
    {
        // A command line that is wrong stops the app here. It is never read as "no options":
        // that is how a mistyped --wow-dir would end up converting in the real install.
        var (options, error) = StartupOptions.Parse(args);
        if (options is null)
        {
            ShowError(error + "\n\nNothing was started.");
            return 2;
        }

        var instance = new SingleInstance();
        if (instance.Blocked)
        {
            ShowError("AltStable Companion seems to be running already.\n\nClose that one first. Nothing was started.");
            return 3;
        }
        if (!instance.First)
        {
            if (options.Explicit)
            {
                // Its folders would be ignored by the instance that is running. Say so, rather
                // than open that one's window as if they had been used.
                ShowError("AltStable Companion is already running, so --wow-dir and --data-dir were not used.\n\n"
                    + "Quit it from its tray icon, then start this again.");
                instance.Dispose();
                return 1;
            }
            // Started to sit in the tray, and it is sitting there already: nothing to do, and
            // certainly no window to put in front of the player at logon.
            var answered = options.Minimized || instance.AskFirstToShow(TimeSpan.FromSeconds(5));
            instance.Dispose();
            if (answered) return 0;
            ShowMessage("AltStable Companion is closing - it is finishing the portraits it was working on.\n\n"
                + "Start it again in a moment.");
            return 4;
        }

        // Only now, as the instance that runs, is anything created on disk.
        if (options.PrepareDataDir() is { } unusable)
        {
            ShowError(unusable + "\n\nNothing was started.");
            instance.Dispose();
            return 2;
        }

        // What ends the process, or would have gone unseen, goes to the log: a player's report
        // of "it just closed" needs it. The log's own file, so this holds before the controller.
        var crashLog = new Log(options.DataDir ?? Settings.DefaultDir);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            crashLog.Write($"unhandled exception{(e.IsTerminating ? ", the app is ending" : "")}: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => crashLog.Write($"unobserved task exception: {e.Exception}");

        App.Options = options;
        App.Instance = instance;
        try
        {
            // The app lives in the tray: closing its window is not leaving it.
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        finally
        {
            instance.Dispose();
        }
    }

    // Also what the XAML previewer calls.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static void ShowError(string text)
    {
        if (OperatingSystem.IsWindows()) NativeMethods.MessageBoxW(0, text, Title, NativeMethods.MB_ICONERROR);
        else Console.Error.WriteLine(Title + ": " + text);
    }

    private static void ShowMessage(string text)
    {
        if (OperatingSystem.IsWindows()) NativeMethods.MessageBoxW(0, text, Title, NativeMethods.MB_ICONINFORMATION);
        else Console.WriteLine(Title + ": " + text);
    }
}
