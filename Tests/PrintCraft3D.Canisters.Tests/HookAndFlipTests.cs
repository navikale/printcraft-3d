using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Hooks at the back, lids that flip, and the pins of lids.</summary>
public class HookAndFlipTests : HingedLidCases
{
    static CanisterFrame Frame(BodyShape shape) => new() { Shape = shape, Length = 140, Size = 110, CornerRadius = 14, IsOpen = true };

    [Theory]
    [InlineData(BodyShape.Rectangle, true)]
    [InlineData(BodyShape.Round, true)]
    [InlineData(BodyShape.Rectangle, false)]
    [InlineData(BodyShape.Round, false)]
    public void Lids_flip_between_the_walls(BodyShape shape, bool isOpen)
    {
        var design = new CanisterDesign { Name = "A", Height = 100, Pattern = Plain, RimLid = new() { IsUsed = true, Flip = new() { IsUsed = isOpen }, Finish = new() { Text = "oo" } } };
        var project = ProjectLimits.Apply(new() { Frame = Frame(shape) with { IsOpen = isOpen, IsStack = false }, Lid = new() { Flip = new() { IsUsed = !isOpen }, Text = "oo" }, Canisters = new[] { design } });
        Assert.Null(Conflicts.Flip(project, 0));
        var model = Check.Build(project);
        AssertApart(model);
        Assert.Equal(2, model.Parts.Count(p => p.Kind == PartKind.Pin));
        var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
        Assert.True(Probe.Interference(new(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled), new(lid.Opened!)) < .03, "The open lid is in the canister.");
    }

    [Theory]
    [InlineData(BodyShape.Rectangle, true, HookKind.Loose)]
    [InlineData(BodyShape.Round, true, HookKind.Loose)]
    [InlineData(BodyShape.Round, false, HookKind.Loose)]
    [InlineData(BodyShape.Rectangle, true, HookKind.Pegboard)]
    [InlineData(BodyShape.Round, false, HookKind.Pegboard)]
    [InlineData(BodyShape.Rectangle, false, HookKind.Cleat)]
    [InlineData(BodyShape.Round, true, HookKind.Cleat)]
    [InlineData(BodyShape.Rectangle, false, HookKind.Fixed)]
    [InlineData(BodyShape.Round, true, HookKind.Fixed)]
    public void Hooks_hold_at_the_back(BodyShape shape, bool isOpen, HookKind kind)
    {
        var project = ProjectLimits.Apply(new() { Frame = Frame(shape) with { IsOpen = isOpen, IsStack = false }, Canisters = new[] { new CanisterDesign { Name = "A", Height = 90, Pattern = Plain, Hooks = new() { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 20 } } } });
        Assert.Null(Conflicts.Hooks(project, 0));
        var model = Check.Build(project);
        AssertApart(model);
        Assert.Equal(kind == HookKind.Fixed ? 0 : shape == BodyShape.Round ? 1 : 2, model.Parts.Count(p => p.Kind == PartKind.Hook));
    }

    [Fact]
    public void Hinges_come_with_their_pins()
    {
        var model = Check.Build(new() { Frame = Frame(BodyShape.Rectangle), Canisters = new[] { new CanisterDesign { Name = "A", Height = 90, Pattern = Plain, RimLid = new() { IsUsed = true, Hinge = HingeSide.Back } } } });
        AssertApart(model);
        Assert.Contains(model.Parts, p => p.Kind == PartKind.Pin);
    }

    public static IEnumerable<object[]> Mountings => from kind in new[] { HookKind.Keyholes, HookKind.Magnets, HookKind.PlateSides } from shape in new[] { BodyShape.Rectangle, BodyShape.Round } from isOpen in new[] { true, false }
        where kind != HookKind.PlateSides || shape == BodyShape.Rectangle select new object[] { kind, shape, isOpen };

    [Theory]
    [MemberData(nameof(Mountings))]
    public void Canisters_can_be_mounted_on_a_wall(HookKind kind, BodyShape shape, bool isOpen)
    {
        foreach (var pattern in new[] { Plain, new WallPattern { Kind = PatternKind.CircleHoles, Size = 6, Bottom = 4, Top = 4 }, new WallPattern { Kind = PatternKind.Leather, Size = 24, Depth = .8, IsRaised = true } })
        {
            var project = ProjectLimits.Apply(new() { Frame = Frame(shape) with { IsOpen = isOpen, IsStack = false }, Lid = new() { Overhang = 2 }, Canisters = new[] { new CanisterDesign { Name = "A", Height = 100, Pattern = pattern, Hooks = new() { Kind = kind } } } });
            Assert.Null(Conflicts.Hooks(project, 0));
            var model = Check.Build(project);
            AssertApart(model);
            var body = model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled;
            // What is on the wall stands out furthest, also beyond the lid.
            Assert.All(model.Parts.Where(p => p.Kind == PartKind.Lid), lid => Assert.True(lid.Assembled.Vertices.Max(v => v.Y) < body.Vertices.Max(v => v.Y)));
            Assert.Equal(kind == HookKind.PlateSides, body.Vertices.Max(v => v.X) > 84);
        }
    }

