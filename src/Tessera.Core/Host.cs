using System.Diagnostics;
using System.Runtime.InteropServices;
using Tessera.Engine;
using Tessera.Engine.Logging;
using Tessera.Engine.Recovery;
using PreviousExit = Tessera.Engine.Recovery.PreviousExit;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Core;

/// <summary>
/// The hidden host window, message loop and service wiring. Everything runs on this one UI thread:
/// WinEvent callbacks (out-of-context hooks are delivered here), timers, tray messages and commands.
/// </summary>
public sealed unsafe class Host
{
    private static Host? s_instance;

    private readonly FileLog _log;
    private readonly bool _restarted;
    private readonly bool _autostart;
    private readonly SettingsStore _store;
    private readonly RecoveryJournal _journal;
    private readonly Scheduler _scheduler;
    private readonly WinEventHub _events;
    private readonly FullscreenGuard _fullscreen;
    private TrayIcon? _tray;
    private LaunchPlacementModule? _placement;

    private nint _hwnd;
    private uint _msgCommand;
    private uint _msgTaskbarCreated;
    private bool _cleanedUp;

    public TesseraSettings Settings { get; private set; }
    public PreviousExit PreviousExit { get; private set; }
    private string _exitReason = "user-exit";
    public MonitorLayout Monitors { get; private set; } = new(Array.Empty<MonitorSnapshot>());
    public ILog Log => _log;
    public nint Hwnd => _hwnd;

    public Host(FileLog log, bool restarted, bool autostart)
    {
        s_instance = this;
        _log = log;
        _restarted = restarted;
        _autostart = autostart;
        _store = new SettingsStore(AppPaths.SettingsFile, log);
        _journal = new RecoveryJournal(AppPaths.RecoveryJournalFile, log);
        _scheduler = new Scheduler(this);
        _events = new WinEventHub(log);
        _fullscreen = new FullscreenGuard(log);
        Settings = TesseraSettings.CreateDefault();
    }

    public int Run()
    {
        var sw = Stopwatch.StartNew();
        Settings = _store.Load();
        if (!File.Exists(_store.FilePath)) _store.Save(Settings); // first run: write defaults so Settings can show them
        _log.Level = Settings.General.LogLevel;
        _log.Info($"Tessera.Core {AppPaths.Version} starting (pid {Environment.ProcessId}{(_restarted ? ", restarted after crash" : "")}). Settings: {_store.LastLoadOutcome}.");

        RecoveryHandlers.Register(_journal, _log);
        var rec = _journal.BeginSession(Environment.ProcessId);
        PreviousExit = rec.PreviousExit;
        if (rec.PreviousRunUnclean)
            _log.Warn($"Previous exit: {rec.PreviousExit}{(rec.PreviousDetail.Length > 0 ? " (" + rec.PreviousDetail + ")" : "")}; " +
                      $"{rec.EntriesUndone} change(s) undone, {rec.EntriesFailed} failed{(_restarted ? "; restarted automatically by Windows" : "")}.");

        CreateHostWindow();
        RefreshMonitors("startup");

        _tray = new TrayIcon(this, _log);
        _tray.Add();

        _fullscreen.Changed += OnFullscreenChanged;
        _events.Foreground += OnForeground;
        _events.Start();

        _placement = new LaunchPlacementModule(this, _events, _scheduler, _log, startedAtSignIn: _autostart);
        ApplySettings();

        _log.Info($"Started in {sw.ElapsedMilliseconds} ms.");

        while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
        {
            Native.TranslateMessage(msg);
            Native.DispatchMessage(msg);
        }

        Shutdown();
        return 0;
    }

    // ---------- settings ----------

    public void ReloadSettings()
    {
        Settings = _store.Load();
        _log.Level = Settings.General.LogLevel;
        _log.Info($"Settings reloaded ({_store.LastLoadOutcome}).");
        ApplySettings();
    }

    public void SaveSettings()
    {
        _store.Save(Settings);
        ApplySettings();
    }

    private void ApplySettings()
    {
        bool suspendedForFullscreen = Settings.General.SuspendDuringFullscreen && _fullscreen.IsFullscreen;
        bool placementOn = Settings.Enabled && Settings.LaunchPlacement.Enabled;
        _placement?.Configure(placementOn, suspendedForFullscreen, Settings.LaunchPlacement);
        _tray?.Update();
    }

    public bool IsPaused => !Settings.Enabled;
    public bool IsSuspendedForFullscreen => Settings.General.SuspendDuringFullscreen && _fullscreen.IsFullscreen;

    // ---------- events ----------

    private void OnForeground(nint hwnd, uint eventTime)
    {
        _fullscreen.Evaluate(hwnd);
        _placement?.OnForeground(hwnd, eventTime);
    }

