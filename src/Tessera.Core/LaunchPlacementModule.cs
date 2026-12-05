using System.Diagnostics;
using System.Runtime.InteropServices;
using Tessera.Engine;
using Tessera.Engine.Logging;
using Tessera.Engine.Origin;
using Tessera.Engine.Placement;
using Tessera.Engine.Settings;
using Tessera.Platform;

namespace Tessera.Core;

/// <summary>
/// Opens newly created application windows on the monitor they were launched from (ADR-0003, matrix LAU-*).
///
/// Distinguishing new windows from existing ones:
///  * every top-level window that exists when the module starts is recorded as pre-existing and never touched;
///  * afterwards, a window is "new" the first time it becomes visible (or uncloaked) — activating, restoring or
///    re-focusing an already-shown window never produces that event, so existing apps are never relocated;
///  * each window is placed once, plus at most one correction if the app moves itself back within ~1.5 s, and
///    never after the user starts dragging it.
/// </summary>
public sealed class LaunchPlacementModule
{
    private const int FitDelayMs = 80, VerifyDelayMs = 600, FinalVerifyDelayMs = 1500;
    private const int MaxSeen = 4096;

    private readonly Host _host;
    private readonly WinEventHub _events;
    private readonly Host.Scheduler _scheduler;
    private readonly ILog _log;
    private readonly InteractionHistory _history = new(64);
    private readonly Dictionary<nint, int> _seen = new();          // hwnd -> pid
    private readonly Dictionary<nint, Candidate> _active = new();  // windows in their placement/verify window
    private LaunchPlacementSettings _settings = new();
    private bool _enabled;
    private bool _hooked;

    private sealed class Candidate
    {
        public required nint Hwnd;
        public required int Pid;
        public required string ClassName;
        public required string Process;
        public required string TargetId;
        public bool Moved;
        public int Reasserts;
        public bool UserInteracted;
        public RectI IntendedVisible;
    }

    /// <summary>Until this tick (Tessera started at sign-in), only explicit shell launches are placed.</summary>
    private readonly long _graceUntil;

    public LaunchPlacementModule(Host host, WinEventHub events, Host.Scheduler scheduler, ILog log, bool startedAtSignIn)
    {
        _graceUntil = startedAtSignIn ? Environment.TickCount64 + 60_000 : 0;
        _host = host;
        _events = events;
        _scheduler = scheduler;
        _log = log;
        _events.WindowShown += OnWindowShown;
        _events.MoveSizeStart += OnMoveSizeStart;
    }

    /// <summary>Applies settings. <paramref name="suspended"/> = a fullscreen app is in front.</summary>
    public void Configure(bool enabled, bool suspended, LaunchPlacementSettings settings)
    {
        _settings = settings;
        bool wasEnabled = _enabled;
        _enabled = enabled;
        if (enabled && !wasEnabled) RecordPreExistingWindows();
        bool wantHooks = enabled && !suspended;
        if (wantHooks != _hooked)
        {
            _events.SetWindowHooks(wantHooks);
            _hooked = wantHooks;
            // Windows that appeared while unhooked (e.g. during a game) count as pre-existing.
            if (wantHooks && wasEnabled) RecordPreExistingWindows();
        }
        if (!enabled) _active.Clear();
    }

    // ---------------- interaction history ----------------

    public void OnForeground(nint hwnd, uint eventTime)
    {
        if (!_enabled) return; // nothing to remember when placement is off
        var cls = Native.GetClassNameOf(hwnd);
        int pid = Native.ProcessIdOf(hwnd);
        var proc = ProcessInfo.Get(pid)?.Name ?? "";
        if (WindowClassification.IsTesseraProcess(proc)) return;
        var (kind, surface) = WindowClassification.ClassifyForeground(cls, proc);
        if (kind == SurfaceKind.Ignore) return;
        if (kind == SurfaceKind.WindowMonitor && (Native.IsIconic(hwnd) || Native.IsCloaked(hwnd))) return;
        string? monitor = kind == SurfaceKind.CursorMonitor
            ? MonitorProvider.MonitorIdOfPoint(Native.CursorPos())
            : MonitorProvider.MonitorIdOfWindow(hwnd);
        if (monitor is null) return;
        long tick = ProcessInfo.WidenTick(eventTime);
        _history.Add(new Interaction(tick, monitor, surface, pid, hwnd));
        if (_log.IsEnabled(LogLevel.Debug)) _log.Debug($"interaction: {surface} on {monitor} ({proc}/{cls})");
    }

