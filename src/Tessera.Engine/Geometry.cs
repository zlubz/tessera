namespace Tessera.Engine;

/// <summary>Integer point in physical (per-monitor-DPI-aware) screen coordinates.</summary>
public readonly record struct PointI(int X, int Y);

/// <summary>Integer rectangle (left/top inclusive, right/bottom exclusive) in physical screen coordinates.</summary>
public readonly record struct RectI(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public PointI Center => new(Left + Width / 2, Top + Height / 2);
    public long Area => IsEmpty ? 0 : (long)Width * Height;

    public static RectI FromXYWH(int x, int y, int w, int h) => new(x, y, x + w, y + h);

    public bool Contains(PointI p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;

    public bool Contains(RectI r) => r.Left >= Left && r.Top >= Top && r.Right <= Right && r.Bottom <= Bottom;

    public RectI Intersect(RectI o)
    {
        var r = new RectI(Math.Max(Left, o.Left), Math.Max(Top, o.Top), Math.Min(Right, o.Right), Math.Min(Bottom, o.Bottom));
        return r.IsEmpty ? default : r;
    }

    public RectI Offset(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);

    public RectI WithPosition(int x, int y) => new(x, y, x + Width, y + Height);

    public override string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}
