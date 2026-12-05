using Tessera.Engine.Placement;

namespace Tessera.Engine.Tests;

public static class Rigs
{
    // Primary 2560x1440 @150 %, taskbar bottom (72 px). Secondary 1920x1080 @100 % to the right, offset down 180.
    public static readonly MonitorSnapshot P150 = new(@"\\.\DISPLAY1", new(0, 0, 2560, 1440), new(0, 0, 2560, 1368), 144, true);
    public static readonly MonitorSnapshot S100Right = new(@"\\.\DISPLAY2", new(2560, 180, 4480, 1260), new(2560, 180, 4480, 1212), 96, false);
    // Secondary to the LEFT with negative coordinates, 125 %.
    public static readonly MonitorSnapshot S125Left = new(@"\\.\DISPLAY3", new(-1920, 0, 0, 1080), new(-1920, 0, 0, 1020), 120, false);
    // Portrait secondary 1080x1920 @100 %, above-right with negative Y.
    public static readonly MonitorSnapshot SPortrait = new(@"\\.\DISPLAY4", new(2560, -200, 3640, 1720), new(2560, -200, 3640, 1672), 96, false);
    // Primary with the taskbar on top (work area starts at y=48).
    public static readonly MonitorSnapshot PTopTaskbar = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1080), new(0, 48, 1920, 1080), 96, true);
    // Primary with the taskbar on the left (work area starts at x=62).
    public static readonly MonitorSnapshot PLeftTaskbar = new(@"\\.\DISPLAY1", new(0, 0, 1920, 1080), new(62, 0, 1920, 1080), 96, true);
}

public static class GeometryTests
{
    [Test] public static void Rect_Basics()
    {
        var r = RectI.FromXYWH(10, 20, 100, 50);
        Assert.Equal(110, r.Right); Assert.Equal(70, r.Bottom);
        Assert.Equal(100, r.Width); Assert.Equal(50, r.Height);
        Assert.Equal(new PointI(60, 45), r.Center);
        Assert.True(r.Contains(new PointI(10, 20)));
        Assert.False(r.Contains(new PointI(110, 20)), "right edge exclusive");
    }

    [Test] public static void Rect_Intersect_Empty_And_Overlap()
    {
        Assert.True(new RectI(0, 0, 10, 10).Intersect(new RectI(10, 0, 20, 10)).IsEmpty);
        Assert.Equal(new RectI(5, 5, 10, 10), new RectI(0, 0, 10, 10).Intersect(new RectI(5, 5, 20, 20)));
    }

    [Test] public static void Layout_FromPoint_Inside_And_Nearest()
    {
        var l = new MonitorLayout([Rigs.P150, Rigs.S100Right, Rigs.S125Left]);
        Assert.Equal(Rigs.S100Right.Id, l.FromPoint(new PointI(3000, 500))!.Id);
        Assert.Equal(Rigs.S125Left.Id, l.FromPoint(new PointI(-5, 10))!.Id);
        // In the gap above the offset secondary: nearest is the secondary (distance 10) vs primary (distance 41).
        Assert.Equal(Rigs.S100Right.Id, l.FromPoint(new PointI(2600, 170))!.Id);
        Assert.Equal(Rigs.P150.Id, l.Primary!.Id);
    }

    [Test] public static void Layout_FromRect_LargestOverlap()
    {
        var l = new MonitorLayout([Rigs.P150, Rigs.S100Right]);
        Assert.Equal(Rigs.P150.Id, l.FromRect(RectI.FromXYWH(2000, 200, 800, 600))!.Id);   // 560 px on P vs 240 on S
        Assert.Equal(Rigs.S100Right.Id, l.FromRect(RectI.FromXYWH(2400, 200, 800, 600))!.Id);
    }

