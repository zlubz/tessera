using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tessera.Engine;

namespace Tessera.Platform;

/// <summary>One active display path from the CCD API, joined to its GDI device name.</summary>
public sealed record DisplayPath(
    string GdiDeviceName,
    string FriendlyName,
    string DevicePath,
    LUID AdapterId,
    uint SourceId,
    uint TargetId,
    uint OutputTechnology,
    uint Rotation,
    uint Scaling,
    double RefreshHz,
    int SourceModeIndex,
    ushort EdidManufacturerRaw,
    ushort EdidProductCode,
    bool? HdrEnabled);

/// <summary>Reads the current monitor layout. Call from a per-monitor-DPI-aware process so values are physical pixels.</summary>
public static unsafe class MonitorProvider
{
    [ThreadStatic] private static List<nint>? t_handles;

    public static MonitorLayout GetLayout()
    {
        var handles = EnumerateHandles();
        Dictionary<string, DisplayPath> paths;
        try { paths = QueryPaths().GroupBy(p => p.GdiDeviceName).ToDictionary(g => g.Key, g => g.First()); }
        catch { paths = new(); }

        var list = new List<MonitorSnapshot>(handles.Count);
        foreach (var h in handles)
        {
            var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
            if (!Native.GetMonitorInfo(h, &mi)) continue;
            var device = Native.ReadFixed(mi.szDevice, 32);
            uint dpi = 96;
            if (Native.GetDpiForMonitor(h, 0 /* MDT_EFFECTIVE_DPI */, out uint dx, out _) == 0 && dx > 0) dpi = dx;
            paths.TryGetValue(device, out var path);
            double hz = path?.RefreshHz ?? 0;
            int rotation = 0;
            var dm = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
            if (Native.EnumDisplaySettingsEx(device, Native.ENUM_CURRENT_SETTINGS, &dm, 0))
            {
                if (hz <= 0) hz = dm.dmDisplayFrequency;
                rotation = (int)dm.dmDisplayOrientation * 90;
            }
            list.Add(new MonitorSnapshot(
                device,
                mi.rcMonitor.ToRectI(),
                mi.rcWork.ToRectI(),
                (int)dpi,
                (mi.dwFlags & Native.MONITORINFOF_PRIMARY) != 0,
                path?.FriendlyName ?? "",
                hz,
                rotation));
        }
        // Stable order: primary first, then left-to-right, top-to-bottom.
        list.Sort((a, b) =>
        {
            if (a.IsPrimary != b.IsPrimary) return a.IsPrimary ? -1 : 1;
            int c = a.Bounds.Left.CompareTo(b.Bounds.Left);
            return c != 0 ? c : a.Bounds.Top.CompareTo(b.Bounds.Top);
        });
        return new MonitorLayout(list);
    }

    public static string? MonitorIdOf(nint hMonitor)
    {
        if (hMonitor == 0) return null;
        var mi = new MONITORINFOEXW { cbSize = (uint)sizeof(MONITORINFOEXW) };
        return Native.GetMonitorInfo(hMonitor, &mi) ? Native.ReadFixed(mi.szDevice, 32) : null;
    }

