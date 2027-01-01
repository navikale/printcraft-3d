using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Hinged lids of jars, of the top canister of a stack, and of inner bins.</summary>
public abstract class HingedLidCases
{
    protected static readonly CanisterFrame Jar = new() { Shape = BodyShape.Rectangle, Length = 110, Size = 90, CornerRadius = 12, IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true };
    protected static readonly WallPattern Plain = new() { Kind = PatternKind.None };

    static TriangleMesh Opened(TriangleMesh lid, Func<V3, V3> turn)
    {
        var mesh = CanisterModelBuilder.Moved(lid, 0, 0, 0);
        for (int i = 0; i < mesh.Vertices.Count; i++) mesh.Vertices[i] = turn(mesh.Vertices[i]);
        return mesh;
    }

    protected static void AssertApart(CanisterModel model)
    {
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        var probes = model.Parts.Select(p => (p.Name, Probe: new Probe(p.Assembled))).ToList();
        for (int i = 0; i < probes.Count; i++)
            for (int k = 0; k < i; k++) Assert.True(Probe.Interference(probes[i].Probe, probes[k].Probe, samples: 12000) < .03, $"{probes[i].Name} is in {probes[k].Name}.");
    }

    protected static void AssertJarsOpen(HingeSide side, LidLatchKind kind)
    {
        foreach (var frame in new[] { Jar, Jar with { IsStack = true, HasSeparateFloor = true, HasBaseRing = true }, Jar with { Joint = JointKind.Thread, HasShapedNeck = false, IsStack = true, Shape = BodyShape.Polygon, Sides = 4 } })
        {
            var design = new CanisterDesign { Name = "A", Height = 65, Pattern = Plain };
            var model = Check.Build(new()
            {
                Frame = frame, Lid = new() { Hinge = side, Latch = new() { Kind = kind }, Text = "oo" },
                Canisters = new[] { design, design with { Name = "B", Pattern = new() { Kind = PatternKind.Ribs, Size = 6 }, Compartments = 3 } }
            });
            int top = model.Project.Canisters.Count - 1;
            Assert.DoesNotContain(model.Canisters[top].Notes, n => n.Contains("no hinge") || n.Contains("no latch"));
            AssertApart(model);
            var rim = HingedLids.Of(model.Project, top)!;
            Assert.Equal(kind, rim.Latch?.Kind ?? LidLatchKind.None);
            Assert.Equal(kind == LidLatchKind.Lever, model.Parts.Any(p => p.Kind == PartKind.Latch && p.Owner == top));
            var (body, lid) = (model.Parts.Single(p => p.Kind == PartKind.Canister && p.Owner == top).Assembled, model.Parts.Single(p => p.Kind == PartKind.Lid && p.Owner == top).Assembled);
            double x = frame.IsStack ? 0 : top * CanisterModelBuilder.Spacing(model.Project), z = frame.IsStack ? 65 * top : 0;
            var at = new V3(rim.HingeAt.X + x, rim.HingeAt.Y, rim.HingeAt.Z + z);
            var open = Opened(lid, v => rim.Hinge!.Opened(v, side, at, 100));
            Assert.True(Probe.Interference(new(body), new(open)) < .03, "The open lid is in the canister.");
            Assert.True(open.Vertices.Max(v => v.Z) > z + 65 + 70);
            // The canister below keeps its neck, and this one has none.
            Assert.Equal(0, HingedLids.Neck(model.Project, top));
            if (frame.IsStack) Assert.True(HingedLids.Neck(model.Project, 0) > 0);
        }
    }

    protected static void AssertInnerBinsOpen(HingeSide side, LidLatchKind kind)
    {
        foreach (var place in new[] { InnerSide.Left, InnerSide.Right })
        {
            var frame = new CanisterFrame { Shape = BodyShape.Rectangle, Length = 180, Size = 110, CornerRadius = 10, IsOpen = true };
            var design = new CanisterDesign
            {
                Height = 70, FrontHeight = 45, Pattern = Plain,
                Inner = new() { Side = place, Width = 80, IsLevel = true, HasLid = true, Hinge = side, Latch = new() { Kind = kind }, Dividers = kind == LidLatchKind.Magnets ? new() : new() { Columns = 2, Drop = 0 } }
            };
            var model = Check.Build(new() { Frame = frame, Canisters = new[] { design } });
            AssertApart(model);
            var inner = new OpenLayout(model.Project.Frame, model.Project.Canisters[0]).Inner()!;
            var hinge = inner.Turning!;
            // Arms and levers have room only at the side that faces the rest of the container.
            bool isFree = kind is not (LidLatchKind.SpringArm or LidLatchKind.Lever) || side == (place == InnerSide.Left ? HingeSide.Left : HingeSide.Right);
            Assert.Equal(isFree ? kind : LidLatchKind.None, hinge.Latch?.Kind ?? LidLatchKind.None);
            Assert.Equal(!isFree, model.Canisters[0].Notes.Any(n => n.Contains("no latch")));
            var lid = model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled;
            var at = new V3(hinge.At.X + inner.Middle, hinge.At.Y, hinge.At.Z);
            var open = new Probe(Opened(lid, v => hinge.Shape.Opened(v, side, at, 95)));
            foreach (var part in model.Parts.Where(p => p.Kind is PartKind.Canister or PartKind.InnerBin)) Assert.True(Probe.Interference(new(part.Assembled), open) < .03, $"The open lid is in {part.Name}.");
        }
    }
}

