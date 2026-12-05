using System.Runtime.InteropServices;
using Tessera.Engine.Logging;
using Tessera.Platform;

namespace Tessera.Core;

/// <summary>
/// One shared set of out-of-context WinEvent hooks (no DLL injection; events are posted to this thread).
/// The foreground hook is always on (it is rare: one event per activation change). The window-show hooks are
/// installed only while a module needs them, and removed while a fullscreen game is in front.
/// </summary>
public sealed unsafe class WinEventHub
{
    private static WinEventHub? s_instance;
    private readonly ILog _log;
    private nint _foregroundHook;
    private readonly List<nint> _windowHooks = new();

    public event Action<nint, uint>? Foreground;
    /// <summary>A top-level window became visible or uncloaked: (hwnd, eventTime).</summary>
    public event Action<nint, uint>? WindowShown;
    /// <summary>The user started moving or sizing a window.</summary>
    public event Action<nint>? MoveSizeStart;

    public WinEventHub(ILog log)
    {
        _log = log;
        s_instance = this;
    }

    public bool WindowHooksActive => _windowHooks.Count > 0;

    public void Start()
    {
        if (_foregroundHook != 0) return;
        _foregroundHook = Hook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND);
        if (_foregroundHook == 0) _log.Error("SetWinEventHook(FOREGROUND) failed.");
    }

    public void SetWindowHooks(bool enabled)
    {
        if (enabled == WindowHooksActive) return;
        if (enabled)
        {
            foreach (var (min, max) in new[]
            {
                (Native.EVENT_OBJECT_SHOW, Native.EVENT_OBJECT_SHOW),
                (Native.EVENT_OBJECT_UNCLOAKED, Native.EVENT_OBJECT_UNCLOAKED),
                (Native.EVENT_SYSTEM_MOVESIZESTART, Native.EVENT_SYSTEM_MOVESIZESTART),
            })
            {
                var h = Hook(min, max);
                if (h != 0) _windowHooks.Add(h); else _log.Error($"SetWinEventHook(0x{min:X}) failed.");
            }
            _log.Debug("Window hooks installed.");
        }
        else
        {
            foreach (var h in _windowHooks) Native.UnhookWinEvent(h);
            _windowHooks.Clear();
            _log.Debug("Window hooks removed.");
        }
    }

    public void Stop()
    {
        SetWindowHooks(false);
        if (_foregroundHook != 0) { Native.UnhookWinEvent(_foregroundHook); _foregroundHook = 0; }
    }

    private static nint Hook(uint min, uint max) =>
        Native.SetWinEventHook(min, max, 0, &Callback, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);

    [UnmanagedCallersOnly]
    private static void Callback(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Cheapest possible rejection first: only whole windows matter.
        if (idObject != Native.OBJID_WINDOW || idChild != Native.CHILDID_SELF || hwnd == 0) return;
        var self = s_instance;
        if (self is null) return;
        try
        {
            switch (evt)
            {
                case Native.EVENT_SYSTEM_FOREGROUND:
                    self.Foreground?.Invoke(hwnd, time);
                    break;
                case Native.EVENT_OBJECT_SHOW:
                case Native.EVENT_OBJECT_UNCLOAKED:
                    self.WindowShown?.Invoke(hwnd, time);
                    break;
                case Native.EVENT_SYSTEM_MOVESIZESTART:
                    self.MoveSizeStart?.Invoke(hwnd);
                    break;
            }
        }
        catch (Exception ex)
        {
            self._log.Error($"WinEvent 0x{evt:X} handler failed: {ex}");
        }
    }
}

/// <summary>
/// Detects a fullscreen game, video or presentation in front, so hooks and overlays can stand down (AC-FS).
/// Evaluated only on foreground changes: no polling.
/// </summary>
public sealed unsafe class FullscreenGuard
{
    private readonly ILog _log;
    public bool IsFullscreen { get; private set; }
    public event Action<bool>? Changed;

    public FullscreenGuard(ILog log) { _log = log; }

    public void Evaluate(nint foreground)
    {
        bool fs = Detect(foreground, out string why);
        if (fs == IsFullscreen) return;
        IsFullscreen = fs;
        _log.Debug($"Fullscreen state -> {fs} ({why})");
        Changed?.Invoke(fs);
    }

    public static bool Detect(nint hwnd, out string why)
    {
        why = "";
        if (Native.SHQueryUserNotificationState(out int quns) == 0 && quns is 3 or 4)
        {
            why = quns == 3 ? "D3D exclusive fullscreen" : "presentation mode";
            return true;
        }
        if (hwnd == 0) return false;
        return CoversMonitor(hwnd, out why);
    }

    /// <summary>A non-shell window without caption covering its whole monitor (borderless fullscreen).</summary>
    public static bool CoversMonitor(nint hwnd, out string why)
    {
        why = "";
        var cls = Native.GetClassNameOf(hwnd);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow")
            return false;
        if ((Native.Style(hwnd) & Native.WS_CAPTION) == Native.WS_CAPTION) return false;
        if (!Native.GetWindowRect(hwnd, out var r)) return false;
        var mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONULL);
        if (mon == 0) return false;
        var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
        if (!Native.GetMonitorInfo(mon, &mi)) return false;
        var b = mi.rcMonitor;
        bool covers = r.Left <= b.Left && r.Top <= b.Top && r.Right >= b.Right && r.Bottom >= b.Bottom;
        if (covers) why = $"borderless window covers monitor ({cls})";
        return covers;
    }
}
