namespace Tessera.Engine.Origin;

/// <summary>How a foreground window should be recorded in the interaction history.</summary>
public enum SurfaceKind
{
    /// <summary>Not recorded (transient shell UI such as Alt+Tab or Task View).</summary>
    Ignore,
    /// <summary>Record with the window's own monitor.</summary>
    WindowMonitor,
    /// <summary>Record with the cursor's monitor (surfaces that span monitors, e.g. the desktop).</summary>
    CursorMonitor,
}

/// <summary>Class-name rules for shell windows. Pure, so it is unit-tested.</summary>
public static class WindowClassification
{
    /// <summary>Window classes that are never treated as newly launched application windows.</summary>
    private static readonly HashSet<string> NeverPlaceClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW",
        "Windows.UI.Core.CoreWindow",              // Start, Search, Action Center, flyouts
        "XamlExplorerHostIslandWindow",            // Alt+Tab / Task View / Snap layouts
        "MultitaskingViewFrame", "ForegroundStaging", "TaskSwitcherWnd",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "#32768",                                   // menus
        "tooltips_class32", "SysShadow", "Xaml_WindowedPopupClass",
        "Windows.Internal.Shell.TabProxyWindow", "ApplicationManager_ImmersiveShellWindow",
        "EdgeUiInputTopWndClass", "EdgeUiInputWndClass", "Shell_InputSwitchTopLevelWindow",
        "TaskListThumbnailWnd", "ThumbnailDeviceHelperWnd", "TaskListOverlayWnd",
        "IME", "MSCTFIME UI", "Shell_Dim", "SnapAssistFlyout", "LauncherTipWnd",
        "Ghost",                                    // hung-window ghost
        "Tessera.Core.HostWindow",
    };

    public static bool IsNeverPlaceClass(string className) => NeverPlaceClasses.Contains(className);

    /// <summary>Classifies a foreground window into an interaction surface.</summary>
    public static (SurfaceKind Kind, InteractionSurface Surface) ClassifyForeground(string className, string processName)
    {
        switch (className)
        {
            case "Shell_TrayWnd":
            case "Shell_SecondaryTrayWnd":
                return (SurfaceKind.WindowMonitor, InteractionSurface.Taskbar);
            case "Progman":
            case "WorkerW":
                return (SurfaceKind.CursorMonitor, InteractionSurface.Desktop);
            case "CabinetWClass":
            case "ExploreWClass":
                return (SurfaceKind.WindowMonitor, InteractionSurface.FileExplorer);
            case "XamlExplorerHostIslandWindow":
            case "MultitaskingViewFrame":
            case "ForegroundStaging":
            case "TaskSwitcherWnd":
            case "Shell_Dim":
            case "#32768":
                return (SurfaceKind.Ignore, InteractionSurface.Application);
            case "Windows.UI.Core.CoreWindow":
                if (processName.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
                    return (SurfaceKind.WindowMonitor, InteractionSurface.StartMenu);
                if (processName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ||
                    processName.Equals("SearchApp", StringComparison.OrdinalIgnoreCase) ||
                    processName.Equals("SearchUI", StringComparison.OrdinalIgnoreCase))
                    return (SurfaceKind.WindowMonitor, InteractionSurface.Search);
                // Other CoreWindows (Action Center, Quick Settings, widgets): opened on the clicked monitor.
                return (SurfaceKind.WindowMonitor, InteractionSurface.Application);
        }
        return (SurfaceKind.WindowMonitor, InteractionSurface.Application);
    }

    /// <summary>Processes that belong to Tessera itself (never placed, never recorded as origins of their own windows).</summary>
    public static bool IsTesseraProcess(string processName) =>
        processName.StartsWith("Tessera.", StringComparison.OrdinalIgnoreCase) ||
        processName.Equals("TesseraSetup", StringComparison.OrdinalIgnoreCase);
}
