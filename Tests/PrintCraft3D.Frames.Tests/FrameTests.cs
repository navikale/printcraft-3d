using PrintCraft3D.Frames.Features.Presets;
using PrintCraft3D.StackableBins.Tests;

namespace PrintCraft3D.Frames.Tests;

public class FrameTests
{
    static readonly FrameModelBuilder Builder = new(new BlockText());
    static FrameModel Build(params FrameDesign[] frames) => Builder.Build(ProjectLimits.Apply(new() { Frames = frames }));

    static void AssertGood(FrameModel model, string name)
    {
        foreach (var part in model.Parts.DistinctBy(p => p.Printed).ToList())
        {
            MeshCheck.AssertPrintable(part.Printed, $"{name}: {part.Name}", mayBeApart: part.Kind == PartKind.Letters);
            Assert.Equal(0, part.Printed.Vertices.Min(v => v.Z), 6);
        }
        // Parts lie beside each other, but not in each other.
        for (int i = 0; i < model.Parts.Count; i++)
            for (int k = 0; k < i; k++)
            {
                var (a, b) = (model.Parts[i], model.Parts[k]);
                double most = Allowed(a, b) + .05, found = Overlap(a.Assembled, b.Assembled);
                Assert.True(found < most, $"{name}: {a.Name} is {found:0.##} in {b.Name}.");
            }
    }

    // A sloped lip starts at the wall of the rebate, so the edge of what is behind it can stand in the slope by its clearance.
    static double Allowed(FramePart a, FramePart b) => a.Kind == PartKind.Frame != (b.Kind == PartKind.Frame) ? .02 : 0;

    /// <summary>How deep two parts are in each other, seen from the front, from the side and from below.</summary>
    static double Overlap(TriangleMesh a, TriangleMesh b)
    {
        static TriangleMesh Seen(TriangleMesh m) => FrameModelBuilder.Transformed(m, v => new(v.X, v.Z, -v.Y));
        var (p, q) = (Seen(a), Seen(b));
        return Probe.Interference(new(p), new(q), samples: 5000);
    }

    public static IEnumerable<object[]> Sets => FrameSets.All.Select(s => new object[] { s.Name });

    [Theory, MemberData(nameof(Sets))]
    public void Ready_made_sets_are_within_the_limits_and_printable(string name)
    {
        var project = FrameSets.All.Single(s => s.Name == name).Create();
        Assert.Equal(FrameJson.Serialize(project), FrameJson.Serialize(ProjectLimits.Apply(project)));
        var model = Builder.Build(project);
        Assert.Empty(model.Frames.SelectMany(f => f.Notes));
        AssertGood(model, name);
    }

    public static IEnumerable<object[]> Shapes => Enum.GetValues<FrameShape>().Select(s => new object[] { s });

    [Theory, MemberData(nameof(Shapes))]
    public void Every_shape_goes_with_every_profile_and_number_of_pieces(FrameShape shape)
    {
        Parallel.ForEach(Enum.GetValues<FaceProfile>().SelectMany(p => new[] { 1, 2, 4, 6 }.Select(n => (Profile: p, Pieces: n))), c =>
        {
            var model = Build(new FrameDesign { Shape = shape, Width = 170, Height = 200, Sides = 6, Depth = 20, Face = 20, Profile = c.Profile, Pieces = c.Pieces, Mount = MountKind.None });
            Assert.Equal(c.Pieces, model.Frames[0].Pieces);
            Assert.Equal(c.Pieces == 1 ? 0 : c.Pieces, model.Parts.Count(p => p.Kind == PartKind.Key));
            AssertGood(model, $"{shape} {c.Profile} {c.Pieces}");
        });
    }