    // ---------------- new windows ----------------

    private void OnMoveSizeStart(nint hwnd)
    {
        if (_active.TryGetValue(hwnd, out var c) && c.Pid == Native.ProcessIdOf(hwnd)) c.UserInteracted = true;
    }

    private void OnWindowShown(nint hwnd, uint eventTime)
    {
        if (!_enabled) return;
        if (Native.GetAncestor(hwnd, Native.GA_ROOT) != hwnd) return;          // child windows
        int pid = Native.ProcessIdOf(hwnd);
        if (_seen.TryGetValue(hwnd, out int seenPid) && seenPid == pid) return; // already handled / pre-existing
        if (!Native.IsWindowVisible(hwnd)) return;
        if (Native.IsCloaked(hwnd)) return;                                    // wait for EVENT_OBJECT_UNCLOAKED

        var sw = Stopwatch.StartNew();
        long showTick = ProcessInfo.WidenTick(eventTime);
        Remember(hwnd, pid);

        var cls = Native.GetClassNameOf(hwnd);
        if (!IsAppWindow(hwnd, cls, out string notWhy))
        {
            if (_log.IsEnabled(LogLevel.Debug)) _log.Debug($"skip {cls}: {notWhy}");
            return;
        }
        var facts = ProcessInfo.Get(pid);
        string proc = facts?.Name ?? "?";
        if (WindowClassification.IsTesseraProcess(proc)) return;

        string title = Native.GetTitleOf(hwnd);
        var rule = _settings.Exclusions.FirstOrDefault(r => r.Matches(proc, cls, title));
        if (rule is not null) { _log.Info($"skip {proc} ({cls}): excluded by rule '{rule.ProcessName}'."); return; }

        long? startTick = facts is { CreationFileTime: > 0 } f ? ProcessInfo.FileTimeToTick(f.CreationFileTime) : null;
        bool youngProcess = startTick is long st && showTick - st <= _settings.NewProcessWindowSeconds * 1000L;
        if (!youngProcess && !_settings.PlaceNewWindowsOfRunningApps)
        {
            _log.Debug($"skip {proc}: new window of a running app (option off).");
            return;
        }

        if (_settings.SkipFullscreenWindows && FullscreenGuard.CoversMonitor(hwnd, out _))
        {
            _log.Info($"skip {proc} ({cls}): fullscreen-sized window.");
            return;
        }

        string cursorMon = MonitorProvider.MonitorIdOfPoint(Native.CursorPos()) ?? _host.Monitors.Primary?.Id ?? "";
        var options = _settings.ToOriginOptions();
        uint? lastInput = Native.LastInputTime();
        var query = new OriginQuery
        {
            ShowTick = showTick,
            ProcessStartTick = startTick,
            ProcessId = pid,
            CursorMonitorId = cursorMon,
            WindowHandle = hwnd,
            LastInputTick = lastInput is uint li ? ProcessInfo.WidenTick(li) : null,
            StartupGrace = Environment.TickCount64 < _graceUntil,
        };
        var result = OriginResolver.Resolve(query, _history, options);
        if (result.Source == OriginSource.Cursor && options.Mode == PlacementMode.LaunchOrigin)
        {
            var parentMon = ParentWindowMonitor(pid);
            if (parentMon is not null)
                result = OriginResolver.Resolve(query with { ParentWindowMonitorId = parentMon }, _history, options);
        }
        if (!result.ShouldPlace)
        {
            if (result.Source == OriginSource.Automatic) _log.Info($"{proc} ({cls}) left where it opened: {result.Reason}.");
            else _log.Debug($"no placement for {proc}: {result.Reason}");
            return;
        }

        string? current = MonitorProvider.MonitorIdOfWindow(hwnd);
        var cand = new Candidate { Hwnd = hwnd, Pid = pid, ClassName = cls, Process = proc, TargetId = result.MonitorId! };
        _active[hwnd] = cand;

        if (current == result.MonitorId)
        {
            _log.Info($"{proc} ({cls}) opened on {current} — already correct [{result.Reason}].");
        }
        else
        {
            bool ok = Move(cand, out string how);
            _log.Info($"{proc} ({cls}) {(ok ? "moved" : "NOT moved")} {current} -> {result.MonitorId} via {how} [{result.Reason}] ({sw.ElapsedMilliseconds} ms after show event)");
            if (!ok) { _active.Remove(hwnd); return; }
            _scheduler.After(FitDelayMs, () => Fit(cand));
        }

        if (_settings.ReassertIfAppMovesBack)
        {
            _scheduler.After(VerifyDelayMs, () => Verify(cand, final: false));
            _scheduler.After(FinalVerifyDelayMs, () => Verify(cand, final: true));
        }
        else
        {
            _scheduler.After(FinalVerifyDelayMs, () => { if (_active.TryGetValue(hwnd, out var cur) && ReferenceEquals(cur, cand)) _active.Remove(hwnd); });
        }
    }

