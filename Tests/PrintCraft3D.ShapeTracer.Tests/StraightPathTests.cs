using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Domain;
using PrintCraft3D.ShapeTracer.Shapes;
using Xunit;

namespace PrintCraft3D.ShapeTracer.Tests;

/// <summary>Lines that go on from each other, around a hammer that lies on its side.</summary>
public class StraightPathTests
{
    const double Mm = .247;

    /// <summary>Handle to the left, head at the top right and claw at the bottom right, in pixels of a picture.</summary>
    static readonly (double X, double Y)[] Hammer =
    {
        (365, 416), (395, 432), (420, 450), (560, 442), (740, 460), (835, 446), (870, 466), (930, 460), (932, 420), (918, 370), (920, 325), (945, 304), (975, 301), (1005, 308),
        (1016, 330), (1016, 370), (1006, 410), (1012, 440), (1030, 465), (1031, 580), (1015, 625), (960, 690), (900, 735), (852, 754), (846, 744), (890, 695), (930, 650), (942, 620), (935, 597),
        (890, 598), (835, 607), (770, 600), (580, 616), (480, 612), (380, 602), (325, 588), (303, 560), (303, 520), (320, 450), (340, 422)
    };

    static (double X, double Y) At(double x, double y) => (x * Mm, (900 - y) * Mm);
    static TracedItem Item() => new() { Edge = TracedInset.ToPoints(Hammer.Select(q => At(q.X, q.Y)).Reverse().ToList()), IsEdited = true, Style = ShapeStyle.Traced };

    static readonly ((double X, double Y) From, (double X, double Y) To)[] Handle = { (At(365, 415), At(283, 415)), (At(284, 412), At(285, 615)), (At(285, 616), At(560, 616)) };
    static readonly ((double X, double Y) From, (double X, double Y) To)[] Head = { (At(975, 301), At(1036, 301)), (At(1034, 304), At(1034, 788)), (At(1031, 789), At(841, 787)), (At(842, 788), At(842, 748)) };

    static TracedItem Draw(TracedItem item, IEnumerable<((double X, double Y) From, (double X, double Y) To)> lines)
    {
        foreach (var (from, to) in lines)
        {
            var drawn = StraightPaths.With(ShapeFitter.WithoutLines(item, null), item, from, to, 3.5, false, null);
            Assert.NotNull(drawn);
            Assert.True(Outlines.IsSimple(drawn!.Outline));
            // What is shown while drawing is what comes out.
            Assert.Equal(Polygons.Area(drawn.Outline), Polygons.Area(ShapeFitter.Fit(drawn.Item, null).Outline), .5);
            item = drawn.Item;
        }
        return item;
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(1, 0, 2)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public void The_end_of_a_handle_gets_square_corners_in_any_order(params int[] order)
    {
        var item = Draw(Item(), order.Select(i => Handle[i]));
        Assert.Single(StraightPaths.Of(item.StraightLines));
        var outline = ShapeFitter.Fit(item, null).Outline;
        foreach (var inside in new[] { At(288, 420), At(288, 610), At(290, 500), At(350, 611) }) Assert.True(Outlines.Contains(outline, inside));
        foreach (var beside in new[] { At(278, 500), At(330, 408), At(330, 622), At(700, 400), At(700, 700) }) Assert.False(Outlines.Contains(outline, beside));
        Assert.Empty(StraightPaths.FreeEnds(ShapeFitter.WithoutLines(item, null), item, null));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Head_and_handle_are_squared_off_as_drawn(bool isBackwards, bool isFlipped)
    {
        var lines = Handle.Concat(Head);
        if (isFlipped) lines = lines.Select(l => (l.To, l.From));
        if (isBackwards) lines = lines.Reverse();
        var item = Draw(Item(), lines);
        Assert.Equal(2, StraightPaths.Of(item.StraightLines).Count);
        Assert.Equal(7, item.StraightLines.Count);
        var outline = ShapeFitter.Fit(item, null).Outline;
        foreach (var inside in new[] { At(288, 420), At(288, 610), At(1028, 308), At(1028, 780), At(850, 780), At(1025, 420) }) Assert.True(Outlines.Contains(outline, inside));
        foreach (var beside in new[] { At(1042, 500), At(835, 770), At(900, 400), At(600, 700), At(950, 795) }) Assert.False(Outlines.Contains(outline, beside));
        // Nothing of the tool is cut away, except what the pen was off.
        Assert.All(Hammer, q => Assert.True(Outlines.Contains(outline, At(q.X, q.Y)) || Enumerable.Range(0, outline.Count).Min(i => Outlines.DistanceToSegment(At(q.X, q.Y), outline[i], outline[(i + 1) % outline.Count])) < 1));

        // A click on one line deletes those that it is joined to, and no others.
        var left = item with { StraightLines = StraightPaths.Without(item.StraightLines, 1) };
        Assert.Single(StraightPaths.Of(left.StraightLines));
        Assert.False(left.StraightLines[0].IsContinued);
    }

    [Fact]
    public void A_line_with_a_free_end_can_be_seen_and_gone_on_from()
    {
        var item = Draw(Item(), Handle.Take(1));
        var end = Assert.Single(StraightPaths.FreeEnds(ShapeFitter.WithoutLines(item, null), item, null));
        Assert.True(Outlines.Length(end, At(283, 415)) < .1);
        // One that begins elsewhere is a line of its own.
        Assert.Equal(2, StraightPaths.Of(Draw(item, new[] { (At(420, 449), At(560, 441)) }).StraightLines).Count);
    }
}
