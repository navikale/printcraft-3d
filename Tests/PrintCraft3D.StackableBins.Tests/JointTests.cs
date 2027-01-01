namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Joints with neighbors, and loose inserts.</summary>
public class JointTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static readonly InsertSection[] Mixed =
    {
        new() { Diameter = 15.2, Count = 6, Text = "AA" }, new() { Kind = InsertCell.Slots, Diameter = 20, Count = 4, IsBelow = true }, new() { Kind = InsertCell.Compartments, Columns = 2, Rows = 2 }, new() { Diameter = 7.6 }
    };

    static StackModel Build(StackProject project) => Builder.Build(ProjectLimits.Apply(project));

    /// <summary>The neighbor at the right side slides in along one axis, and cannot be pulled away.</summary>
    static void AssertJoins(StackModel model, V3 along, double length)
    {
        var parts = model.Parts.Where(p => p.Kind is PartKind.Bin or PartKind.Key or PartKind.Latch or PartKind.Lid).Select(p => p.Assembled).ToList();
        var kind = model.Project.Frame.SideLink.Kind;
        double width = model.Project.Frame.Width, reach = model.Parts.Where(p => p.Kind == PartKind.Bin).Max(p => p.Assembled.Vertices.Max(v => v.X)) - width;
        double apart = kind switch { SideJointKind.Keys => 2 * reach + .3, SideJointKind.Magnets => 2 * reach + .2, SideJointKind.RailClick => 2 * (reach - .6) - 3 + .3, _ => 2 * reach - 3 + .3 };
        double Meets(double dx, double way) => parts.Max(a => parts.Max(b => Probe.Interference(new(a), new(StackModelBuilder.Moved(b, width + apart + dx, -along.Y * way, -along.Z * way)), samples: 8000)));
        foreach (double way in new[] { 0, .3, .5, 1 }) Assert.True(Meets(0, way * length) < (kind == SideJointKind.RailClick && way > 0 ? 4 : .02), $"The neighbor collides at {way}.");
        if (kind == SideJointKind.RailClick) Assert.True(Meets(0, 1.5) > .3, "The rail does not click.");
        if (kind != SideJointKind.Magnets) Assert.True(Meets(1.5, 0) > .3, "The joint does not hold.");
        Assert.True(Meets(-1, 0) > .3, "The neighbors can be pushed together.");
    }

    [Theory]
    [InlineData(LatchSides.None, LatchKind.SpringArm, 0)]
    [InlineData(LatchSides.None, LatchKind.SpringArm, 0, SideJointKind.Keys)]
    [InlineData(LatchSides.None, LatchKind.SpringArm, 1.2, SideJointKind.RailClick)]
    [InlineData(LatchSides.LeftAndRight, LatchKind.SpringArm, 1.2, SideJointKind.Keys)]
    [InlineData(LatchSides.FrontAndBack, LatchKind.SpringArm, 1.2, SideJointKind.Magnets)]
    [InlineData(LatchSides.FrontAndBack, LatchKind.SpringArm, 1.2)]
    [InlineData(LatchSides.LeftAndRight, LatchKind.SwingLever, 1.2)]
    [InlineData(LatchSides.LeftAndRight, LatchKind.Pin, 3)]
    public void Neighboring_stacks_join(LatchSides latches, LatchKind kind, double lip, SideJointKind joint = SideJointKind.Rail)
    {
        var model = Build(new()
        {
            Frame = new() { SideJoint = SideJoint.Both, SideLink = new() { Kind = joint }, HasBaseRing = true, Latches = latches, LatchKind = kind, LipWidth = lip }, IsStepped = lip == 0,
            Bins = new BinDesign[] { new() { Height = 80, Front = new() { IsUsed = true } }, new() { Height = 70, Lid = new() { Style = LidStyle.Flat } } }
        });
        Assert.All(model.Bins, b => Assert.DoesNotContain(b.Notes, n => n.Contains("joint")));
        foreach (var part in model.Parts.Where(p => p.Kind is PartKind.Bin or PartKind.Key or PartKind.BaseRing)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        AssertJoins(model, new(0, 0, 1), 80);
        Assert.Equal(joint == SideJointKind.Keys ? 2 : 0, model.Parts.Count(p => p.Kind == PartKind.Key));
        // The ring goes on from below.
        var ring = new Probe(model.Parts.Single(p => p.Kind == PartKind.BaseRing).Assembled);
        foreach (var part in model.Parts.Where(p => p.Kind != PartKind.BaseRing)) foreach (double down in new[] { 0, -2, -5.0 }) Assert.True(Probe.Interference(new(part.Assembled), ring, down) < .02, $"The ring is in {part.Name}, {down} mm down.");
    }

    [Theory]
    [InlineData(SideJointKind.Rail)]
    [InlineData(SideJointKind.RailClick)]
    [InlineData(SideJointKind.Keys)]
    [InlineData(SideJointKind.Magnets)]
    public void Neighboring_sleeves_join(SideJointKind joint)
    {
        var model = Build(new() { Frame = new() { SideJoint = SideJoint.Both, SideLink = new() { Kind = joint } }, Drawers = new() { IsUsed = true }, Bins = new BinDesign[] { new() { Height = 60 }, new() { Height = 45 } } });
        Assert.All(model.Bins, b => Assert.DoesNotContain(b.Notes, n => n.Contains("joint")));
        foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Bin)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        AssertJoins(model, new(0, -1, 0), 120);
    }

    [Fact]
    public void Ends_of_a_row_have_a_joint_on_one_side_and_crowded_sides_have_none()
    {
        StackModel Of(SideJoint joint, params Opening[] openings) => Build(new() { Frame = new() { SideJoint = joint, Latches = LatchSides.None, LipWidth = 0 }, Bins = new BinDesign[] { new() { Openings = openings } } });
        (double, double) Reach(StackModel m) => (Math.Round(-m.Parts[0].Assembled.Vertices.Min(v => v.X), 3), Math.Round(m.Parts[0].Assembled.Vertices.Max(v => v.X) - 160, 3));
        Assert.Equal((0, 3.8), Reach(Of(SideJoint.RightOnly)));
        Assert.Equal((3.8, 0), Reach(Of(SideJoint.LeftOnly)));
        var crowded = Of(SideJoint.Both, new Opening { Wall = Walls.Left, Width = 100 });
        Assert.Equal((0, 0), Reach(crowded));
        Assert.Contains(crowded.Bins[0].Notes, n => n.Contains("no joint"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mixed_inserts_go_into_bins_and_drawers(bool areDrawers)
    {
        var insert = new InsertDesign { IsUsed = true, Sections = Mixed };
        var model = Build(new() { Drawers = new() { IsUsed = areDrawers }, Bins = new BinDesign[] { new() { Height = 70, Insert = insert }, new() { Height = 60, Insert = insert with { Height = 20 } } } });
        Assert.All(model.Bins, b => Assert.Empty(b.Notes));
        foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Insert))
        {
            MeshCheck.AssertPrintable(part.Printed, part.Name);
            Assert.True(part.TextStart < part.Printed.Vertices.Count);
            var around = model.Parts.Single(p => p.Bin == part.Bin && p.Kind == (areDrawers ? PartKind.Drawer : PartKind.Bin));
            foreach (double up in new[] { 0, 10.0 }) Assert.True(Probe.Interference(new(around.Assembled), new(part.Assembled), up) < .02, $"The insert of bin {part.Bin} does not fit.");
        }
        Assert.Equal(2, model.Parts.Count(p => p.Kind == PartKind.Insert));
        var blocked = Build(new() { Bins = new BinDesign[] { new() { Insert = insert, Partitions = new Partition[] { new() { Position = 60 } } } } });
        Assert.Contains("in its way", Assert.Single(blocked.Bins[0].Notes));
    }
}