    [Test] public static void ExpectedSize_ScalesOnlyWhenWindowScales()
    {
        Assert.Equal((800, 600), PlacementCalculator.ExpectedSize(1200, 900, 144, 96, scalesWithDpi: true));
        Assert.Equal((1200, 900), PlacementCalculator.ExpectedSize(1200, 900, 144, 96, scalesWithDpi: false));
        Assert.Equal((1500, 1125), PlacementCalculator.ExpectedSize(1200, 900, 96, 120, scalesWithDpi: true));
        Assert.Equal((1200, 900), PlacementCalculator.ExpectedSize(1200, 900, 96, 96, scalesWithDpi: true));
        Assert.Equal((1200, 900), PlacementCalculator.ExpectedSize(1200, 900, 0, 96, scalesWithDpi: true));
    }

    // name, current rect, source, target, size, style, expected
    private static readonly (string Name, RectI Cur, MonitorSnapshot Src, MonitorSnapshot Dst, int W, int H, PlacementStyle Style, RectI Expected)[] PlaceCases =
    [
        ("top-left stays top-left", RectI.FromXYWH(0, 0, 1200, 900), Rigs.P150, Rigs.S100Right, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(2560, 180, 800, 600)),
        ("bottom-right stays bottom-right", RectI.FromXYWH(1360, 468, 1200, 900), Rigs.P150, Rigs.S100Right, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(3680, 612, 800, 600)),
        ("centred stays centred", RectI.FromXYWH(680, 234, 1200, 900), Rigs.P150, Rigs.S100Right, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(3120, 396, 800, 600)),
        ("centre style", RectI.FromXYWH(0, 0, 1200, 900), Rigs.P150, Rigs.S100Right, 800, 600, PlacementStyle.Center, RectI.FromXYWH(3120, 396, 800, 600)),
        ("too big is shrunk to work area", RectI.FromXYWH(0, 0, 2560, 1368), Rigs.P150, Rigs.S100Right, 2560, 1368, PlacementStyle.PreserveRelative, RectI.FromXYWH(2560, 180, 1920, 1032)),
        ("to negative-coordinate monitor", RectI.FromXYWH(0, 0, 1000, 700), Rigs.P150, Rigs.S125Left, 1000, 700, PlacementStyle.PreserveRelative, RectI.FromXYWH(-1920, 0, 1000, 700)),
        ("from negative-coordinate monitor, right edge", RectI.FromXYWH(-1000, 100, 1000, 700), Rigs.S125Left, Rigs.P150, 1200, 840, PlacementStyle.PreserveRelative, RectI.FromXYWH(1360, 165, 1200, 840)),
        ("to portrait monitor, wide window shrinks", RectI.FromXYWH(100, 100, 1600, 900), Rigs.P150, Rigs.SPortrait, 1600, 900, PlacementStyle.PreserveRelative, RectI.FromXYWH(2560, 8, 1080, 900)),
        ("partly offscreen source treated as clamped fraction", RectI.FromXYWH(-300, -50, 800, 600), Rigs.P150, Rigs.S100Right, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(2560, 180, 800, 600)),
        ("window exactly work-area size", RectI.FromXYWH(0, 0, 1920, 1032), Rigs.S100Right, Rigs.S100Right, 1920, 1032, PlacementStyle.PreserveRelative, RectI.FromXYWH(2560, 180, 1920, 1032)),
        ("centre style on portrait", RectI.FromXYWH(0, 0, 800, 600), Rigs.P150, Rigs.SPortrait, 800, 600, PlacementStyle.Center, RectI.FromXYWH(2700, 436, 800, 600)),
        ("top taskbar work area", RectI.FromXYWH(2560, 180, 800, 600), Rigs.S100Right, Rigs.PTopTaskbar, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(0, 48, 800, 600)),
        ("left taskbar work area", RectI.FromXYWH(2560, 180, 800, 600), Rigs.S100Right, Rigs.PLeftTaskbar, 800, 600, PlacementStyle.PreserveRelative, RectI.FromXYWH(62, 0, 800, 600)),
    ];

    [Test] public static void Place_AllCases()
    {
        foreach (var c in PlaceCases)
        {
            var r = PlacementCalculator.Place(c.Cur, c.Src.WorkArea, c.Dst.WorkArea, c.W, c.H, c.Style);
            Assert.Equal(c.Expected, r, c.Name);
            Assert.True(PlacementCalculator.IsInside(r, c.Dst.WorkArea), c.Name + " inside work area");
        }
    }

