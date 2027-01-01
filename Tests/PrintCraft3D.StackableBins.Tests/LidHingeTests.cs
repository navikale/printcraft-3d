using PrintCraft3D.Commands;
using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Lids on hinges, and settings that do not go together.</summary>
public class LidHingeTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());

    static StackProject Project(HingeSide side, double lip = 1.2, LatchSides latches = LatchSides.None, double thickness = 2, double overhang = 0, bool hasFront = false) => ProjectLimits.Apply(new()
    {
        Frame = new() { Latches = latches, LipWidth = lip },
        Bins = new BinDesign[] { new() { Lid = new() { Style = LidStyle.Flat, Hinge = side, Thickness = thickness, Finish = new() { Overhang = overhang } }, Front = new() { IsUsed = hasFront } } }
    });

    [Theory]
    [InlineData(HingeSide.Back)]
    [InlineData(HingeSide.Front, 0)]
    [InlineData(HingeSide.Left, 4, LatchSides.FrontAndBack)]
    [InlineData(HingeSide.Right, 1.2, LatchSides.None, 6, 3)]
    [InlineData(HingeSide.Back, 1.2, LatchSides.LeftAndRight)]
    [InlineData(HingeSide.Back, 1.2, LatchSides.LeftAndRight, 2, 0, true)]
    public void Lids_turn_at_the_chosen_side(HingeSide side, double lip = 1.2, LatchSides latches = LatchSides.None, double thickness = 2, double overhang = 0, bool hasFront = false)
    {
        var model = Builder.Build(Project(side, lip, latches, thickness, overhang, hasFront));
        Assert.DoesNotContain(model.Bins[0].Notes, n => n.Contains("no hinge"));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        var (bin, lid) = (model.Parts.Single(p => p.Kind == PartKind.Bin).Assembled, model.Parts.Single(p => p.Kind == PartKind.Lid));
        Assert.True(Probe.Interference(new(bin), new(lid.Assembled)) < .02);
        Assert.True(Probe.Interference(new(bin), new(lid.Opened!)) < .02);
        // The open lid stands beyond its wall. A cover of the front hangs over the bin.
        var v = lid.Opened!.Vertices;
        Assert.True(side switch { HingeSide.Back => v.Min(q => q.Y) > (hasFront ? 70 : 115), HingeSide.Front => v.Max(q => q.Y) < 5, HingeSide.Left => v.Max(q => q.X) < 5, _ => v.Min(q => q.X) > 155 });
    }

    [Theory]
    [InlineData(HingeSide.Back, LidLatchKind.SpringArm)]
    [InlineData(HingeSide.Back, LidLatchKind.Lever, 0, 1, 6, 3)]
    [InlineData(HingeSide.Front, LidLatchKind.Lever)]
    [InlineData(HingeSide.Left, LidLatchKind.Magnets, 1.2, 2, 1.6)]
    [InlineData(HingeSide.Right, LidLatchKind.Magnets, 4, 2, 6, 2)]
    [InlineData(HingeSide.Right, LidLatchKind.SpringArm, 4, 2, 4)]
    [InlineData(HingeSide.Back, LidLatchKind.Snap)]
    [InlineData(HingeSide.Front, LidLatchKind.Snap, 0, 2)]
    [InlineData(HingeSide.Left, LidLatchKind.Snap, 4, 2, 5, 3)]
    [InlineData(HingeSide.Right, LidLatchKind.Snap)]
    public void Latches_hold_the_lid_opposite_the_hinge(HingeSide side, LidLatchKind kind, double lip = 1.2, int count = 1, double thickness = 2, double overhang = 0)
    {
        var project = Project(side, lip, thickness: thickness, overhang: overhang);
        project = project with { Bins = new[] { project.Bins[0] with { Lid = project.Bins[0].Lid with { Latch = new() { Kind = kind, Count = count } }, Perforation = new() { Walls = Walls.All } } } };
        Assert.Null(Conflicts.Latch(project, 0, kind));
        var model = Builder.Build(project);
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        Probe bin = new(model.Parts.Single(p => p.Kind == PartKind.Bin).Assembled), lid = new(model.Parts.Single(p => p.Kind == PartKind.Lid).Assembled);
        Assert.True(Probe.Interference(bin, lid) < .02);
        var levers = model.Parts.Where(p => p.Kind == PartKind.Latch).Select(p => new Probe(p.Assembled)).ToList();
        Assert.Equal(kind == LidLatchKind.Lever ? count : 0, levers.Count);
        foreach (var lever in levers) Assert.True(Probe.Interference(lever, bin) < .02 && Probe.Interference(lever, lid) < .02);
        var open = new Probe(model.Parts.Single(p => p.Kind == PartKind.Lid).Opened!);
        Assert.True(Probe.Interference(bin, open) < .02);
        // Lifting the lid a little meets the hook.
        if (kind is LidLatchKind.SpringArm or LidLatchKind.Snap) Assert.True(Probe.Interference(bin, lid, -1) > .3 || Probe.Interference(bin, lid, 1) > .3);
        foreach (var lever in levers) Assert.True(Probe.Interference(lever, lid, -1) > .3 || Probe.Interference(lever, lid, 1) > .3);
    }

    [Fact]
    public void Latches_give_way_with_a_reason()
    {
        var project = Project(HingeSide.Back);
        Assert.NotNull(Conflicts.Latch(Project(HingeSide.None), 0, LidLatchKind.Lever));
        Assert.All(Enum.GetValues<LidLatchKind>(), k => Assert.Null(Conflicts.Latch(project, 0, k)));
        Assert.NotNull(Conflicts.Latch(project with { Frame = project.Frame with { Latches = LatchSides.LeftAndRight, LatchKind = LatchKind.Snap } }, 0, LidLatchKind.Snap));
        Assert.NotNull(Conflicts.Latch(project with { Bins = new[] { project.Bins[0] with { Lid = project.Bins[0].Lid with { Finish = new() { HasSeal = true } } } } }, 0, LidLatchKind.Snap));
        Assert.NotNull(Conflicts.Latch(Project(HingeSide.Back, hasFront: true), 0, LidLatchKind.Lever));
        var labeled = project with { Bins = new[] { project.Bins[0] with { Label = new() { Style = LabelStyle.Insert, Wall = Walls.Front }, Lid = project.Bins[0].Lid with { Latch = new() { Kind = LidLatchKind.Lever } } } } };
        Assert.Contains("label", Conflicts.Latch(labeled, 0, LidLatchKind.Lever));
        Assert.Contains(Builder.Build(labeled).Bins[0].Notes, n => n.Contains("no latch"));
        // Files without the setting, and with nonsense in it
        Assert.Equal(LidLatchKind.None, LidLatchDesign.Limited(null).Kind);
        Assert.Equal(new LidLatchDesign(), LidLatchDesign.Limited(new() { Kind = (LidLatchKind)99, Width = double.NaN }));
    }

    [Fact]
    public void Hinges_give_way_with_a_reason()
    {
        var project = Project(HingeSide.Left, latches: LatchSides.LeftAndRight);
        Assert.Contains("latches", Conflicts.Hinge(project, 0, HingeSide.Left));
        Assert.Contains(Builder.Build(project).Bins[0].Notes, n => n.Contains("no hinge"));
        Assert.Null(Conflicts.Hinge(project, 0, HingeSide.Back));
        Assert.NotNull(Conflicts.Hinge(Project(HingeSide.Front, hasFront: true), 0, HingeSide.Front));
        Assert.NotNull(Conflicts.SideJoint(Project(HingeSide.Right)));
        var stackable = Project(HingeSide.Back);
        stackable = stackable with { Bins = new[] { stackable.Bins[0] with { Lid = stackable.Bins[0].Lid with { Style = LidStyle.Stackable } } } };
        Assert.Contains(Builder.Build(stackable).Bins[0].Notes, n => n.Contains("no hinge"));
    }

    [Fact]
    public void Toolboxes_and_drawers_keep_their_kind()
    {
        var box = StackSets.All.Single(s => s.Name.Contains("toolbox")).Create();
        Assert.NotNull(Conflicts.Kind(box, StackKind.Drawers));
        Assert.NotNull(Conflicts.Kind(box, StackKind.Bins));
        Assert.Null(Conflicts.Kind(box, StackKind.FoldOut));
        Assert.NotNull(Conflicts.Add(box));
        Assert.NotNull(Conflicts.Delete(box));
        Assert.All(Enum.GetValues<StackKind>(), k => Assert.Null(Conflicts.Kind(new(), k)));
    }

    [Fact]
    public void What_is_left_out_of_a_bin_is_a_conflict()
    {
        var divided = new BinDesign { Partitions = new Partition[] { new() { Position = 60 } } };
        var project = new StackProject { Bins = new[] { divided } };
        Assert.NotNull(Conflicts.Block(project, divided));
        Assert.NotNull(Conflicts.Slots(divided, SlotLayout.LeftToRight));
        Assert.NotNull(Conflicts.Slots(divided, SlotLayout.Both));
        Assert.Null(Conflicts.Slots(divided, SlotLayout.FrontToBack));
        var slotted = new BinDesign { Slots = new() { Layout = SlotLayout.FrontToBack } };
        Assert.NotNull(Conflicts.Ramp(slotted));
        Assert.NotNull(Conflicts.Partitions(project, slotted, Run.LeftToRight));
        Assert.Null(Conflicts.Partitions(project, slotted, Run.FrontToBack));
        Assert.NotNull(Conflicts.Block(project, slotted));
    }

    [Fact]
    public void Ready_made_stacks_have_no_conflicts()
    {
        foreach (var project in StackSets.All.Select(s => s.Create()))
            for (int i = 0; i < project.Bins.Count; i++)
            {
                var bin = project.Bins[i];
                Assert.True(!bin.Insert.IsUsed || Conflicts.Block(project, bin) is null);
                Assert.True(bin.ScoopRadius == 0 || Conflicts.Ramp(bin) is null);
                Assert.Null(Conflicts.Slots(bin, bin.Slots.Layout));
                Assert.Null(Conflicts.Lid(project, i, bin.Lid.Style));
                Assert.Null(Conflicts.Hinge(project, i, bin.Lid.Hinge));
                Assert.True(!bin.Lid.Finish.HasSeal || Conflicts.Seal(project, i) is null);
            }
    }
}