    [Fact]
    public void A_plate_goes_above_open_containers_only()
    {
        var design = new CanisterDesign { Name = "A", Height = 90, Pattern = Plain, Hooks = new() { Kind = HookKind.PlateAbove, Count = 3, Screw = 5 } };
        var open = ProjectLimits.Apply(new() { Frame = Frame(BodyShape.Rectangle), Canisters = new[] { design } }).Canisters[0];
        Assert.Equal((3, 5.0, HookKind.None), (open.ScrewHoles, open.ScrewDiameter, open.Hooks.Kind));
        Assert.Contains("lid", Conflicts.Hooks(ProjectLimits.Apply(new() { Frame = Frame(BodyShape.Rectangle) with { IsOpen = false }, Canisters = new[] { design } }), 0));
        Assert.NotNull(Conflicts.Hooks(ProjectLimits.Apply(new() { Frame = Frame(BodyShape.Round), Canisters = new[] { design } }), 0));
        Assert.NotNull(Conflicts.Hooks(ProjectLimits.Apply(new() { Frame = Frame(BodyShape.Round), Canisters = new[] { design with { Hooks = new() { Kind = HookKind.PlateSides } } } }), 0));
    }

    public static IEnumerable<object[]> Hinged => from kind in new[] { HookKind.Loose, HookKind.Keyholes, HookKind.Magnets, HookKind.PlateSides, HookKind.Pegboard, HookKind.Cleat } from shape in new[] { BodyShape.Rectangle, BodyShape.Round } from depth in new[] { 0.0, 30 }
        where kind != HookKind.PlateSides || shape == BodyShape.Rectangle select new object[] { kind, shape, depth };

    /// <summary>The hinge is above the mounting, and that of a deep lid at its upper edge, so that the lid opens before the wall.</summary>
    [Theory]
    [MemberData(nameof(Hinged))]
    public void Hinged_lids_open_before_the_wall(HookKind kind, BodyShape shape, double depth)
    {
        foreach (bool isOpen in new[] { true, false })
        {
            var hooks = new HookDesign { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 12 };
            var latch = new LidLatchDesign { Kind = depth > 0 ? LidLatchKind.Magnets : LidLatchKind.Snap };
            var project = ProjectLimits.Apply(new()
            {
                Frame = Frame(shape) with { IsOpen = isOpen, IsStack = false, EdgeRadius = depth > 0 ? 6 : 0 }, Lid = new() { Hinge = HingeSide.Back, Depth = depth, Latch = latch },
                Canisters = new[] { new CanisterDesign { Name = "A", Height = 110, Pattern = Plain, Hooks = hooks, RimLid = new() { IsUsed = true, Hinge = HingeSide.Back, Depth = depth, Latch = latch } } }
            });
            Assert.Null(Conflicts.Hooks(project, 0));
            var model = Check.Build(project);
            AssertApart(model);
            Assert.DoesNotContain(model.Canisters[0].Notes, n => n.Contains("no hinge") || n.Contains("no latch") || n.Contains("There are no"));
            var body = model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled;
            var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
            var layout = isOpen ? new PrintCraft3D.Canisters.Geometry.OpenLayout(project.Frame, project.Canisters[0]) : HingedLids.Of(project, 0)!;
            bool isOnWall = kind != HookKind.Loose;
            Assert.Equal(depth > 0 && isOnWall, layout.Hinge!.Raise > 0);
            Probe standing = new(body);
            var found = PrintCraft3D.Canisters.Geometry.OpenLayout.FindHooks(layout.Frame, layout.Design, 0);
            double wall = found.Place(found.Shape.Face, 0, 0).Y;
            foreach (double angle in new[] { 1.0, 3, 8, 25, 60, 90 })
            {
                var turned = new TriangleMesh();
                turned.Vertices.AddRange(lid.Assembled.Vertices.Select(v => layout.Hinge.Opened(v, HingeSide.Back, layout.HingeAt, angle)));
                turned.Faces.AddRange(lid.Assembled.Faces);
                turned.SolidStarts.AddRange(lid.Assembled.SolidStarts);
                // Ridges of a flat lid have to click first.
                if (depth > 0 || angle > 5) Assert.True(Probe.Interference(standing, new(turned), samples: 12000) < .05, $"The lid meets the canister at {angle}°.");
                if (isOnWall) Assert.True(turned.Vertices.Max(v => v.Y) < wall, $"The lid meets the wall at {angle}°.");
            }
        }
    }

    [Fact]
    public void Lids_that_cannot_turn_before_a_wall_are_told()
    {
        static CanisterProject With(double depth, LidLatchKind latch = LidLatchKind.None) => ProjectLimits.Apply(new()
        {
            Frame = Frame(BodyShape.Rectangle), Canisters = new[] { new CanisterDesign { Name = "A", Height = 110, Pattern = Plain, Hooks = new() { Kind = HookKind.Keyholes }, RimLid = new() { IsUsed = true, Hinge = HingeSide.Back, Depth = depth, Latch = new() { Kind = latch } } } }
        });
        Assert.Contains("too high", Conflicts.Hooks(With(100), 0));
        Assert.Null(Conflicts.Hooks(With(30), 0));
        Assert.Contains("jam", Conflicts.Latch(With(30).Frame, With(30).Canisters[0], LidLatchKind.Snap));
        Assert.Contains("below the hinge", Conflicts.Hooks(With(0) with { Canisters = new[] { With(0).Canisters[0] with { Height = 30 } } }, 0));
    }
}
