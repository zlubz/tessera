namespace Tessera.Engine.Placement;

public enum PlacementStyle
{
    /// <summary>Keep the window's relative position inside the work area (e.g. top-left stays top-left).</summary>
    PreserveRelative,
    /// <summary>Centre the window in the target work area.</summary>
    Center,
}

/// <summary>Pure geometry for moving a window between monitors. All values are physical pixels.</summary>
public static class PlacementCalculator
{
    /// <summary>
    /// Expected window size on the target monitor. Per-monitor-aware windows are rescaled by Windows
    /// (WM_DPICHANGED suggested rect), and DPI-virtualised windows are scaled by the system, so in both
    /// cases the physical size follows the DPI ratio. System-aware windows keep their physical size.
    /// </summary>
    public static (int Width, int Height) ExpectedSize(int width, int height, int sourceDpi, int targetDpi, bool scalesWithDpi)
    {
        if (!scalesWithDpi || sourceDpi <= 0 || targetDpi <= 0 || sourceDpi == targetDpi)
            return (width, height);
        double f = (double)targetDpi / sourceDpi;
        return ((int)Math.Round(width * f), (int)Math.Round(height * f));
    }

    /// <summary>
    /// Computes the rect for a window of the given size on the target work area, positioned according to
    /// <paramref name="style"/> relative to where it was on the source work area. The result is always fully
    /// inside the target work area; windows larger than it are shrunk to fit.
    /// </summary>
    public static RectI Place(RectI current, RectI sourceWork, RectI targetWork, int width, int height, PlacementStyle style)
    {
        int w = Math.Min(width, targetWork.Width);
        int h = Math.Min(height, targetWork.Height);

        int x, y;
        if (style == PlacementStyle.Center)
        {
            x = targetWork.Left + (targetWork.Width - w) / 2;
            y = targetWork.Top + (targetWork.Height - h) / 2;
        }
        else
        {
            double fx = Fraction(current.Left - sourceWork.Left, sourceWork.Width - current.Width);
            double fy = Fraction(current.Top - sourceWork.Top, sourceWork.Height - current.Height);
            x = targetWork.Left + (int)Math.Round(fx * (targetWork.Width - w));
            y = targetWork.Top + (int)Math.Round(fy * (targetWork.Height - h));
        }
        return Clamp(RectI.FromXYWH(x, y, w, h), targetWork);
    }

    /// <summary>Moves (and if needed shrinks) a rect so that it lies fully inside the bounds.</summary>
    public static RectI Clamp(RectI r, RectI bounds)
    {
        int w = Math.Min(r.Width, bounds.Width);
        int h = Math.Min(r.Height, bounds.Height);
        int x = Math.Clamp(r.Left, bounds.Left, bounds.Right - w);
        int y = Math.Clamp(r.Top, bounds.Top, bounds.Bottom - h);
        return RectI.FromXYWH(x, y, w, h);
    }

    /// <summary>True when the rect is fully inside the bounds (within a tolerance in px).</summary>
    public static bool IsInside(RectI r, RectI bounds, int tolerance = 0) =>
        r.Left >= bounds.Left - tolerance && r.Top >= bounds.Top - tolerance &&
        r.Right <= bounds.Right + tolerance && r.Bottom <= bounds.Bottom + tolerance;

    private static double Fraction(int offset, int range)
    {
        if (range <= 0) return 0.0;
        return Math.Clamp((double)offset / range, 0.0, 1.0);
    }
}

/// <summary>
/// Conversion between screen coordinates and the "workspace coordinates" used by
/// WINDOWPLACEMENT.rcNormalPosition (relative to the primary monitor's work-area origin).
/// </summary>
public static class Workspace
{
    public static RectI ToScreen(RectI workspaceRect, MonitorSnapshot primary)
    {
        int dx = primary.WorkArea.Left - primary.Bounds.Left;
        int dy = primary.WorkArea.Top - primary.Bounds.Top;
        return workspaceRect.Offset(dx, dy);
    }

    public static RectI FromScreen(RectI screenRect, MonitorSnapshot primary)
    {
        int dx = primary.WorkArea.Left - primary.Bounds.Left;
        int dy = primary.WorkArea.Top - primary.Bounds.Top;
        return screenRect.Offset(-dx, -dy);
    }
}
