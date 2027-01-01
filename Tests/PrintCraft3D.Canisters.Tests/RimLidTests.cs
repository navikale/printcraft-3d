using PrintCraft3D.Canisters.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Canisters.Tests;

/// <summary>Lids of open containers, and settings that do not go together.</summary>
public class RimLidTests
{
    static readonly CanisterFrame Box = new() { Shape = BodyShape.Rectangle, Length = 160, Size = 120, CornerRadius = 16, IsOpen = true };
    static readonly WallPattern Plain = new() { Kind = PatternKind.None };
    static CanisterDesign Design(HingeSide side = HingeSide.None) => new() { Height = 60, Pattern = Plain, RimLid = new() { IsUsed = true, Hinge = side } };

    static CanisterModel AssertFits(CanisterFrame frame, CanisterDesign design)
    {
        var model = Check.Build(new() { Frame = frame, Canisters = new[] { design } });
        foreach (var part in model.Parts) Check.AssertClosed(part.Printed, part.Name);
        var lid = new Probe(model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled);
        foreach (var part in model.Parts.Where(p => p.Kind != PartKind.Lid)) Assert.True(Probe.Interference(new(part.Assembled), lid) < .03, $"The lid is in {part.Name}.");
        return model;
    }

    [Theory]
    [InlineData(HingeSide.Back, PatternKind.None, false)]
    [InlineData(HingeSide.Front, PatternKind.Ribs, true)]
    [InlineData(HingeSide.Left, PatternKind.Diamonds, false)]
    [InlineData(HingeSide.Right, PatternKind.HexHoles, false)]
    public void Lids_turn_at_the_chosen_side(HingeSide side, PatternKind pattern, bool isRaised)
    {
        var design = Design(side) with { Pattern = new() { Kind = pattern, IsRaised = isRaised, Size = 6 }, Dividers = new() { Columns = 3, Rows = 2, Drop = 0 } };
        var model = AssertFits(Box, design);
        var layout = new OpenLayout(model.Project.Frame, model.Project.Canisters[0]);
        Assert.NotNull(layout.Hinge);
        var opened = CanisterModelBuilder.Moved(model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled, 0, 0, 0);
        for (int i = 0; i < opened.Vertices.Count; i++) opened.Vertices[i] = layout.Hinge.Opened(opened.Vertices[i], side, layout.HingeAt, 100);
        Assert.True(Probe.Interference(new(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled), new(opened)) < .03);
        Assert.True(opened.Vertices.Max(v => v.Z) > 150);
    }

