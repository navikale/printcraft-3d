using PrintCraft3D.Canisters.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Deep hinged lids, round ends, soft edges, and patterns of the front and the back.</summary>
public class DeepLidTests
{
    static readonly CanisterFrame Pill = new() { Shape = BodyShape.Rectangle, Length = 74, Size = 36, CornerRadius = 18, IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true, EdgeRadius = 7 };
    static readonly WallPattern Y = new() { Kind = PatternKind.Tripods, Size = 27, Depth = .9, IsRaised = true, Faces = PatternFaces.FrontAndBack, Bottom = 7, Top = 1 };

    static void AssertOpens(CanisterModel model)
    {
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        Probe body = new(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled);
        var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
        double closed = Probe.Interference(body, new(lid.Assembled), samples: 12000), open = Probe.Interference(body, new(lid.Opened!), samples: 12000);
        Assert.True(closed < .03, $"The closed lid is {closed:0.###} in the canister.");
        Assert.True(open < .03, $"The open lid is {open:0.###} in the canister.");
    }

    public static IEnumerable<object[]> All => from side in new[] { HingeSide.Back, HingeSide.Front, HingeSide.Left, HingeSide.Right } from kind in Enum.GetValues<LidLatchKind>() select new object[] { side, kind };

    [Theory, MemberData(nameof(All))]
    public void Deep_lids_open_at_any_side(HingeSide side, LidLatchKind kind)
    {
        foreach (var frame in new[] { Pill, Pill with { Length = 100, Size = 80, CornerRadius = 12, EdgeRadius = 4 } })
        {
            var model = Check.Build(new() { Frame = frame, Lid = new() { Hinge = side, Depth = 30, Latch = new() { Kind = kind, Width = 14 } }, Canisters = new[] { new CanisterDesign { Height = 80, Pattern = Y } } });
            Assert.DoesNotContain(model.Canisters[0].Notes, n => n.Contains("no hinge"));
            AssertOpens(model);
            double top = model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled.Vertices.Max(v => v.Z);
            Assert.InRange(top, 110, 114);
        }
    }

    [Theory, InlineData(BodyShape.Round), InlineData(BodyShape.Oval), InlineData(BodyShape.Polygon)]
    public void Curved_walls_have_hinges_too(BodyShape shape)
    {
        foreach (double depth in new[] { 0.0, 25 })
        {
            var model = Check.Build(new() { Frame = Pill with { Shape = shape, Length = 110, Size = 84, Sides = 4, CornerRadius = 8, EdgeRadius = 0 }, Lid = new() { Hinge = HingeSide.Back, Depth = depth, Latch = new() { Kind = LidLatchKind.Snap } }, Canisters = new[] { new CanisterDesign { Height = 70, Pattern = new() { Kind = PatternKind.None } } } });
            Assert.DoesNotContain(model.Canisters[0].Notes, n => n.Contains("no hinge"));
            AssertOpens(model);
        }
    }

    [Fact]
    public void The_pocket_case_is_like_its_picture()
    {
        var model = Check.Build(CanisterSets.All.Single(s => s.Name == "Hinged pocket case").Create());
        AssertOpens(model);
        var (project, notes) = (model.Project, model.Canisters[0].Notes);
        Assert.Equal((18.0, 7.0, 34.0), (project.Frame.CornerRadius, project.Frame.EdgeRadius, project.Lid.Depth));
        Assert.DoesNotContain(notes, n => n.Contains("no hinge") || n.Contains("no latch"));
        var body = model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled.Vertices;
        // The pattern stands out at the front only, and the bottom is narrower than the wall above.
        Assert.InRange(body.Where(v => Math.Abs(v.X) < 15 && v.Z is > 20 and < 100).Max(v => -v.Y), 18.6, 18.95);
        Assert.InRange(body.Where(v => v.Z is > 20 and < 60).Max(v => v.X), 36.9, 37.05);
        Assert.True(body.Where(v => v.Z < .01).Max(v => v.X) < 35.5);
    }

    [Fact]
    public void Interlocking_shapes_fill_the_wall()
    {
        int high = 0, count = 0;
        for (double u = 0; u < 1; u += .01)
            for (double v = 0; v < 1.2; v += .01)
            {
                double at = Patterns.Wall(PatternKind.Tripods, u, v);
                Assert.InRange(at, 0, 1);
                Assert.Equal(at, Patterns.Wall(PatternKind.Tripods, u + 1, v), 6);
                count++;
                if (at > .4) high++;
            }
        Assert.InRange(high / (double)count, .6, .95);
    }

    [Fact]
    public void Random_soft_edges_and_deep_lids_are_closed()
    {
        Parallel.For(0, 40, seed =>
        {
            var r = new Random(seed);
            var kinds = Enum.GetValues<PatternKind>();
            var project = new CanisterProject
            {
                Frame = new() { Shape = Enum.GetValues<BodyShape>()[r.Next(Enum.GetValues<BodyShape>().Length)], Length = 50 + r.Next(100), Size = 30 + r.Next(80), CornerRadius = r.Next(50), Sides = r.Next(3, 9), EdgeRadius = r.Next(14), IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true, IsOpen = r.Next(4) == 0 },
                Lid = new() { Hinge = (HingeSide)r.Next(5), Depth = r.Next(60), Thickness = 1 + r.NextDouble() * 3, Latch = new() { Kind = (LidLatchKind)r.Next(5) } },
                Canisters = new[] { new CanisterDesign { Height = 30 + r.Next(100), Pattern = new() { Kind = kinds[r.Next(kinds.Length)], Size = 4 + r.Next(25), Depth = r.NextDouble() * 2, IsRaised = r.Next(2) == 0, Faces = (PatternFaces)r.Next(2), Bottom = r.Next(10), Top = r.Next(5) }, RimLid = new() { IsUsed = r.Next(2) == 0, Depth = r.Next(40), Hinge = (HingeSide)r.Next(5) } } }
            };
            foreach (var part in Check.Build(project).Parts) Check.AssertClosed(part.Printed, $"{seed} {part.Name}");
        });
    }
}