    /// <summary>Is this a real, top-level application window that a user would think of as "the app opening"?</summary>
    private static bool IsAppWindow(nint hwnd, string cls, out string why)
    {
        if (WindowClassification.IsNeverPlaceClass(cls)) { why = "shell/system class"; return false; }
        long style = Native.Style(hwnd), ex = Native.ExStyle(hwnd);
        if ((style & Native.WS_CHILD) != 0) { why = "child"; return false; }
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) { why = "tool window"; return false; }
        if ((ex & Native.WS_EX_NOACTIVATE) != 0 && (ex & Native.WS_EX_APPWINDOW) == 0) { why = "no-activate overlay"; return false; }
        if (Native.GetWindow(hwnd, Native.GW_OWNER) != 0) { why = "owned (dialog/popup)"; return false; }
        bool hasCaption = (style & Native.WS_CAPTION) == Native.WS_CAPTION;
        bool sizable = (style & Native.WS_THICKFRAME) != 0;
        bool appWindow = (ex & Native.WS_EX_APPWINDOW) != 0;
        if (!hasCaption && !sizable && !appWindow) { why = "no caption/frame (splash or popup)"; return false; }
        if (!Native.GetWindowRect(hwnd, out var r) || r.Right - r.Left < 120 || r.Bottom - r.Top < 60) { why = "too small"; return false; }
        why = "";
        return true;
    }

    // ---------------- moving ----------------

    private bool Move(Candidate c, out string how)
    {
        var layout = _host.Monitors;
        var target = layout.ById(c.TargetId);
        if (target is null)
        {
            _host.RefreshMonitors("unknown target monitor");
            layout = _host.Monitors;
            target = layout.ById(c.TargetId);
            if (target is null) { how = "n/a (target monitor gone)"; return false; }
        }
        var primary = layout.Primary!;
        nint hwnd = c.Hwnd;

        var wp = new WINDOWPLACEMENT { length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!Native.GetWindowPlacement(hwnd, ref wp)) { how = "n/a (GetWindowPlacement failed)"; return false; }

        bool maximized = Native.IsZoomed(hwnd), minimized = Native.IsIconic(hwnd);
        if (maximized || minimized)
        {
            // Re-home the restored rect onto the target; Windows maximizes onto the monitor holding that rect.
            var normalScreen = Workspace.ToScreen(wp.rcNormalPosition.ToRectI(), primary);
            var source = layout.FromRect(normalScreen) ?? primary;
            var (w, h) = PlacementCalculator.ExpectedSize(normalScreen.Width, normalScreen.Height, source.Dpi, target.Dpi, true);
            var newNormal = PlacementCalculator.Place(normalScreen, source.WorkArea, target.WorkArea, w, h, _settings.Style);
            wp.rcNormalPosition = RECT.From(Workspace.FromScreen(newNormal, primary));
            wp.showCmd = maximized ? Native.SW_SHOWMAXIMIZED : Native.SW_SHOWMINNOACTIVE;
            wp.flags = 0;
            if (!Native.SetWindowPlacement(hwnd, ref wp))
            {
                how = Denied() ? "denied (elevated app; needs the optional elevated helper)" : "SetWindowPlacement failed";
                return false;
            }
            c.Moved = true;
            c.IntendedVisible = newNormal;
            if (maximized && MonitorProvider.MonitorIdOfWindow(hwnd) != target.Id)
            {
                // Fallback for apps that ignore the placement while maximized: restore, move, re-maximize.
                Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
                Native.SetWindowPos(hwnd, 0, newNormal.Left, newNormal.Top, newNormal.Width, newNormal.Height,
                    Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
                Native.ShowWindow(hwnd, Native.SW_SHOWMAXIMIZED);
                how = "placement (maximized, fallback restore/move/maximize)";
                return true;
            }
            how = maximized ? "placement (maximized)" : "placement (minimized)";
            return true;
        }

        if (!Native.GetWindowRect(hwnd, out var wr)) { how = "n/a (GetWindowRect failed)"; return false; }
        var windowRect = wr.ToRectI();
        var visible = WindowGeometry.VisibleRect(hwnd, windowRect);
        var src = layout.FromRect(visible) ?? primary;
        var (ew, eh) = PlacementCalculator.ExpectedSize(visible.Width, visible.Height, src.Dpi, target.Dpi, true);
        var intended = PlacementCalculator.Place(visible, src.WorkArea, target.WorkArea, ew, eh, _settings.Style);
        // Convert the visible-frame position back to the window rect (invisible resize borders).
        int dx = visible.Left - windowRect.Left, dy = visible.Top - windowRect.Top;
        if (!Native.SetWindowPos(hwnd, 0, intended.Left - dx, intended.Top - dy, 0, 0,
                Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER))
        {
            how = Denied() ? "denied (elevated app; needs the optional elevated helper)" : "SetWindowPos failed";
            return false;
        }
        c.Moved = true;
        c.IntendedVisible = intended;
        how = src.Dpi != target.Dpi ? $"move ({src.ScalePercent}% -> {target.ScalePercent}%)" : "move";
        return true;
    }

    private static bool Denied() => Marshal.GetLastPInvokeError() == Native.ERROR_ACCESS_DENIED;

    /// <summary>After the DPI change settles, make sure the window is fully inside the target work area at the intended spot.</summary>
    /// <summary>The handle still refers to the same window (handles can be reused after a window is destroyed).</summary>
    private static bool StillSameWindow(Candidate c) =>
        Native.IsWindow(c.Hwnd) && Native.ProcessIdOf(c.Hwnd) == c.Pid && Native.GetClassNameOf(c.Hwnd) == c.ClassName;

    private void Fit(Candidate c)
    {
        nint hwnd = c.Hwnd;
        if (!StillSameWindow(c) || c.UserInteracted || Native.IsZoomed(hwnd) || Native.IsIconic(hwnd)) return;
        var target = _host.Monitors.ById(c.TargetId);
        if (target is null || !Native.GetWindowRect(hwnd, out var wr)) return;
        var windowRect = wr.ToRectI();
        var visible = WindowGeometry.VisibleRect(hwnd, windowRect);
        // Use the real post-DPI size: keep the intended top-left (or re-centre), and keep it fully inside the work area.
        var desired = _settings.Style == PlacementStyle.Center
            ? PlacementCalculator.Place(visible, target.WorkArea, target.WorkArea, visible.Width, visible.Height, PlacementStyle.Center)
            : PlacementCalculator.Clamp(RectI.FromXYWH(c.IntendedVisible.Left, c.IntendedVisible.Top, visible.Width, visible.Height), target.WorkArea);
        if (Math.Abs(desired.Left - visible.Left) <= 2 && Math.Abs(desired.Top - visible.Top) <= 2 &&
            desired.Width == visible.Width && desired.Height == visible.Height)
            return;
        int ml = visible.Left - windowRect.Left, mt = visible.Top - windowRect.Top;
        int mr = windowRect.Right - visible.Right, mb = windowRect.Bottom - visible.Bottom;
        bool resize = desired.Width != visible.Width || desired.Height != visible.Height;
        Native.SetWindowPos(hwnd, 0, desired.Left - ml, desired.Top - mt, desired.Width + ml + mr, desired.Height + mt + mb,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER | (resize ? 0 : Native.SWP_NOSIZE));
        _log.Debug($"fit {c.Process}: {visible} -> {desired}");
    }

    /// <summary>Corrects (once) apps that move themselves back to their remembered monitor after showing.</summary>
    private void Verify(Candidate c, bool final)
    {
        nint hwnd = c.Hwnd;
        try
        {
            if (!StillSameWindow(c) || c.UserInteracted || !_enabled || !_hooked) return;
            if (Native.IsIconic(hwnd)) return;
            string? now = MonitorProvider.MonitorIdOfWindow(hwnd);
            if (now == c.TargetId || c.Reasserts >= 1) return;
            c.Reasserts++;
            bool ok = Move(c, out string how);
            _log.Info($"{c.Process} moved itself to {now}; re-asserted -> {c.TargetId} via {how}: {(ok ? "ok" : "failed")}.");
            if (ok) _scheduler.After(FitDelayMs, () => Fit(c));
        }
        finally
        {
            if (final && _active.TryGetValue(hwnd, out var cur) && ReferenceEquals(cur, c)) _active.Remove(hwnd);
        }
    }

    // ---------------- helpers ----------------

    private void Remember(nint hwnd, int pid)
    {
        if (_seen.Count >= MaxSeen)
        {
            foreach (var dead in _seen.Keys.Where(h => !Native.IsWindow(h)).ToList()) _seen.Remove(dead);
            if (_seen.Count >= MaxSeen) _seen.Clear(); // extreme case; pre-existing windows will simply be re-learned
        }
        _seen[hwnd] = pid;
    }

    private void RecordPreExistingWindows()
    {
        foreach (var h in WindowGeometry.EnumerateTopLevel()) Remember(h, Native.ProcessIdOf(h));
        _log.Debug($"Recorded {_seen.Count} pre-existing top-level windows.");
    }

    private static readonly HashSet<string> NonUserParents = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "svchost", "sihost", "RuntimeBroker", "ApplicationFrameHost", "services", "wininit", "winlogon",
        "StartMenuExperienceHost", "SearchHost", "ShellExperienceHost", "taskhostw", "dllhost", "OpenWith",
    };

    private static string? ParentWindowMonitor(int pid)
    {
        int parent = ProcessInfo.ParentOf(pid);
        if (parent <= 4) return null;
        var pf = ProcessInfo.Get(parent);
        if (pf is null || NonUserParents.Contains(pf.Value.Name) || WindowClassification.IsTesseraProcess(pf.Value.Name)) return null;
        var w = WindowGeometry.FirstVisibleWindowOf(parent);
        return w == 0 ? null : MonitorProvider.MonitorIdOfWindow(w);
    }
}