    [Fact]
    public void The_content_fits_and_the_lip_covers_its_edge()
    {
        foreach (var shape in Enum.GetValues<FrameShape>())
        {
            var f = ProjectLimits.Apply(new() { Frames = new[] { new FrameDesign { Shape = shape, Width = 120, Height = 150, CornerRadius = 80 } } }).Frames[0];
            var layout = new FrameLayout(f);
            // The deep notch of a heart is rounded off.
            Outline content = shape == FrameShape.Heart ? layout.Edge.Inside(FrameLayout.GrowthOf(f)) : FrameShapes.Content(f), room = layout.Edge.Inside(layout.BandInset), opening = layout.Edge.Inside(f.Face);
            Assert.True(Outlines.Surrounds(room, content), $"{shape}: the content does not fit.");
            Assert.True(Outlines.Surrounds(content, opening), $"{shape}: the lip does not cover the edge.");
            Assert.Equal(120 - 2 * f.Lip, Polygons.Bounds(opening).Width, shape is FrameShape.Rectangle or FrameShape.Oval or FrameShape.Arch ? .1 : 12);
        }
    }

    [Fact]
    public void Large_frames_are_divided_for_the_printer()
    {
        foreach (var (w, h) in new[] { (300.0, 400.0), (200, 260), (900, 100), (500, 700) })
        {
            var model = Build(new FrameDesign { Width = w, Height = h, Back = BackKind.Bought });
            Assert.True(model.Frames[0].Pieces > 1);
            Assert.DoesNotContain(model.Frames[0].Notes, n => n.StartsWith("Too large"));
            Assert.All(model.Parts.Where(p => p.Kind == PartKind.Frame), p => Assert.True(p.Size.X <= 256 && p.Size.Y <= 256));
        }
        Assert.Equal(1, Build(new FrameDesign()).Frames[0].Pieces);
        // It can still be asked for one.
        Assert.Contains(Build(new FrameDesign { Width = 300, Height = 400, Pieces = 1 }).Frames[0].Notes, n => n.StartsWith("Too large"));
    }

    [Theory]
    [InlineData(MountKind.Keyholes), InlineData(MountKind.Nail), InlineData(MountKind.Magnets), InlineData(MountKind.Stand)]
    public void Mounts_go_with_every_shape(MountKind mount)
    {
        Parallel.ForEach(Enum.GetValues<FrameShape>().SelectMany(s => Enum.GetValues<BackHold>().Select(h => (s, h))), c =>
        {
            var f = new FrameDesign { Shape = c.s, Width = 150, Height = 180, Sides = 8, Face = 22, Depth = 18, BackThickness = 3, Hold = c.h, Mount = mount, Cable = CableSide.Bottom, Pieces = 2 };
            var model = Build(f);
            var layout = FrameModelBuilder.LayoutOf(model.Project, 0);
            Assert.True(FrameLayout.MountObstacle(model.Project.Frames[0], mount) is null, $"{c}: {FrameLayout.MountObstacle(model.Project.Frames[0], mount)}");
            Assert.True(layout.Notes.Count == 0, $"{c}: {string.Join(" ", layout.Notes)}");
            var gap = Assert.Single(layout.Gaps);
            Assert.True(mount != MountKind.Stand || Math.Abs(layout.Edge.At(gap.Way, 0).X) > layout.StandHalf + gap.Half * .7, $"{c}: the stand covers the cable.");
            AssertGood(model, $"{mount} {c}");
        });
    }

    [Fact]
    public void Pockets_are_open_at_the_back_and_closed_at_the_front()
    {
        var model = Build(new FrameDesign());
        var layout = FrameModelBuilder.LayoutOf(model.Project, 0);
        var frame = FrameModelBuilder.Transformed(model.Parts.First(p => p.Kind == PartKind.Frame).Assembled, v => new(v.X, v.Z, -v.Y));
        var probe = new Probe(frame);
        Assert.Equal(4, layout.Pockets.Count);
        foreach (var pocket in layout.Pockets.Where(p => p.From == 0))
        {
            var b = Polygons.Bounds(pocket.Edge);
            double x = b.X + b.Width / 2, y = b.Y + 5 - layout.Bounds.Y;
            Assert.False(probe.IsSolid(x, y, 1));
            Assert.False(probe.IsSolid(x, y, 4));
            Assert.True(probe.IsSolid(x, y, 10));
            // The head of the screw is held behind the slot.
            Assert.True(probe.IsSolid(x + 3.5, y + 9, 1));
            Assert.False(probe.IsSolid(x + 3.5, y + 9, 4));
        }
    }

