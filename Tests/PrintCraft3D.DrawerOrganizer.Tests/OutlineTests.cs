namespace PrintCraft3D.DrawerOrganizer.Tests;

public class OutlineTests
{
    static readonly Outline L = new() { (0, 0), (60, 0), (60, 20), (25, 20), (25, 50), (0, 50) };
    static readonly Outline U = new() { (0, 0), (90, 0), (90, 60), (60, 60), (60, 20), (30, 20), (30, 60), (0, 60) };

    [Fact]
    public void OffsetKeepsTheDistanceOnSlantedWalls()
    {
        var triangle = new Outline { (0, 0), (80, 0), (20, 50) };
        var inner = Outlines.Offset(triangle, 3);
        Assert.Equal(3, inner.Count);
        for (int i = 0; i < 3; i++) Assert.Equal(3, Outlines.DistanceToSegment(inner[i], triangle[i], triangle[(i + 1) % 3]), 6);
    }

    [Fact]
    public void OffsetDropsEdgesThatVanish()
    {
        // The short chamfer is gone after 1.7 mm, but every vertex still has a partner.
        var outline = new Outline { (0, 0), (39, 0), (40, 1), (40, 40), (0, 40) };
        var inner = Outlines.Offset(outline, 4);
        Assert.Equal(5, inner.Count);
        Assert.Equal(inner[1], inner[2]);
        Assert.Equal((36.0, 4.0), (Math.Round(inner[1].X, 6), Math.Round(inner[1].Y, 6)));
    }

    [Fact]
    public void OffsetRefusesShapesThatAreTooNarrow()
    {
        Assert.Empty(Outlines.Offset(L, 11));
        Assert.Empty(Outlines.Offset(Outlines.Rectangle(new(0, 0, 10, 50)), 5));
        Assert.NotEmpty(Outlines.Offset(L, 9));
    }

    [Fact]
    public void ClipSeparatesPieces()
    {
        var pieces = Outlines.Clip(U, new(10, 30, 70, 40));
        Assert.Equal(new[] { 600.0, 600.0 }, pieces.Select(Polygons.Area).Select(a => Math.Round(a, 6)));
        Assert.Single(Outlines.Clip(U, new(10, 10, 70, 40)));
        Assert.Empty(Outlines.Clip(U, new(35, 30, 20, 20)));
        Assert.Equal(Polygons.Area(U), Outlines.Clip(U, new(0, 0, 90, 60)).Sum(Polygons.Area), 6);
    }

    [Fact]
    public void ClipMatchesSampling()
    {
        var random = new Random(5);
        for (int run = 0; run < 300; run++)
        {
            // A star around the center never crosses itself.
            int n = random.Next(3, 14);
            var star = Outlines.Clean(Enumerable.Range(0, n).Select(i =>
            {
                double a = 2 * Math.PI * i / n, r = random.Next(8, 50);
                return (Math.Round(50 + r * Math.Cos(a)), Math.Round(50 + r * Math.Sin(a)));
            }).ToList());
            if (star.Count < 3 || !Outlines.IsSimple(star)) continue;
            var window = new Rect2(random.Next(0, 60), random.Next(0, 60), random.Next(5, 50), random.Next(5, 50));
            var pieces = Outlines.Clip(star, window);
            for (int k = 0; k < 60; k++)
            {
                var q = (random.NextDouble() * 100, random.NextDouble() * 100);
                Assert.Equal(window.Contains(q) && Outlines.Contains(star, q), pieces.Any(o => Outlines.Contains(o, q)));
            }
        }
    }

    [Fact]
    public void DistanceIsMeasuredBetweenTheRealShapes()
    {
        // The bounds overlap, but along the diagonal the circles are 16 * sqrt(2) - 20 = 2.63 apart.
        var (a, b) = (Outlines.Ellipse(new(0, 0, 20, 20)), Outlines.Ellipse(new(16, 16, 20, 20)));
        Assert.False(Outlines.AreCloserThan(a, b, 2.5));
        Assert.True(Outlines.AreCloserThan(a, b, 2.8));
        Assert.True(Outlines.AreCloserThan(L, Outlines.Rectangle(new(5, 5, 3, 3)), 0));
    }

    [Fact]
    public void InsideNoticesWallsThatOnlyPassThrough()
    {
        Assert.False(Outlines.IsInside(Outlines.Rectangle(new(10, 30, 70, 20)), U, .05));
        Assert.True(Outlines.IsInside(Outlines.Rectangle(new(0, 0, 90, 20)), U, .05));
        Assert.False(Outlines.IsInside(Outlines.Rectangle(new(0, 0, 90, 20.2)), U, .05));
    }

    [Fact]
    public void RoundingReachesTheRadiusAtAnyAngle()
    {
        var hexagon = Outlines.Ellipse(new(0, 0, 100, 100), 6);
        var round = Polygons.RoundPolygon(hexagon, 10, arcSegments: 32);
        // Rounded with the full radius, a corner ends r / cos(30°) - r before its tip.
        Assert.Equal(100 - (10 / Math.Cos(Math.PI / 6) - 10), round.Max(q => q.X), 2);
    }

    public static IEnumerable<object[]> Kinds => Enum.GetValues<ShapeKind>().Where(k => k != ShapeKind.Custom && k != ShapeKind.Drawer).Select(k => new object[] { k });

    [Theory, MemberData(nameof(Kinds))]
    public void ShapesFillTheirBoundsHoweverTheyAreTurned(ShapeKind kind)
    {
        var shape = FootprintShape.Preset(kind, 70, 40) with { CutOffset = 6 };
        if (shape.Corners is { } c) shape = shape with { Corners = new[] { new ShapeCorner(CornerStyle.Notch, 12, 7), c[1], new ShapeCorner(CornerStyle.Chamfer, 9, 14), new ShapeCorner() } };
        for (int i = 0; i < 4; i++, shape = shape.Turned())
        {
            var (w, d) = i % 2 == 0 ? (70.0, 40.0) : (40.0, 70.0);
            var outline = shape.Outline(w, d);
            Assert.True(Outlines.IsSimple(outline) && Polygons.SignedArea(outline) > 0);
            var bounds = Polygons.Bounds(outline);
            Assert.Equal((0, 0, w, d), (Math.Round(bounds.X, 6), Math.Round(bounds.Y, 6), Math.Round(bounds.Width, 6), Math.Round(bounds.Height, 6)));
            AssertSame(outline.ConvertAll(q => (w - q.X, q.Y)), shape.Flipped(true).Outline(w, d));
            AssertSame(outline.ConvertAll(q => (q.X, d - q.Y)), shape.Flipped(false).Outline(w, d));
            AssertSame(outline.ConvertAll(q => (d - q.Y, q.X)), shape.Turned().Outline(d, w));
        }
    }

    static void AssertSame(Outline expected, Outline actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        foreach (var q in expected) Assert.Contains(actual, a => Outlines.Length(a, q) < 1e-6);
    }
}
