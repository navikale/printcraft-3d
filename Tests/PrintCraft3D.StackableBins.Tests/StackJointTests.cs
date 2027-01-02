namespace PrintCraft3D.StackableBins.Tests;

/// <summary>What holds drawers and bins on each other, flat walls with magnets, and knobs.</summary>
public class StackJointTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static StackModel Build(StackProject project) => Builder.Build(ProjectLimits.Apply(project));

    static double Meets(IEnumerable<TriangleMesh> a, IEnumerable<TriangleMesh> b, double x = 0, double y = 0, double z = 0) =>
        a.Max(p => b.Max(q => Probe.Interference(new(p), new(StackModelBuilder.Moved(q, x, y, z)), samples: 16000)));

    static StackProject Drawers(StackJoint joint, SideJoint side = SideJoint.None) => new()
    {
        Frame = new() { Width = 140, Depth = 110, CornerRadius = 12, SideJoint = side }, Drawers = new() { IsUsed = true, Joint = joint },
        Bins = new BinDesign[] { new() { Height = 60 }, new() { Height = 70 }, new() { Height = 60 } }
    };

    [Theory]
    [InlineData(StackJoint.Rail)]
    [InlineData(StackJoint.RailClick)]
    [InlineData(StackJoint.Keys)]
    [InlineData(StackJoint.Magnets)]
    [InlineData(StackJoint.Loose)]
    [InlineData(StackJoint.SpringArm)]
    public void Sleeves_hold_on_to_each_other(StackJoint joint)
    {
        var project = Drawers(joint);
        Assert.Null(Conflicts.Stacked(project, joint));
        var model = Build(project);
        Assert.Equal(joint, model.Project.Joint);
        Assert.All(model.Bins, b => Assert.Empty(b.Notes));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        Assert.Equal(joint == StackJoint.Keys ? 4 : 0, model.Parts.Count(p => p.Kind == PartKind.Key));
        List<TriangleMesh> Of(int bin) => model.Parts.Where(p => p.Bin == bin && p.Kind is PartKind.Bin or PartKind.Key).Select(p => p.Assembled).ToList();
        var (low, high) = (Of(0), Of(1));
        Assert.True(Meets(low, high) < .03, "The sleeves collide.");
        bool slides = joint is StackJoint.Rail or StackJoint.RailClick;
        // Slid on from behind, or dropped on from above. Only a bump or a hook is in the way.
        foreach (double way in new[] { 2, 10, 40.0 })
            if (slides) Assert.True(Meets(low, high, y: way) < (joint == StackJoint.RailClick ? .35 : .03), $"The sleeve collides {way} mm behind.");
            else if (joint is StackJoint.Loose or StackJoint.Magnets) Assert.True(Meets(low, high, z: way) < .03, $"The sleeve collides {way} mm up.");
        // It stays when its drawer is pulled.
        if (joint == StackJoint.Magnets) return;
        Assert.True(Meets(low, high, y: -1.5) > .5, "The sleeve can be pulled to the front.");
        Assert.True(Meets(low, high, x: 1.5) > .5, "The sleeve can shift.");
        if (joint != StackJoint.Loose) Assert.True(Meets(low, high, z: 1) > .4, "The sleeve can be lifted.");
        if (joint is StackJoint.RailClick or StackJoint.Keys) Assert.True(Meets(low.Take(joint == StackJoint.Keys ? 1 : 9), high, y: 1.5) > .05 || joint == StackJoint.Keys, "The rail does not click.");
    }

    [Fact]
    public void Magnets_lie_in_flat_tops()
    {
        var model = Build(Drawers(StackJoint.Magnets));
        var sleeve = model.Parts.First(p => p.Kind == PartKind.Bin).Assembled;
        Assert.Equal(60, sleeve.Vertices.Max(v => v.Z), 6);
        Assert.Equal(0, sleeve.Vertices.Min(v => v.X), 6);
        Assert.NotNull(Conflicts.Stacked(Drawers(StackJoint.Rail) with { Drawers = new() { IsUsed = true, Link = new() { MagnetDiameter = 14 } }, Frame = new() { Width = 60, CornerRadius = 14 } }, StackJoint.Magnets));
    }

    [Fact]
    public void Only_joints_that_work_are_offered()
    {
        var kinds = Enum.GetValues<StackJoint>();
        List<StackJoint> Of(StackProject p) => kinds.Where(k => Conflicts.Stacked(ProjectLimits.Apply(p), k) is null).ToList();
        var latches = new[] { StackJoint.Loose, StackJoint.Snap, StackJoint.SpringArm, StackJoint.SwingLever, StackJoint.Pin };
        Assert.Equal(latches, Of(new() { Bins = new BinDesign[] { new(), new() } }));
        // A hopper has latches only, and none at its open front.
        var hopper = new StackProject { Bins = new BinDesign[] { new() { Front = new() { IsUsed = true } }, new() } };
        Assert.Equal(latches, Of(hopper));
        Assert.Contains("Hopper", Conflicts.Stacked(hopper, StackJoint.Rail));
        Assert.NotNull(Conflicts.Latches(hopper, LatchSides.FrontAndBack));
        Assert.Equal(new[] { StackJoint.Loose, StackJoint.SpringArm, StackJoint.Rail, StackJoint.RailClick, StackJoint.Keys, StackJoint.Magnets }, Of(Drawers(StackJoint.Rail)));
        Assert.DoesNotContain(StackJoint.SpringArm, Of(Drawers(StackJoint.Rail) with { Bins = new BinDesign[] { new() { Height = 32 }, new() { Height = 32 } } }));
        Assert.Empty(Of(new() { FoldOut = new() { IsUsed = true }, Bins = new BinDesign[] { new(), new(), new() } }));
        // Older files have rails.
        Assert.Equal(StackJoint.Rail, ProjectLimits.Apply(new() { Drawers = new() { IsUsed = true, Joint = StackJoint.Pin } }).Joint);
    }

    [Fact]
    public void One_command_joins_bins_and_drawers()
    {
        var feature = new Features.Frame.FrameFeature();
        foreach (var project in new[] { new StackProject { Bins = new BinDesign[] { new(), new() } }, Drawers(StackJoint.Rail) })
            foreach (var kind in Enum.GetValues<StackJoint>())
            {
                var document = new Editing.StackDocument(ProjectLimits.Apply(project));
                bool isOffered = Conflicts.Stacked(document.Project, kind) is null;
                feature.Handle(new Features.Frame.JoinStack(kind), document);
                if (isOffered) Assert.Equal(kind, document.Project.Joint); else Assert.Equal(ProjectLimits.Apply(project).Joint, document.Project.Joint);
            }
    }

    // ---- Flat walls

    /// <summary>The outside of a side is one flat wall, with pockets that a magnet fits into and a wall behind them.</summary>
    static void AssertFlat(StackModel model, double y, bool isSleeve)
    {
        foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Bin))
        {
            MeshCheck.AssertPrintable(part.Printed, part.Name);
            var mesh = new Probe(part.Assembled);
            double face = part.Assembled.Vertices.Max(v => v.X), low = part.Assembled.Vertices.Min(v => v.Z), high = part.Assembled.Vertices.Max(v => v.Z);
            double Solid(double inwards, double at) => mesh.Column(face - inwards + 1e-5, at + 1.3e-5).Sum(q => q.To - q.From);
            if (isSleeve) continue;
            // Latches may have pushed it aside.
            y = Enumerable.Range(0, 60).Select(k => y + (k + 1) / 2 * (k % 2 == 0 ? 1 : -1)).MinBy(q => Solid(.3, q));
            Assert.True(Solid(.3, y) < Solid(.3, y + 7) - 5, $"{part.Name} has no pocket.");
            Assert.True(Math.Abs(Solid(2.5, y) - Solid(2.5, y + 7)) < .5, $"{part.Name} has a hole through its wall.");
            // As flat 25 mm further back as beside the magnet.
            Assert.Equal(Solid(.3, y + 7), Solid(.3, y + 25), 1);
        }
    }

    [Theory]
    [InlineData(0, 0, 2, LatchSides.None)]
    [InlineData(0, 4, 1.6, LatchSides.None)]
    [InlineData(1.2, 3, 1.6, LatchSides.FrontAndBack)]
    [InlineData(0, 3, 4, LatchSides.LeftAndRight)]
    public void Bins_have_magnets_in_flat_walls(double lip, double joint, double wall, LatchSides latches)
    {
        var link = new SideLink { Kind = SideJointKind.Magnets, IsFlat = true, JointWall = joint };
        var project = ProjectLimits.Apply(new()
        {
            Frame = new() { Wall = wall, SideJoint = SideJoint.Both, SideLink = link, LipWidth = lip, Latches = latches, LatchKind = LatchKind.Snap },
            Bins = new BinDesign[] { new() { Height = 70, Label = new() { Style = LabelStyle.RaisedText } }, new() { Height = 60 } }
        });
        Assert.Null(Conflicts.FlatWall(project));
        var model = Builder.Build(project);
        Assert.All(model.Bins, b => Assert.DoesNotContain(b.Notes, n => n.Contains("joint")));
        double thick = Math.Max(2.9, joint), reach = Math.Max(lip, Math.Max(0, thick - wall));
        foreach (var part in model.Parts.Where(p => p.Kind == PartKind.Bin))
        {
            Assert.Equal(project.Frame.Width + reach, part.Assembled.Vertices.Max(v => v.X), 6);
            Assert.True(part.TextStart <= part.Assembled.Vertices.Count);
        }
        AssertFlat(model, project.Frame.Depth / 2, false);
        Assert.True(model.Parts[0].TextStart < model.Parts[0].Assembled.Vertices.Count, "The letters lost their place.");
        // Lids and upper bins still go in.
        Assert.True(Meets(model.Parts.Where(p => p.Bin == 0).Select(p => p.Assembled), model.Parts.Where(p => p.Bin == 1).Select(p => p.Assembled), z: 5) < .03);
    }

    [Fact]
    public void Sleeves_have_magnets_in_flat_walls()
    {
        var project = Drawers(StackJoint.Rail, SideJoint.Both);
        project = project with { Frame = project.Frame with { SideLink = new() { Kind = SideJointKind.Magnets, IsFlat = true } } };
        var model = Build(project);
        Assert.All(model.Bins, b => Assert.Empty(b.Notes));
        AssertFlat(model, 0, true);
        Assert.NotNull(Conflicts.FlatWall(project with { Drawers = project.Drawers with { Joint = StackJoint.SpringArm } }));
        var perforated = new StackProject { Bins = new BinDesign[] { new() { Perforation = new() { Walls = Walls.Left } } }, Frame = new() { Latches = LatchSides.None } };
        Assert.Contains("holes", Conflicts.FlatWall(perforated));
        Assert.NotNull(Conflicts.FlatWall(perforated with { Bins = new BinDesign[] { new() }, Frame = new() { Latches = LatchSides.LeftAndRight, LatchKind = LatchKind.SpringArm } }));
    }

    // ---- Knobs

    public static IEnumerable<object[]> Kinds => Enum.GetValues<DrawerKnob>().Where(k => k is not (DrawerKnob.None or DrawerKnob.Notch)).Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Bins_have_knobs(DrawerKnob kind)
    {
        foreach (var (size, wall) in new[] { (12.0, 1.2), (24, 2.4) })
        {
            var project = ProjectLimits.Apply(new() { Frame = new() { Wall = wall, Latches = LatchSides.LeftAndRight }, Bins = new BinDesign[] { new() { Height = 70, Knob = new() { Kind = kind, Size = size } }, new() { Height = 90, Knob = new() { Kind = kind, Size = size }, Label = new() { Style = LabelStyle.Insert } } } });
            var model = Builder.Build(project);
            Assert.All(model.Bins, b => Assert.DoesNotContain(b.Notes, n => n.Contains("knob")));
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
            bool isLoose = kind is DrawerKnob.Ball or DrawerKnob.Mushroom or DrawerKnob.Button;
            Assert.Equal(isLoose ? 2 : 0, model.Parts.Count(p => p.Kind == PartKind.Knob));
            foreach (var knob in model.Parts.Where(p => p.Kind == PartKind.Knob))
                foreach (var part in model.Parts.Where(p => p != knob)) Assert.True(Meets(new[] { part.Assembled }, new[] { knob.Assembled }) < .03, $"The knob is in {part.Name}.");
            if (kind is not (DrawerKnob.Screw or DrawerKnob.FingerHole)) Assert.True(model.Parts.Min(p => p.Assembled.Vertices.Min(v => v.Y)) < -6, "Nothing stands out.");
        }
    }

    [Fact]
    public void Knobs_need_room_on_a_closed_front()
    {
        string? Of(BinDesign bin, DrawerKnob kind = DrawerKnob.Ball) => Conflicts.Knob(ProjectLimits.Apply(new() { Bins = new[] { bin } }), 0, kind);
        Assert.Null(Of(new()));
        Assert.Null(Of(new() { Front = new() { IsUsed = true } }, DrawerKnob.None));
        Assert.Contains("open", Of(new() { Front = new() { IsUsed = true } }));
        Assert.Contains("Openings", Of(new(), DrawerKnob.Notch));
        Assert.Contains("room", Of(new() { Height = 40, Openings = new Opening[] { new() { Width = 120, Bottom = 8 } } }));
        var hopper = Build(new() { Bins = new BinDesign[] { new() { Front = new() { IsUsed = true }, Knob = new() { Kind = DrawerKnob.Ball } } } });
        Assert.Contains(hopper.Bins[0].Notes, n => n.Contains("knob"));
    }

    [Fact]
    public void A_hole_for_a_finger_is_in_the_middle_of_a_front()
    {
        var drawers = Build(new() { Drawers = new() { IsUsed = true, Knob = DrawerKnob.FingerHole, KnobSize = 24 }, Bins = new BinDesign[] { new() { Height = 70, Label = new() { Style = LabelStyle.None } } } });
        var drawer = drawers.Parts.Single(p => p.Kind == PartKind.Drawer).Assembled;
        var bins = Build(new() { Bins = new BinDesign[] { new() { Height = 70, Lid = new() { Style = LidStyle.None }, Label = new() { Style = LabelStyle.None }, Knob = new() { Kind = DrawerKnob.FingerHole, Size = 24 } } } });
        foreach (var (mesh, width) in new[] { (drawer, drawers.Project.Frame.Width), (bins.Parts.Single(p => p.Kind == PartKind.Bin).Assembled, bins.Project.Frame.Width) })
        {
            // A line from the front to the back of the front wall
            var probe = new Probe(mesh);
            double low = mesh.Vertices.Min(v => v.Z), high = mesh.Vertices.Max(v => v.Z), middle = (low + high) / 2;
            bool IsFree(double x, double z) => Enumerable.Range(0, 60).All(k => !probe.Column(width / 2 + x + .013, k * .1 + .011).Any(q => q.From < z && q.To > z));
            Assert.True(IsFree(0, middle) && IsFree(8, middle) && IsFree(0, middle + 7), "There is no hole in the middle.");
            Assert.False(IsFree(20, middle));
            Assert.False(IsFree(0, middle + 22));
        }
    }
}
