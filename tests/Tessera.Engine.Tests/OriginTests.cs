using Tessera.Engine.Origin;

namespace Tessera.Engine.Tests;

/// <summary>
/// Origin inference scenarios, written as replayed event traces: a list of interactions, then a new window.
/// M1 = primary, M2 = secondary.
/// </summary>
public static class OriginTests
{
    private const string M1 = @"\\.\DISPLAY1";
    private const string M2 = @"\\.\DISPLAY2";
    private const int Explorer = 100, Chrome = 200, NewApp = 300, Terminal = 400, Discord = 500, Steam = 600;

    private static InteractionHistory H(params Interaction[] items)
    {
        var h = new InteractionHistory();
        foreach (var i in items) h.Add(i);
        return h;
    }

    private static Interaction I(long t, string m, InteractionSurface s, int pid) => new(t, m, s, pid);

    private static OriginResult R(InteractionHistory h, long show, long? start, int pid, string cursor = M1,
        string? parent = null, PlacementMode mode = PlacementMode.LaunchOrigin) =>
        OriginResolver.Resolve(new OriginQuery
        {
            ShowTick = show, ProcessStartTick = start, ProcessId = pid, CursorMonitorId = cursor, ParentWindowMonitorId = parent,
        }, h, new OriginOptions { Mode = mode });

