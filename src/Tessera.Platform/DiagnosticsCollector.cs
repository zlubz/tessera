using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Tessera.Engine.Diagnostics;
using Tessera.Engine.Settings;

namespace Tessera.Platform;

/// <summary>
/// Collects Windows build, monitor resolutions/refresh/DPI/orientation/primary, display topology, taskbar settings and
/// Tessera state automatically, so test reports need no manual system-information gathering.
/// No personal files, window titles or full process lists are collected.
/// </summary>
public static class DiagnosticsCollector
{
    /// <summary>Known tools that change shell/window behaviour (they can interact with Tessera).</summary>
    private static readonly string[] KnownShellTools =
    {
        "DisplayFusion", "DisplayFusionHookAppWIN6064", "StartAllBackCfg", "StartIsBack", "ExplorerPatcher", "ep_setup",
        "RetroBar", "CairoDesktop", "Windhawk", "TranslucentTB", "Start11", "Start11Srv", "Fences", "Groupy", "WindowBlinds",
        "PowerToys", "PowerToys.FancyZones", "AquaSnap", "DualMonitorTaskbar", "Actual Window Manager", "MultiMon",
        "Rainmeter", "Wallpaper64", "wallpaper32", "lively", "TaskbarX", "Nilesoft.Shell", "OpenShellMenu", "StartMenu",
    };

    /// <summary>Replaces the user-profile path, user name and computer name with placeholders.</summary>
    public static string Redact(string text) =>
        Privacy.Redact(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName, Environment.MachineName);

    public static DiagnosticsReport Collect(TesseraSettings? settings = null)
    {
        var r = new DiagnosticsReport { TesseraVersion = AppPaths.Version, GeneratedUtc = DateTime.UtcNow };
        Try(r, "OS", () => r.Os = ReadOs());
        Try(r, "Monitors", () => FillMonitors(r));
        Try(r, "Taskbar", () => r.Taskbar = ReadTaskbar());
        Try(r, "Shell tools", () =>
        {
            var running = ProcessInfo.RunningProcessNames();
            r.ShellToolsDetected = KnownShellTools.Where(running.Contains).ToList();
        });
        Try(r, "Tessera state", () =>
        {
            r.Tessera = new TesseraState
            {
                CoreRunning = CoreLink.IsRunning,
                AutostartEnabled = Autostart.IsEnabled(),
                SettingsPath = Redact(AppPaths.SettingsFile),
                LogPath = Redact(AppPaths.LogDir),
                LaunchPlacementEnabled = settings is { Enabled: true, LaunchPlacement.Enabled: true },
                LaunchPlacementMode = settings?.LaunchPlacement.Mode.ToString() ?? "",
            };
        });
        return r;
    }

    private static void Try(DiagnosticsReport r, string what, Action a)
    {
        try { a(); }
        catch (Exception ex) { r.CollectionWarnings.Add($"{what}: {ex.GetType().Name}: {ex.Message}"); }
    }