    [Fact]
    public void Patterns_and_text_stand_out_from_the_front()
    {
        Parallel.ForEach(new[] { (FrameShape.Rectangle, 1), (FrameShape.Rectangle, 4), (FrameShape.Oval, 2), (FrameShape.Polygon, 1), (FrameShape.Heart, 2), (FrameShape.Arch, 1) }, c =>
            Parallel.ForEach(new[] { PatternKind.Diamonds, PatternKind.Tripods, PatternKind.Leather, PatternKind.Ribs }, kind =>
            {
                var f = new FrameDesign { Shape = c.Item1, Width = 140, Height = 130, Face = 20, Pieces = c.Item2, Pattern = new() { Kind = kind, Size = 12, Depth = 1, IsRaised = true, Bottom = 1, Top = 1 }, Label = c.Item1 is FrameShape.Rectangle or FrameShape.Arch ? "oo o" : "", Mount = MountKind.None };
                var model = Build(f);
                Assert.Empty(model.Frames[0].Notes);
                AssertGood(model, $"{c} {kind}");
                Assert.Equal(-model.Project.Frames[0].Depth - 1, model.Parts.Where(p => p.Kind == PartKind.Frame).Min(p => p.Assembled.Vertices.Min(v => v.Y)), .15);
            }));
    }

    [Fact]
    public void Dials_have_all_marks_within_the_opening()
    {
        foreach (var shape in Enum.GetValues<FrameShape>())
            foreach (var marks in Enum.GetValues<DialMarks>())
            {
                var model = Build(new FrameDesign { Shape = shape, Width = 160, Height = 150, Content = FrameContent.Clock, Marks = marks, Glass = 0, Behind = 14, Mount = MountKind.None });
                var dial = model.Parts.Single(p => p.Kind == PartKind.Face);
                var opening = FrameModelBuilder.LayoutOf(model.Project, 0).Edge.Inside(model.Project.Frames[0].Face);
                double low = FrameModelBuilder.LayoutOf(model.Project, 0).Bounds.Y;
                Assert.Equal(marks == DialMarks.None, dial.TextStart == dial.Assembled.Vertices.Count);
                Assert.All(dial.Assembled.Vertices.Skip(dial.TextStart), v => Assert.True(Outlines.Contains(opening, (v.X, v.Z + low)), $"{shape} {marks}"));
                AssertGood(model, $"{shape} {marks}");
            }
    }

    [Fact]
    public void Neighbors_are_joined_by_keys()
    {
        var frame = new FrameDesign { Glass = 0, Behind = 3, Mount = MountKind.None };
        var project = ProjectLimits.Apply(new() { HasSideKeys = true, Frames = new[] { frame, frame with { Height = 100 }, frame with { Width = 200, Height = 260 } } });
        var model = Builder.Build(project);
        Assert.Equal(2, model.Parts.Count(p => p.Name.Contains("neighbor")));
        AssertGood(model, "joined");
        Assert.NotNull(Conflicts.SideKeys(project with { Frames = new[] { frame, frame with { Shape = FrameShape.Oval } } }));
    }

    [Fact]
    public void A_stand_does_not_tip_over()
    {
        foreach (var shape in Enum.GetValues<FrameShape>())
            foreach (double lean in new[] { 0.0, 12, 25 })
            {
                var model = Build(new FrameDesign { Shape = shape, Height = 200, Width = 150, Mount = MountKind.Stand, Lean = lean });
                var stand = model.Parts.Single(p => p.Kind == PartKind.Stand).Assembled;
                double middle = model.Parts.Where(p => p.Kind == PartKind.Frame).SelectMany(p => p.Assembled.Vertices).Average(v => v.Y);
                Assert.InRange(middle, stand.Vertices.Min(v => v.Y) + 4, stand.Vertices.Max(v => v.Y) - 8);
                AssertGood(model, $"stand {shape} {lean}");
            }
    }
}
