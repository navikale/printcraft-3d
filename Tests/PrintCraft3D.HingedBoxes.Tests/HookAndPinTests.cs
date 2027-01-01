using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HingedBoxes.Tests;

/// <summary>Printed pins in place of screws, and hooks at the back.</summary>
public class HookAndPinTests
{
    static readonly HingedModelBuilder Builder = new(new BlockText());

    static HingedModel AssertFits(HingedBox box)
    {
        var model = Builder.Build(ProjectLimits.Apply(new() { Boxes = new[] { box } }));
        var parts = model.Parts.Where(p => p.IsPrinted && p.Kind != PartKind.Gasket).ToList();
        foreach (var part in parts.DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        var probes = parts.Select(p => (p.Name, Probe: new Probe(p.Assembled))).ToList();
        for (int i = 0; i < probes.Count; i++)
            for (int k = 0; k < i; k++) Assert.True(Probe.Interference(probes[i].Probe, probes[k].Probe, samples: 16000) < .05, $"{probes[i].Name} is in {probes[k].Name}.");
        return model;
    }

    [Theory]
    [InlineData(HingeSide.Back, 3)]
    [InlineData(HingeSide.Left, 5)]
    public void Pins_take_the_place_of_screws(HingeSide side, double diameter)
    {
        var box = new HingedBox { Width = 130, Depth = 100, HingeSide = side, LatchKind = LidLatchKind.Lever, Screw = diameter };
        int screws = Builder.Build(ProjectLimits.Apply(new() { Boxes = new[] { box } })).Parts.Count(p => p.Kind == PartKind.Screw);
        var model = AssertFits(box with { HasPrintedPins = true });
        Assert.True(screws > 0);
        Assert.Equal(screws, model.Parts.Count(p => p.Kind == PartKind.Pin));
        Assert.DoesNotContain(model.Parts, p => p.Kind == PartKind.Screw);
        Assert.Empty(model.Boxes[0].Screws);
    }

    [Theory]
    [InlineData(HingeSide.Back, HookKind.Loose)]
    [InlineData(HingeSide.Front, HookKind.Loose)]
    [InlineData(HingeSide.Left, HookKind.Loose)]
    [InlineData(HingeSide.Front, HookKind.Pegboard)]
    [InlineData(HingeSide.Left, HookKind.Cleat)]
    [InlineData(HingeSide.Right, HookKind.Fixed)]
    public void Hooks_stay_clear_of_hinges_and_latches(HingeSide side, HookKind kind)
    {
        var box = new HingedBox { Width = 200, Depth = 120, BaseHeight = 80, HingeSide = side, LatchKind = LidLatchKind.Lever, HasPrintedPins = true, Hooks = new() { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 20 } };
        Assert.Null(Conflicts.Hooks(ProjectLimits.Apply(new() { Boxes = new[] { box } }).Boxes[0]));
        var model = AssertFits(box);
        int hooks = model.Parts.Count(p => p.Kind == PartKind.Hook);
        Assert.True(kind == HookKind.Fixed ? hooks == 0 : hooks > 0);
        var lid = new Probe(model.Parts.Single(p => p.Kind == PartKind.Lid).Opened);
        foreach (var part in model.Parts.Where(p => p.Kind is PartKind.Hook or PartKind.Base)) Assert.True(Probe.Interference(lid, new(part.Assembled), samples: 16000) < .05, $"The open lid is in {part.Name}.");
    }

    [Fact]
    public void Hooks_need_a_high_base() => Assert.NotNull(Conflicts.Hooks(ProjectLimits.Apply(new() { Boxes = new[] { new HingedBox { HingeSide = HingeSide.Left, BaseHeight = 18, Hooks = new() { Kind = HookKind.Loose } } } }).Boxes[0]));

    [Theory]
    [InlineData(HingeSide.Front, HookKind.Keyholes)]
    [InlineData(HingeSide.Left, HookKind.Keyholes)]
    [InlineData(HingeSide.Right, HookKind.Magnets)]
    [InlineData(HingeSide.Left, HookKind.PlateSides)]
    [InlineData(HingeSide.Front, HookKind.PlateSides)]
    public void Boxes_can_be_mounted_on_a_wall(HingeSide side, HookKind kind)
    {
        var box = new HingedBox { Width = 200, Depth = 120, BaseHeight = 90, HingeSide = side, LatchKind = LidLatchKind.Snap, HasPrintedPins = true, Hooks = new() { Kind = kind } };
        Assert.Null(Conflicts.Hooks(ProjectLimits.Apply(new() { Boxes = new[] { box } }).Boxes[0]));
        var model = AssertFits(box);
        var (body, lid) = (model.Parts.Single(p => p.Kind == PartKind.Base).Assembled, model.Parts.Single(p => p.Kind == PartKind.Lid));
        Assert.True(Probe.Interference(new(body), new(lid.Opened), samples: 16000) < .05, "The open lid is in the base.");
        // The lid keeps clear of the wall, closed and open.
        foreach (var mesh in new[] { lid.Assembled, lid.Opened }) Assert.True(mesh.Vertices.Max(v => v.Y) < body.Vertices.Max(v => v.Y));
    }

    [Fact]
    public void Lids_that_open_to_the_wall_are_told()
    {
        static string? Reason(HingeSide side, LidLatchKind latch, HookKind kind) => Conflicts.Hooks(ProjectLimits.Apply(new() { Boxes = new[] { new HingedBox { Width = 200, Depth = 120, BaseHeight = 90, HingeSide = side, LatchKind = latch, Hooks = new() { Kind = kind } } } }).Boxes[0]);
        Assert.Contains("opens to the back", Reason(HingeSide.Back, LidLatchKind.Snap, HookKind.Keyholes));
        Assert.Contains("latches", Reason(HingeSide.Front, LidLatchKind.Lever, HookKind.PlateSides));
        Assert.Contains("lid", Reason(HingeSide.Left, LidLatchKind.Snap, HookKind.PlateAbove));
    }
}
