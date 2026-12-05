using System.Diagnostics;
using System.IO;
using System.Windows;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Settings;

public partial class App : Application
{
    private const string MutexName = @"Local\Tessera.Settings.SingleInstance.{0B6A1E7D-3C1F-4E0B-8B71-2C4F7D9E5A10}";
    private const string ActivateEventName = @"Local\Tessera.Settings.Activate.{0B6A1E7D-3C1F-4E0B-8B71-2C4F7D9E5A10}";

    private Mutex? _mutex;
    private EventWaitHandle? _activate;

    /// <summary>Runs before App.xaml is parsed, so even resource/theme failures are logged.</summary>
    static App()
    {
        StartupLog.Write($"Settings starting: {Environment.ProcessPath} args=[{string.Join(" ", Environment.GetCommandLineArgs().Skip(1))}] " +
                         $"cwd={Environment.CurrentDirectory} base={AppContext.BaseDirectory} os={Environment.OSVersion.Version} " +
                         $"runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            StartupLog.Fatal("AppDomain (terminating=" + e.IsTerminating + ")", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) => { StartupLog.Write("Unobserved task exception: " + e.Exception); e.SetObserved(); };
    }

    public App()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            StartupLog.Fatal("UI thread", e.Exception);
            // Keep running when the window already exists; otherwise there is nothing useful to show.
            e.Handled = MainWindow is { IsLoaded: true };
            if (!e.Handled) Shutdown(10);
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Startup_Core(e);
        }
        catch (Exception ex)
        {
            StartupLog.Fatal("OnStartup", ex);
            Shutdown(11);
        }
    }

    private void Startup_Core(StartupEventArgs e)
    {
        StartupLog.Write("OnStartup: checking single instance");
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Bring the existing Settings window to the front and quit.
            StartupLog.Write("Another Settings instance is running; asking it to come to the front.");
            try { EventWaitHandle.OpenExisting(ActivateEventName).Set(); } catch (WaitHandleCannotBeOpenedException) { }
            Shutdown();
            return;
        }
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        var t = new Thread(() =>
        {
            while (_activate.WaitOne())
                Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.BringToFront());
        }) { IsBackground = true, Name = "Activate listener" };
        t.Start();

        base.OnStartup(e);

        // Opening Tessera from the Start menu should also start the background app if it isn't running.
        if (!CoreLink.IsRunning && File.Exists(AppPaths.CoreExe) && !e.Args.Contains("--no-start-core"))
        {
            try { Process.Start(new ProcessStartInfo(AppPaths.CoreExe) { UseShellExecute = false, WorkingDirectory = AppPaths.AppDir }); }
            catch { /* the status card shows "not running" with a Start button */ }
        }

        StartupLog.Write("Creating main window");
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        StartupLog.Write($"Main window shown at {window.Left:0},{window.Top:0} size {window.ActualWidth:0}x{window.ActualHeight:0} state {window.WindowState}");
    }

    public static void ApplyTheme(ThemePreference pref)
    {
#pragma warning disable WPF0001
        Current.ThemeMode = pref switch
        {
            ThemePreference.Light => ThemeMode.Light,
            ThemePreference.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
#pragma warning restore WPF0001
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StartupLog.Write($"Settings exiting (code {e.ApplicationExitCode}).");
        _activate?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