    [Test] public static void Place_ResultAlwaysInsideTarget_Fuzz()
    {
        var rnd = new Random(1234);
        var mons = new[] { Rigs.P150, Rigs.S100Right, Rigs.S125Left, Rigs.SPortrait, Rigs.PTopTaskbar, Rigs.PLeftTaskbar };
        for (int i = 0; i < 5000; i++)
        {
            var s = mons[rnd.Next(mons.Length)];
            var d = mons[rnd.Next(mons.Length)];
            var cur = RectI.FromXYWH(rnd.Next(-4000, 5000), rnd.Next(-2000, 3000), rnd.Next(50, 5000), rnd.Next(50, 3000));
            var style = rnd.Next(2) == 0 ? PlacementStyle.PreserveRelative : PlacementStyle.Center;
            var r = PlacementCalculator.Place(cur, s.WorkArea, d.WorkArea, cur.Width, cur.Height, style);
            Assert.True(PlacementCalculator.IsInside(r, d.WorkArea), $"case {i}: {r} not inside {d.WorkArea}");
            Assert.True(r.Width > 0 && r.Height > 0, $"case {i}: empty");
            Assert.True(r.Width <= cur.Width && r.Height <= cur.Height, $"case {i}: grew");
        }
    }

    [Test] public static void Clamp_Cases()
    {
        var b = new RectI(0, 0, 1000, 800);
        Assert.Equal(RectI.FromXYWH(0, 0, 200, 100), PlacementCalculator.Clamp(RectI.FromXYWH(-50, -50, 200, 100), b));
        Assert.Equal(RectI.FromXYWH(800, 700, 200, 100), PlacementCalculator.Clamp(RectI.FromXYWH(950, 750, 200, 100), b));
        Assert.Equal(RectI.FromXYWH(0, 0, 1000, 800), PlacementCalculator.Clamp(RectI.FromXYWH(10, 10, 3000, 3000), b));
        Assert.Equal(RectI.FromXYWH(10, 10, 200, 100), PlacementCalculator.Clamp(RectI.FromXYWH(10, 10, 200, 100), b));
    }

    [Test] public static void IsInside_Tolerance()
    {
        var b = new RectI(0, 0, 100, 100);
        Assert.False(PlacementCalculator.IsInside(new RectI(-2, 0, 50, 50), b));
        Assert.True(PlacementCalculator.IsInside(new RectI(-2, 0, 50, 50), b, tolerance: 2));
    }

    [Test] public static void Workspace_RoundTrip_AndOffsets()
    {
        var r = RectI.FromXYWH(100, 100, 400, 300);
        // Bottom taskbar: workspace == screen.
        Assert.Equal(r, Workspace.ToScreen(r, Rigs.P150));
        // Top taskbar: workspace y=100 is screen y=148.
        Assert.Equal(r.Offset(0, 48), Workspace.ToScreen(r, Rigs.PTopTaskbar));
        Assert.Equal(r, Workspace.FromScreen(Workspace.ToScreen(r, Rigs.PTopTaskbar), Rigs.PTopTaskbar));
        // Left taskbar.
        Assert.Equal(r.Offset(62, 0), Workspace.ToScreen(r, Rigs.PLeftTaskbar));
        // Secondary monitor rect expressed in workspace coords of a top-taskbar primary.
        var onSecondary = RectI.FromXYWH(2560, 180, 800, 600);
        Assert.Equal(onSecondary.Offset(0, -48), Workspace.FromScreen(onSecondary, Rigs.PTopTaskbar));
    }

    [Test] public static void ScalePercent()
    {
        Assert.Equal(150, Rigs.P150.ScalePercent);
        Assert.Equal(125, Rigs.S125Left.ScalePercent);
        Assert.Equal(100, Rigs.S100Right.ScalePercent);
        Assert.Equal(175, (Rigs.P150 with { Dpi = 168 }).ScalePercent);
    }
}
