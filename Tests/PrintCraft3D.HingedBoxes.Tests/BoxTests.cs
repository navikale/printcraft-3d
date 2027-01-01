using PrintCraft3D.HingedBoxes.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.HingedBoxes.Tests;

public class BoxTests
{
    static readonly HingedModelBuilder Builder = new(new BlockText());
    static HingedModel Build(params HingedBox[] boxes) => Builder.Build(ProjectLimits.Apply(new() { Boxes = boxes }));
    static HingedPart Find(HingedModel m, PartKind kind) => m.Parts.First(p => p.Kind == kind);
    static Probe At(TriangleMesh mesh) => new(mesh);

    static void AssertPrintable(HingedModel model)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed))
        {
            MeshCheck.AssertPrintable(part.Printed, part.Name, mayBeApart: part.Kind == PartKind.Letters);
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
        }
    }

    [Fact]
    public void One_choice_sets_what_is_inside()
    {
        var kinds = new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Block };
        foreach (var from in kinds)
            foreach (var to in kinds)
            {
                var box = Build(new HingedBox { Insert = new Insert().With(from, 95).With(to, 95) }).Project.Boxes[0];
                Assert.Equal(to, box.Insert.Inside);
            }
    }

    [Fact]
    public void Dividers_and_cells_go_where_they_are_dragged()
    {
        foreach (var insert in new Insert[] { new() { Kind = InsertKind.Compartments, Columns = 3, Rows = 3, LastRows = 2 }, new() { Kind = InsertKind.Mixed, Layout = new() { IsUsed = true, Sections = new InsertSection[] { new() { Diameter = 20, Count = 3 }, new() { Diameter = 12, Count = 4 } } } } })
        {
            var box = new HingedBox { Width = 180, Depth = 110, Insert = insert };
            var model = Build(new HingedBox(), box);
            Assert.NotEmpty(model.Inside);
            foreach (var item in model.Inside)
                foreach (double by in new[] { -12, 9, 300.0 })
                {
                    var step = item.Follow(by, by, 1);
                    Assert.Equal(1, step.Id.Owner);
                    var after = Build(new HingedBox(), model.Project.Boxes[1] with { Insert = model.Project.Boxes[1].Insert.Moved(step) });
                    // The walls that a divider ends at can be somewhere else now.
                    Assert.Contains(after.Inside, q => q.Id == step.Id && Math.Abs(q.Area.X - step.Area.X) + Math.Abs(q.Area.Y - step.Area.Y) < .2);
                    AssertPrintable(after);
                }
            foreach (var item in model.Inside.Where(q => q.Id.Part == InsidePart.Divider))
                Assert.Contains(model.Parts, p => p.Kind == PartKind.Base && p.Owner == 1 && new Probe(p.Assembled).IsSolid(item.Area.X + item.Area.Width / 2 + .01, item.Area.Y + item.Area.Height / 2 + .013, item.Low + 5));
        }
    }

    public static IEnumerable<object[]> Sets => BoxSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_sets_are_within_the_limits_and_printable(string name)
    {
        var project = BoxSets.All.Single(s => s.Name == name).Create();
        Assert.Equal(project.Boxes, ProjectLimits.Apply(project).Boxes);
        var model = Builder.Build(project);
        AssertPrintable(model);
        Assert.DoesNotContain(model.Boxes.SelectMany(b => b.Notes), n => !n.StartsWith("Print the "));
    }

    public static IEnumerable<object[]> Shapes => new object[][]
    {
        new object[] { new HingedBox() }, new object[] { new HingedBox { Screw = 5, GasketWidth = 5, Wall = 4, LatchWidth = 14 } }, new object[] { new HingedBox { Width = 40, Depth = 30, BaseHeight = 1, LidHeight = 1, CornerRadius = 1, Screw = 2 } },
        new object[] { new HingedBox { Lid = new() { Overhang = 4, Grip = LidGrip.Panels, Top = LidTop.Rings, OpeningLength = 40 }, LidThickness = 4 } }, new object[] { new HingedBox { Bevel = 6, Wall = 1.6, Lid = new() { Overhang = 1, Grip = LidGrip.Ribs, Text = "ooo" } } },
        new object[] { new HingedBox { HasGasket = false, BaseHeight = 60, LidHeight = 9, CornerRadius = 25 } }
    };

    [Theory, MemberData(nameof(Shapes))]
    public void Boxes_close_open_and_stay_closed(HingedBox design)
    {
        var model = Build(design);
        AssertPrintable(model);
        var layout = new BoxLayout(model.Project.Boxes[0]);
        var (body, lid, latch) = (At(Find(model, PartKind.Base).Assembled), Find(model, PartKind.Lid).Assembled, Find(model, PartKind.Latch).Assembled);
        Assert.True(Probe.Interference(body, At(lid)) < .02, "The closed lid is in the base.");
        foreach (double angle in new[] { 5, 20, 45, 80, HingedModelBuilder.OpenAngle, 140 })
            Assert.True(Probe.Interference(body, At(HingedModelBuilder.Transformed(lid, v => layout.Opened(v, angle)))) < .02, $"The lid meets the base at {angle}°.");
        foreach (double swing in new[] { 0, 10, 35, 80 })
        {
            var moved = At(HingedModelBuilder.Transformed(latch, v => layout.Swung(v, swing)));
            Assert.True(Probe.Interference(body, moved) < .02 && Probe.Interference(At(lid), moved) < .02, $"The latch meets the box at {swing}°.");
        }
        // The screws of the first latch: first the one in the lid, then the one in the base
        var screws = model.Parts.Where(p => p.Kind == PartKind.Screw).Select(p => p.Assembled).ToList();
        Assert.True(Probe.Interference(At(latch), At(screws[0])) < .02 && Probe.Interference(At(latch), At(screws[1])) < .02);
        Assert.True(Probe.Interference(At(HingedModelBuilder.Moved(latch, 0, 0, 1)), At(screws[1])) > .5, "The latch does not hold the lid down.");
        if (Find(model, PartKind.Base) is { } && model.Parts.FirstOrDefault(p => p.Kind == PartKind.Gasket) is { } gasket)
        {
            Assert.True(Probe.Interference(body, At(gasket.Assembled)) < .02);
            Assert.InRange(Probe.Interference(At(lid), At(gasket.Assembled)), .1, .5);
        }
        double head = Find(model, PartKind.Lid).Assembled.Vertices.Max(v => v.Z);
        Assert.Equal(layout.Top, head, 6);
    }

    [Theory]
    [InlineData(SideJointKind.Rail, 2, 0)]
    [InlineData(SideJointKind.Keys, 3, 3)]
    [InlineData(SideJointKind.Magnets, 0, 0)]
    [InlineData(SideJointKind.RailClick, 0, 0)]
    [InlineData(SideJointKind.Magnets, 2, 0, true)]
    [InlineData(SideJointKind.Magnets, 0, 3, true)]
    public void Neighboring_boxes_join_and_have_base_rings(SideJointKind kind, int ribs, double overhang, bool isFlat = false)
    {
        var box = new HingedBox { SideRibs = ribs, HasBaseRing = true, Lid = new() { Overhang = overhang }, LabelStyle = LabelStyle.Insert };
        var model = Builder.Build(ProjectLimits.Apply(new() { SideJoint = SideJoint.Both, SideLink = new() { Kind = kind, IsFlat = isFlat }, Boxes = new[] { box, box with { Bevel = 5, BaseHeight = 60 } } }));
        Assert.All(model.Boxes, b => Assert.Empty(b.Notes));
        AssertPrintable(model);
        List<TriangleMesh> Of(int owner) => model.Parts.Where(p => p.Owner == owner && p.Kind is PartKind.Base or PartKind.Lid or PartKind.Key or PartKind.BaseRing).Select(p => p.Assembled).ToList();
        var (first, second) = (Of(0), Of(1));
        double Meets(double dx, double up) => first.Max(a => second.Max(b => Probe.Interference(new(a), new(HingedModelBuilder.Moved(b, dx, 0, -up)), samples: 8000)));
        // The box with the rail or the key is lifted out.
        foreach (double up in new[] { 0, 5, 30.0 }) Assert.True(Meets(0, up) < (kind == SideJointKind.RailClick && up > 0 ? 4 : .02), $"The box collides {up} mm up.");
        if (kind != SideJointKind.Magnets) Assert.True(Meets(1.5, 0) > 1, "The joint does not hold.");
        Assert.True(Meets(-1, 0) > 1, "The neighbors can be pushed together.");
        for (int i = 0; i < 2; i++)
        {
            var ring = new Probe(model.Parts.Single(p => p.Owner == i && p.Kind == PartKind.BaseRing).Assembled);
            foreach (var part in model.Parts.Where(p => p.Owner == i && p.Kind != PartKind.BaseRing)) foreach (double down in new[] { 0, -4.0 }) Assert.True(Probe.Interference(new(part.Assembled), ring, down) < .03, $"The ring is in {part.Name}.");
        }
        Assert.Contains(Build(box with { BaseHeight = 5 }).Boxes[0].Notes, n => n.Contains("base ring"));
    }

    [Fact]
    public void Inserts_of_older_kinds_keep_their_cells_as_a_block()
    {
        foreach (var box in Features.Presets.BoxSets.All.SelectMany(s => ProjectLimits.Apply(s.Create()).Boxes).Where(b => b.Insert.IsPart))
        {
            var changed = Build(box with { Insert = box.Insert.With(box.Insert.AsBlock(box.Depth)) });
            AssertPrintable(changed);
            Assert.Empty(changed.Boxes[0].Notes);
            Assert.Contains(changed.Parts, p => p.Kind == PartKind.Insert);
        }
    }

    [Fact]
    public void Dividers_come_back_when_the_block_is_taken_out()
    {
        HingedBox Limited(Insert insert) => ProjectLimits.Apply(new() { Boxes = new[] { new HingedBox { Insert = insert } } }).Boxes[0];
        var divided = Limited(new Insert().Divided(3, 2)).Insert;
        Assert.Equal((InsertKind.Compartments, 3, 2), (divided.Kind, divided.Columns, divided.Rows));
        var block = Limited(divided.With(divided.AsBlock(95) with { IsUsed = true })).Insert;
        Assert.Equal(InsertKind.Mixed, block.Kind);
        Assert.NotEmpty(block.Layout.Sections);
        var back = Limited(block.With(block.AsBlock(95) with { IsUsed = false })).Insert;
        Assert.Equal((InsertKind.Compartments, 3), (back.Kind, back.Columns));
        Assert.Equal(InsertKind.None, Limited(new Insert().With(new() { IsUsed = false })).Insert.Kind);
        Assert.Equal(InsertKind.None, divided.Divided(1, 1).Kind);
    }

    [Fact]
    public void Lids_with_any_finish_are_printable()
    {
        Parallel.For(0, 60, seed =>
        {
            var r = new Random(seed);
            double Between(double a, double b) => a + r.NextDouble() * (b - a);
            var finish = new LidFinish { Top = (LidTop)(seed % 5), Text = r.Next(4) == 0 ? "ox" : "", HasHoles = r.Next(4) == 0, HoleSize = Between(1, 15), OpeningLength = r.Next(2) * Between(5, 200), OpeningWidth = Between(5, 200), Overhang = Between(-2, 8), Grip = (LidGrip)r.Next(5), GripCount = r.Next(3, 90), GripDepth = Between(.2, 6) };
            var model = Build(new HingedBox { Width = Between(40, 240), Depth = Between(30, 200), CornerRadius = Between(1, 40), Wall = Between(1, 6), Floor = Between(1, 6), LidThickness = r.Next(2) * Between(1, 10), Bevel = Between(0, 8), LidHeight = Between(1, 50), HasGasket = r.Next(2) == 0, Lid = finish });
            try { AssertPrintable(model); }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }

    [Theory]
    [InlineData(15.2, 0)]
    [InlineData(11.2, 0)]
    [InlineData(15.2, 11.2)]
    public void Holes_keep_apart_and_the_block_fits(double first, double second)
    {
        var model = Build(new HingedBox { Width = 62, Depth = 96, CornerRadius = 9, Insert = new() { Kind = InsertKind.Holes, HoleSize = first, SecondHoleSize = second } });
        var holes = new PartMesher(new(model.Project.Boxes[0]), new BlockText()).Holes();
        Assert.Equal(holes.Count, model.Boxes[0].Holes);
        Assert.True(holes.Count >= 15, $"Only {holes.Count} holes.");
        Assert.Equal(second > 0 ? 2 : 1, holes.Select(h => h.Size).Distinct().Count());
        for (int a = 0; a < holes.Count; a++)
            for (int b = a + 1; b < holes.Count; b++)
                Assert.True(Outlines.Length((holes[a].X, holes[a].Y), (holes[b].X, holes[b].Y)) >= (holes[a].Size + holes[b].Size) / 2 + 1.19);
        AssertPrintable(model);
        Assert.True(Probe.Interference(At(Find(model, PartKind.Base).Assembled), At(Find(model, PartKind.Insert).Assembled)) < .02);
    }

    [Fact]
    public void Hole_sections_have_the_wanted_numbers_side_by_side()
    {
        HoleSection[] sections = { new(19.2, 4), new(15.2, 7), new(11.2, 0), new(6, 5) };
        var model = Build(new HingedBox { Width = 180, Depth = 90, Insert = new() { Kind = InsertKind.Holes, Sections = sections } });
        var holes = new PartMesher(new(model.Project.Boxes[0]), new BlockText()).Holes();
        Assert.Empty(model.Boxes[0].Notes);
        Assert.Equal(new[] { 4, 7, 5 }, new[] { 0, 1, 3 }.Select(i => holes.Count(h => h.Section == i)));
        Assert.True(holes.Count(h => h.Section == 2) > 10);
        Assert.All(holes, h => Assert.Equal(sections[h.Section].Diameter, h.Size));
        for (int i = 0; i < 3; i++) Assert.True(holes.Where(h => h.Section == i).Max(h => h.X + h.Size / 2) + 1.19 <= holes.Where(h => h.Section == i + 1).Min(h => h.X - h.Size / 2));
        AssertPrintable(model);

        var full = Build(new HingedBox { Width = 60, Depth = 60, Insert = new() { Kind = InsertKind.Holes, Sections = new HoleSection[] { new(15.2, 40), new(15.2, 3) } } });
        Assert.Equal(2, full.Boxes[0].Notes.Count(n => n.Contains("holes of 15.2 mm in section")));
    }

    [Fact]
    public void An_inserted_label_slides_into_its_holder_from_above()
    {
        var model = Build(new HingedBox { Name = "oo", LabelStyle = LabelStyle.Insert });
        Assert.Empty(model.Boxes[0].Notes);
        AssertPrintable(model);
        var plate = Find(model, PartKind.LabelInsert);
        Assert.InRange(plate.Size.Z, 2, 2.4);
        Assert.True(plate.TextStart < plate.Assembled.Vertices.Count);
        foreach (var kind in new[] { PartKind.Base, PartKind.Lid, PartKind.Latch })
            foreach (double up in new[] { 0, 5, 20 })
                Assert.True(Probe.Interference(At(Find(model, kind).Assembled), At(HingedModelBuilder.Moved(plate.Assembled, 0, 0, up))) < .02, $"The label meets the {kind} {up} mm up.");
        Assert.NotEmpty(Build(new HingedBox { BaseHeight = 12, LabelStyle = LabelStyle.Insert }).Boxes[0].Notes);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void Wide_plates_go_around_the_corners(int latches, bool isStraight)
    {
        var model = Build(new HingedBox { Name = "oooooo", Width = latches == 1 ? 90 : 190, Depth = 80, CornerRadius = 18, Latches = latches, LabelWidth = 140, LabelStyle = LabelStyle.Insert, IsLabelStraight = isStraight });
        AssertPrintable(model);
        var plate = Find(model, PartKind.LabelInsert);
        Assert.Equal(latches == 1 && !isStraight, plate.Size.Z > 3);
        foreach (var kind in new[] { PartKind.Base, PartKind.Lid, PartKind.Latch })
            foreach (double up in new[] { 0, 5, 20 })
                Assert.True(Probe.Interference(At(Find(model, kind).Assembled), At(HingedModelBuilder.Moved(plate.Assembled, 0, 0, up))) < .05, $"The label meets the {kind} {up} mm up.");
    }

    [Fact]
    public void Mixed_inserts_have_cells_of_every_kind()
    {
        var layout = new InsertDesign { Sections = new InsertSection[] { new() { Diameter = 15.2, Count = 4 }, new() { Kind = InsertCell.Slots, Diameter = 20, Count = 3, Text = "ooo" }, new() { Kind = InsertCell.Compartments, Rows = 2, Columns = 1 } } };
        var model = Build(new HingedBox { Width = 140, Depth = 90, Insert = new() { Kind = InsertKind.Mixed, Layout = layout } });
        AssertPrintable(model);
        Assert.Empty(model.Boxes[0].Notes);
        var insert = Find(model, PartKind.Insert);
        Assert.True(insert.TextStart < insert.Assembled.Vertices.Count);
        Assert.True(Probe.Interference(At(Find(model, PartKind.Base).Assembled), At(insert.Assembled)) < .02);
    }

    [Fact]
    public void Raised_letters_can_be_printed_separately()
    {
        var (joined, loose) = (Build(new HingedBox { Label = "ooo" }), Build(new HingedBox { Label = "ooo", HasLooseLetters = true }));
        var letters = Find(loose, PartKind.Letters);
        AssertPrintable(loose);
        Assert.Equal(.8, letters.Size.Z, 3);
        Assert.Equal(joined.Parts.Count + 1, loose.Parts.Count);
        Assert.Equal(Find(joined, PartKind.Base).TextStart, Find(loose, PartKind.Base).Assembled.Vertices.Count);
        Assert.Equal(Find(joined, PartKind.Base).Assembled.Vertices.Skip(Find(joined, PartKind.Base).TextStart).Min(v => v.Y), letters.Assembled.Vertices.Min(v => v.Y), 6);
    }

    [Fact]
    public void Slots_that_do_not_fit_are_reported()
    {
        SlotGroup cell = new("oo", 20, 3.2, 40);
        var model = Build(new HingedBox { Width = 60, Depth = 60, Insert = new() { Kind = InsertKind.Slots, Groups = new[] { cell with { Count = 4 }, cell } } });
        Assert.Contains("no room for 40 slots", Assert.Single(model.Boxes[0].Notes));
        AssertPrintable(model);
        Assert.NotEqual(Find(model, PartKind.Insert).TextStart, Find(model, PartKind.Insert).Assembled.Vertices.Count);
    }

    [Fact]
    public void What_has_no_room_is_a_conflict()
    {
        var narrow = ProjectLimits.Apply(new HingedProject { Boxes = new[] { new HingedBox { Width = 50, Depth = 40, BaseHeight = 10 } } });
        Assert.NotNull(Conflicts.Latches(narrow.Boxes[0], 2));
        Assert.Null(Conflicts.Latches(narrow.Boxes[0], 1));
        Assert.NotNull(Conflicts.Hinges(narrow.Boxes[0], 2));
        Assert.NotNull(Conflicts.BaseRing(narrow.Boxes[0]));
        Assert.NotNull(Conflicts.SideJoint(narrow));
        foreach (var set in Features.Presets.BoxSets.All)
        {
            var p = ProjectLimits.Apply(set.Create());
            foreach (var box in p.Boxes)
            {
                Assert.Null(Conflicts.Latches(box, box.Latches));
                Assert.Null(Conflicts.Hinges(box, box.Hinges));
                Assert.True(!box.HasBaseRing || Conflicts.BaseRing(box) is null);
            }
            Assert.True(p.SideJoint == PrintCraft3D.Geometry.SideJoint.None || Conflicts.SideJoint(p) is null);
        }
    }

    [Fact]
    public void Random_boxes_are_printable()
    {
        Parallel.For(0, 120, new() { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, seed =>
        {
            var r = new Random(seed);
            double Between(double low, double high) => low + r.NextDouble() * (high - low);
            var box = new HingedBox
            {
                Width = Between(20, 300), Depth = Between(20, 250), BaseHeight = Between(0, 90), LidHeight = Between(0, 60), CornerRadius = Between(0, 60), Wall = Between(1, 7), Floor = Between(1, 7), Bevel = Between(0, 9),
                HasGasket = r.Next(2) == 0, GasketWidth = Between(1, 7), Hinges = r.Next(0, 4), Latches = r.Next(0, 4), LatchWidth = Between(5, 90), Screw = Between(1, 7), SideRibs = r.Next(0, 8), HasBracketRibs = r.Next(2) == 0,
                RibWidth = Between(0, 40), RibDepth = Between(0, 9), Label = r.Next(2) == 0 ? "ooo" : "", LabelHeight = Between(2, 60), LabelStyle = (LabelStyle)r.Next(2), IsLabelStraight = r.Next(3) == 0, HasLooseLetters = r.Next(2) == 0, LabelWidth = Between(5, 120),
                Insert = new()
                {
                    Kind = (InsertKind)r.Next(4), Height = r.Next(2) * Between(0, 80), Columns = r.Next(0, 6), Rows = r.Next(0, 6), LastRows = r.Next(0, 5), Thickness = Between(0, 7), HoleSize = Between(2, 60), SecondHoleSize = r.Next(2) * Between(2, 40),
                    Sections = Enumerable.Range(0, r.Next(0, 5)).Select(_ => new HoleSection(Between(2, 40), r.Next(0, 12))).ToArray(), Web = Between(0, 6), Groups = Enumerable.Range(0, r.Next(0, 6)).Select(_ => new SlotGroup(r.Next(2) == 0 ? "oo" : "", Between(3, 40), Between(.5, 10), r.Next(0, 9))).ToArray()
                }
            };
            try
            {
                var model = Build(box);
                foreach (var part in model.Parts.Where(p => p.IsPrinted).DistinctBy(p => p.Printed)) MeshCheck.AssertPrintable(part.Printed, part.Name, mayBeApart: part.Kind == PartKind.Letters);
                Assert.Equal(model.Project.Boxes, ProjectLimits.Apply(model.Project).Boxes);
            }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }
}
