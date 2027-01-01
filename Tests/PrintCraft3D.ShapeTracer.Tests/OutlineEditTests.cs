using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Shapes;
using Xunit;

namespace PrintCraft3D.ShapeTracer.Tests;

/// <summary>Changing outlines by hand, and keeping a distance between cutouts.</summary>
public class OutlineEditTests
{
    static readonly Outline Box = Outlines.Rectangle(new(0, 0, 100, 40));

    [Fact]
    public void Small_steps_and_bumps_become_one_straight_edge()
    {
        // A step in the upper edge, a bump in the left one, and a real notch in the lower one that has to stay.
        var uneven = new Outline { (0, 0), (30, 0), (30, 5), (40, 5), (40, 0), (100, 0), (100, 40), (45, 40), (44.6, 40.5), (0, 40.5), (0, 24), (-.6, 22), (-.6, 19), (0, 17) };
        var even = OutlineEdits.Evened(uneven, 0, out int count);
        Assert.Equal(2, count);
        Assert.Equal(8, even.Count);
        // All of it is as high as the longest piece, 40 or 40.5, less the notch.
        Assert.All(even, q => Assert.True(q.X is > -1e-6 and < 100.000001 && q.Y is > -1e-6 and < 40.000001));
        Assert.Equal(3950, Polygons.Area(even), 3);
        Assert.Contains(even, q => q == (30, 5));
        // Again, there is nothing left to do.
        OutlineEdits.Evened(even, 0, out count);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Curves_are_not_uneven()
    {
        foreach (double size in new[] { 20.0, 80, 300 })
        {
            var round = Outlines.Simplify(Outlines.Ellipse(new(0, 0, size, size), 720), .02);
            OutlineEdits.Evened(round, 0, out int count);
            Assert.Equal(0, count);
            Assert.DoesNotContain(OutlineEdits.Options(round, 0), o => o.IsCorner);
        }
    }

    [Fact]
    public void Round_and_slanted_corners_can_become_sharp()
    {
        var round = Polygons.RoundPolygon(Box, 8, 12);
        var corners = OutlineEdits.Options(round, 0).Where(o => o.IsCorner).ToList();
        Assert.Equal(4, corners.Count);
        Assert.All(corners, c => Assert.Equal(64 - Math.PI * 16, Polygons.Area(c.Changed) - Polygons.Area(round), 0));
        var slanted = new Outline { (12, 0), (100, 0), (100, 40), (0, 40), (0, 9) };
        var only = Assert.Single(OutlineEdits.Options(slanted, 0));
        Assert.Equal(4000, Polygons.Area(only.Changed), 6);
        Assert.Contains(only.Line, q => Outlines.Length(q, (0, 0)) < 1e-9);
    }

    [Fact]
    public void Edges_and_corners_move_with_what_is_beside_them()
    {
        var top = OutlineEdits.EdgesOf(Box).Single(e => e.From.Y > 39 && e.To.Y > 39);
        Assert.Equal(4, OutlineEdits.EdgesOf(Box).Count);
        // The inside is at the left of an edge.
        Assert.Equal(100 * 45, Polygons.Area(OutlineEdits.EdgeMoved(Box, top, -5)), 6);
        Assert.Equal(100 * 30, Polygons.Area(OutlineEdits.EdgeMoved(Box, top, 10)), 6);
        // Not through the other side.
        Assert.Same(Box, OutlineEdits.EdgeMoved(Box, top, 45));
        // Slanted neighbors go on in their direction.
        var wedge = new Outline { (0, 0), (100, 0), (80, 40), (20, 40) };
        var moved = OutlineEdits.EdgeMoved(wedge, OutlineEdits.EdgesOf(wedge).Single(e => e.From.Y > 39 && e.To.Y > 39), 10);
        Assert.Contains(moved, q => Outlines.Length(q, (85, 30)) < 1e-6);
        // Edges that go on in the same direction get a step.
        var half = OutlineEdits.CornerAdded(Box, 2, (50, 41));
        Assert.Equal(4050, Polygons.Area(half), 6);
        Assert.Equal(5, OutlineEdits.CornersOf(OutlineEdits.CornerAdded(Box, 2, (50, 60))).Count);
        Assert.Equal(4, OutlineEdits.CornerRemoved(half, 3).Count);
        Assert.Equal(4100, Polygons.Area(OutlineEdits.CornerMoved(Box, 2, (105, 40))), 6);
        Assert.Same(Box, OutlineEdits.CornerMoved(Box, 2, (-20, 20)));
    }

    [Fact]
    public void Cutouts_of_any_form_keep_their_distance()
    {
        var round = Outlines.Ellipse(new(-20, -20, 40, 40), 180);
        var spacing = new Spacing(new[] { round }, 4);
        var own = new[] { Outlines.Ellipse(new(-10, -10, 20, 20), 180) };
        Outline[] At(double x, double y) => new[] { Outlines.Translate(own[0], x, y) };
        Assert.Equal(6, spacing.Thinnest(At(36, 0), 20)!.Value.Width, 2);
        Assert.Null(spacing.Thinnest(At(80, 0), 20));
        // From too far, from too near, and from within the other one.
        foreach (double from in new[] { 36.0, 32, 28.5 })
        {
            double x = from * Math.Cos(.6), y = from * Math.Sin(.6);
            var by = spacing.Settled(At(x, y), 8)!.Value;
            Assert.Equal(4, spacing.Thinnest(At(x + by.X, y + by.Y), 20)!.Value.Width, 1);
            Assert.Equal(34, Outlines.Length((0, 0), (x + by.X, y + by.Y)), 1);
        }
        Assert.Null(spacing.Settled(At(45, 0), 3));
        // Along one direction only.
        var up = spacing.Settled(At(10, 30), 6, canX: false)!.Value;
        Assert.Equal(0, up.X);
        Assert.Equal(34, Outlines.Length((0, 0), (10, 30 + up.Y)), 1);
    }
}
