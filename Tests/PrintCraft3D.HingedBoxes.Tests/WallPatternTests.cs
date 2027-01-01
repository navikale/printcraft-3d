using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HingedBoxes.Tests;

public class WallPatternTests
{
    static readonly HingedModelBuilder Builder = new(new BlockText());
    static HingedModel Build(HingedBox box, SideJoint joint = SideJoint.None) => Builder.Build(ProjectLimits.Apply(new() { Boxes = new[] { box }, SideJoint = joint }));
    static WallPattern Of(PatternKind kind, PatternFaces faces = PatternFaces.Around) => new() { Kind = kind, Size = 20, Depth = 1, IsRaised = true, Faces = faces, Bottom = 1, Top = 1 };

    [Theory, InlineData(HingeSide.Back), InlineData(HingeSide.Front), InlineData(HingeSide.Left), InlineData(HingeSide.Right)]
    public void Patterns_stay_clear_of_everything_on_the_walls(HingeSide side)
    {
        Parallel.ForEach(Enum.GetValues<LidLatchKind>(), kind =>
        {
            var box = new HingedBox { Width = 130, Depth = 100, HingeSide = side, LatchKind = kind, LatchWidth = 18, HasBaseRing = true, BaseRingHeight = 5, Label = "oo", LabelStyle = kind == LidLatchKind.Snap ? LabelStyle.Raised : LabelStyle.Insert, LabelWidth = 24 };
            var (plain, model) = (Build(box), Build(box with { Pattern = Of(PatternKind.Tripods) }));
            foreach (var part in model.Parts.DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, part.Name);
            foreach (var place in new[] { PartKind.Base, PartKind.Lid })
            {
                var (a, b) = (plain.Parts.First(p => p.Kind == place).Assembled, model.Parts.First(p => p.Kind == place).Assembled);
                Assert.True(b.Vertices.Count > a.Vertices.Count + 1000);
                Assert.Equal(a.Vertices.Max(v => v.X), b.Vertices.Max(v => v.X), 6);
                Assert.Equal(a.Vertices.Min(v => v.Y), b.Vertices.Min(v => v.Y), 6);
            }
            var layout = new BoxLayout(model.Project.Boxes[0]);
            Probe body = new(model.Parts.First(p => p.Kind == PartKind.Base).Assembled);
            var lid = model.Parts.First(p => p.Kind == PartKind.Lid).Assembled;
            foreach (double angle in new[] { 0, 30, HingedModelBuilder.OpenAngle })
                Assert.True(Probe.Interference(body, new(HingedModelBuilder.Transformed(lid, v => layout.Opened(v, angle))), samples: 12000) < .03, $"The lid meets the base at {angle}°.");
            foreach (var lever in model.Parts.Where(p => p.Kind is PartKind.Latch or PartKind.BaseRing or PartKind.LabelInsert)) Assert.True(Probe.Interference(body, new(lever.Assembled), samples: 12000) < .05 && Probe.Interference(new(lid), new(lever.Assembled), samples: 12000) < .05, $"The pattern is in {lever.Name}.");
        });
    }

    [Fact]
    public void Every_kind_is_printable_and_holes_are_none()
    {
        Parallel.ForEach(Enum.GetValues<PatternKind>(), kind =>
        {
            var model = Build(new() { Pattern = Of(kind) });
            Assert.Equal(!Patterns.IsHoles(kind) && kind != PatternKind.None, model.Project.Boxes[0].Pattern.IsRelief);
            foreach (var part in model.Parts.DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, $"{kind} {part.Name}");
        });
    }

    [Fact]
    public void Sides_stay_smooth_for_neighbors_or_on_request()
    {
        int Count(HingedBox b, SideJoint j = SideJoint.None) => Build(b, j).Parts.First(p => p.Kind == PartKind.Base).Assembled.Vertices.Count;
        var box = new HingedBox { SideRibs = 0 };
        int around = Count(box with { Pattern = Of(PatternKind.Bumps) }), two = Count(box with { Pattern = Of(PatternKind.Bumps, PatternFaces.FrontAndBack) }), none = Count(box);
        Assert.True(around > two && two > none);
        int flat = Count(box with { Pattern = Of(PatternKind.Bumps, PatternFaces.Flat) });
        Assert.True(around > flat && flat > two);
        Assert.Equal(two - none, Count(box with { Pattern = Of(PatternKind.Bumps) }, SideJoint.Both) - Count(box, SideJoint.Both));
    }
}