// A class for each side, so they run at the same time.
public class JarHingeAtBackTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Jars_and_stacks_open(LidLatchKind kind) => AssertJarsOpen(HingeSide.Back, kind);
}

public class InnerHingeAtBackTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Lids_of_inner_bins_open(LidLatchKind kind) => AssertInnerBinsOpen(HingeSide.Back, kind);
}

public class JarHingeAtFrontTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Jars_and_stacks_open(LidLatchKind kind) => AssertJarsOpen(HingeSide.Front, kind);
}

public class InnerHingeAtFrontTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Lids_of_inner_bins_open(LidLatchKind kind) => AssertInnerBinsOpen(HingeSide.Front, kind);
}

public class JarHingeAtLeftTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Jars_and_stacks_open(LidLatchKind kind) => AssertJarsOpen(HingeSide.Left, kind);
}

public class InnerHingeAtLeftTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Lids_of_inner_bins_open(LidLatchKind kind) => AssertInnerBinsOpen(HingeSide.Left, kind);
}

public class JarHingeAtRightTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Jars_and_stacks_open(LidLatchKind kind) => AssertJarsOpen(HingeSide.Right, kind);
}

public class InnerHingeAtRightTests : HingedLidCases
{
    [Theory]
    [InlineData(LidLatchKind.None)]
    [InlineData(LidLatchKind.Snap)]
    [InlineData(LidLatchKind.SpringArm)]
    [InlineData(LidLatchKind.Lever)]
    [InlineData(LidLatchKind.Magnets)]
    public void Lids_of_inner_bins_open(LidLatchKind kind) => AssertInnerBinsOpen(HingeSide.Right, kind);
}

public class HingedLidTests : HingedLidCases
{
    [Fact]
    public void Hinges_give_way_to_a_neck_with_a_reason()
    {
        CanisterModel Built(CanisterFrame f, CanisterDesign d, HingeSide side = HingeSide.Back) => Check.Build(new() { Frame = f, Lid = new() { Hinge = side }, Canisters = new[] { d } });
        foreach (var model in new[]
        {
            Built(Jar with { Shape = BodyShape.Fluted, Size = 90, HasShapedNeck = false }, new() { Pattern = Plain }), Built(Jar with { HasShapedNeck = false, Joint = JointKind.Thread }, new() { Pattern = Plain, Twist = 60 }),
            Built(Jar, new() { Pattern = Plain, Label = "oo" }, HingeSide.Front), Built(Jar with { SideJoint = SideJoint.Both }, new() { Pattern = Plain }, HingeSide.Left)
        })
        {
            Assert.True(model.Canisters[0].Notes.Any(n => n.Contains("no hinge")), $"{model.Project.Frame.Shape} {model.Project.Canisters[0].Twist} {model.Project.Canisters[0].Label} {model.Project.Frame.SideJoint}: {string.Join(" ", model.Canisters[0].Notes)}");
            Assert.True(HingedLids.Neck(model.Project, 0) > 0);
        }
        // Projects without the setting keep their neck.
        Assert.Equal(HingeSide.None, CanisterJson.Deserialize(CanisterJson.Serialize(new() { Frame = Jar, Canisters = new CanisterDesign[] { new() } })).Lid.Hinge);
        Assert.NotNull(Conflicts.SideJoint(ProjectLimits.Apply(new() { Frame = Jar, Lid = new() { Hinge = HingeSide.Left }, Canisters = new CanisterDesign[] { new() { Pattern = Plain } } })));
    }

    [Fact]
    public void Random_canisters_with_hinged_lids_are_printable()
    {
        Parallel.For(0, 40, new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4) }, seed =>
        {
            var r = new Random(seed);
            double Between(double low, double high) => low + r.NextDouble() * (high - low);
            var project = new CanisterProject
            {
                Frame = Jar with { Length = Between(35, 200), Size = Between(35, 160), CornerRadius = Between(0, 40), Wall = Between(1, 5), IsStack = r.Next(2) == 0, HasSeparateFloor = r.Next(2) == 0, HasShapedNeck = r.Next(2) == 0, HasBaseRing = r.Next(2) == 0, IsStraightInside = r.Next(2) == 0, Joint = (JointKind)r.Next(4) },
                Lid = new() { Hinge = (HingeSide)r.Next(1, 5), Thickness = Between(1, 6), Latch = new() { Kind = (LidLatchKind)r.Next(5), Count = r.Next(1, 3), Width = Between(16, 60) } },
                Canisters = Enumerable.Range(0, r.Next(1, 3)).Select(i => new CanisterDesign { Name = $"C{i}", Height = Between(20, 120), Pattern = new() { Kind = (PatternKind)r.Next(16) }, Compartments = r.Next(5) }).ToArray()
            };
            try { AssertApart(Check.Build(project)); }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }
}
