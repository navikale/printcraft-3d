using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Features.Bins;
using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Parts must go together: no two may share space, but stacked bins must rest on each other and latches must hold.</summary>
public class FitTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());
    static StackModel Build(StackFrame frame, params BinDesign[] bins) => Builder.Build(ProjectLimits.Apply(new() { Frame = frame, Bins = bins }));

    static void AssertNothingCollides(StackModel model)
    {
        var probes = model.Parts.Select(p => new Probe(p.Assembled)).ToList();
        var pairs = from a in Enumerable.Range(0, probes.Count) from b in Enumerable.Range(a + 1, probes.Count - a - 1) select (a, b);
        Parallel.ForEach(pairs, pair =>
        {
            double shared = Probe.Interference(probes[pair.a], probes[pair.b]);
            Assert.True(shared < 1e-3, $"{model.Parts[pair.a].Name} and {model.Parts[pair.b].Name} share {shared:0.###} mm.");
        });
    }

    [Theory]
    [InlineData(1.2, 1.6, .3, LatchSides.LeftAndRight)]
    [InlineData(0, 1.2, .2, LatchSides.FrontAndBack)]
    [InlineData(3, 2.4, .5, LatchSides.LeftAndRight)]
    [InlineData(1.2, 1.6, .3, LatchSides.None)]
    public void Presets_stack_without_collisions(double lip, double wall, double clearance, LatchSides latches)
    {
        var frame = new StackFrame { LipWidth = lip, Wall = wall, Clearance = clearance, Latches = latches };
        AssertNothingCollides(Build(frame, BinPresets.All.Select(p => p.Create(frame)).ToArray()));
    }

    [Fact]
    public void Bins_stand_on_stackable_lids() =>
        AssertNothingCollides(Build(new(), new BinDesign { Lid = new() { Style = LidStyle.Stackable } }, new BinDesign { Lid = new() { Style = LidStyle.Flat } }, new BinDesign { Lid = new() { Style = LidStyle.Flat } }));

    [Theory]
    [InlineData(LidStyle.None)]
    [InlineData(LidStyle.Flat)]
    [InlineData(LidStyle.Stackable)]
    public void Parts_rest_on_the_rim_and_latches_hold_them(LidStyle lid)
    {
        var bins = lid == LidStyle.None ? new BinDesign[] { new(), new() } : new BinDesign[] { new() { Lid = new() { Style = lid } } };
        double Shared(LatchSides latches, double lift)
        {
            var parts = Build(new() { Latches = latches }, bins).Parts;
            return Probe.Interference(new(parts[0].Assembled), new(parts[1].Assembled), lift, 20000);
        }
        Assert.True(Shared(LatchSides.LeftAndRight, 0) < 1e-3);
        Assert.True(Shared(LatchSides.LeftAndRight, -.2) > .1, "The part does not rest on the rim.");
        Assert.True(Shared(LatchSides.LeftAndRight, .1) < 1e-3, "The latch has no play.");
        Assert.True(Shared(LatchSides.LeftAndRight, 1) > .5, "The latch does not hold.");
        Assert.True(Shared(LatchSides.None, 1) < 1e-3);
    }

    /// <summary>A lid that flips lies between the walls, where no latch holds it.</summary>
    static IEnumerable<LidStyle> LatchedLids => Enum.GetValues<LidStyle>().Where(s => s != LidStyle.Flip);
    public static IEnumerable<object[]> Kinds => from kind in new[] { LatchKind.SwingLever, LatchKind.Pin, LatchKind.Snap } from lid in LatchedLids select new object[] { kind, lid };

    [Theory, MemberData(nameof(Kinds))]
    public void Every_kind_of_latch_fits_and_holds(LatchKind kind, LidStyle lid)
    {
        foreach (var (clearance, lip) in new[] { (.3, 1.2), (1, 0), (.1, 4) })
        {
            var bin = new BinDesign { Height = 80, Ribs = new() { PerWall = 5 }, Perforation = new() { Walls = Walls.All } };
            var bins = lid == LidStyle.None ? new[] { bin, bin, bin } : new[] { bin with { Lid = new() { Style = lid } } };
            var model = Build(new() { LatchKind = kind, Clearance = clearance, LipWidth = lip }, bins);
            Assert.All(model.Bins, b => Assert.Empty(b.Notes));
            foreach (var part in model.Parts.DistinctBy(p => p.Name)) MeshCheck.AssertPrintable(part.Printed, part.Name);
            AssertNothingCollides(model);
            Assert.Equal(kind == LatchKind.Snap ? 0 : 2, model.Parts.Count(p => p.Kind == PartKind.Latch && p.Bin == 0));
            // What stands on the first bin rests on it, and is held by the bin or by its levers or pins.
            var above = new Probe(model.Parts.First(p => p.Kind == PartKind.Lid || p.Kind == PartKind.Bin && p.Bin == 1).Assembled);
            var holding = model.Parts.Where(p => p.Bin == 0 && p.Kind is PartKind.Bin or PartKind.Latch).Where(p => p.Bin == 0).Select(p => new Probe(p.Assembled)).ToList();
            double Held(double lift) => holding.Max(h => Probe.Interference(h, above, lift, 60000));
            Assert.True(Held(-.2) > .1, "The part does not rest on the rim.");
            Assert.True(Held(1) > .25, $"The latch does not hold: {Held(1)}.");
        }
    }

    [Theory]
    [InlineData(true, LatchSides.LeftAndRight)]
    [InlineData(false, LatchSides.LeftAndRight)]
    [InlineData(true, LatchSides.FrontAndBack)]
    public void Flat_lids_end_behind_the_front_opening(bool isHinged, LatchSides latches)
    {
        foreach (var kind in Enum.GetValues<LatchKind>())
        {
            var bin = new BinDesign { Height = 80, Front = new() { IsUsed = true, Reach = 42 }, Lid = new() { Style = LidStyle.Flat, IsHinged = isHinged, CoversFront = false } };
            var model = Build(new() { Latches = latches, LatchKind = kind }, bin);
            var lid = model.Parts.Single(p => p.Kind == PartKind.Lid);
            Assert.Equal(42, lid.Assembled.Vertices.Min(v => v.Y), 3);
            Assert.True(lid.Assembled.Vertices.Max(v => v.Y) >= 120 - 1e-6);
            if (latches == LatchSides.LeftAndRight) Assert.Equal(78, lid.Size.Y, 3);
            MeshCheck.AssertPrintable(lid.Printed, "Lid");
            AssertNothingCollides(model);
            AssertNothingCollides(model with { Parts = model.Parts.Select(p => p.Opened is null ? p : p with { Assembled = p.Opened }).ToList() });
            var body = new Probe(model.Parts[0].Assembled);
            Assert.True(Probe.Interference(body, new(lid.Assembled), -.2) > .1, "The lid does not rest on the rim.");
            if (latches == LatchSides.LeftAndRight) Assert.Equal(2, new BinLayout(new(model.Project.Frame), bin, new(model.Project.Frame with { Depth = 78 })).Arms.Count);
        }
    }

    [Theory]
    [InlineData(LatchKind.SpringArm)]
    [InlineData(LatchKind.SwingLever)]
    [InlineData(LatchKind.Pin)]
    [InlineData(LatchKind.Snap)]
    public void Latches_stay_clear_of_hinged_fronts(LatchKind kind)
    {
        foreach (var lid in LatchedLids)
        {
            var bin = new BinDesign { Height = 80, Front = new() { IsUsed = true, Reach = 46 }, Lid = new() { IsHinged = true, Style = lid }, Ribs = new() { PerWall = 4 } };
            var model = Build(new() { LatchKind = kind }, lid == LidStyle.None ? new[] { bin, new BinDesign { Height = 80, Ribs = new() { PerWall = 4 } } } : new[] { bin });
            Assert.DoesNotContain(model.Bins[0].Notes, n => n.Contains("latch"));
            AssertNothingCollides(model);
            var above = new Probe(model.Parts.First(p => p.Kind == PartKind.Lid || p.Kind == PartKind.Bin && p.Bin == 1).Assembled);
            var holding = model.Parts.Where(p => p.Bin == 0 && p.Kind is PartKind.Bin or PartKind.Latch).Where(p => p.Bin == 0).Select(p => new Probe(p.Assembled)).ToList();
            Assert.True(holding.Max(h => Probe.Interference(h, above, 1, 60000)) > .25, $"{kind} does not hold {lid}.");
        }
    }

    [Fact]
    public void Each_bin_has_its_own_front_and_lid()
    {
        var document = new StackDocument(new() { Bins = new BinDesign[] { new() { Height = 80 }, new() { Height = 80 }, new() { Height = 80, Lid = new() { Style = LidStyle.Flat, Thickness = 5 } } } });
        var feature = new BinsFeature();
        feature.Handle(new HingeLids(true, AllBins: true), document);
        feature.Handle(new SetFront(1, FrontKind.Open), document);
        feature.Handle(new SetFront(2, FrontKind.Closed), document);
        document.Settle();
        Assert.Equal(new[] { FrontKind.Hinged, FrontKind.Open, FrontKind.Closed }, document.Project.Bins.Select(b => b.FrontKind));
        var model = Builder.Build(document.Project);
        Assert.Equal(new[] { 0 }, model.Parts.Where(p => p.Kind == PartKind.HingedLid).Select(p => p.Bin));
        Assert.Equal(120, model.Parts.Single(p => p.Kind == PartKind.Lid).Size.Y, 3);
        AssertNothingCollides(model);
        // Older projects had one thickness for both lids.
        var old = StackJson.Deserialize("{\"Bins\":[{\"Height\":80,\"Lid\":{\"IsHinged\":true,\"Thickness\":2.6,\"IsVented\":true}}]}").Bins[0].Lid;
        Assert.Equal((2.6, true), (old.HingedThickness, old.IsHingedVented));
    }

    [Theory]
    [InlineData(SlotLayout.LeftToRight)]
    [InlineData(SlotLayout.FrontToBack)]
    [InlineData(SlotLayout.Both)]
    public void Dividers_fit_every_slot(SlotLayout layout)
    {
        var model = Build(new(), new BinDesign { Slots = new() { Layout = layout, Pitch = 16, Dividers = 30 } });
        Assert.True(model.Parts.Count > 5);
        AssertNothingCollides(model);
    }

    [Theory]
    [InlineData(0, SlotLayout.Both, 0)]
    [InlineData(12, SlotLayout.Both, 0)]
    [InlineData(40, SlotLayout.None, 20)]
    [InlineData(12, SlotLayout.FrontToBack, 0)]
    public void Bins_with_extended_fronts_go_together(double extension, SlotLayout slots, double scoop)
    {
        var bin = new BinDesign
        {
            Height = 80, Front = new() { IsUsed = true, Extension = extension }, ScoopRadius = scoop, Ribs = new() { PerWall = 4 },
            Slots = new() { Layout = slots, Dividers = 30 }, Label = new() { Style = LabelStyle.Insert, Text = "Valves", Height = 14 },
            Perforation = new() { Walls = Walls.Left | Walls.Right }, Partitions = slots == SlotLayout.None ? new Partition[] { new() { Position = 70 }, new() { Run = Run.LeftToRight, Position = 25 } } : Array.Empty<Partition>()
        };
        var model = Build(new(), bin, bin with { Lid = new() { Style = LidStyle.Flat } });
        Assert.Contains(model.Parts, p => p.Kind == PartKind.LabelInsert);
        foreach (var part in model.Parts.DistinctBy(p => p.Name)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        AssertNothingCollides(model);
    }

    [Theory]
    [InlineData(12, 1.6, LatchSides.LeftAndRight, SlotLayout.None)]
    [InlineData(0, 2.4, LatchSides.FrontAndBack, SlotLayout.Both)]
    [InlineData(40, 1.2, LatchSides.None, SlotLayout.FrontToBack)]
    public void Hinged_lids_open_below_the_next_bin(double extension, double wall, LatchSides latches, SlotLayout slots)
    {
        var frame = new StackFrame { Wall = wall, Latches = latches };
        var bin = new BinDesign
        {
            Height = 80, Front = new() { IsUsed = true, Extension = extension }, Lid = new() { IsHinged = true, IsVented = true }, Ribs = new() { PerWall = 4 }, Slots = new() { Layout = slots, Dividers = 30 },
            Label = new() { Style = LabelStyle.Insert, Text = "Valves" }, Perforation = new() { Walls = Walls.Left | Walls.Right },
            Partitions = slots == SlotLayout.None ? new Partition[] { new() { Position = 70 }, new() { Run = Run.LeftToRight, Position = 25 }, new() { Run = Run.LeftToRight, Position = 48 } } : Array.Empty<Partition>()
        };
        var model = Build(frame, bin, bin, bin with { Lid = bin.Lid with { Style = LidStyle.Flat } });
        Assert.Equal(3, model.Parts.Count(p => p.Kind == PartKind.HingedLid));
        foreach (var part in model.Parts.DistinctBy(p => p.Name)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        AssertNothingCollides(model);
        AssertNothingCollides(model with { Parts = model.Parts.Select(p => p.Opened is null ? p : p with { Assembled = p.Opened }).ToList() });

        var parts = model.Parts.Where(p => p.Bin == 0).ToList();
        var (body, lid) = (new Probe(parts[0].Assembled), parts.Single(p => p.Kind == PartKind.HingedLid));
        Assert.True(Probe.Interference(body, new(lid.Assembled), 1.5) > .3, "The pins do not hold the lid.");
        // On the whole way, only the bumps that hold the lid open may be touched, at the sides.
        var g = new FrameGeometry(model.Project.Frame);
        var layout = new BinLayout(g, model.Project.Bins[0]);
        var hinge = layout.Front!.Lid!;
        Assert.Equal(extension < 40, layout.HasLidStop(layout.Front));
        var others = model.Parts.Where(p => p != lid && p.Bin < 2).Select(p => new Probe(p.Assembled)).ToList();
        double touched = 0;
        for (int i = 1; i < 12; i++)
        {
            var moving = new Probe(new PartMesher(g, new BlockText()).Hinged(layout, hinge, hinge.ClosedAngle * i / 12).Mesh);
            double shared = others.Max(o => Probe.Interference(o, moving, 0, 20000));
            touched = Math.Max(touched, shared);
            for (double x = wall + 1; x < 160 - wall; x += 3) for (double y = -extension - 5; y < 60; y += 1.5)
                foreach (var p in moving.Column(x, y)) foreach (var o in others) foreach (var q in o.Column(x, y))
                    Assert.True(Math.Min(p.To, q.To) - Math.Max(p.From, q.From) < 1e-3, $"The lid touches something at {x}, {y} on its way.");
        }
        Assert.Equal(extension < 40, touched > .1);
    }

    [Theory]
    [InlineData(true, 0, LatchSides.LeftAndRight)]
    [InlineData(true, 0, LatchSides.FrontAndBack)]
    [InlineData(false, 0, LatchSides.LeftAndRight)]
    [InlineData(true, 25, LatchSides.LeftAndRight)]
    public void Stepped_bins_leave_the_lids_below_free(bool isHinged, double step, LatchSides latches)
    {
        var bin = new BinDesign
        {
            Height = 80, Front = new() { IsUsed = true, Reach = 42 }, Lid = new() { IsHinged = isHinged }, Ribs = new() { PerWall = 4 }, Label = new() { Style = LabelStyle.Insert, Text = "Valves" },
            Partitions = new Partition[] { new() { Run = Run.LeftToRight, Position = 500 } }
        };
        var project = ProjectLimits.Apply(new() { Frame = new() { Latches = latches }, IsStepped = true, Step = step, Bins = new[] { bin, bin, bin with { Lid = bin.Lid with { Style = LidStyle.Flat } } } });
        var frames = SteppedStack.Frames(project);
        Assert.Equal(120, frames[2].Depth);
        Assert.Equal(step > 0 ? step : isHinged ? 52 : 42, frames[0].Depth - frames[1].Depth);
        var model = Builder.Build(project);
        foreach (var part in model.Parts.DistinctBy(p => p.Name)) MeshCheck.AssertPrintable(part.Printed, part.Name);
        AssertNothingCollides(model);
        AssertNothingCollides(model with { Parts = model.Parts.Select(p => p.Opened is null ? p : p with { Assembled = p.Opened }).ToList() });

        // The backs are flush, and each bin rests on the one below and is held by its latches.
        var bodies = model.Parts.Where(p => p.Kind == PartKind.Bin).Select(p => new Probe(p.Assembled)).ToList();
        double back = frames[0].Depth - .8;
        Assert.All(bodies.Select((b, i) => b.IsSolid(80, back, model.Bins[i].Base + 40)), Assert.True);
        Assert.True(Probe.Interference(bodies[0], bodies[1], -.2) > .1, "The bin does not rest on the one below.");
        Assert.True(Probe.Interference(bodies[0], bodies[1], 1) > .5, "The latch does not hold.");
        if (!isHinged) return;
        var lids = model.Parts.Where(p => p.Kind == PartKind.HingedLid).ToList();
        double Rise(StackPart lid) => lid.Opened!.Vertices.Max(v => v.Z) - lid.Assembled.Vertices.Max(v => v.Z);
        // A lid that is free opens far beyond level.
        Assert.Equal(step == 0, Rise(lids[0]) > 30);
        Assert.True(Rise(lids[2]) < 5);
        if (step == 0) Assert.True(lids[0].Assembled.Vertices.Max(v => v.Y) < frames[0].Depth - frames[1].Depth, "The lid is covered.");
    }

    [Fact]
    public void Every_preset_can_get_a_hinged_lid()
    {
        var frame = new StackFrame();
        var document = new StackDocument(new() { Frame = frame, Bins = BinPresets.All.Select(p => p.Create(frame)).ToArray() });
        new BinsFeature().Handle(new HingeLids(true, AllBins: true), document);
        var model = Builder.Build(ProjectLimits.Apply(document.Project));
        AssertNothingCollides(Builder.Build(ProjectLimits.Apply(document.Project with { IsStepped = true })));
        Assert.Equal(BinPresets.All.Count, model.Parts.Count(p => p.Kind == PartKind.HingedLid));
        AssertNothingCollides(model);
    }

    [Theory]
    [InlineData(LatchSides.LeftAndRight, 12)]
    [InlineData(LatchSides.None, 0)]
    public void Lids_close_extended_fronts_if_wanted(LatchSides latches, double extension)
    {
        var frame = new StackFrame { Latches = latches };
        StackModel Covered(bool covers) => Build(frame, new BinDesign { Height = 80, Front = new() { IsUsed = true, Height = 35, Reach = 45, Extension = extension }, Lid = new() { Style = LidStyle.Flat, CoversFront = covers } });
        // From the inside of the bin, no line forwards may lead out above the front wall, apart from the gap.
        int Blocked(StackModel model)
        {
            var probe = new Probe(model.Parts[1].Assembled);
            return Enumerable.Range(37, 42).Count(z => Enumerable.Range(-150, 200).Any(y => probe.IsSolid(80, y / 10.0, z)));
        }
        Assert.Equal(42, Blocked(Covered(true)));
        Assert.True(Blocked(Covered(false)) < 10);
        MeshCheck.AssertPrintable(Covered(true).Parts[1].Printed, "Lid");
        AssertNothingCollides(Covered(true));
        // The lid comes off upwards.
        var parts = Covered(true).Parts;
        if (latches == LatchSides.None) foreach (double lift in new[] { 1, 5, 20 }) Assert.True(Probe.Interference(new(parts[0].Assembled), new(parts[1].Assembled), lift) < 1e-3);
    }

    [Fact]
    public void Extended_fronts_are_open_over_the_full_width_and_stand_out()
    {
        var frame = new StackFrame { Latches = LatchSides.None };
        var probe = new Probe(Build(frame, new BinDesign { Height = 80, Front = new() { IsUsed = true, Height = 35, Reach = 45, Extension = 12 } }).Parts[0].Assembled);
        double middle = frame.Wall / 2;
        for (double x = middle; x < 160; x += 5) for (double y = -14; y < 10; y += 1) Assert.False(probe.IsSolid(x, y, 50), $"There is material at {x}, {y}.");
        Assert.True(probe.IsSolid(80, middle - 11.9, 34.8));
        Assert.True(probe.IsSolid(middle, 40, 30) && probe.IsSolid(middle, 60, 70) && probe.IsSolid(middle, 60, 79));
        Assert.False(probe.IsSolid(middle, 30, 70) || probe.IsSolid(-.6, 30, 78));
    }

    [Fact]
    public void Openings_and_holes_go_through()
    {
        var frame = new StackFrame { Latches = LatchSides.None };
        var bin = new BinDesign
        {
            Openings = new Opening[] { new() { Width = 60, Bottom = 30 }, new() { Wall = Walls.Right, Shape = OpeningShape.Window, Width = 40, Height = 20, Bottom = 25, Offset = 10 } },
            Perforation = new() { Walls = Walls.Back, Floor = true, Pattern = HolePattern.Round, Size = 6, Web = 3 }
        };
        var probe = new Probe(Build(frame, bin).Parts[0].Assembled);
        double middle = frame.Wall / 2;
        Assert.False(probe.IsSolid(80, middle, 50));
        Assert.False(probe.IsSolid(80, middle, 69));
        Assert.False(probe.IsSolid(80, -.6, 69), "The lip crosses the notch.");
        Assert.True(probe.IsSolid(80, middle, 25));
        Assert.True(probe.IsSolid(130, middle, 50));
        // Seen from outside, right is towards the back.
        Assert.False(probe.IsSolid(160 - middle, 70, 35));
        Assert.True(probe.IsSolid(160 - middle, 40, 35));
        Assert.True(probe.IsSolid(middle, 60, 35));
        var layout = new BinLayout(new(frame), bin);
        Assert.All(layout.WallHoles(Walls.Back), h => Assert.False(probe.IsSolid(80 - h.Average(q => q.X), 120 - middle, h.Average(q => q.Y))));
        Assert.All(layout.FloorHoles(), h => Assert.False(probe.IsSolid(h.Average(q => q.X), h.Average(q => q.Y), .8)));
        Assert.True(layout.WallHoles(Walls.Back).Count > 50 && layout.FloorHoles().Count > 50);
        Assert.Empty(layout.WallHoles(Walls.Front));
    }

    [Fact]
    public void Measured_volume_matches_a_known_box()
    {
        var mesh = new TriangleMesh();
        mesh.AddPrism(Outlines.Rectangle(new(0, 0, 100, 1.6)), 0, 50);
        mesh.AddPrism(Outlines.Rectangle(new(50, 0, 100, 1.6)), 0, 50);
        Assert.InRange(MeshMeasure.Volume(mesh), 12000 * .98, 12000 * 1.02);
    }
}
