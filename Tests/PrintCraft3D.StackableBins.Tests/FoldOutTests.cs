using PrintCraft3D.StackableBins.Features.Presets;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>The toolbox with trays on links.</summary>
public class FoldOutTests
{
    static readonly StackModelBuilder Builder = new(new BlockText());

    static StackModel Build(double width, double depth, double wall, bool hasHandle, bool hasLids, LabelStyle label = LabelStyle.RaisedText, TrayLidHold hold = TrayLidHold.Loose, bool hasSideHandles = false, double height = 60, HingeSide hinge = HingeSide.None, Func<FoldOutStyle, FoldOutStyle>? change = null)
    {
        var tray = new BinDesign { Name = "Tray", Height = 35, Lid = new() { Style = hasLids ? LidStyle.Flat : LidStyle.None, Hinge = hinge }, Label = new() { Style = label, Width = 60, Height = 12 } };
        return Builder.Build(ProjectLimits.Apply(new()
        {
            Frame = new() { Width = width, Depth = depth, Wall = wall }, FoldOut = (change ?? (s => s))(new() { IsUsed = true, HasHandle = hasHandle, LidHold = hold, HasSideHandles = hasSideHandles }),
            Bins = new[] { tray with { Name = "Base", Height = height }, tray with { Partitions = new Partition[] { new() { Position = 40 }, new() { Run = Run.LeftToRight, Position = depth / 2 } } }, tray with { Insert = new() { IsUsed = true, Sections = new InsertSection[] { new() { Diameter = 8, Count = 6 } } } } }
        }));
    }

    [Theory]
    [InlineData(StackKind.Bins)]
    [InlineData(StackKind.Drawers)]
    [InlineData(StackKind.FoldOut)]
    public void Panels_can_ask_about_a_toolbox_for_stacks_of_any_size(StackKind kind)
    {
        foreach (double width in new[] { 10.0, 40, 90, 120, 300 })
            foreach (double depth in new[] { 10.0, 40, 70, 90, 110, 300 })
            {
                var p = ProjectLimits.Apply(new() { Frame = new() { Width = width, Depth = depth }, FoldOut = new() { IsUsed = kind == StackKind.FoldOut }, Drawers = new() { IsUsed = kind == StackKind.Drawers }, Bins = new BinDesign[] { new(), new(), new() } });
                Conflicts.SideHandles(p);
                foreach (var handle in Enum.GetValues<TrayHandle>()) Conflicts.Handle(p, handle);
            }
    }

    static double Overlap(TriangleMesh a, TriangleMesh b) => Probe.Interference(new(a), new(b), samples: 6000);

    [Theory]
    [InlineData(220, 160, 2, true, false, LabelStyle.RaisedText)]
    [InlineData(220, 160, 2, true, true, LabelStyle.Insert)]
    [InlineData(100, 130, 1.2, false, true, LabelStyle.None)]
    [InlineData(300, 260, 3, true, true, LabelStyle.RaisedText)]
    [InlineData(220, 160, 2, true, true, LabelStyle.RaisedText, TrayLidHold.Snap)]
    [InlineData(200, 150, 1.6, false, true, LabelStyle.Insert, TrayLidHold.Snap)]
    [InlineData(220, 160, 2, true, true, LabelStyle.None, TrayLidHold.Latches)]
    [InlineData(260, 180, 2, false, true, LabelStyle.Insert, TrayLidHold.Latches)]
    [InlineData(220, 160, 2, true, true, LabelStyle.None, TrayLidHold.Levers)]
    [InlineData(260, 180, 2, false, true, LabelStyle.Insert, TrayLidHold.Levers)]
    public void Parts_are_printable_and_clear_of_each_other(double width, double depth, double wall, bool hasHandle, bool hasLids, LabelStyle label, TrayLidHold hold = TrayLidHold.Loose)
    {
        AssertFits(Build(width, depth, wall, hasHandle, hasLids, label, hold, hasSideHandles: true, height: 75 + depth / 10));
    }

