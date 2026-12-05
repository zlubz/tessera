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

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            // Bring the existing Settings window to the front and quit.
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

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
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
        _activate?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
