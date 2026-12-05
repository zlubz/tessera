namespace Tessera.Engine;

/// <summary>Immutable snapshot of one physical monitor, in physical pixels.</summary>
/// <param name="Id">Stable-for-the-session id (GDI device name, e.g. \\.\DISPLAY2).</param>
public sealed record MonitorSnapshot(
    string Id,
    RectI Bounds,
    RectI WorkArea,
    int Dpi,
    bool IsPrimary,
    string FriendlyName = "",
    double RefreshHz = 0,
    int RotationDegrees = 0)
{
    public int ScalePercent => (int)Math.Round(Dpi * 100.0 / 96.0);
}

/// <summary>A consistent set of monitors captured at one moment.</summary>
public sealed class MonitorLayout
{
    public IReadOnlyList<MonitorSnapshot> Monitors { get; }

    public MonitorLayout(IReadOnlyList<MonitorSnapshot> monitors)
    {
        Monitors = monitors;
    }

    public MonitorSnapshot? Primary => Monitors.FirstOrDefault(m => m.IsPrimary) ?? Monitors.FirstOrDefault();

    public MonitorSnapshot? ById(string? id) => id is null ? null : Monitors.FirstOrDefault(m => m.Id == id);

    /// <summary>Monitor containing the point, or the nearest one (same rule as MONITOR_DEFAULTTONEAREST).</summary>
    public MonitorSnapshot? FromPoint(PointI p)
    {
        if (Monitors.Count == 0) return null;
        foreach (var m in Monitors)
            if (m.Bounds.Contains(p)) return m;
        return Monitors.MinBy(m => DistanceSquared(m.Bounds, p));
    }

    /// <summary>Monitor with the largest intersection with the rect, or nearest to its centre.</summary>
    public MonitorSnapshot? FromRect(RectI r)
    {
        if (Monitors.Count == 0) return null;
        MonitorSnapshot? best = null;
        long bestArea = 0;
        foreach (var m in Monitors)
        {
            long a = m.Bounds.Intersect(r).Area;
            if (a > bestArea) { bestArea = a; best = m; }
        }
        return best ?? FromPoint(r.Center);
    }

    private static long DistanceSquared(RectI r, PointI p)
    {
        long dx = p.X < r.Left ? r.Left - p.X : p.X >= r.Right ? p.X - (r.Right - 1) : 0;
        long dy = p.Y < r.Top ? r.Top - p.Y : p.Y >= r.Bottom ? p.Y - (r.Bottom - 1) : 0;
        return dx * dx + dy * dy;
    }
}
