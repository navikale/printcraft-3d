using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HingedBoxes.Tests;

/// <summary>Hinges at any side of a box, with every kind of latch at the opposite one.</summary>
public class HingeSideTests
{
    static readonly HingedModelBuilder Builder = new(new BlockText());
    static HingedModel Build(HingedBox box, SideJoint joint = SideJoint.None) => Builder.Build(ProjectLimits.Apply(new() { Boxes = new[] { box }, SideJoint = joint }));

    public static IEnumerable<object[]> All => from side in new[] { HingeSide.Back, HingeSide.Front, HingeSide.Left, HingeSide.Right } from kind in Enum.GetValues<LidLatchKind>() select new object[] { side, kind };

    [Theory, MemberData(nameof(All))]
    public void Boxes_open_and_close_at_any_side(HingeSide side, LidLatchKind kind)
    {
        foreach (bool hasGasket in new[] { true, false })
        {
            var model = Build(new()
            {
                Width = 130, Depth = 100, HingeSide = side, LatchKind = kind, HasGasket = hasGasket, LatchWidth = 18, Label = "oo", LabelStyle = LabelStyle.Insert, LabelWidth = 24, HasBaseRing = true, BaseRingHeight = 5, Lid = new() { Overhang = 2, Grip = LidGrip.Ribs },
                Insert = new() { Kind = InsertKind.Compartments, Columns = 3, Rows = 3 }
            });
            Assert.DoesNotContain(model.Boxes[0].Notes, n => n.Contains("no ") || n.Contains("Too large"));
            foreach (var part in model.Parts.DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, part.Name);
            var layout = new BoxLayout(model.Project.Boxes[0]);
            Assert.Equal(kind, layout.LatchKind);
            Assert.Equal(kind == LidLatchKind.Lever, model.Parts.Any(p => p.Kind == PartKind.Latch));
            TriangleMesh Of(PartKind k) => model.Parts.First(p => p.Kind == k).Assembled;
            Probe body = new(Of(PartKind.Base)), lid = new(Of(PartKind.Lid));
            Assert.True(Probe.Interference(body, lid) < .02, "The closed lid is in the base.");
            foreach (double angle in new[] { 20, 60, HingedModelBuilder.OpenAngle })
                Assert.True(Probe.Interference(body, new(HingedModelBuilder.Transformed(Of(PartKind.Lid), v => layout.Opened(v, angle)))) < .03, $"The lid meets the base at {angle}°.");
            foreach (var other in new[] { PartKind.LabelInsert, PartKind.BaseRing }) Assert.True(Probe.Interference(body, new(Of(other))) < .05 && Probe.Interference(lid, new(Of(other))) < .05, $"{other} is in the box.");
            if (hasGasket)
            {
                Assert.True(Probe.Interference(body, new(Of(PartKind.Gasket))) < .02, "Something is in the groove of the gasket.");
                Assert.InRange(Probe.Interference(lid, new(Of(PartKind.Gasket))), .1, .5);
            }
            // Lifting the lid a little meets what holds it.
            if (kind is LidLatchKind.Snap or LidLatchKind.SpringArm)
            {
                double Held(double up) => Enumerable.Range(-300, 600).Select(k => layout.Turn(layout.LatchPlace(k * .03, 0, layout.Latches[0].Middle))).Max(q => body.Column(q.X, q.Y).DefaultIfEmpty((-9.0, -9.0)).Max(a => lid.Column(q.X, q.Y).Select(b => Math.Min(a.Item2, b.To + up) - Math.Max(a.Item1, b.From + up)).DefaultIfEmpty(0).Max()));
                Assert.True(Held(0) < .02 && Held(kind == LidLatchKind.Snap ? .5 : 1) > .2, "Nothing holds the lid.");
            }
            // The open lid is beyond its side.
            var open = model.Parts.Single(p => p.Kind == PartKind.Lid).Opened.Vertices;
            Assert.True(side switch { HingeSide.Back => open.Min(v => v.Y) > 40, HingeSide.Front => open.Max(v => v.Y) < -40, HingeSide.Left => open.Max(v => v.X) < -50, _ => open.Min(v => v.X) > 50 });
            foreach (var place in new[] { HingeSide.Left, HingeSide.Right, HingeSide.Front, HingeSide.Back })
                Assert.True(model.Parts.Where(p => p.IsPrinted && p.Kind is PartKind.Base or PartKind.Lid).SelectMany(p => p.Assembled.Vertices).Max(v => place switch { HingeSide.Left => -v.X, HingeSide.Right => v.X, HingeSide.Front => -v.Y, _ => v.Y }) < layout.Extent(place) + (place == HingeSide.Front ? 6 : .1), $"Something stands out at the {place}.");
        }
    }