    static void AssertFits(StackModel model)
    {
        Assert.All(model.Bins, b => Assert.DoesNotContain(b.Notes, n => n.Contains("room")));
        Assert.Equal(2, model.Parts.Count(p => p.Kind == PartKind.Handle));
        Assert.Equal(8, model.Parts.Count(p => p.Kind == PartKind.Link));
        Assert.Equal(3, model.Parts.Count(p => p.Kind == PartKind.Bin));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        foreach (bool isOpen in new[] { false, true })
        {
            var parts = model.Parts.Select(p => (p.Name, Mesh: isOpen && p.Opened is not null ? p.Opened : p.Assembled)).ToList();
            for (int i = 0; i < parts.Count; i++)
                for (int k = i + 1; k < parts.Count; k++) Assert.True(Overlap(parts[i].Mesh, parts[k].Mesh) < .02, $"{parts[i].Name} and {parts[k].Name} collide, open: {isOpen}.");
        }
    }

    [Theory]
    [InlineData(TrayHandle.Plate, 60, 26, 3, SideHandle.Bar, 80, 26, 5, 10)]
    [InlineData(TrayHandle.Plate, 300, 70, 8, SideHandle.Arch, 200, 60, 14, 24)]
    [InlineData(TrayHandle.Arch, 130, 34, 4, SideHandle.Arch, 112, 34, 8, 14)]
    [InlineData(TrayHandle.Arch, 170, 60, 5, SideHandle.Fingers, 112, 34, 8, 14)]
    [InlineData(TrayHandle.Twin, 200, 34, 4, SideHandle.Fingers, 80, 26, 14, 10)]
    [InlineData(TrayHandle.Twin, 400, 50, 6, SideHandle.Fingers, 130, 50, 5, 20)]
    [InlineData(TrayHandle.Strap, 140, 30, 4, SideHandle.Bar, 100, 40, 10, 18)]
    public void Handles_of_all_types_and_sizes_are_printable_and_clear(TrayHandle handle, double width, double height, double thickness, SideHandle side, double length, double reach, double bar, double wide)
    {
        FoldOutStyle Change(FoldOutStyle s) => s with { Handle = handle, HandleWidth = width, HandleHeight = height, HandleThickness = thickness, SideHandle = side, SideHandleLength = length, SideHandleReach = reach, SideHandleBar = bar, SideHandleWidth = wide };
        var model = Build(260, 200, 2, true, true, LabelStyle.None, hasSideHandles: true, height: 110, change: Change);
        AssertFits(model);
        var trays = model.Parts.Where(p => p.Kind == PartKind.Bin && p.Bin > 0).Select(p => p.Assembled).ToList();
        Assert.All(trays, t => Assert.Equal(110 + 35 + height, t.Vertices.Max(v => v.Z), 6));
        var grip = model.Parts.First(p => p.Kind == PartKind.Handle).Printed;
        Assert.Equal(reach, grip.Vertices.Max(v => v.Y), 1);
        Assert.Equal(wide, grip.Vertices.Max(v => v.Z), 6);
    }

    [Theory]
    [InlineData(LabelStyle.None, true, TrayLidHold.Latches)]
    [InlineData(LabelStyle.RaisedText, false, TrayLidHold.Latches)]
    [InlineData(LabelStyle.Insert, true, TrayLidHold.Loose)]
    [InlineData(LabelStyle.None, false, TrayLidHold.Levers)]
    public void Hinged_lids_of_trays_open_to_the_outside(LabelStyle label, bool hasHandle, TrayLidHold hold)
    {
        var model = Build(260, 180, 2, hasHandle, true, label, hold, hasSideHandles: true, height: 95, hinge: HingeSide.Right);
        AssertFits(model);
        var (tray, lid) = (model.Parts.Single(p => p.Kind == PartKind.Bin && p.Bin == 1), model.Parts.Single(p => p.Kind == PartKind.Lid && p.Bin == 1));
        // The open lid stands upright at the front.
        Assert.True(lid.Opened!.Vertices.Max(v => v.Z) > tray.Opened!.Vertices.Max(v => v.Z) + 20);
        Assert.True(lid.Opened!.Vertices.Max(v => v.Y) < tray.Opened!.Vertices.Min(v => v.Y) + 20);
        // Its axle goes through all knuckles.
        Assert.Equal(hold != TrayLidHold.Loose, Lifts(model, 1) > .1);
    }