    private static OsInfo ReadOs()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        int build = int.TryParse(k?.GetValue("CurrentBuildNumber") as string, out var b) ? b : Environment.OSVersion.Version.Build;
        var product = k?.GetValue("ProductName") as string ?? "Windows";
        // ProductName still says "Windows 10" on Windows 11.
        if (build >= 22000) product = product.Replace("Windows 10", "Windows 11");
        return new OsInfo
        {
            ProductName = product,
            Edition = k?.GetValue("EditionID") as string ?? "",
            DisplayVersion = k?.GetValue("DisplayVersion") as string ?? k?.GetValue("ReleaseId") as string ?? "",
            Build = build,
            Revision = k?.GetValue("UBR") is int ubr ? ubr : 0,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            DarkAppMode = SystemTheme.AppsUseDark(),
            DarkSystemMode = SystemTheme.SystemUsesDark(),
        };
    }

    private static unsafe void FillMonitors(DiagnosticsReport r)
    {
        var layout = MonitorProvider.GetLayout();
        var paths = MonitorProvider.QueryPaths();
        int i = 1;
        foreach (var m in layout.Monitors)
        {
            var path = paths.FirstOrDefault(p => p.GdiDeviceName == m.Id);
            var dm = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
            int bpp = 0;
            string orientation = m.Bounds.Height > m.Bounds.Width ? "Portrait" : "Landscape";
            if (Native.EnumDisplaySettingsEx(m.Id, Native.ENUM_CURRENT_SETTINGS, &dm, 0))
            {
                bpp = (int)dm.dmBitsPerPel;
                orientation = dm.dmDisplayOrientation switch
                {
                    0 => "Landscape",
                    1 => "Portrait",
                    2 => "Landscape (flipped)",
                    3 => "Portrait (flipped)",
                    _ => orientation,
                };
            }
            r.Monitors.Add(new MonitorInfo
            {
                Index = i++,
                DeviceName = m.Id,
                FriendlyName = m.FriendlyName,
                IsPrimary = m.IsPrimary,
                X = m.Bounds.Left, Y = m.Bounds.Top, Width = m.Bounds.Width, Height = m.Bounds.Height,
                WorkX = m.WorkArea.Left, WorkY = m.WorkArea.Top, WorkWidth = m.WorkArea.Width, WorkHeight = m.WorkArea.Height,
                Dpi = m.Dpi,
                ScalePercent = m.ScalePercent,
                RefreshHz = m.RefreshHz,
                BitsPerPixel = bpp,
                Orientation = orientation,
                Connection = path is null ? "" : MonitorProvider.OutputTechnologyName(path.OutputTechnology),
                HdrEnabled = path?.HdrEnabled,
                EdidManufacturer = path is null ? "" : MonitorProvider.DecodeEdidManufacturer(path.EdidManufacturerRaw),
                EdidProductCode = path?.EdidProductCode ?? 0,
            });
        }
        // Paths sharing a source are clones (duplicate displays).
        var sharedSources = paths.GroupBy(p => (p.AdapterId.LowPart, p.AdapterId.HighPart, p.SourceId)).Where(g => g.Count() > 1)
            .SelectMany(g => g).ToHashSet();
        foreach (var p in paths)
        {
            r.DisplayPaths.Add(new DisplayPathInfo
            {
                SourceDevice = p.GdiDeviceName,
                TargetName = p.FriendlyName,
                AdapterLuid = $"{p.AdapterId.HighPart:X8}:{p.AdapterId.LowPart:X8}",
                SourceId = p.SourceId,
                TargetId = p.TargetId,
                Rotation = MonitorProvider.RotationName(p.Rotation),
                Scaling = MonitorProvider.ScalingName(p.Scaling),
                OutputTechnology = MonitorProvider.OutputTechnologyName(p.OutputTechnology),
                RefreshHz = p.RefreshHz,
                CloneGroupShared = sharedSources.Contains(p),
            });
        }
    }

    private static TaskbarInfo ReadTaskbar()
    {
        var t = new TaskbarInfo();
        using (var adv = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
        {
            t.Alignment = adv?.GetValue("TaskbarAl") is int al ? (al == 0 ? "Left" : "Center") : "Center (default)";
            t.ShowOnAllDisplays = adv?.GetValue("MMTaskbarEnabled") is int en ? en != 0 : null;
            t.MultiMonitorMode = adv?.GetValue("MMTaskbarMode") is int mode
                ? mode switch { 0 => "All taskbars", 1 => "Main taskbar and taskbar where window is open", 2 => "Taskbar where window is open", _ => mode.ToString() }
                : "All taskbars (default)";
        }
        using (var sr = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3"))
        {
            if (sr?.GetValue("Settings") is byte[] bytes && bytes.Length > 8) t.AutoHide = (bytes[8] & 0x01) != 0;
        }
        int count = 0;
        nint h = 0;
        while ((h = Native.FindWindowEx(0, h, "Shell_SecondaryTrayWnd", null)) != 0) count++;
        t.SecondaryTaskbarCount = count;
        return t;
    }

    /// <summary>Writes report.txt, report.json, recent logs, settings and recovery journal into a zip. Returns its path.</summary>
    public static string WriteBundle(DiagnosticsReport report, string? directory = null)
    {
        directory ??= Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) directory = AppPaths.LocalDir;
        Directory.CreateDirectory(directory);
        var zipPath = Path.Combine(directory, $"Tessera-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        AddText(zip, "report.txt", Redact(DiagnosticsFormatter.ToText(report)));
        AddText(zip, "report.json", Redact(JsonSerializer.Serialize(report, TesseraJsonContext.Default.DiagnosticsReport)));
        AddText(zip, "PRIVACY.txt",
            "This report contains: Windows version, display hardware and layout, taskbar settings, Tessera settings and logs.\n" +
            "It does not contain window titles, document names, command-line arguments, or your user name / computer name\n" +
            "(replaced by %USERPROFILE%, <user>, <computer>). Logs name the apps (process names) whose windows Tessera handled.\n");
        AddSettings(zip);
        AddRedactedFileIfExists(zip, AppPaths.RecoveryJournalFile, "recovery-journal.json");
        if (Directory.Exists(AppPaths.LogDir))
        {
            foreach (var f in Directory.GetFiles(AppPaths.LogDir, "*.log").OrderByDescending(File.GetLastWriteTimeUtc).Take(5))
                AddRedactedFileIfExists(zip, f, "logs/" + Path.GetFileName(f));
        }
        return zipPath;
    }

    private static void AddText(ZipArchive zip, string name, string text)
    {
        var e = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var w = new StreamWriter(e.Open());
        w.Write(text);
    }

    /// <summary>Settings with exclusion-rule title fragments redacted (they are text the user typed from window titles).</summary>
    private static void AddSettings(ZipArchive zip)
    {
        try
        {
            if (!File.Exists(AppPaths.SettingsFile)) return;
            var s = SettingsStore.Deserialize(File.ReadAllText(AppPaths.SettingsFile));
            if (s is null) { AddRedactedFileIfExists(zip, AppPaths.SettingsFile, "settings.json"); return; }
            foreach (var r in s.LaunchPlacement.Exclusions)
                if (!string.IsNullOrEmpty(r.TitleContains)) r.TitleContains = $"<redacted, {r.TitleContains.Length} chars>";
            AddText(zip, "settings.json", Redact(SettingsStore.Serialize(s)));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AddText(zip, "settings.json", "(unreadable: " + ex.GetType().Name + ")");
        }
    }

    private static void AddRedactedFileIfExists(ZipArchive zip, string path, string name)
    {
        if (!File.Exists(path)) return;
        try
        {
            // Read with sharing so a log that is being written can still be read.
            using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(src);
            AddText(zip, name, Redact(reader.ReadToEnd()));
        }
        catch (IOException) { }
    }
}