    [Fact]
    public void Two_magnets_or_arms_have_their_places()
    {
        foreach (var kind in new[] { LidLatchKind.Snap, LidLatchKind.SpringArm, LidLatchKind.Magnets })
            foreach (var side in new[] { HingeSide.Back, HingeSide.Right })
            {
                var layout = new BoxLayout(Build(new() { Width = 200, Depth = 160, HingeSide = side, LatchKind = kind, Latches = 2 }).Project.Boxes[0]);
                Assert.Equal((2, kind), (layout.Latches.Count, layout.LatchKind));
            }
    }

    [Fact]
    public void What_has_no_room_gives_way_with_a_reason()
    {
        var low = Build(new() { BaseHeight = 8, LidHeight = 9, LatchKind = LidLatchKind.SpringArm });
        Assert.Contains(low.Boxes[0].Notes, n => n.Contains("no latch") && n.Contains("base height"));
        Assert.NotNull(Conflicts.Latch(low.Project.Boxes[0], LidLatchKind.Magnets));
        Assert.Null(Conflicts.Latch(low.Project.Boxes[0], LidLatchKind.Lever));
        var joined = Build(new() { HingeSide = HingeSide.Left }, SideJoint.Both);
        Assert.NotNull(Conflicts.SideJoint(joined.Project));
        Assert.Contains(joined.Boxes[0].Notes, n => n.Contains("no joint"));
        Assert.NotNull(Conflicts.HingeSide(joined.Project, joined.Project.Boxes[0], HingeSide.Right));
        Assert.Null(Conflicts.HingeSide(joined.Project, joined.Project.Boxes[0], HingeSide.Front));
    }
}

/// <summary>Apart from the others, so they run at the same time.</summary>
public class HingeSideRandomTests
{
    static HingedModel Build(HingedBox box) => new HingedModelBuilder(new BlockText()).Build(ProjectLimits.Apply(new() { Boxes = new[] { box } }));

    [Fact]
    public void Random_boxes_with_any_latch_are_printable()
    {
        Parallel.For(0, 80, new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
        {
            var r = new Random(seed);
            double Between(double low, double high) => low + r.NextDouble() * (high - low);
            var box = new HingedBox
            {
                Width = Between(20, 300), Depth = Between(20, 250), BaseHeight = Between(5, 90), LidHeight = Between(5, 60), CornerRadius = Between(0, 60), Wall = Between(1, 7), Bevel = Between(0, 9), HasGasket = r.Next(2) == 0, GasketWidth = Between(1, 7),
                HingeSide = (HingeSide)r.Next(5), LatchKind = (LidLatchKind)r.Next(5), Hinges = r.Next(1, 3), Latches = r.Next(1, 3), LatchWidth = Between(5, 60), Screw = Between(1, 7), MagnetDiameter = Between(1, 14), MagnetThickness = Between(0, 6), Label = r.Next(2) == 0 ? "oo" : "", LabelStyle = (LabelStyle)r.Next(2), HasBaseRing = r.Next(2) == 0
            };
            try
            {
                var model = Build(box);
                foreach (var part in model.Parts.Where(p => p.IsPrinted).DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, part.Name);
                Assert.True(Probe.Interference(new(model.Parts.Single(p => p.Kind == PartKind.Base).Assembled), new(model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled), samples: 8000) < .03);
                Assert.Equal(model.Project.Boxes, ProjectLimits.Apply(model.Project).Boxes);
            }
            catch (Exception ex) { throw new Exception($"Seed {seed} {box.LatchKind} {box.HingeSide}: {ex.Message}", ex); }
        });
    }
}
