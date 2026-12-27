using System.Windows;
using System.Windows.Threading;
using E4GO.Core;
using E4GO.Core.Execution;
using E4GO.Core.Storage;
using E4GO.Views;

namespace E4GO;

public partial class App : Application
{
    private bool _crashing;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Installed first, so a failure while the main window is being built is handled too.
        DispatcherUnhandledException += OnUiThreadException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            ProcessCommandRunner.StopAll();
            LogCrash(args.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogCrash(args.Exception);
            args.SetObserved();
        };

        // Before StartupUri creates the main window, so it never appears in the wrong colours.
        ThemeManager.Start();
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // A child process must not outlive the window that was watching it.
        ProcessCommandRunner.StopAll();
        ThemeManager.Stop();
        base.OnExit(e);
    }

    private void OnUiThreadException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (_crashing) return; // the message box below pumps messages, so a second failure can arrive meanwhile
        _crashing = true;

        ProcessCommandRunner.StopAll();
        LogCrash(e.Exception);
        MessageBox.Show(
            "E4GO Toolkit hit an unexpected error and has to close. Any running action was stopped.",
            "E4GO Toolkit",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        Shutdown(1);
    }

    // Type name only: exception messages can contain file paths and user names.
    private static void LogCrash(Exception? exception)
    {
        try
        {
            var log = new FileActionLog(AppPaths.LogFile)
            {
                Enabled = new SettingsStore(AppPaths.SettingsFile).Load().LoggingEnabled
            };
            log.Write($"CRASH: {exception?.GetType().Name ?? "unknown error"}");
        }
        catch (Exception)
        {
            // A crash handler that throws would hide the original failure.
        }
    }
}