    private void OnFullscreenChanged(bool fullscreen)
    {
        _log.Info(fullscreen ? "Fullscreen app in front: suspending hooks." : "Fullscreen app gone: resuming.");
        ApplySettings();
    }

    public void RefreshMonitors(string reason)
    {
        try
        {
            Monitors = MonitorProvider.GetLayout();
            var desc = string.Join("; ", Monitors.Monitors.Select(m =>
                $"{m.Id}{(m.IsPrimary ? "*" : "")} {m.Bounds} work {m.WorkArea} {m.ScalePercent}% {m.RefreshHz:0.##}Hz {m.FriendlyName}"));
            _log.Info($"Monitors ({reason}): {desc}");
        }
        catch (Exception ex)
        {
            _log.Error("Monitor enumeration failed: " + ex.Message);
        }
    }

    // ---------- actions used by the tray ----------

    public void OpenSettingsApp()
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsExe)) { _log.Warn("Settings app not found at " + AppPaths.SettingsExe); return; }
            var p = Process.Start(new ProcessStartInfo(AppPaths.SettingsExe) { UseShellExecute = false, WorkingDirectory = AppPaths.AppDir });
            if (p is null) { _log.Warn("Settings app did not start."); return; }
            int pid = p.Id;
            _log.Info($"Started Settings (pid {pid}).");
            // Report a Settings process that dies right away (its own log, settings.log, has the details).
            Task.Run(() =>
            {
                try
                {
                    if (p.WaitForExit(15_000) && p.ExitCode != 0)
                        _log.Warn($"Settings (pid {pid}) failed shortly after start (exit code {p.ExitCode}). See settings.log in the log folder.");
                }
                catch { }
                finally { p.Dispose(); }
            });
        }
        catch (Exception ex) { _log.Error("Could not start Settings: " + ex.Message); }
    }

    public void CreateDiagnostics()
    {
        var snapshot = Settings;
        Task.Run(() =>
        {
            try
            {
                var zip = DiagnosticsCollector.WriteBundle(DiagnosticsCollector.Collect(snapshot));
                _log.Info("Diagnostics written: " + zip);
                _tray?.ShowInfo("Diagnostics report created", Path.GetFileName(zip) + " was saved. Attach it to your test report.");
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{zip}\"") { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                _log.Error("Diagnostics failed: " + ex);
                _tray?.ShowInfo("Diagnostics failed", ex.Message);
            }
        });
    }

    public void OpenLogFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.LogDir}\"") { UseShellExecute = false }); }
        catch (Exception ex) { _log.Error("Could not open log folder: " + ex.Message); }
    }

    public void ToggleAutostart()
    {
        try
        {
            if (Autostart.IsEnabled()) Autostart.Disable(); else Autostart.Enable(AppPaths.CoreExe);
            _log.Info("Start with Windows: " + Autostart.IsEnabled());
        }
        catch (Exception ex) { _log.Error("Autostart change failed: " + ex.Message); }
    }

    public void Exit(string reason = "user-exit")
    {
        _exitReason = reason;
        Native.DestroyWindow(_hwnd);
    }

    // ---------- window ----------

    private void CreateHostWindow()
    {
        _msgCommand = Native.RegisterWindowMessage(CoreLink.CommandMessageName);
        _msgTaskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        var hInst = Native.GetModuleHandle(null);
        fixed (char* cls = CoreLink.HostWindowClass)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = hInst,
                lpszClassName = cls,
            };
            if (Native.RegisterClassEx(&wc) == 0)
                throw new InvalidOperationException("RegisterClassEx failed: " + Marshal.GetLastPInvokeError());
        }
        // A hidden top-level (not message-only) window so it receives broadcasts such as TaskbarCreated.
        _hwnd = Native.CreateWindowEx((uint)Native.WS_EX_TOOLWINDOW, CoreLink.HostWindowClass, "Tessera", (uint)Native.WS_POPUP,
            0, 0, 0, 0, 0, 0, hInst, 0);
        if (_hwnd == 0) throw new InvalidOperationException("CreateWindowEx failed: " + Marshal.GetLastPInvokeError());
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        var self = s_instance;
        if (self is null) return Native.DefWindowProc(hwnd, msg, wParam, lParam);
        try
        {
            return self.HandleMessage(hwnd, msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            self._log.Error($"Message 0x{msg:X} handler failed: {ex}");
            return 0;
        }
    }

    private nint HandleMessage(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        if (msg == _msgCommand && _msgCommand != 0)
        {
            switch ((CoreLink.Command)(uint)wParam)
            {
                case CoreLink.Command.ReloadSettings: ReloadSettings(); break;
                case CoreLink.Command.Exit: _log.Info("Exit requested by another process."); Exit("exit-command"); break;
                case CoreLink.Command.ExitForInstaller: _log.Info("Exit requested by the installer/uninstaller."); Exit("installer"); break;
                case CoreLink.Command.SimulateCrash:
                    _log.Warn("Simulated crash requested (test hook).");
                    new Thread(() => throw new InvalidOperationException("Simulated crash (Tessera.Core --simulate-crash)")) { IsBackground = true }.Start();
                    break;
                case CoreLink.Command.OpenSettings: OpenSettingsApp(); break;
                case CoreLink.Command.CreateDiagnostics: CreateDiagnostics(); break;
            }
            return 0;
        }
        if (msg == _msgTaskbarCreated && _msgTaskbarCreated != 0)
        {
            _log.Info("Explorer taskbar (re)created; re-adding tray icon.");
            _tray?.Add();
            return 0;
        }
        switch (msg)
        {
            case TrayIcon.CallbackMessage:
                _tray?.OnCallback(wParam, lParam);
                return 0;
            case Native.WM_TIMER:
                _scheduler.OnTimer();
                return 0;
            case Native.WM_DISPLAYCHANGE:
                RefreshMonitors("display change");
                return 0;
            case Native.WM_SETTINGCHANGE:
            {
                // Work area (taskbar moved/auto-hide) or theme changes.
                string? area = lParam != 0 ? Marshal.PtrToStringUni(lParam) : null;
                if (area == "ImmersiveColorSet") { _tray?.Update(); try { Native.FlushMenuThemes(); } catch { } }
                else if ((uint)wParam == 0x002F /* SPI_SETWORKAREA */) RefreshMonitors("work area change");
                return 0;
            }
            case Native.WM_DPICHANGED:
                RefreshMonitors("DPI change");
                return 0;
            case Native.WM_QUERYENDSESSION:
                return 1;
            case Native.WM_ENDSESSION:
                if (wParam != 0) { _log.Info("Windows is signing out / shutting down."); _exitReason = "sign-out"; Shutdown(); }
                return 0;
            case Native.WM_DESTROY:
                Native.PostQuitMessage(0);
                return 0;
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // ---------- shutdown ----------

    private void Shutdown()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        try { _placement?.Configure(false, false, Settings.LaunchPlacement); } catch { }
        try { _events.Stop(); } catch { }
        try { _tray?.Remove(); } catch { }
        try { _journal.EndSession(_exitReason); } catch { }
        Native.UnregisterApplicationRestart();
        _log.Info($"Tessera.Core stopped cleanly ({_exitReason}).");
    }

    /// <summary>
    /// Best effort on a crash: remove hooks and the tray icon, undo journaled changes, and record the crash so the next
    /// start can tell it apart from a Task Manager termination. Windows then restarts Tessera (RegisterApplicationRestart)
    /// if it had been running for at least 60 seconds.
    /// </summary>
    public void EmergencyCleanup(string detail = "unknown")
    {
        if (_cleanedUp) return;
        _cleanedUp = true;
        try { _events.Stop(); } catch { }
        try { _tray?.Remove(); } catch { }
        try { _journal.MarkCrashed(detail); } catch { }
    }

    // ---------- scheduler ----------

    /// <summary>Single Win32 timer multiplexing short one-shot callbacks (no polling when idle).</summary>
    public sealed class Scheduler
    {
        private const nuint TimerId = 1;
        private readonly Host _host;
        private readonly List<(long Due, Action Action)> _items = new();
        private long _armedFor = long.MaxValue;

        public Scheduler(Host host) { _host = host; }

        public void After(int ms, Action action)
        {
            _items.Add((Environment.TickCount64 + Math.Max(0, ms), action));
            Arm();
        }

        public void OnTimer()
        {
            Native.KillTimer(_host._hwnd, TimerId);
            _armedFor = long.MaxValue;
            long now = Environment.TickCount64;
            var due = _items.Where(i => i.Due <= now + 5).ToList();
            _items.RemoveAll(i => i.Due <= now + 5);
            foreach (var (_, a) in due)
            {
                try { a(); }
                catch (Exception ex) { _host._log.Error("Scheduled action failed: " + ex); }
            }
            Arm();
        }

        private void Arm()
        {
            if (_items.Count == 0) return;
            long next = _items.Min(i => i.Due);
            if (next >= _armedFor) return;
            _armedFor = next;
            uint delay = (uint)Math.Max(1, next - Environment.TickCount64);
            Native.SetTimer(_host._hwnd, TimerId, delay, 0);
        }
    }
}
