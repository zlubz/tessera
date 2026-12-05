using System.Diagnostics;
using Tessera.Engine.Logging;
using Tessera.Engine.Recovery;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Core;

/// <summary>
/// Entry point. Command-line switches (used by the installer/uninstaller and for support):
///   --autostart     started by the Run key at sign-in (silent if already running)
///   --exit          ask a running instance to exit, then return
///   --recover       undo any changes journaled by a crashed run, then return (no UI)
///   --diagnostics   write a diagnostics zip to the Desktop and select it in Explorer, then return
///   --simulate-crash  test hook: makes the running instance crash on purpose (to verify crash recovery)
/// </summary>
public static class Program
{
    private const string MutexName = @"Local\Tessera.Core.SingleInstance.{6F1D2C4B-6B83-4B2E-9C11-5A0C1B7E9A21}";

    [STAThread]
    public static int Main(string[] args)
    {
        var argSet = new HashSet<string>(args.Select(a => a.Trim().ToLowerInvariant()));
        Directory.CreateDirectory(AppPaths.LogDir);
        using var log = new FileLog(AppPaths.LogDir);

        if (argSet.Contains("--exit"))
            return CoreLink.RequestExitAndWait(10_000) ? 0 : 1;

        if (argSet.Contains("--simulate-crash"))
            return CoreLink.Send(CoreLink.Command.SimulateCrash) ? 0 : 1;

        if (argSet.Contains("--recover"))
        {
            if (CoreLink.IsRunning) return 0; // a live instance owns the journal
            var j = new RecoveryJournal(AppPaths.RecoveryJournalFile, log);
            RecoveryHandlers.Register(j, log);
            var r = j.RecoverOnly();
            log.Info($"--recover: found {r.EntriesFound}, undone {r.EntriesUndone}, failed {r.EntriesFailed}.");
            return r.EntriesFailed == 0 ? 0 : 2;
        }

        if (argSet.Contains("--diagnostics"))
        {
            var settings = new SettingsStore(AppPaths.SettingsFile, log).Load();
            var zip = DiagnosticsCollector.WriteBundle(DiagnosticsCollector.Collect(settings));
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = false }); } catch { }
            return 0;
        }

        nint mutex = Native.CreateMutex(0, true, MutexName);
        if (mutex == 0 || System.Runtime.InteropServices.Marshal.GetLastPInvokeError() == Native.ERROR_ALREADY_EXISTS)
        {
            // Already running: a manual launch opens Settings; an autostart launch is silent.
            if (!argSet.Contains("--autostart")) CoreLink.Send(CoreLink.Command.OpenSettings);
            return 0;
        }

        try { Native.SetPreferredAppMode(1 /* AllowDark: menus follow the system theme */); Native.FlushMenuThemes(); }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { }

        // Restart automatically after a crash or hang (not after reboots or updates).
        Native.RegisterApplicationRestart("--restarted", 4 /* RESTART_NO_PATCH */ | 8 /* RESTART_NO_REBOOT */);

        var host = new Host(log, argSet.Contains("--restarted"), argSet.Contains("--autostart"));
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            log.Error("Unhandled exception (crash): " + e.ExceptionObject);
            host.EmergencyCleanup(e.ExceptionObject?.GetType().Name ?? "unknown");
        };
        try
        {
            return host.Run();
        }
        catch (Exception ex)
        {
            log.Error("Fatal: " + ex);
            host.EmergencyCleanup(ex.GetType().Name);
            return 3;
        }
        finally
        {
            Native.CloseHandle(mutex);
        }
    }
}

/// <summary>Undo handlers for every kind of journaled system change. Phase 1 makes no persistent changes yet.</summary>
public static class RecoveryHandlers
{
    public static void Register(RecoveryJournal journal, ILog log)
    {
        // Phase 2+ registers e.g. "hidden-window", "hidden-native-taskbar", "tray-relay" here.
        _ = journal;
        _ = log;
    }
}
