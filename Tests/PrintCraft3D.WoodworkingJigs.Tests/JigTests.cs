using PrintCraft3D.StackableBins.Tests;
using PrintCraft3D.WoodworkingJigs.Features.Presets;

namespace PrintCraft3D.WoodworkingJigs.Tests;

public class JigTests
{
    static readonly JigModelBuilder Builder = new(new BlockText());
    static JigProject Of(Jig jig, Printer? printer = null) => ProjectLimits.Apply(new() { Printer = printer ?? new(), Jigs = new[] { jig } });
    static JigModel Build(Jig jig, Printer? printer = null) => Builder.Build(Of(jig, printer));
    static JigLayout Layout(Jig jig, Printer? printer = null) => new(Of(jig, printer).Jigs[0], Of(jig, printer).Printer);
    static double Extra => new Printer().HoleExtra;

    static void AssertPrintable(JigModel model, string name, bool mayHang = false)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed))
        {
            MeshCheck.AssertPrintable(part.Printed, $"{name}, {part.Name}");
            MeshCheck.AssertPrintable(part.Assembled, $"{name}, {part.Name} in use");
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
            if (!mayHang) Assert.True(Overhang.Of(part.Printed) is not { } found, $"{name}, {part.Name}: {Overhang.Of(part.Printed)}");
        }
    }

    public static IEnumerable<object[]> Sets => JigSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_jigs_are_within_the_limits_and_printable(string name)
    {
        var project = new JigProject { Jigs = new[] { JigSets.All.Single(s => s.Name == name).Create() } };
        Assert.Equal(JigJson.Serialize(project), JigJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        Assert.Empty(model.Jigs[0].Notes);
        AssertPrintable(model, name);
    }

    /// <summary>The places of all holes at the wood, found in the finished mesh.</summary>
    static void AssertHole(TriangleMesh mesh, double x, double y, double radius, double z, string name)
    {
        var probe = new Probe(mesh);
        for (int k = 0; k < 24; k++)
        {
            double a = (k + .37) * Math.PI / 12, cos = Math.Cos(a), sin = Math.Sin(a);
            Assert.False(probe.IsSolid(x + (radius - .08) * cos, y + (radius - .08) * sin, z), $"{name}: the hole at ({x:0.#}, {y:0.#}) is too narrow.");
            Assert.True(probe.IsSolid(x + (radius + .08) * cos, y + (radius + .08) * sin, z), $"{name}: the hole at ({x:0.#}, {y:0.#}) is too wide.");
        }
    }

    [Fact]
    public void Holes_are_where_they_were_asked_for()
    {
        foreach (bool isMirrored in new[] { false, true })
        {
            var jig = new Jig { Drill = new() { Bit = 6, Columns = 3, SpacingX = 25, Rows = 2, SpacingY = 18 }, Fence = new() { Kind = FenceKind.Corner, Front = 20, Side = 30, IsMirrored = isMirrored }, HasLabel = false };
            var model = Build(jig);
            double shift = model.Jigs[0].Shift;
            var mesh = model.Parts[0].Assembled;
            int way = isMirrored ? -1 : 1;
            for (int i = 0; i < 3; i++) for (int j = 0; j < 2; j++) AssertHole(mesh, shift + way * (30 + 25 * i), 20 + 18 * j, 3 + Extra / 2, 6, $"mirrored {isMirrored}");
            // The stops touch the edges of the wood, and nothing of the jig is in it.
            var probe = new Probe(mesh);
            Assert.True(probe.IsSolid(shift + way * 40, -.1, -5) && !probe.IsSolid(shift + way * 40, .1, -5), "The front stop is not at the edge.");
            Assert.True(probe.IsSolid(shift - way * .1, 25, -5) && !probe.IsSolid(shift + way * .1, 25, -5), "The side stop is not at the edge.");
        }
    }

    [Fact]
    public void Holes_lean_as_far_as_the_angle_says()
    {
        foreach (double angle in new[] { -45, -20, 15, 45.0 })
        {
            var jig = new Jig { Thickness = 20, Drill = new() { Bit = 8, Columns = 1, Angle = angle }, Fence = new() { Kind = FenceKind.None }, HasLabel = false };
            var model = Build(jig);
            var probe = new Probe(model.Parts[0].Assembled);
            double x = model.Jigs[0].Shift, tan = Math.Tan(angle * Math.PI / 180), cos = Math.Cos(angle * Math.PI / 180), r = 4 + Extra / 2;
            foreach (double z in new[] { .5, 10, 19.5 })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    Assert.False(probe.IsSolid(x, z * tan + side * (r / cos - .1), z), $"{angle}° at {z}");
                    Assert.True(probe.IsSolid(x, z * tan + side * (r / cos + .1), z), $"{angle}° at {z}");
                }
            }
            AssertPrintable(model, $"{angle}°");
        }
    }

    [Fact]
    public void Sleeves_fit_and_stop_above_the_wood()
    {
        var model = Build(new() { Thickness = 16, Drill = new() { Bit = 5, HasSleeve = true, Sleeve = 8, Columns = 1 }, HasLabel = false });
        var (mesh, x) = (model.Parts[0].Assembled, model.Jigs[0].Shift);
        AssertHole(mesh, x, 37, 4 + Extra / 2, 10, "sleeve");
        AssertHole(mesh, x, 37, 3 + Extra / 2, .5, "drill");
        Assert.Contains(model.Hardware, h => h.StartsWith("1 drill sleeve 5 x 8"));
    }

    /// <summary>The holes of both guides meet when the boards are joined.</summary>
    [Fact]
    public void Dowel_holes_meet_when_the_boards_are_joined()
    {
        foreach (var joint in new[] { DowelJoint.Corner, DowelJoint.Tee })
            foreach (double offset in new[] { 0, 7.0 })
                foreach (bool hasSide in new[] { false, true })
                {
                    var plates = Layout(Jig.Usual(JigKind.Dowels) with { Joint = joint, DowelOffset = offset, Fence = new() { Kind = hasSide ? FenceKind.Corner : FenceKind.Front, Side = 30 } }).Plates;
                    Assert.Equal(2, plates.Count);
                    var (end, face) = (plates[0].Targets, plates[1].Targets);
                    for (int i = 0; i < end.Count; i++)
                    {
                        Assert.Equal(end[i].X, face[i].X, 6);
                        // Turned over onto the face, what was behind comes to the front.
                        double at = 18 - end[i].Y;
                        Assert.Equal(offset > 0 ? offset : 9, at, 6);
                        Assert.Equal(joint == DowelJoint.Corner ? at : 0, face[i].Y, 6);
                    }
                }
        var model = Build(Jig.Usual(JigKind.Dowels) with { Joint = DowelJoint.Edge, HasLabel = false });
        var probe = new Probe(model.Parts[0].Assembled);
        double x = model.Parts[0].Assembled.Vertices.Average(v => v.X);
        // The board goes between both stops, with a little room.
        for (double y = -.05; y < 18.1; y += .5) Assert.False(probe.IsSolid(x + 3, y, -5), $"Something is in the way at {y}.");
        Assert.True(probe.IsSolid(x + 3, -.3, -5) && probe.IsSolid(x + 3, 18.3, -5), "The board is loose.");
    }

    /// <summary>Follows the edge of a template with a round guide, as a router does, and measures what its bit cuts.</summary>
    [Fact]
    public void Routers_cut_the_shape_that_was_asked_for()
    {
        foreach (var shape in new[] { RouterShape.Rectangle, RouterShape.Circle, RouterShape.Slot, RouterShape.Polygon })
            foreach (var (bit, guide) in new[] { (8, 16.0), (6, 30), (12.7, 12.7) })
                foreach (bool isOpening in new[] { true, false })
                {
                    var r = new Routing { Shape = shape, Use = isOpening ? RouterUse.Opening : RouterUse.Around, Width = 100, Depth = 60, Radius = 20, Bit = bit, Guide = guide };
                    var plate = Layout(Jig.Usual(JigKind.Router) with { Router = r }).Plates[0];
                    var edge = isOpening ? plate.Holes[0].Rings[0].Ring : plate.Edge;
                    var wanted = RouterShapes.Around(r, 0);
                    // The guide gets everywhere along the edge, and the side of the bit is nearer to its middle by half of the difference.
                    foreach (var q in Offset(edge, isOpening ? -guide / 2 : guide / 2)) Assert.True(Distance(q, edge) > guide / 2 - .05, $"{shape}, guide {guide}: the guide does not get into a corner.");
                    var cut = Offset(edge, isOpening ? (bit - guide) / 2 : (guide - bit) / 2);
                    foreach (var q in cut) Assert.True(Distance(q, wanted) < .12, $"{shape}, bit {bit}, guide {guide}, opening {isOpening}: {Distance(q, wanted):0.###} mm off.");
                    var (a, b) = (Polygons.Bounds(cut), Polygons.Bounds(wanted));
                    Assert.Equal(b.Width, a.Width, 1);
                    Assert.Equal(b.Height, a.Height, 1);
                }

        // All shapes are convex, so each point goes straight away from its edge.
        static Outline Offset(Outline o, double by) => o.SelectMany((p, i) =>
        {
            var q = o[(i + 1) % o.Count];
            double l = Outlines.Length(p, q), nx = (q.Y - p.Y) / l * by, ny = -(q.X - p.X) / l * by;
            return new[] { (p.X + nx, p.Y + ny), (q.X + nx, q.Y + ny) };
        }).ToList();
        static double Distance((double X, double Y) q, Outline o) => o.Select((p, i) => Outlines.DistanceToSegment(q, p, o[(i + 1) % o.Count])).Min();
    }

    [Fact]
    public void A_plug_fits_its_pocket()
    {
        var layout = Layout(Jig.Usual(JigKind.Router) with { Router = new() { Use = RouterUse.Inlay, Bit = 6, Guide = 16 } });
        var (pocket, plug) = (Polygons.Bounds(layout.Plates[0].Holes[0].Rings[0].Ring), layout.Plates[1].Bounds);
        Assert.Equal(100 + 10, pocket.Width, 6);
        Assert.Equal(100 - 10, plug.Width, 6);
    }

    [Fact]
    public void Corner_templates_lie_flush_with_the_board()
    {
        var model = Build(Jig.Usual(JigKind.Router) with { HasLabel = false, Router = new() { Shape = RouterShape.Corner, Use = RouterUse.Around, Radius = 25, Bit = 12, Guide = 12 } });
        var (probe, x) = (new Probe(model.Parts[0].Assembled), model.Jigs[0].Shift);
        double inside = 25 - 25 / Math.Sqrt(2);
        Assert.True(probe.IsSolid(x + inside + .2, inside + .2, 4) && !probe.IsSolid(x + inside - .2, inside - .2, 4), "The radius is wrong.");
        Assert.False(probe.IsSolid(x + 30, -.2, 4), "A stop is in the way of the router.");
        Assert.True(probe.IsSolid(x + 60, -.2, -5) && !probe.IsSolid(x + 60, .2, -5), "The stop is not at the edge.");
        AssertPrintable(model, "corner");
    }

    [Fact]
    public void Setup_blocks_have_the_heights_they_show()
    {
        var model = Build(Jig.Usual(JigKind.Setup));
        var probe = new Probe(model.Parts[0].Printed);
        for (int i = 0; i < 8; i++) Assert.Equal(3 + i, probe.Column(14 * i + 7.01, 10.01).Single().To, 6);
        var spacers = Build(Jig.Usual(JigKind.Setup) with { Setup = new() { Kind = SetupKind.Spacers, First = 2, Step = .5, Count = 4, Length = 60 } });
        Assert.Equal(new[] { 2, 2.5, 3, 3.5 }, spacers.Parts.Select(p => p.Size.Z));
        foreach (double angle in new[] { 1, 15, 45, 80.0 })
        {
            var wedge = Build(Jig.Usual(JigKind.Setup) with { Setup = new() { Kind = SetupKind.Wedge, Length = 80, Angle = angle } });
            var size = wedge.Parts[0].Size;
            Assert.Equal(angle, Math.Atan2(size.Y, size.X) * 180 / Math.PI, 6);
            AssertPrintable(wedge, $"wedge {angle}");
        }
    }

    public static IEnumerable<object[]> Links => Enum.GetValues<SideJointKind>().Select(k => new object[] { k });

    [Theory, MemberData(nameof(Links))]
    public void Long_jigs_are_cut_between_holes_and_joined(SideJointKind kind)
    {
        foreach (double bed in new[] { 180, 256.0 })
        {
            var printer = new Printer { Width = bed, Depth = bed };
            var jig = Jig.Usual(JigKind.ShelfPins) with { Thickness = 14, Drill = new() { Columns = 20 }, Split = new() { Link = new() { Kind = kind } } };
            var model = Build(jig, printer);
            Assert.Empty(model.Jigs[0].Notes);
            var pieces = model.Parts.Where(p => p.Name.Contains("piece")).ToList();
            Assert.True(pieces.Count >= 3);
            Assert.All(model.Parts, p => Assert.True(Math.Max(p.Size.X, p.Size.Y) <= bed, $"{p.Name} is {p.Size.X:0.#} mm long."));
            AssertPrintable(model, $"{kind}, {bed}");
            var probes = pieces.Select(p => new Probe(p.Assembled)).ToList();
            for (int i = 0; i + 1 < probes.Count; i++) Assert.True(Probe.Interference(probes[i], probes[i + 1]) < .05, $"{kind}: pieces {i + 1} and {i + 2} reach into each other.");
            // Every hole is whole.
            var layout = Layout(jig, printer).Plates[0];
            double shift = model.Jigs[0].Shift;
            foreach (var (x, y) in layout.Targets)
            {
                var around = pieces.Single(p => p.Assembled.Vertices.Min(v => v.X) < x + shift - 3 && p.Assembled.Vertices.Max(v => v.X) > x + shift + 7);
                AssertHole(around.Assembled, x + shift, y, 2.5 + Extra / 2, 7, $"{kind}");
            }
            Assert.Equal(kind == SideJointKind.Keys, model.Parts.Any(p => p.Name.Contains("key")));
            Assert.Equal(kind == SideJointKind.Magnets, model.Hardware.Any(h => h.Contains("magnet")));
        }
    }

    [Fact]
    public void The_size_of_a_jig_in_pieces_is_that_of_the_whole_jig()
    {
        var model = Build(new() { Kind = JigKind.ShelfPins, Drill = new() { Columns = 13, SpacingX = 32 }, HasTest = false });
        Assert.True(model.Parts.Count(p => p.Name.Contains("piece")) > 1);
        Assert.InRange(model.Jigs[0].Size.X, 12 * 32, 12 * 32 + 80);
    }

    [Fact]
    public void The_index_pin_goes_through_the_jig()
    {
        var model = Build(Jig.Usual(JigKind.ShelfPins) with { HasLabel = false });
        var (plate, pin) = (model.Parts[0], model.Parts[1]);
        Assert.True(Probe.Interference(new(plate.Assembled), new(pin.Assembled)) < .01, "The pin does not fit the jig.");
        Assert.True(pin.Assembled.Vertices.Min(v => v.Z) < -5, "The pin does not reach into the wood.");
    }

    [Fact]
    public void Problems_are_reported_and_nothing_is_lost_silently()
    {
        string Notes(Jig jig, Printer? printer = null) => string.Join("\n", Build(jig, printer).Jigs[0].Notes);
        Assert.Contains("distance from the front edge", Notes(new() { Fence = new() { Front = 2 } }));
        Assert.Contains("distance between holes", Notes(new() { Drill = new() { Bit = 20, SpacingX = 10 } }));
        Assert.Contains("left out", Notes(Jig.Usual(JigKind.Hardware) with { Drill = new() { Bit = 20 }, Hardware = new() { Kind = HardwareKind.Handle, Spacing = 15 } }));
        Assert.Contains("label has no room", Notes(new() { Label = "Much too long a label for a plate", Drill = new() { Columns = 1 } }));
        Assert.Contains("radius of", Notes(Jig.Usual(JigKind.Router) with { Router = new() { Radius = 1 } }));
        Assert.Contains("screw hole", Notes(Jig.Usual(JigKind.Router) with { Margin = 8, Router = new() { HasScrews = true } }), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("too large", Notes(Jig.Usual(JigKind.Router) with { Router = new() { Width = 500, Depth = 500 } }), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("too thin for these joints", Notes(Jig.Usual(JigKind.ShelfPins) with { Thickness = 5, Drill = new() { Columns = 20 }, Split = new() { Link = new() { Kind = SideJointKind.Magnets } } }));
        Assert.Contains("too large for a board", Notes(Jig.Usual(JigKind.Dowels) with { Board = 8, Drill = new() { Bit = 10 } }));
        Assert.Contains("further down than the board", Notes(new() { Board = 6, Fence = new() { Height = 20 } }));
    }

    [Fact]
    public void Sizes_are_written_as_in_a_workshop()
    {
        Assert.Equal(new[] { "1/4", "3/4", "1 1/2", "2", "23/32", "0.197" }, new[] { 6.35, 19.05, 38.1, 50.8, 18.256, 5 }.Select(v => Measure.Text(v, true)));
        Assert.Equal(new[] { "5", "6.35", "12.5" }, new[] { 5, 6.35, 12.5 }.Select(v => Measure.Text(v, false)));
    }

    public static IEnumerable<object[]> Kinds => Enum.GetValues<JigKind>().Select(k => new object[] { k });

    [Theory, MemberData(nameof(Kinds))]
    public void Every_choice_goes_with_every_other(JigKind kind)
    {
        var usual = Jig.Usual(kind);
        var all = (from fence in Enum.GetValues<FenceKind>() where Conflicts.Fence(usual, fence) is null || kind == JigKind.Router
                   from isMirrored in new[] { false, true } where !isMirrored || fence == FenceKind.Corner
                   from variant in Enumerable.Range(0, kind switch { JigKind.Router => 30, JigKind.Hardware => 8, JigKind.Dowels => 6, JigKind.Setup => 3, JigKind.Panels => 24, JigKind.Clamping => 10, _ => 4 })
                   select (fence, isMirrored, variant)).ToList();
        Parallel.ForEach(all, c =>
        {
            var (fence, isMirrored, v) = c;
            var jig = usual with
            {
                Fence = usual.Fence with { Kind = fence, IsMirrored = isMirrored }, HasTest = true, CornerRadius = v % 2 * 8,
                Drill = usual.Drill with { HasSleeve = v % 2 == 1, Sleeve = 12, Rows = 2, Angle = v / 2 * 25, HasInsert = v % 4 > 1, SleeveLength = v % 3 * 10 }, Holes = new() { IsOn = v > 11, Count = v % 4 + 1, Guide = 10 + v },
                Joint = (DowelJoint)(v % 3), DowelOffset = v % 2 * 8, Hardware = usual.Hardware with { Kind = (HardwareKind)(v % 4), IsUpright = v > 3 },
                Router = new() { Shape = (RouterShape)(v % 5), Use = (RouterUse)(v / 5 % 3), HasScrews = v > 14 }, Setup = usual.Setup with { Kind = (SetupKind)(v % 3) },
                Pocket = new() { Angle = 6 + 4 * v, Bit = 6.35 + v, Base = 60 + 20 * v }, Holder = new() { Joint = (PanelJoint)(v % 3), HasLever = v / 3 % 2 == 1, Height = v > 5 ? 30 : 15, HasWindow = v % 2 == 0, Wall = v > 5 ? 3 : 5, Arm = v > 17 ? 80 : 45 },
                Front = new() { Gap = 1.5 + v, HasBack = v % 2 == 0 }, Clamp = new() { Kind = (ClampKind)(v % 2), Angle = new[] { 90, 60, 45, 120, 150 }[v / 2 % 5], Length = 80 }, Gauge = new() { IsNarrow = v % 2 == 1, RodOffset = v - 2, Largest = 20 + 30 * v }
            };
            AssertPrintable(Build(jig), $"{kind} {c}");
        });
    }
}
