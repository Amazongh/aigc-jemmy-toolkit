using System;
using System.Threading;
using System.Windows;

namespace JemmyWidget;

public partial class App : System.Windows.Application
{
    private const string MutexName = "Local\\JemmyAntigravityWidget_SingleInstance_v1";
    private const string WakeEventName = "Local\\JemmyAntigravityWidget_Wake_v1";

    private Mutex? _mutex;
    private EventWaitHandle? _wakeEvent;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) LogCrash(ex);
        };

        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Signal already-running instance to show & gently bounce!
            try
            {
                using var existing = EventWaitHandle.OpenExisting(WakeEventName);
                existing.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        ThreadPool.RegisterWaitForSingleObject(_wakeEvent, (_, _) =>
        {
            Dispatcher.BeginInvoke(() => _mainWindow?.WakeFromSecondLaunch());
        }, null, -1, false);

        _mainWindow = new MainWindow();
        MainWindow = _mainWindow;
        _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _wakeEvent?.Dispose(); } catch { }
        try { _mutex?.ReleaseMutex(); } catch { }
        try { _mutex?.Dispose(); } catch { }
        base.OnExit(e);
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            System.IO.Directory.CreateDirectory(AppPaths.ConfigDir);
            var p = System.IO.Path.Combine(AppPaths.ConfigDir, "crash.log");
            System.IO.File.AppendAllText(p, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
        }
        catch { }
    }
}
