using System.Globalization;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.WoodworkingJigs.Tests;

/// <summary>Jigs that are not plates with holes, checked against what they are for.</summary>
public class AidTests
{
    static readonly JigModelBuilder Builder = new(new BlockText());
    static JigModel Build(Jig jig) => Builder.Build(ProjectLimits.Apply(new() { Jigs = new[] { jig with { HasLabel = false, HasMarks = false } } }));
    static TriangleMesh Slab(Outline outline, double from, double to)
    {
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, Polygons.SignedArea(outline) > 0 ? outline : Enumerable.Reverse(outline).ToList(), null, from, to);
        return mesh;
    }
    static double Shared(TriangleMesh a, TriangleMesh b) => Probe.Interference(new(a), new(b));
    static TriangleMesh Back(JigModel model, TriangleMesh mesh) => JigModelBuilder.Moved(mesh, -model.Jigs[0].Shift, 0, 0);

    [Theory]
    [InlineData(18, 90, 9.5, 10, 16)]
    [InlineData(19.05, 90, 9.525, 10, 15.875)]
    [InlineData(18, 65, 8, 15, 25)]
    [InlineData(30, 110, 12, 6, 20)]
    public void Screws_of_pocket_holes_leave_the_middle_of_the_board(double board, double size, double bit, double angle, double distance)
    {
        var jig = Jig.Usual(JigKind.PocketHoles) with { Board = board, Pocket = new() { Base = size, Bit = bit, Angle = angle, Distance = distance } };
        var model = Build(jig);
        Assert.DoesNotContain(model.Jigs[0].Notes, n => !n.StartsWith("Too large"));
        var mesh = Back(model, model.Parts[0].Assembled);
        // The slope, measured beside the slot
        var probe = new Probe(mesh);
        double x = size / 2 - 3;
        double Top(double y) => probe.Column(x, y).Max(c => c.To);
        double tan = (Top(60) - Top(20)) / 40, foot = Top(20) - 20 * tan, turn = Math.Atan(tan);
        Assert.Equal(angle, turn * 180 / Math.PI, 2);
        // The router lies against the front stop, where the floor of the tray begins.
        double low = -size, high = 20;
        for (int i = 0; i < 40; i++) { double y = (low + high) / 2; if (probe.Column(x, y) is var c && c.Any() && c.Max(q => q.To) < foot + y * tan + 1) high = y; else low = y; }
        double middle = high + size / 2 + .3;
        string hint = model.Jigs[0].Hints[0];
        double reach = double.Parse(hint["Set the bit ".Length..hint.IndexOf(" mm")], CultureInfo.InvariantCulture);
        // The side of the bit that is next to the end of the board, at half of its height in the pocket
        double y0 = middle - bit / 2 * Math.Cos(turn) + reach * Math.Sin(turn), z0 = foot + middle * tan - bit / 2 * Math.Sin(turn) - reach * Math.Cos(turn);
        Assert.InRange(y0, distance - .6, distance + .6);
        double ys = y0 - bit / 2 * Math.Sin(turn), zs = z0 + bit / 2 * Math.Cos(turn);
        Assert.InRange(zs - ys * tan, -board / 2 - .25, -board / 2 + .25);
        // The bit goes through the slot everywhere between both ends.
        for (double at = middle; foot + at * tan - reach / Math.Cos(turn) < 0; at += 5)
            for (double deep = 0; deep < (foot + at * tan) * Math.Cos(turn); deep += 1.5)
                for (int side = -1; side <= 1; side++)
                    Assert.False(probe.IsSolid(side * bit / 2, at + deep * Math.Sin(turn), foot + at * tan - deep * Math.Cos(turn)), $"The bit touches the jig at {at:0}, {deep:0}.");
    }

    public static IEnumerable<object[]> Holders => from joint in Enum.GetValues<PanelJoint>() from lever in new[] { false, true } from board in new[] { 12, 18, 25.0 } select new object[] { joint, lever, board };

    [Theory, MemberData(nameof(Holders))]
    public void Panels_go_into_their_holder_and_are_held(PanelJoint joint, bool hasLever, double board)
    {
        var jig = Jig.Usual(JigKind.Panels) with { Board = board, Holder = new() { Joint = joint, HasLever = hasLever } };
        var model = Build(jig);
        var mesh = Back(model, model.Parts[0].Assembled);
        double t = board / 2;
        var panels = new List<Outline> { Outlines.Rectangle(Rect2.Between((joint == PanelJoint.Corner ? -t : -200, -t), (200, t))), Outlines.Rectangle(Rect2.Between((-t, t), (t, 200))) };
        if (joint == PanelJoint.Cross) panels.Add(Outlines.Rectangle(Rect2.Between((-t, -200), (t, -t))));
        foreach (var panel in panels)
        {
            Assert.True(Shared(mesh, Slab(panel, -60, -.05)) < .01, "A panel does not go in.");
            // Moved to any side by more than the play, it meets a wall.
            if (!hasLever) foreach (int way in new[] { -1, 1 }) Assert.True(Shared(mesh, Slab(panel.ConvertAll(q => panel == panels[0] ? (q.X, q.Y + way * .5) : (q.X + way * .5, q.Y)), -60, -.05)) > 1, "A panel is loose.");
        }
        var levers = model.Parts.Where(p => p.Name.Contains("lever")).ToList();
        Assert.Equal(!hasLever ? 0 : joint switch { PanelJoint.Corner => 2, PanelJoint.Tee => 1, _ => 0 }, levers.Count);
        foreach (var lever in levers)
        {
            var placed = Back(model, lever.Assembled);
            Assert.True(Shared(mesh, placed) < .01, "A lever does not turn in its gap.");
            // Both panels lie against the walls that levers press them to.
            foreach (var panel in panels) Assert.True(Shared(placed, Slab(panel.ConvertAll(q => panel == panels[0] ? (q.X, q.Y + .15) : (q.X + .15, q.Y)), -60, -.05)) < .01, "A lever is in the wood before it clamps.");
        }
        if (levers.Count == 0) return;
        // Turned along the wall, the first lever presses on the panel, and its handle stays free.
        var screw = levers[0].Printed;
        var (x0, y0) = Hinge(mesh, t);
        foreach (var (turn, presses) in new[] { (0.0, true), (-90.0, false) })
        {
            double a = turn * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
            // The hole of the lever is at the origin of its own shape.
            var own = Centered(screw);
            var turned = JigModelBuilder.Transformed(own, v => new(x0 + v.X * cos - v.Y * sin, y0 + v.X * sin + v.Y * cos, v.Z - 12.3));
            Assert.True(Shared(mesh, turned) < .01, $"The lever meets the holder at {turn}°.");
            Assert.Equal(presses, Shared(turned, Slab(panels[0].ConvertAll(q => (q.X, q.Y + .15)), -60, -.05)) > .5);
        }
    }

    /// <summary>The middle of the hole for a screw in front of the outer wall.</summary>
    static (double X, double Y) Hinge(TriangleMesh mesh, double half)
    {
        // Its ear is what reaches out furthest to the front.
        double low = mesh.Vertices.Min(v => v.Y);
        var ear = mesh.Vertices.Where(v => v.Y < low + .01).ToList();
        return ((ear.Min(v => v.X) + ear.Max(v => v.X)) / 2, low + 7);
    }

    static TriangleMesh Centered(TriangleMesh lever)
    {
        // The handle is 10 mm wide with the hole in its middle line, and the disk begins 1.5 mm + play beside it.
        double end = lever.Vertices.Max(v => v.X);
        var tip = lever.Vertices.Where(v => v.X > end - .01).ToList();
        double y = (tip.Min(v => v.Y) + tip.Max(v => v.Y)) / 2;
        return JigModelBuilder.Moved(lever, -(end - 41), -y, 0);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4.5, true)]
    public void Fronts_are_as_far_apart_as_the_spacer_says(double gap, bool hasBack)
    {
        var model = Build(Jig.Usual(JigKind.Fronts) with { Front = new() { Gap = gap, HasBack = hasBack } });
        var mesh = Back(model, model.Parts[0].Assembled);
        foreach (int way in new[] { -1, 1 })
        {
            TriangleMesh Front(double at) => Slab(Outlines.Rectangle(Rect2.Between((.01, way * at), (300, way * 100))), -18, -.01);
            Assert.True(Shared(mesh, Front(gap / 2 + .01)) < .01, "A front does not go in.");
            Assert.True(Shared(mesh, Front(gap / 2 - .2)) > 1, "The gap gets too narrow.");
        }
    }

    public static IEnumerable<object[]> Corners => from kind in Enum.GetValues<ClampKind>() from angle in new[] { 45, 90, 120, 135.0 } select new object[] { kind, angle };

    [Theory, MemberData(nameof(Corners))]
    public void Blocks_lie_against_both_boards_of_a_corner(ClampKind kind, double angle)
    {
        var model = Build(Jig.Usual(JigKind.Clamping) with { Clamp = new() { Kind = kind, Angle = angle, Length = 70 } });
        double a = angle * Math.PI / 180;
        foreach (var part in model.Parts)
        {
            var mesh = Back(model, part.Assembled);
            foreach (var board in model.Jigs[0].Fittings) Assert.True(Shared(mesh, Back(model, board)) < .05, $"{part.Name} reaches into a board.");
            // A little further in, it meets both.
            double way = part.Name.Contains("outside") ? .3 : -.3;
            var pressed = JigModelBuilder.Moved(mesh, way * Math.Cos(a / 2) / Math.Sin(a / 2), way * 1, 0);
            Assert.All(model.Jigs[0].Fittings, board => Assert.True(Shared(pressed, Back(model, board)) > 1, $"{part.Name} does not touch a board."));
        }
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(false, 3)]
    [InlineData(true, -3)]
    public void The_gauge_shows_the_radius(bool isNarrow, double offset)
    {
        var model = Build(Jig.Usual(JigKind.RadiusGauge) with { Gauge = new() { IsNarrow = isNarrow, RodOffset = offset } });
        var mesh = Back(model, model.Parts[0].Assembled);
        // The caliper goes in from below, until its end is at 0.
        TriangleMesh Beam(double end) => Slab(Outlines.Rectangle(new(-offset - 8, -100, 16, 100 + end)), 2.5, 6.1);
        Assert.True(Shared(mesh, Beam(-.01)) < .01, "The caliper does not go in.");
        Assert.True(Shared(mesh, Beam(.5)) > .5, "The caliper has no stop.");
        // The rod is free, and ends at the curve.
        double factor = isNarrow ? 1 : 1 / (Math.Sqrt(2) - 1);
        Assert.Contains($"x {factor.ToString("0.###", CultureInfo.InvariantCulture)}", model.Jigs[0].Hints[0]);
        Assert.True(Shared(mesh, Slab(Outlines.Rectangle(new(-2, -1, 4, 60)), 2.5, 6.1)) < .01, "The rod has no room.");
        foreach (double radius in new[] { 12, 30, 49.0 })
        {
            double depth = radius / factor;
            TriangleMesh Disk(double r) => Slab(Outlines.Ellipse(new(-r, depth + radius - r, 2 * r, 2 * r), 360), 0, 8);
            Assert.True(Shared(mesh, Disk(radius - .05)) < .01, $"A curve of {radius} mm does not go in.");
            Assert.True(Shared(mesh, Disk(radius + .2)) > .05, $"The wings do not touch a curve of {radius} mm.");
        }
    }
}
