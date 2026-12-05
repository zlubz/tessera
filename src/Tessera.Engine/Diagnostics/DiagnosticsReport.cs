using System.Globalization;
using System.Text;

namespace Tessera.Engine.Diagnostics;

/// <summary>System information collected automatically for test reports and bug reports.</summary>
public sealed class DiagnosticsReport
{
    public string TesseraVersion { get; set; } = "";
    public DateTime GeneratedUtc { get; set; } = DateTime.UtcNow;
    public OsInfo Os { get; set; } = new();
    public List<MonitorInfo> Monitors { get; set; } = new();
    public List<DisplayPathInfo> DisplayPaths { get; set; } = new();
    public TaskbarInfo Taskbar { get; set; } = new();
    public List<string> ShellToolsDetected { get; set; } = new();
    public TesseraState Tessera { get; set; } = new();
    public List<string> CollectionWarnings { get; set; } = new();
}

public sealed class OsInfo
{
    public string ProductName { get; set; } = "";
    public string Edition { get; set; } = "";
    public string DisplayVersion { get; set; } = "";
    public int Build { get; set; }
    public int Revision { get; set; }
    public string Architecture { get; set; } = "";
    public bool DarkAppMode { get; set; }
    public bool DarkSystemMode { get; set; }
    public string FullBuild => Revision > 0 ? $"{Build}.{Revision}" : Build.ToString(CultureInfo.InvariantCulture);
}

public sealed class MonitorInfo
{
    public int Index { get; set; }
    public string DeviceName { get; set; } = "";
    public string FriendlyName { get; set; } = "";
    public bool IsPrimary { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int WorkX { get; set; }
    public int WorkY { get; set; }
    public int WorkWidth { get; set; }
    public int WorkHeight { get; set; }
    public int Dpi { get; set; }
    public int ScalePercent { get; set; }
    public double RefreshHz { get; set; }
    public int BitsPerPixel { get; set; }
    public string Orientation { get; set; } = "";
    public string Connection { get; set; } = "";
    public bool? HdrEnabled { get; set; }
    public string EdidManufacturer { get; set; } = "";
    public int EdidProductCode { get; set; }
}

public sealed class DisplayPathInfo
{
    public string SourceDevice { get; set; } = "";
    public string TargetName { get; set; } = "";
    public string AdapterLuid { get; set; } = "";
    public uint SourceId { get; set; }
    public uint TargetId { get; set; }
    public string Rotation { get; set; } = "";
    public string Scaling { get; set; } = "";
    public string OutputTechnology { get; set; } = "";
    public double RefreshHz { get; set; }
    public bool CloneGroupShared { get; set; }
}

public sealed class TaskbarInfo
{
    public string Alignment { get; set; } = "";
    public bool? ShowOnAllDisplays { get; set; }
    public string MultiMonitorMode { get; set; } = "";
    public bool? AutoHide { get; set; }
    public int SecondaryTaskbarCount { get; set; }
}

public sealed class TesseraState
{
    public bool CoreRunning { get; set; }
    public bool AutostartEnabled { get; set; }
    public string SettingsPath { get; set; } = "";
    public string LogPath { get; set; } = "";
    public bool LaunchPlacementEnabled { get; set; }
    public string LaunchPlacementMode { get; set; } = "";
}

public static class DiagnosticsFormatter
{
    /// <summary>Human-readable summary suitable for pasting into a test report.</summary>
    public static string ToText(DiagnosticsReport r)
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        sb.AppendLine($"Tessera diagnostics — {r.GeneratedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} (Tessera {r.TesseraVersion})");
        sb.AppendLine();
        sb.AppendLine("WINDOWS");
        sb.AppendLine($"  {r.Os.ProductName} {r.Os.Edition}, version {r.Os.DisplayVersion}, build {r.Os.FullBuild}, {r.Os.Architecture}");
        sb.AppendLine($"  Theme: apps {(r.Os.DarkAppMode ? "dark" : "light")}, system {(r.Os.DarkSystemMode ? "dark" : "light")}");
        sb.AppendLine();
        sb.AppendLine($"MONITORS ({r.Monitors.Count})");
        foreach (var m in r.Monitors)
        {
            sb.AppendLine($"  #{m.Index} {m.DeviceName}{(m.IsPrimary ? "  [PRIMARY]" : "")}  {m.FriendlyName}");
            sb.AppendLine(string.Format(ci, "     {0}x{1} @ {2:0.###} Hz, {3}% scale ({4} dpi), {5}, {6}-bit",
                m.Width, m.Height, m.RefreshHz, m.ScalePercent, m.Dpi, m.Orientation, m.BitsPerPixel));
            sb.AppendLine($"     position ({m.X},{m.Y}), work area ({m.WorkX},{m.WorkY}) {m.WorkWidth}x{m.WorkHeight}");
            var extra = new List<string>();
            if (m.Connection.Length > 0) extra.Add("connection " + m.Connection);
            if (m.HdrEnabled is bool hdr) extra.Add("HDR " + (hdr ? "on" : "off"));
            if (m.EdidManufacturer.Length > 0) extra.Add($"EDID {m.EdidManufacturer}:{m.EdidProductCode:X4}");
            if (extra.Count > 0) sb.AppendLine("     " + string.Join(", ", extra));
        }
        sb.AppendLine();
        sb.AppendLine("DISPLAY TOPOLOGY (active paths)");
        if (r.DisplayPaths.Count == 0) sb.AppendLine("  (unavailable)");
        foreach (var p in r.DisplayPaths)
        {
            sb.AppendLine(string.Format(ci, "  {0} -> {1} (adapter {2}, source {3}, target {4}) {5}, rotation {6}, scaling {7}, {8:0.###} Hz{9}",
                p.SourceDevice, p.TargetName.Length > 0 ? p.TargetName : "(unnamed)", p.AdapterLuid, p.SourceId, p.TargetId,
                p.OutputTechnology, p.Rotation, p.Scaling, p.RefreshHz, p.CloneGroupShared ? ", CLONE/DUPLICATE" : ""));
        }
        sb.AppendLine();
        sb.AppendLine("TASKBAR");
        sb.AppendLine($"  Alignment: {r.Taskbar.Alignment}; on all displays: {Fmt(r.Taskbar.ShowOnAllDisplays)}; mode: {r.Taskbar.MultiMonitorMode}; auto-hide: {Fmt(r.Taskbar.AutoHide)}; secondary taskbars: {r.Taskbar.SecondaryTaskbarCount}");
        sb.AppendLine();
        sb.AppendLine("OTHER SHELL / WINDOW TOOLS RUNNING");
        sb.AppendLine("  " + (r.ShellToolsDetected.Count == 0 ? "none detected" : string.Join(", ", r.ShellToolsDetected)));
        sb.AppendLine();
        sb.AppendLine("TESSERA");
        sb.AppendLine($"  Core running: {r.Tessera.CoreRunning}; autostart: {r.Tessera.AutostartEnabled}; launch placement: {(r.Tessera.LaunchPlacementEnabled ? "on" : "off")} ({r.Tessera.LaunchPlacementMode})");
        sb.AppendLine($"  Settings: {r.Tessera.SettingsPath}");
        sb.AppendLine($"  Logs: {r.Tessera.LogPath}");
        if (r.CollectionWarnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("COLLECTION WARNINGS");
            foreach (var w in r.CollectionWarnings) sb.AppendLine("  " + w);
        }
        return sb.ToString();
    }

    private static string Fmt(bool? b) => b is null ? "unknown" : b.Value ? "yes" : "no";
}
