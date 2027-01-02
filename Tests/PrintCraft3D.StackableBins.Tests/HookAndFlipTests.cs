namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Hooks at the back, lids that flip, and the printed pins of lids and levers.</summary>
public class HookAndFlipTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static readonly BinDesign Flipping = new() { Name = "A", Height = 100, Lid = new() { Style = LidStyle.Flip, Finish = new() { Text = "oo" } } };

    static StackModel AssertFits(StackProject project, double limit = .03)
    {
        var model = Builder.Build(ProjectLimits.Apply(project));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name, part.Kind == PartKind.Letters);
        var probes = model.Parts.Select(p => (p.Name, Probe: new Probe(p.Assembled))).ToList();
        for (int i = 0; i < probes.Count; i++)
            for (int k = 0; k < i; k++) Assert.True(Probe.Interference(probes[i].Probe, probes[k].Probe, samples: 12000) < limit, $"{probes[i].Name} is in {probes[k].Name}.");
        return model;
    }

    [Theory]
    [InlineData(56, 4, 2, 1.2)]
    [InlineData(40, 3, 1.6, 0)]
    [InlineData(70, 7, 4, 4)]
    public void Lids_flip_between_the_walls(double axis, double pin, double thickness, double lip)
    {
        var bin = Flipping with { Lid = Flipping.Lid with { Thickness = thickness, Flip = new() { Axis = axis, Pin = pin } } };
        var model = AssertFits(new() { Frame = new() { LipWidth = lip }, Bins = new[] { bin } });
        Assert.Equal(2, model.Parts.Count(p => p.Kind == PartKind.Pin));
        var (body, lid) = (new Probe(model.Parts.Single(p => p.Kind == PartKind.Bin).Assembled), model.Parts.Single(p => p.Kind == PartKind.Lid));
        Assert.True(Probe.Interference(body, new(lid.Opened!)) < .03, "The open lid is in the bin.");
        Assert.True(lid.Assembled.Vertices.Max(v => v.Z) < 100);
        Assert.True(lid.Opened!.Vertices.Max(v => v.Z) > 110);
        // Pins come out again, and are on the way of the open and the closed lid.
        Assert.Equal(LidStyle.Flip, model.Project.Bins[0].Lid.Style);
    }

    [Fact]
    public void A_lid_flips_on_the_top_of_a_stack_only()
    {
        var lower = Flipping with { Name = "B" };
        var model = AssertFits(new() { Bins = new[] { Flipping, lower } });
        Assert.Single(model.Parts, p => p.Kind == PartKind.Lid);
        Assert.Contains(model.Bins.SelectMany(b => b.Notes), n => n.Contains("There is no lid"));
    }

    [Fact]
    public void What_is_in_the_way_of_a_flip_lid_is_told()
    {
        static string? Reason(BinDesign bin) => Conflicts.Lid(new() { Bins = new[] { bin } }, 0, LidStyle.Flip);
        Assert.Null(Reason(Flipping));
        Assert.NotNull(Reason(Flipping with { Height = 30 }));
        Assert.NotNull(Reason(Flipping with { Insert = new() { IsUsed = true } }));
        Assert.NotNull(Reason(Flipping with { Front = new() { IsUsed = true } }));
        Assert.Equal(LidStyle.Flat, ProjectLimits.Apply(new() { Bins = new[] { Flipping, Flipping }, FoldOut = new() { IsUsed = true } }).Bins[1].Lid.Style);
    }

    [Theory]
    [InlineData(HookKind.Loose, 2, 14, 20, 25, 4)]
    [InlineData(HookKind.Loose, 1, 60, 3, 8, 2)]
    [InlineData(HookKind.Loose, 4, 10, 40, 60, 8)]
    [InlineData(HookKind.Fixed, 3, 14, 20, 25, 5)]
    public void Hooks_hold_the_bin_at_its_back(HookKind kind, int count, double width, double gap, double drop, double thickness)
    {
        var hooks = new HookDesign { Kind = kind, Count = count, Width = width, Gap = gap, Drop = drop, Thickness = thickness };
        var model = AssertFits(new() { Bins = new[] { Flipping with { Hooks = hooks }, Flipping with { Name = "B", Hooks = hooks, Lid = new(), Perforation = new() { Walls = Walls.All } } } });
        Assert.Equal(kind == HookKind.Loose ? 2 * count : 0, model.Parts.Count(p => p.Kind == PartKind.Hook));
        // The edge fits between the back and the end of the hook.
        double back = model.Project.Frame.Depth, far = model.Parts.SelectMany(p => p.Assembled.Vertices).Max(v => v.Y);
        Assert.InRange(far - back, gap + thickness - .01, gap + 2 * thickness + 4);
    }

    [Theory]
    [InlineData(HookKind.Pegboard, 6)]
    [InlineData(HookKind.Cleat, 12)]
    public void Bins_hang_on_pegboards_and_cleats(HookKind kind, double gap)
    {
        var hooks = new HookDesign { Kind = kind, Count = 2, Gap = gap };
        var model = AssertFits(new() { Bins = new[] { Flipping with { Hooks = hooks }, Flipping with { Name = "B", Hooks = hooks, Lid = new() } } });
        Assert.Equal(4, model.Parts.Count(p => p.Kind == PartKind.Hook));
    }

    [Theory]
    [InlineData(PegBoard.Quarter, PegStyle.Swing, 15)]
    [InlineData(PegBoard.Quarter, PegStyle.Snap, 0)]
    [InlineData(PegBoard.Skadis, PegStyle.Drop, 30)]
    [InlineData(PegBoard.Square, PegStyle.Bolts, 0)]
    public void Bins_go_on_all_pegboards(PegBoard board, PegStyle pegs, double tilt)
    {
        var hooks = new HookDesign { Kind = HookKind.Pegboard, Board = board, Pegs = pegs, Tilt = tilt, Gap = PegHoles.UsualThickness(board) };
        var project = ProjectLimits.Apply(new() { Bins = new[] { Flipping with { Height = 90, Hooks = hooks } } });
        Assert.Null(Conflicts.Hooks(project, 0));
        Assert.Contains(AssertFits(project).Parts, p => p.Kind == PartKind.Hook);
        Assert.NotNull(Conflicts.Hooks(project with { Bins = new[] { project.Bins[0] with { Hooks = hooks with { Board = PegBoard.Quarter, Pegs = PegStyle.Drop } } } }, 0));
    }

    [Fact]
    public void What_is_in_the_way_of_hooks_is_told()
    {
        static string? Reason(BinDesign bin, StackProject? p = null) => Conflicts.Hooks((p ?? new()) with { Bins = new[] { bin } }, 0);
        var bin = new BinDesign { Hooks = new() { Kind = HookKind.Loose } };
        Assert.Null(Reason(bin));
        Assert.Null(Reason(bin with { Height = 90, Lid = new() { Style = LidStyle.Flat, Hinge = HingeSide.Back } }));
        Assert.Contains("below the hinge", Reason(bin with { Height = 20, Lid = new() { Style = LidStyle.Flat, Hinge = HingeSide.Back } }));
        Assert.Null(Reason(bin with { Lid = new() { Style = LidStyle.Flat, Hinge = HingeSide.Left } }));
        Assert.NotNull(Reason(bin with { Height = 20 }));
        Assert.NotNull(Reason(bin, new() { Frame = new() { Latches = LatchSides.FrontAndBack } }));
        Assert.NotNull(Reason(bin, new() { Drawers = new() { IsUsed = true } }));
    }

    [Theory]
    [InlineData(HingeSide.Back)]
    [InlineData(HingeSide.Left)]
    public void Hinges_and_levers_come_with_their_pins(HingeSide side)
    {
        var model = AssertFits(new() { Frame = new() { Latches = LatchSides.None }, Bins = new BinDesign[] { new() { Lid = new() { Style = LidStyle.Flat, Hinge = side, Latch = new() { Kind = LidLatchKind.Lever, Count = 1 } } } } });
        Assert.Contains(model.Parts, p => p.Kind == PartKind.Pin && p.Name.Contains("hinge pin"));
        Assert.Contains(model.Parts, p => p.Kind == PartKind.Pin && p.Name.Contains("latch pin"));
    }

    [Fact]
    public void Swing_levers_come_with_their_pins()
    {
        var model = AssertFits(new() { Frame = new() { Latches = LatchSides.LeftAndRight, LatchKind = LatchKind.SwingLever }, Bins = new BinDesign[] { new() { Name = "A" }, new() { Name = "B" } } });
        int levers = model.Parts.Count(p => p.Kind == PartKind.Latch);
        Assert.True(levers > 0);
        Assert.Equal(levers, model.Parts.Count(p => p.Name.Contains("lever pin")));
    }

    [Theory]
    [InlineData(HookKind.Keyholes, 2, 0, 4)]
    [InlineData(HookKind.Keyholes, 3, 3, 5)]
    [InlineData(HookKind.Magnets, 4, 3, 4)]
    [InlineData(HookKind.PlateAbove, 3, 3, 4)]
    [InlineData(HookKind.PlateSides, 2, 0, 4)]
    [InlineData(HookKind.PlateSides, 4, 3, 5)]
    public void Bins_can_be_mounted_on_a_wall(HookKind kind, int count, double lip, double screw)
    {
        var bin = new BinDesign { Name = "A", Height = 110, Lid = new() { Style = LidStyle.None }, Hooks = new() { Kind = kind, Count = count, Screw = screw } };
        var project = ProjectLimits.Apply(new() { Frame = new() { Width = 180, LipWidth = lip }, Bins = new[] { bin } });
        Assert.Null(Conflicts.Hooks(project, 0));
        var model = AssertFits(project);
        var mesh = model.Parts.Single(p => p.Kind == PartKind.Bin).Assembled;
        Assert.DoesNotContain(model.Parts, p => p.Kind == PartKind.Hook);
        Assert.DoesNotContain(model.Bins[0].Notes, n => n.Contains("only room"));
        var g = model.Project.Frame;
        double back = g.Depth, far = mesh.Vertices.Max(v => v.Y);
        Assert.True(far > back + lip + 1);
        Assert.Equal(kind == HookKind.PlateSides, mesh.Vertices.Max(v => v.X) > g.Width + 12);
        Assert.Equal(kind == HookKind.PlateAbove, mesh.Vertices.Max(v => v.Z) > 125);
        // It touches the wall further down as well.
        Assert.Contains(mesh.Vertices, v => v.Y > far - .01 && v.Z < 40);
        if (!bin.Hooks.IsPlate) return;
        // The holes go through, and nothing is in the way of a screwdriver.
        var solid = new Probe(mesh);
        var holes = mesh.Vertices.Where(v => v.Y > far - .001).GroupBy(v => (Math.Round(v.X, 3), Math.Round(v.Z, 3))).Select(q => q.Key).ToList();
        double head = screw * 1.1, x = kind == HookKind.PlateSides ? mesh.Vertices.Max(v => v.X) - 3 - head : 0, z = kind == HookKind.PlateSides ? holes.Max(q => q.Item2) - 3 - head : mesh.Vertices.Max(v => v.Z) - 5 - head;
        // Beside the corners of the mesh, which a line could just touch.
        const double aside = .137;
        for (double y = -20; y < far + 1; y += .5) Assert.False(solid.Column((kind == HookKind.PlateSides ? x : g.Width / 2) + aside, y + .011).Any(q => q.From < z + aside && q.To > z + aside), $"There is something at {y}.");
    }

    [Fact]
    public void What_is_in_the_way_of_a_plate_is_told()
    {
        static string? Reason(StackProject p) => Conflicts.Hooks(p, 0);
        var above = new BinDesign { Height = 110, Lid = new() { Style = LidStyle.Flat }, Hooks = new() { Kind = HookKind.PlateAbove } };
        Assert.Contains("lid", Reason(new() { Bins = new[] { above } }));
        Assert.Contains("next bin", Reason(new() { Bins = new[] { above, above } }));
        var sides = above with { Hooks = new() { Kind = HookKind.PlateSides } };
        Assert.Null(Reason(new() { Bins = new[] { sides } }));
        Assert.Contains("Neighbors", Reason(new() { Frame = new() { SideJoint = SideJoint.Both }, Bins = new[] { sides } }));
        Assert.Contains("low", Reason(new() { Bins = new[] { sides with { Height = 30 } } }));
    }

    [Theory]
    [InlineData(HookKind.Loose, 0)]
    [InlineData(HookKind.Keyholes, 0)]
    [InlineData(HookKind.Keyholes, 3)]
    [InlineData(HookKind.Magnets, 3)]
    [InlineData(HookKind.PlateSides, 0)]
    [InlineData(HookKind.Pegboard, 3)]
    [InlineData(HookKind.Cleat, 0)]
    public void Hinged_lids_open_before_the_wall(HookKind kind, double lip)
    {
        foreach (var latches in new[] { LatchSides.None, LatchSides.LeftAndRight })
        {
            var bin = new BinDesign { Name = "A", Height = 110, Lid = new() { Style = LidStyle.Flat, Hinge = HingeSide.Back, Finish = new() { Overhang = 2 } }, Hooks = new() { Kind = kind, Gap = kind == HookKind.Pegboard ? 6 : 12 } };
            var project = ProjectLimits.Apply(new() { Frame = new() { Width = 180, LipWidth = lip, Latches = latches }, Bins = new[] { bin } });
            Assert.Null(Conflicts.Hooks(project, 0));
            var model = AssertFits(project);
            Assert.DoesNotContain(model.Bins[0].Notes, n => n.Contains("no hinge") || n.Contains("There are no"));
            var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
            foreach (var part in model.Parts.Where(p => p.Kind is PartKind.Bin or PartKind.Hook)) Assert.True(Probe.Interference(new(part.Assembled), new(lid.Opened!)) < .05, $"The open lid is in {part.Name}.");
            if (kind == HookKind.Loose) continue;
            double wall = project.Frame.Depth + StackModelBuilder.HookOf(model.Project, 0, new(model.Project.Frame)).Face;
            Assert.True(lid.Opened!.Vertices.Max(v => v.Y) < wall, "The open lid meets the wall.");
        }
    }
}