    [Test] public static void TaskbarClickOnSecondary_NewProcess_GoesToSecondary()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 2500, start: 1100, pid: NewApp);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(OriginSource.Interaction, r.Source);
    }

    [Test] public static void OriginBeatsCursor_CursorMovedAwayDuringSlowStartup()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer), I(1500, M1, InteractionSurface.Application, Chrome));
        // App process started at 1100 (before the user clicked Chrome on M1); window appears at 9000 with the cursor on M1.
        var r = R(h, show: 9000, start: 1100, pid: NewApp, cursor: M1);
        Assert.Equal(M2, r.MonitorId);
    }

    [Test] public static void StartMenuOnSecondary()
    {
        var h = H(I(1000, M1, InteractionSurface.Application, Chrome), I(2000, M2, InteractionSurface.StartMenu, 50));
        Assert.Equal(M2, R(h, show: 3000, start: 2100, pid: NewApp).MonitorId);
    }

    [Test] public static void SearchOnSecondary()
    {
        var h = H(I(2000, M2, InteractionSurface.Search, 51));
        var r = R(h, show: 3000, start: 2200, pid: NewApp);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(InteractionSurface.Search, r.Surface!.Value);
    }

    [Test] public static void DesktopShortcutOnSecondary()
    {
        var h = H(I(2000, M2, InteractionSurface.Desktop, Explorer));
        Assert.Equal(M2, R(h, show: 2600, start: 2050, pid: NewApp).MonitorId);
    }

    [Test] public static void FileExplorerWindowOnSecondary()
    {
        var h = H(I(2000, M2, InteractionSurface.FileExplorer, Explorer));
        Assert.Equal(M2, R(h, show: 4000, start: 2300, pid: NewApp).MonitorId);
    }

    [Test] public static void RunDialogOnSecondary()
    {
        var h = H(I(2000, M2, InteractionSurface.Application, Explorer));
        Assert.Equal(M2, R(h, show: 2500, start: 2100, pid: NewApp).MonitorId);
    }

    [Test] public static void LaunchFromPrimary_GoesToPrimary_EvenWithCursorOnSecondary()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer), I(5000, M1, InteractionSurface.Taskbar, Explorer));
        Assert.Equal(M1, R(h, show: 6000, start: 5100, pid: NewApp, cursor: M2).MonitorId);
    }

    [Test] public static void SingleInstanceApp_NewWindow_UsesShowTime()
    {
        // Chrome running for an hour on M1; user opens a new window from the taskbar jump list on M2.
        var h = H(I(3_000_000, M1, InteractionSurface.Application, Chrome), I(3_600_000, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 3_600_400, start: 0, pid: Chrome);
        Assert.Equal(M2, r.MonitorId);
        Assert.True(r.Reason.Contains("window show"), r.Reason);
    }

    [Test] public static void OwnProcessInteractionsIgnored()
    {
        // The new app's own splash screen became foreground on M1 before its main window: ignore it.
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer), I(1500, M1, InteractionSurface.Application, NewApp));
        Assert.Equal(M2, R(h, show: 1600, start: 1100, pid: NewApp).MonitorId);
    }

    [Test] public static void InteractionAfterReferenceIgnored()
    {
        // Process started at 1100 (from M2). User clicked M1 at 1500; window shows at 2000. Reference = start (1100).
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer), I(1500, M1, InteractionSurface.Taskbar, Explorer));
        Assert.Equal(M2, R(h, show: 2000, start: 1100, pid: NewApp).MonitorId);
    }

    [Test] public static void SmallClockSkewTolerated()
    {
        // Foreground event timestamp slightly after process creation (timer granularity).
        var h = H(I(1100, M2, InteractionSurface.Taskbar, Explorer));
        Assert.Equal(M2, R(h, show: 2000, start: 1000, pid: NewApp).MonitorId);
    }

    [Test] public static void SkewBeyondToleranceIgnored()
    {
        var h = H(I(1500, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 2000, start: 1000, pid: NewApp, cursor: M1);
        Assert.Equal(M1, r.MonitorId); Assert.Equal(OriginSource.Cursor, r.Source);
    }

    [Test] public static void TooOldInteraction_FallsBackToCursor()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 500_000, start: 499_000, pid: NewApp, cursor: M1);
        Assert.Equal(M1, r.MonitorId); Assert.Equal(OriginSource.Cursor, r.Source);
    }

    [Test] public static void NoHistory_ParentWindowUsed()
    {
        var r = R(H(), show: 2000, start: 1500, pid: NewApp, cursor: M1, parent: M2);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(OriginSource.ParentWindow, r.Source);
    }

    [Test] public static void TerminalOnSecondary_LaunchesGuiApp()
    {
        var h = H(I(1000, M2, InteractionSurface.Application, Terminal));
        Assert.Equal(M2, R(h, show: 3000, start: 2000, pid: NewApp, parent: M2).MonitorId);
    }

    [Test] public static void NoHistoryNoParent_Cursor()
    {
        var r = R(H(), show: 2000, start: 1500, pid: NewApp, cursor: M2);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(OriginSource.Cursor, r.Source);
    }

    [Test] public static void LinkClickedInDiscordOnSecondary_OpensBrowserWindowThere()
    {
        var h = H(I(1000, M1, InteractionSurface.Application, Chrome), I(50_000, M2, InteractionSurface.Application, Discord));
        Assert.Equal(M2, R(h, show: 50_800, start: 0, pid: Chrome).MonitorId);
    }

    [Test] public static void SlowLauncher_SteamFromSecondary_TenSeconds()
    {
        var h = H(I(1000, M2, InteractionSurface.StartMenu, 50), I(4000, M1, InteractionSurface.Application, Chrome));
        Assert.Equal(M2, R(h, show: 11_000, start: 1200, pid: Steam).MonitorId);
    }

    [Test] public static void ProcessOlderThanWindow_UsesShowTime()
    {
        // Process started 60 s before showing (beyond the 30 s "new process" window): use show time.
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer), I(60_000, M1, InteractionSurface.Taskbar, Explorer));
        Assert.Equal(M1, R(h, show: 61_000, start: 1000, pid: NewApp).MonitorId);
    }

    [Test] public static void UnknownProcessStart_UsesShowTime()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        Assert.Equal(M2, R(h, show: 1500, start: null, pid: NewApp).MonitorId);
    }

    [Test] public static void Mode_Cursor_IgnoresHistory()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 1500, start: 1100, pid: NewApp, cursor: M1, mode: PlacementMode.CursorMonitor);
        Assert.Equal(M1, r.MonitorId); Assert.Equal(OriginSource.Cursor, r.Source);
    }

    [Test] public static void Mode_Off_NeverPlaces()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        Assert.False(R(h, show: 1500, start: 1100, pid: NewApp, mode: PlacementMode.Off).ShouldPlace);
    }

    [Test] public static void Mode_StartOnly_TaskbarLaunchNotPlaced()
    {
        var h = H(I(1000, M2, InteractionSurface.Taskbar, Explorer));
        Assert.False(R(h, show: 1500, start: 1100, pid: NewApp, mode: PlacementMode.StartMenuOnly).ShouldPlace);
    }

    [Test] public static void Mode_StartOnly_StartLaunchPlaced()
    {
        var h = H(I(1000, M2, InteractionSurface.StartMenu, 50));
        Assert.Equal(M2, R(h, show: 1500, start: 1100, pid: NewApp, mode: PlacementMode.StartMenuOnly).MonitorId);
    }

    [Test] public static void ExplorerFromSecondaryTaskbar_SameProcessAsTaskbar()
    {
        // explorer.exe hosts both the taskbar and File Explorer windows; a new Explorer window from M2's taskbar goes to M2.
        var h = H(I(1000, M1, InteractionSurface.FileExplorer, Explorer), I(900_000, M2, InteractionSurface.Taskbar, Explorer));
        var r = R(h, show: 900_300, start: 0, pid: Explorer, cursor: M2);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(InteractionSurface.Taskbar, r.Surface!.Value);
    }

    [Test] public static void CtrlN_InBrowserOnSecondary_StaysOnSecondary()
    {
        var h = H(I(1000, M1, InteractionSurface.Taskbar, Explorer), I(600_000, M2, InteractionSurface.Application, Chrome));
        Assert.Equal(M2, R(h, show: 601_000, start: 0, pid: Chrome, cursor: M2).MonitorId);
    }

    [Test] public static void StaleAppInteraction_CursorOnOtherMonitor_TrustsCursor()
    {
        // Last known interaction: an app on M1 20 s ago. The launch gave no shell signal; the cursor is on M2.
        var h = H(I(1000, M1, InteractionSurface.Application, Discord));
        var r = R(h, show: 21_500, start: 21_000, pid: NewApp, cursor: M2);
        Assert.Equal(M2, r.MonitorId); Assert.Equal(OriginSource.Cursor, r.Source);
    }

    [Test] public static void StaleShellInteraction_StillWins()
    {
        // Slow app launched from Start on M2 20 s ago; cursor now on M1: Start is a strong signal.
        var h = H(I(1000, M2, InteractionSurface.StartMenu, 50));
        Assert.Equal(M2, R(h, show: 21_500, start: 1_200, pid: NewApp, cursor: M1).MonitorId);
    }

    [Test] public static void RecentAppInteraction_BeatsCursor()
    {
        // Link clicked in an app on M2 one second ago; cursor drifted to M1.
        var h = H(I(10_000, M2, InteractionSurface.Application, Discord));
        Assert.Equal(M2, R(h, show: 11_200, start: 11_000, pid: NewApp, cursor: M1).MonitorId);
    }

    [Test] public static void History_CollapsesRepeats_AndRingWraps()
    {
        var h = new InteractionHistory(capacity: 4);
        h.Add(I(1, M1, InteractionSurface.Taskbar, Explorer));
        h.Add(I(2, M1, InteractionSurface.Taskbar, Explorer)); // collapsed
        Assert.Equal(1, h.Count);
        for (int i = 0; i < 10; i++) h.Add(I(10 + i, i % 2 == 0 ? M1 : M2, InteractionSurface.Application, 1000 + i));
        Assert.Equal(4, h.Count);
        var snap = h.Snapshot();
        Assert.Equal(16L, snap[0].Tick);
        Assert.Equal(19L, snap[^1].Tick);
        Assert.Equal(17L, h.LatestBetween(0, 17, 0)!.Value.Tick);
        Assert.Null(h.LatestBetween(0, 5, 0));
    }
}