    [Fact]
    public void Random_toolboxes_are_printable()
    {
        var errors = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 80, new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
        {
            try { Check(seed); }
            catch (Exception ex) { errors.Add($"Seed {seed}: {ex.Message}"); }
        });
        Assert.True(errors.IsEmpty, string.Join("\n", errors));
    }

    static void Check(int seed)
    {
        var r = new Random(seed);
        double Between(double low, double high) => low + r.NextDouble() * (high - low);
        T Any<T>() where T : struct, Enum => Enum.GetValues<T>()[r.Next(Enum.GetValues<T>().Length)];
        BinDesign Tray() => new()
        {
            Height = Between(10, 90), Label = new() { Style = Any<LabelStyle>(), Text = "oo", Width = Between(20, 120), Height = Between(8, 30) }, Insert = new() { IsUsed = r.Next(2) == 0 },
            Lid = new() { Style = r.Next(4) > 0 ? LidStyle.Flat : LidStyle.None, Hinge = r.Next(2) == 0 ? HingeSide.Front : HingeSide.None, Thickness = Between(1, 6), Finish = new() { Overhang = Between(0, 4), Grip = Any<LidGrip>() } }
        };
        var model = Builder.Build(ProjectLimits.Apply(new()
        {
            Frame = new() { Width = Between(80, 400), Depth = Between(90, 320), Wall = Between(1.2, 5), CornerRadius = Between(0, 30), LatchWidth = Between(5, 40), LatchesPerSide = r.Next(1, 4) },
            FoldOut = new()
            {
                IsUsed = true, HasHandle = r.Next(4) > 0, HasSideHandles = r.Next(2) == 0, LidHold = Any<TrayLidHold>(), Handle = Any<TrayHandle>(), HandleWidth = Between(40, 420), HandleHeight = Between(20, 80), HandleThickness = Between(2, 9),
                SideHandle = Any<SideHandle>(), SideHandleLength = Between(70, 220), SideHandleReach = Between(20, 70), SideHandleBar = Between(4, 16), SideHandleWidth = Between(8, 26)
            },
            Bins = new[] { new() { Height = Between(40, 200) }, Tray(), Tray() }
        }));
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{part.Name}, {model.Project.FoldOut.LidHold}, {model.Project.FoldOut.Handle}, {model.Project.Frame.Width:0} x {model.Project.Frame.Depth:0} r {model.Project.Frame.CornerRadius:0} w {model.Project.Frame.Wall:0.0}", mayBeApart: part.Kind == PartKind.Letters);
        for (int side = 1; side <= 2; side++)
            if (model.Parts.SingleOrDefault(p => p.Kind == PartKind.Lid && p.Bin == side) is { } lid && Probe.Interference(new(model.Parts.Single(p => p.Kind == PartKind.Bin && p.Bin == side).Assembled), new(lid.Assembled), samples: 6000) is > .03 and var into)
                Assert.Fail($"The lid is {into:0.00} mm in tray {side}, {model.Project.FoldOut.LidHold}, {model.Project.FoldOut.Handle}, hinge {model.Project.Bins[side].Lid.Hinge}, height {model.Project.Bins[side].Height:0}.");
    }

    static double Lifts(StackModel model, int bin)
    {
        // Only the side away from the hinge.
        var (tray, lid) = (model.Parts.Single(p => p.Bin == bin && p.Kind == PartKind.Bin).Assembled, model.Parts.Single(p => p.Bin == bin && p.Kind == PartKind.Lid).Assembled);
        double middle = (tray.Vertices.Min(v => v.Y) + tray.Vertices.Max(v => v.Y)) / 2, worst = 0;
        var (a, b, random) = (new Probe(tray), new Probe(lid), new Random(3));
        for (int i = 0; i < 40000; i++)
        {
            double x = random.NextDouble() * 260, y = middle + random.NextDouble() * (tray.Vertices.Max(v => v.Y) - middle);
            foreach (var p in a.Column(x, y)) foreach (var q in b.Column(x, y)) worst = Math.Max(worst, Math.Min(p.To, q.To + .9) - Math.Max(p.From, q.From + .9));
        }
        return worst;
    }

    [Fact]
    public void Latches_are_at_both_sides_and_those_inside_stay_within_the_tray()
    {
        foreach (var hold in new[] { TrayLidHold.Latches, TrayLidHold.Levers })
        {
            var model = Build(220, 160, 2, true, true, LabelStyle.None, hold);
            Assert.True(Lifts(model, 1) > .1);
            // Trays are apart by half a millimeter.
            Assert.True(model.Parts.Where(p => p.Bin == 1).Max(p => p.Assembled.Vertices.Max(v => v.Y)) < 79.76);
            Assert.Equal(hold == TrayLidHold.Levers ? 2 : 0, model.Parts.Count(p => p.Kind == PartKind.Latch));
        }
        var low = Builder.Build(ProjectLimits.Apply(new() { FoldOut = new() { IsUsed = true, LidHold = TrayLidHold.Latches }, Frame = new() { Width = 220, Depth = 160 }, Bins = new BinDesign[] { new(), new() { Height = 22, Lid = new() { Style = LidStyle.Flat } }, new() } }));
        Assert.Contains(low.Bins[1].Notes, n => n.Contains("too low"));
    }

    [Theory]
    [InlineData(TrayLidHold.Loose, LabelStyle.None, false)]
    [InlineData(TrayLidHold.Snap, LabelStyle.None, true)]
    [InlineData(TrayLidHold.Latches, LabelStyle.None, true)]
    [InlineData(TrayLidHold.Latches, LabelStyle.RaisedText, true)]
    public void Joints_hold_the_lids_on_the_trays(TrayLidHold hold, LabelStyle label, bool holds)
    {
        var model = Build(220, 160, 2, true, true, label, hold);
        foreach (int bin in new[] { 1, 2 })
        {
            var (tray, lid) = (model.Parts.Single(p => p.Bin == bin && p.Kind == PartKind.Bin).Assembled, model.Parts.Single(p => p.Bin == bin && p.Kind == PartKind.Lid).Assembled);
            double Lifted(double up) => Probe.Interference(new(tray), new(lid), up);
            Assert.True(Lifted(0) < .02);
            Assert.Equal(holds, new[] { .6, .9, 1.2 }.Max(Lifted) > .1);
        }
    }

    [Fact]
    public void Side_handles_are_screwed_to_holes_in_the_base()
    {
        var model = Build(220, 160, 2, true, false, hasSideHandles: true, height: 75);
        var bottom = new Probe(model.Parts.Single(p => p.Kind == PartKind.Bin && p.Bin == 0).Assembled);
        foreach (var handle in model.Parts.Where(p => p.Kind == PartKind.Handle))
        {
            bool isRight = handle.Assembled.Vertices.Max(v => v.X) > 200;
            double low = handle.Assembled.Vertices.Min(v => v.Z);
            foreach (double y in new[] { handle.Assembled.Vertices.Min(v => v.Y) + 5, handle.Assembled.Vertices.Max(v => v.Y) - 5 })
            {
                Assert.False(bottom.IsSolid(isRight ? 218.5 : 1.5, y, low + 7));
                Assert.False(new Probe(handle.Assembled).IsSolid(isRight ? 222 : -2, y, low + 7));
                Assert.True(bottom.IsSolid(isRight ? 218.5 : 1.5, y, low + 11));
            }
        }
        Assert.Contains(Build(220, 160, 2, true, false, hasSideHandles: true, height: 40).Bins[0].Notes, n => n.Contains("side handles"));
    }

    [Fact]
    public void Trays_swing_level_and_their_screw_holes_meet_the_links()
    {
        var model = Build(220, 160, 2, true, true);
        var links = model.Parts.Where(p => p.Kind == PartKind.Link).ToList();
        var trays = model.Parts.Where(p => p.Kind == PartKind.Bin && p.Bin > 0).ToList();
        var bottom = model.Parts.Single(p => p.Kind == PartKind.Bin && p.Bin == 0);
        foreach (var link in links)
        {
            // Holes stay at the base, and move with the tray at the other end.
            var (closed, open) = (Ends(link.Assembled), Ends(link.Opened!));
            Assert.Equal(closed.Low.Y, open.Low.Y, 6);
            Assert.Equal(closed.Low.Z, open.Low.Z, 6);
            Assert.Equal(closed.High.Z, open.High.Z, 6);
            var tray = trays.Single(t => Math.Abs(t.Opened!.Vertices[0].Y - t.Assembled.Vertices[0].Y - (open.High.Y - closed.High.Y)) < 1e-6);
            foreach (var (mesh, at) in new[] { (bottom.Assembled, closed.Low), (tray.Assembled, closed.High), (tray.Opened!, open.High) })
            {
                Assert.True(IsHoleAt(mesh, at), "A screw hole is not at the end of its link.");
                Assert.False(IsHoleAt(mesh, at with { Y = at.Y + 4 }), "The wall around a screw hole is missing.");
            }
        }

        // The trays are in the way of nothing while they swing.
        var (front, back) = (trays[0].Assembled, trays[1].Assembled);
        double way = front.Vertices[0].Y - trays[0].Opened!.Vertices[0].Y, length = way / Math.Sqrt(2);
        foreach (double angle in new[] { 40.0, 25, 0, -25, -40 })
        {
            double a = angle * Math.PI / 180, up = length * Math.Cos(a) - way / 2, aside = way / 2 - length * Math.Sin(a);
            var (f, b) = (StackModelBuilder.Moved(front, 0, -aside, up), StackModelBuilder.Moved(back, 0, aside, up));
            Assert.True(Math.Max(Overlap(f, b), Math.Max(Overlap(f, bottom.Assembled), Overlap(b, bottom.Assembled))) < .02, $"The trays collide at {angle}°.");
        }

        static (V3 Low, V3 High) Ends(TriangleMesh link)
        {
            var (low, high) = (link.Vertices.Min(v => v.Z) + 5, link.Vertices.Max(v => v.Z) - 5);
            V3 At(double z, bool isLow) { var tip = link.Vertices.OrderBy(v => isLow ? v.Z : -v.Z).First(); return new(tip.X, tip.Y, z); }
            return (At(low, true), At(high, false));
        }
        // Above a screw hole's middle there is wall, but not at it.
        static bool IsHoleAt(TriangleMesh mesh, V3 at)
        {
            var probe = new Probe(mesh);
            return new[] { 1.5, 218.5 }.All(x => !probe.IsSolid(x, at.Y + .01, at.Z) && probe.IsSolid(x, at.Y + .01, at.Z + 3));
        }
    }

    [Theory]
    [InlineData(30, 55)]
    [InlineData(55, 30)]
    public void Handles_meet_at_the_same_height_when_trays_differ(double front, double back)
    {
        var model = Builder.Build(ProjectLimits.Apply(new() { Frame = new() { Width = 220, Depth = 160 }, FoldOut = new() { IsUsed = true }, Bins = new BinDesign[] { new(), new() { Height = front }, new() { Height = back } } }));
        var trays = model.Parts.Where(p => p.Kind == PartKind.Bin && p.Bin > 0).ToList();
        foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, part.Name);
        Assert.Equal(trays[0].Assembled.Vertices.Max(v => v.Z), trays[1].Assembled.Vertices.Max(v => v.Z), 6);
        Assert.True(Overlap(trays[0].Assembled, trays[1].Assembled) < .02);
        // A hand gets through both.
        var holes = trays.Select(t => new Probe(t.Assembled)).Select((p, i) => p.Column(110, i == 0 ? 78 : 82)).ToList();
        Assert.All(holes, h => Assert.Equal(2, h.Count));
        Assert.Equal(holes[0][1].From, holes[1][1].From, 6);
        Assert.True(holes.Min(h => h[1].From) - holes.Max(h => h[0].To) > 20);
    }

    [Fact]
    public void A_toolbox_with_one_or_two_bins_still_builds()
    {
        var one = Builder.Build(ProjectLimits.Apply(new() { FoldOut = new() { IsUsed = true }, Bins = new BinDesign[] { new() } }));
        Assert.Contains(one.Bins[0].Notes, n => n.Contains("Add a bin"));
        var two = Builder.Build(ProjectLimits.Apply(new() { FoldOut = new() { IsUsed = true }, Bins = new BinDesign[] { new(), new() } }));
        Assert.Equal(3, two.Parts.Count(p => p.Kind == PartKind.Bin));
        Assert.Equal(2, two.Bins.Count);
    }

    [Fact]
    public void Ready_made_stacks_are_printable_without_notes()
    {
        foreach (var set in StackSets.All)
        {
            var project = set.Create();
            Assert.Equal(StackJson.Serialize(project), StackJson.Serialize(ProjectLimits.Apply(project)));
            var model = Builder.Build(project);
            foreach (var part in model.Parts) MeshCheck.AssertPrintable(part.Printed, $"{set.Name}: {part.Name}", mayBeApart: part.Kind == PartKind.Letters);
            Assert.DoesNotContain(model.Bins.SelectMany(b => b.Notes), n => !n.StartsWith("Print the "));
        }
    }
}