public static unsafe class WindowGeometry
{
    /// <summary>The visible frame (excluding invisible resize borders) via DWM; falls back to the window rect.</summary>
    public static RectI VisibleRect(nint hwnd, RectI windowRect)
    {
        RECT r;
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof(RECT)) == 0)
        {
            var v = r.ToRectI();
            if (!v.IsEmpty && windowRect.Contains(v)) return v;
        }
        return windowRect;
    }

    [ThreadStatic] private static List<nint>? t_list;
    [ThreadStatic] private static int t_pid;

    public static List<nint> EnumerateTopLevel()
    {
        t_list = new List<nint>(256);
        Native.EnumWindows(&CollectAll, 0);
        var r = t_list;
        t_list = null;
        return r;
    }

    public static nint FirstVisibleWindowOf(int pid)
    {
        t_list = new List<nint>(4);
        t_pid = pid;
        Native.EnumWindows(&CollectVisibleOfPid, 0);
        var r = t_list.Count > 0 ? t_list[0] : 0;
        t_list = null;
        return r;
    }

    [UnmanagedCallersOnly]
    private static int CollectAll(nint hwnd, nint _)
    {
        t_list?.Add(hwnd);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int CollectVisibleOfPid(nint hwnd, nint _)
    {
        if (Native.ProcessIdOf(hwnd) == t_pid && Native.IsWindowVisible(hwnd) && !Native.IsCloaked(hwnd) &&
            (Native.Style(hwnd) & Native.WS_CAPTION) == Native.WS_CAPTION && Native.GetWindow(hwnd, Native.GW_OWNER) == 0)
        {
            t_list?.Add(hwnd);
            return 0; // stop
        }
        return 1;
    }
}
