using System.Text.Json;

namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Pockets in the shape of traced things, in blocks of all tools.</summary>
public class TracedInsetTests
{
    static readonly TracedInset Large = new() { Name = "Large", Pockets = new[] { new TracedPocket { Name = "Bar", Points = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, 120, 30))), Depth = 8, Clearance = 0 } } };

    [Fact]
    public void Without_room_a_block_gets_larger_or_the_shape_is_trimmed()
    {
        var design = new InsertDesign().Adding(InsertSection.Of(Large), 0);
        Outline Room(double width, double depth) => Polygons.RoundPolygon(Outlines.Rectangle(new(0, 0, width, depth)), 6);
        var container = new InsertContainer("box", () => (100, 60), Room, (_, _) => { });
        Assert.False(InsertFit.Fits(design, 0, Room(100, 60), 0));
        // 120 with a bevel of .8 and an edge of 1 on both sides.
        var larger = InsertFit.Enlarged(design, 0, container, (100, 60), 0)!.Value;
        Assert.Equal((124.0, 60.0), larger);
        var trimmed = InsertFit.Trimmed(design, 0, Room(100, 60), 0)!.Value;
        Assert.InRange(trimmed.Left, .78, .81);
        var notes = new List<string>();
        var mesh = InsertBlock.Build(trimmed.Design, Room(100, 60), 0, 20, new BlockText(), notes)!;
        Assert.Empty(notes);
        MeshCheck.AssertPrintable(mesh.Mesh, "Trimmed");
        Assert.Equal(20, new Probe(mesh.Mesh).Column(.6, 30.01).Max(s => s.To), 3);
        Assert.Equal(12, new Probe(mesh.Mesh).Column(5, 30.01).Max(s => s.To), 2);
        // Turned, and beside other cells that keep their room.
        var beside = design.Adding(new() { Diameter = 20, Count = 3, IsBelow = false }, 0) with { };
        beside = beside with { Sections = beside.Sections.Select(s => s.Shape is null ? s : s with { Turn = 90 }).ToArray() };
        Assert.False(InsertFit.Fits(beside, 1, Room(100, 70), 0));
        var cut = InsertFit.Trimmed(beside, 1, Room(100, 70), 0)!.Value;
        Assert.InRange(cut.Left, .45, .58);
        Assert.Empty(InsertBlock.Lacking(cut.Design, Room(100, 70)));
        Assert.Equal((100.0, 124.0), InsertFit.Enlarged(beside, 1, container with { Size = () => (100, 70) }, (100, 70), 0)!.Value);
    }

    static readonly Outline Bar = Outlines.Rectangle(new(-40, -10, 80, 20));
    static TracedPocket Pocket(Outline outline, double depth, params FingerGrab[] grabs) => new() { Points = TracedInset.ToPoints(outline), Depth = depth, Clearance = .5, Grabs = grabs };
    static TracedInset Inset(params TracedPocket[] pockets) => TracedInset.Limited(new() { Name = "Thing", Pockets = pockets })!;

    static (InsertMesh? Mesh, List<string> Notes) Build(TracedInset inset, Outline? outline = null, double top = 32, Func<InsertSection, InsertSection>? change = null)
    {
        var (notes, section) = (new List<string>(), InsertSection.Of(inset));
        var mesh = InsertBlock.Build(InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { change?.Invoke(section) ?? section } }), outline ?? Outlines.Rectangle(new(-75, -50, 150, 100)), 0, top, new BlockText(), notes);
        if (mesh is not null) MeshCheck.AssertPrintable(mesh.Mesh, "Traced");
        return (mesh, notes);
    }

    static double Height(Probe probe, double x, double y) => probe.Column(x + 1.3e-4, y + .7e-4).Max(s => s.To);

    [Fact]
    public void A_pocket_has_its_depth_and_its_clearance()
    {
        var (mesh, notes) = Build(Inset(Pocket(Bar, 12)));
        Assert.Empty(notes);
        var probe = new Probe(mesh!.Mesh);
        Assert.Equal(20, Height(probe, 0, 0), 3);
        Assert.Equal(20, Height(probe, 40.35, 0), 3);
        // The bevel is outside of the straight wall, and slopes up from there.
        Assert.InRange(Height(probe, 40.9, 0), 31.4, 31.8);
        Assert.Equal(32, Height(probe, 41.4, 0), 3);
        // The wall below the bevel is where the clearance ends.
        Assert.False(probe.IsSolid(40.45, 3, 25));
        Assert.True(probe.IsSolid(40.55, 3, 25));
    }

    [Theory]
    [InlineData(GrabKind.Round, 0, 20)]
    [InlineData(GrabKind.Bar, 0, 20)]
    [InlineData(GrabKind.Bar, 18, 14)]
    [InlineData(GrabKind.Bar, 6, 26)]
    [InlineData(GrabKind.Scoop, 0, 20)]
    public void Finger_grabs_are_cut_beside_the_thing(GrabKind kind, double depth, double bottom)
    {
        var inset = Inset(Pocket(Bar, 12, new FingerGrab { Kind = kind, Y = 14, Width = 20, Length = 30, Angle = 90, Depth = depth }));
        var probe = new Probe(Build(inset).Mesh!.Mesh);
        // Everything is moved to the middle of the block.
        double Height(Probe probe, double x, double y) => TracedInsetTests.Height(probe, x, y - InsetShape.Of(inset).Middle.Y);
        Assert.InRange(Height(probe, 0, 14), bottom - .05, bottom + .5);
        Assert.Equal(32, Height(probe, 20, 14), 3);
        // A shallow grab does not fill the pocket, and a deep one goes on below it.
        Assert.Equal(20, Height(probe, -30, 0), 3);
        Assert.Equal(depth > 12 ? 14 : 20, Height(probe, 0, 6), 3);
        if (kind == GrabKind.Scoop) Assert.InRange(Height(probe, 0, 22), 24, 30);
    }

    [Fact]
    public void Things_with_openings_get_pegs_and_pockets_can_overlap()
    {
        var ring = new TracedPocket { Points = TracedInset.ToPoints(Outlines.Ellipse(new(-30, -30, 60, 60))), Holes = new[] { TracedInset.ToPoints(Outlines.Ellipse(new(-15, -15, 30, 30))) }, Depth = 8, Clearance = .5 };
        var (mesh, notes) = Build(Inset(ring, Pocket(Bar, 14).Placed(50, 0, 90)), Outlines.Rectangle(new(-80, -60, 160, 120)));
        Assert.Empty(notes);
        var probe = new Probe(mesh!.Mesh);
        // Everything is moved to the middle of the block.
        double move = -(-30 + 60) / 2.0;
        Assert.Equal(32, Height(probe, move, 0), 3);
        Assert.Equal(24, Height(probe, move - 22, 0), 3);
        Assert.Equal(18, Height(probe, move + 50, 0), 3);
    }

    [Fact]
    public void Shapes_turn_repeat_and_take_another_depth()
    {
        var inset = Inset(Pocket(Bar, 12));
        var (mesh, notes) = Build(inset, change: s => s with { Turn = 90, Count = 0, Depth = 5 });
        Assert.Empty(notes);
        Assert.Equal(6, mesh!.Cells);
        Assert.Equal(27, new Probe(mesh.Mesh).Column(12.2, 1).Max(s => s.To), 3);
        (mesh, notes) = Build(inset, Outlines.Rectangle(new(0, 0, 60, 60)));
        Assert.Null(mesh);
        Assert.Contains(notes, n => n.Contains("\"Thing\", which needs 82.6 × 22.6 mm"));
        Assert.Contains(Build(inset, top: 10).Notes, n => n.Contains("only 8 mm deep instead of 12 mm"));
    }

    [Fact]
    public void Automatic_grabs_lie_across_the_middle()
    {
        var grab = FingerGrabs.Across(Bar.ConvertAll(q => (q.X * .8 - q.Y * .6 + 100, q.X * .6 + q.Y * .8 + 50)));
        Assert.Equal((100.0, 50.0, 46.0), (Math.Round(grab.X, 1), Math.Round(grab.Y, 1), Math.Round(grab.Length, 1)));
        Assert.Equal(Math.Atan2(.6, .8) * 180 / Math.PI + 90, (grab.Angle % 180 + 180) % 180, 1);
        var inset = Inset(Pocket(Bar, 12)).WithGrabs(true);
        Assert.True(inset.HasGrabs);
        Assert.False(inset.WithGrabs(false).HasGrabs);
        Assert.Equal(inset.Pockets[0].Points, inset.Mirrored().Mirrored().Pockets[0].Points);
    }

    [Fact]
    public void Insets_survive_files_and_broken_ones_are_refused()
    {
        string folder = Directory.CreateTempSubdirectory("cutouts").FullName;
        try
        {
            var library = new InsetLibrary(folder);
            Assert.Empty(library.Entries());
            var inset = Inset(Pocket(Bar, 12, new FingerGrab())) with { Name = "Pliers: 6/8" };
            library.Add(inset);
            var entry = Assert.Single(library.Entries());
            Assert.Equal(inset, InsetLibrary.Read(entry.Path));
            string other = Path.Combine(folder, "other.json");
            foreach (string text in new[] { "{}", "{\"Inset\":{\"Pockets\":[null,{\"Points\":[1,2]}]}}", "nonsense" })
            {
                File.WriteAllText(other, text);
                Assert.ThrowsAny<JsonException>(() => InsetLibrary.Read(other));
            }
        }
        finally { Directory.Delete(folder, true); }
        // A section without its shape must not stop a project from opening.
        Assert.Equal(InsertCell.Compartments, InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { new InsertSection { Kind = InsertCell.Traced } } }).Sections[0].Kind);
    }

    [Fact]
    public void Random_shapes_give_printable_blocks()
    {
        Parallel.For(0, 24, seed =>
        {
            var r = new Random(seed);
            double Between(double a, double b) => a + r.NextDouble() * (b - a);
            // Wavy outlines with sharp corners and narrow notches.
            Outline Wavy()
            {
                double size = Between(10, 28);
                var (n, wave, turn) = (r.Next(5, 90), r.Next(2, 9), Between(0, 6));
                return Enumerable.Range(0, n).Select(i => 2 * Math.PI * i / n).Select(a => (size * (1.5 + Math.Sin(a * wave + turn)) / 1.5 * Math.Cos(a), size * (1.5 + Math.Cos(a * wave)) / 1.5 * Math.Sin(a))).ToList();
            }
            var pockets = Enumerable.Range(0, r.Next(1, 3)).Select(_ => Pocket(Wavy(), r.Next(4) * 5, Enumerable.Range(0, r.Next(3)).Select(_ => new FingerGrab { Kind = (GrabKind)r.Next(3), X = Between(-30, 30), Y = Between(-30, 30), Width = Between(8, 25), Length = Between(20, 60), Angle = Between(0, 360), Depth = r.Next(2) * Between(3, 10) }).ToArray()).Placed(Between(-40, 40), Between(-40, 40), Between(0, 360))).ToArray();
            try { Assert.NotNull(Build(TracedInset.Limited(new() { Name = "Random", Bevel = r.Next(3) * .8, Pockets = pockets })!, Outlines.Rectangle(new(-130, -130, 260, 260)), Between(8, 40), s => s with { Turn = r.Next(2) * Between(0, 360) }).Mesh); }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }
}