    [Theory]
    [InlineData(HingeSide.Back, LidLatchKind.Snap, PatternKind.None, false)]
    [InlineData(HingeSide.Right, LidLatchKind.Snap, PatternKind.Diamonds, false)]
    [InlineData(HingeSide.Front, LidLatchKind.SpringArm, PatternKind.Ribs, true)]
    [InlineData(HingeSide.Left, LidLatchKind.SpringArm, PatternKind.HexHoles, false)]
    [InlineData(HingeSide.Back, LidLatchKind.Lever, PatternKind.Diamonds, false)]
    [InlineData(HingeSide.Left, LidLatchKind.Lever, PatternKind.Ribs, true)]
    [InlineData(HingeSide.Right, LidLatchKind.Magnets, PatternKind.HexHoles, false)]
    [InlineData(HingeSide.Back, LidLatchKind.Magnets, PatternKind.Diamonds, false)]
    public void Latches_hold_the_lid_opposite_the_hinge(HingeSide side, LidLatchKind kind, PatternKind pattern, bool isRaised)
    {
        foreach (int count in new[] { 1, 2 })
        {
            var design = Design(side) with { Pattern = new() { Kind = pattern, IsRaised = isRaised, Size = 6 }, RimLid = new() { IsUsed = true, Hinge = side, Latch = new() { Kind = kind, Count = count } } };
            var model = AssertFits(Box, design);
            var layout = new OpenLayout(model.Project.Frame, model.Project.Canisters[0]);
            Assert.Equal(count, layout.LatchPlaces.Length);
            Assert.Equal(kind == LidLatchKind.Lever ? count : 0, model.Parts.Count(p => p.Kind == PartKind.Latch));
            Probe body = new(model.Parts.Single(p => p.Kind == PartKind.Canister).Assembled), lid = new(model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled);
            foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Latch)) Assert.True(Probe.Interference(new(part.Assembled), body) < .03);
            if (kind is LidLatchKind.Snap or LidLatchKind.SpringArm) Assert.True(Math.Max(Probe.Interference(body, lid, 1), Probe.Interference(body, lid, -1)) > .2);
        }
    }

    [Theory]
    [InlineData(BodyShape.Round)]
    [InlineData(BodyShape.Oval)]
    [InlineData(BodyShape.Fluted)]
    [InlineData(BodyShape.Polygon)]
    public void Loose_lids_fit_any_outline(BodyShape shape)
    {
        AssertFits(Box with { Shape = shape, Size = 100, Length = 130 }, Design() with { Form = BodyForm.Barrel, Compartments = 4 });
        AssertFits(Box with { Shape = shape, Size = 100, Length = 130 }, Design() with { Insert = new() { IsUsed = true } });
    }

    [Fact]
    public void Lids_and_hinges_give_way_with_a_reason()
    {
        CanisterModel Built(CanisterDesign d, CanisterFrame? f = null) => Check.Build(new() { Frame = f ?? Box, Canisters = new[] { d } });
        foreach (var design in new[] { Design() with { FrontHeight = 30 }, Design() with { Lean = 20 }, Design() with { ScrewHoles = 2 }, Design() with { Inner = new() { Side = InnerSide.Left } } })
        {
            var model = Built(design);
            Assert.DoesNotContain(model.Parts, p => p.Name.EndsWith("Canister lid"));
            Assert.Contains(model.Canisters[0].Notes, n => n.Contains("There is no lid"));
        }
        Assert.Contains(Built(Design(HingeSide.Back), Box with { Shape = BodyShape.Fluted }).Canisters[0].Notes, n => n.Contains("no hinge"));
        Assert.Contains(Built(Design(HingeSide.Front) with { Label = "oo" }).Canisters[0].Notes, n => n.Contains("no hinge"));
        foreach (var kind in Enum.GetValues<LidLatchKind>().Skip(1))
        {
            Assert.NotNull(Conflicts.Latch(Box, Design(), kind));
            Assert.Null(Conflicts.Latch(Box, Design(HingeSide.Back), kind));
            Assert.Equal(kind == LidLatchKind.Snap, Conflicts.Latch(Box, Design(HingeSide.Back) with { Label = "oo" }, kind) is null);
            Assert.Equal(kind == LidLatchKind.Snap, Conflicts.Latch(Box with { SideJoint = SideJoint.LeftOnly }, Design(HingeSide.Right), kind) is null);
        }
        Assert.NotNull(Conflicts.Hinge(Box with { SideJoint = SideJoint.Both }, Design(), HingeSide.Left));
        Assert.Null(Conflicts.Hinge(Box with { SideJoint = SideJoint.Both }, Design(), HingeSide.Back));
    }

    [Fact]
    public void Ready_made_sets_have_no_conflicts()
    {
        foreach (var set in CanisterSets.All)
        {
            var p = ProjectLimits.Apply(set.Create());
            Assert.True(p.Frame.SideJoint == SideJoint.None || Conflicts.SideJoint(p) is null, set.Name);
            Assert.True(!p.Frame.HasBaseRing || Conflicts.BaseRing(p) is null, set.Name);
            foreach (var c in p.Canisters)
            {
                var reasons = new[]
                {
                    Conflicts.Form(p.Frame, c, c.Form), c.Twist != 0 ? Conflicts.Twist(p.Frame, c) : null, p.Frame.IsOpen && c.Lean > 0 ? Conflicts.Lean(p.Frame, c) : null, Conflicts.Pattern(c, c.Pattern.Kind), c.HasLabel ? Conflicts.Label(p.Frame, c, c.LabelStyle) : null,
                    c.Insert.IsUsed ? Conflicts.Block(p.Frame, c) : null, c.TabLength > 0 || c.ScrewHoles > 0 ? Conflicts.Mounting(p.Frame, c, c.ScrewHoles > 0) : null, c.Feet.Count > 0 ? Conflicts.Feet(p.Frame) : null
                };
                Assert.True(reasons.All(r => r is null), $"{set.Name}, {c.Name}: {string.Join(" ", reasons)}");
            }
        }
    }
}