    public static string? MonitorIdOfWindow(nint hwnd) =>
        MonitorIdOf(Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST));

    public static string? MonitorIdOfPoint(PointI p) =>
        MonitorIdOf(Native.MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, Native.MONITOR_DEFAULTTONEAREST));

    private static List<nint> EnumerateHandles()
    {
        t_handles = new List<nint>();
        Native.EnumDisplayMonitors(0, 0, &EnumProc, 0);
        var r = t_handles;
        t_handles = null;
        return r;
    }

    [UnmanagedCallersOnly]
    private static int EnumProc(nint hMonitor, nint hdc, RECT* rect, nint data)
    {
        t_handles?.Add(hMonitor);
        return 1;
    }

    /// <summary>Active display paths with names, refresh rates and HDR state (CCD API).</summary>
    public static List<DisplayPath> QueryPaths()
    {
        var result = new List<DisplayPath>();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (Native.GetDisplayConfigBufferSizes(Native.QDC_ONLY_ACTIVE_PATHS, out uint np, out uint nm) != 0) return result;
            var pathArr = new DISPLAYCONFIG_PATH_INFO[np];
            var modeArr = new DISPLAYCONFIG_MODE_INFO[nm];
            int rc;
            fixed (DISPLAYCONFIG_PATH_INFO* pp = pathArr)
            fixed (DISPLAYCONFIG_MODE_INFO* pm = modeArr)
                rc = Native.QueryDisplayConfig(Native.QDC_ONLY_ACTIVE_PATHS, ref np, pp, ref nm, pm, 0);
            if (rc == 122 /* ERROR_INSUFFICIENT_BUFFER */) continue;
            if (rc != 0) return result;

            for (int i = 0; i < np; i++)
            {
                var p = pathArr[i];
                var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                src.header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = Native.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                    size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME),
                    adapterId = p.sourceInfo.adapterId,
                    id = p.sourceInfo.id,
                };
                string gdi = Native.DisplayConfigGetDeviceInfo(&src.header) == 0 ? Native.ReadFixed(src.viewGdiDeviceName, 32) : "";

                var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                tgt.header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = Native.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                    size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME),
                    adapterId = p.targetInfo.adapterId,
                    id = p.targetInfo.id,
                };
                string friendly = "", devPath = "";
                ushort mfg = 0, prod = 0;
                if (Native.DisplayConfigGetDeviceInfo(&tgt.header) == 0)
                {
                    friendly = Native.ReadFixed(tgt.monitorFriendlyDeviceName, 64);
                    devPath = Native.ReadFixed(tgt.monitorDevicePath, 128);
                    if ((tgt.flags & 0x2) != 0) { mfg = tgt.edidManufactureId; prod = tgt.edidProductCodeId; } // edidIdsValid
                }

                bool? hdr = null;
                var aci = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO();
                aci.header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = Native.DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO,
                    size = (uint)sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO),
                    adapterId = p.targetInfo.adapterId,
                    id = p.targetInfo.id,
                };
                if (Native.DisplayConfigGetDeviceInfo(&aci.header) == 0 && (aci.value & 0x1) != 0)
                    hdr = (aci.value & 0x2) != 0;

                var rr = p.targetInfo.refreshRate;
                double hz = rr.Denominator == 0 ? 0 : (double)rr.Numerator / rr.Denominator;
                int srcMode = p.sourceInfo.modeInfoIdx == 0xFFFFFFFF ? -1 : (int)(p.sourceInfo.modeInfoIdx & 0xFFFF);

                result.Add(new DisplayPath(gdi, friendly, devPath, p.sourceInfo.adapterId, p.sourceInfo.id, p.targetInfo.id,
                    p.targetInfo.outputTechnology, p.targetInfo.rotation, p.targetInfo.scaling, Math.Round(hz, 3), srcMode, mfg, prod, hdr));
            }
            return result;
        }
        return result;
    }

    public static string DecodeEdidManufacturer(ushort raw)
    {
        if (raw == 0) return "";
        int v = ((raw & 0xFF) << 8) | (raw >> 8); // stored byte-swapped
        char a = (char)('@' + ((v >> 10) & 0x1F));
        char b = (char)('@' + ((v >> 5) & 0x1F));
        char c = (char)('@' + (v & 0x1F));
        return new string(new[] { a, b, c });
    }

    public static string OutputTechnologyName(uint t) => t switch
    {
        0 => "VGA", 1 => "S-Video", 2 => "Composite", 3 => "Component", 4 => "DVI", 5 => "HDMI", 6 => "LVDS",
        8 => "D-Jpn", 9 => "SDI", 10 => "DisplayPort", 11 => "Embedded DisplayPort", 12 => "UDI", 13 => "Embedded UDI",
        14 => "SDTV dongle", 15 => "Miracast", 16 => "Indirect (wired)", 17 => "Indirect (virtual)",
        0x80000000 => "Internal", 0xFFFFFFFF => "Other", _ => $"Unknown({t})",
    };

    public static string RotationName(uint r) => r switch { 1 => "0°", 2 => "90°", 3 => "180°", 4 => "270°", _ => $"?({r})" };

    public static string ScalingName(uint s) => s switch
    {
        1 => "identity", 2 => "centered", 3 => "stretched", 4 => "aspect-preserving", 5 => "custom", 128 => "preferred", _ => $"?({s})",
    };
}
