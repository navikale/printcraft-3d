namespace PrintCraft3D.StackableBins.Tests;

/// <summary>The arrangement of sections in inserts of any outline.</summary>
public class InsertTests
{
    public static IEnumerable<object[]> Presets => InsertPresets.All.Select(p => new object[] { p.Name });

    [Theory, MemberData(nameof(Presets))]
    public void Layouts_to_start_from_fit_a_common_box(string name)
    {
        var notes = new List<string>();
        var mesh = InsertBlock.Build(InsertPresets.All.First(p => p.Name == name).ApplyTo(new()), Outlines.Rectangle(new(0, 0, 150, 100)), 0, 28, new BlockText(), notes);
        Assert.Empty(notes);
        MeshCheck.AssertPrintable(mesh!.Mesh, name);
    }

    [Fact]
    public void Every_size_to_add_has_room_in_a_small_box()
    {
        foreach (var size in InsertPresets.Sizes)
        {
            var notes = new List<string>();
            Assert.NotNull(InsertBlock.Build(InsertDesign.Limited(new() { IsUsed = true, Sections = new[] { size.Section } }), Outlines.Rectangle(new(0, 0, 80, 60)), 0, 28, new BlockText(), notes));
            Assert.Empty(notes);
        }
    }

    static readonly Outline Box = Outlines.Rectangle(new(10, 20, 160, 100));

    static (InsertMesh? Mesh, List<string> Notes) Build(Outline outline, params InsertSection[] sections)
    {
        var notes = new List<string>();
        var mesh = InsertBlock.Build(InsertDesign.Limited(new() { IsUsed = true, Sections = sections }), outline, 2, 40, new BlockText(), notes);
        if (mesh is not null) MeshCheck.AssertPrintable(mesh.Mesh, "Insert");
        return (mesh, notes);
    }

    [Fact]
    public void Sections_of_every_kind_share_a_block()
    {
        var (mesh, notes) = Build(Box, new() { Diameter = 15.2, Count = 8 }, new() { Kind = InsertCell.Slots, Diameter = 20, Count = 5, Text = "ooo" }, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 2, IsBelow = true }, new() { Kind = InsertCell.Compartments, Columns = 2, Rows = 3 });
        Assert.Empty(notes);
        Assert.Equal(8 + 5 + 2 + 6, mesh!.Cells);
        Assert.True(mesh.TextStart < mesh.Mesh.Vertices.Count);
        Assert.All(mesh.Mesh.Vertices, v => Assert.True(v.X is >= 10 and <= 170 && v.Y is >= 20 and <= 120));
    }

    [Fact]
    public void Depths_and_widths_are_kept()
    {
        var (mesh, _) = Build(Box, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 1, Width = 50, Depth = 10 }, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 1 });
        var probe = new Probe(mesh!.Mesh);
        Assert.Equal(30, probe.Column(35, 70).Max(s => s.To), 6);
        Assert.Equal(4, probe.Column(120, 70).Max(s => s.To), 6);
        Assert.Equal(40, probe.Column(61.8, 70).Max(s => s.To), 6);
    }

    [Fact]
    public void What_does_not_fit_is_reported()
    {
        var (mesh, notes) = Build(Box, new() { Diameter = 40, Count = 30 }, new() { Diameter = 190 });
        Assert.True(mesh!.Cells is >= 3 and < 30);
        Assert.Contains(notes, n => n.Contains("of 30 holes of 40 mm in section 1"));
        Assert.Contains(notes, n => n.Contains("no room for the holes of 190 mm in section 2"));
        Assert.Null(Build(Outlines.Rectangle(new(0, 0, 10, 10)), new InsertSection { Diameter = 20 }).Mesh);
    }

    [Fact]
    public void Random_inserts_stay_within_any_outline()
    {
        var outlines = new[] { Box, Outlines.Ellipse(new(-60, -60, 120, 120)), Outlines.Ellipse(new(0, 0, 200, 70)), new Outline { (0, 0), (150, 0), (150, 60), (70, 60), (70, 130), (0, 130) }, Outlines.Rectangle(new(0, 0, 40, 180)) };
        Parallel.For(0, 80, seed =>
        {
            var r = new Random(seed);
            double Between(double a, double b) => a + r.NextDouble() * (b - a);
            var outline = outlines[seed % outlines.Length];
            var sections = Enumerable.Range(0, r.Next(1, 6)).Select(_ => new InsertSection
            {
                Kind = (InsertCell)r.Next(3), IsBelow = r.Next(2) == 0, Diameter = Between(4, 40), Thickness = Between(1, 8), Count = r.Next(2) * r.Next(1, 15), Columns = r.Next(1, 4), Rows = r.Next(1, 4), Width = r.Next(4) == 0 ? Between(10, 60) : 0, Depth = r.Next(2) * Between(3, 50), Text = r.Next(2) == 0 ? "ooo" : ""
            }).ToArray();
            try
            {
                var (mesh, _) = Build(outline, sections);
                if (mesh is null) return;
                Assert.All(mesh.Mesh.Vertices.Skip(outline.Count * 8), v => Assert.True(Outlines.Contains(outline, (v.X, v.Y)) || Enumerable.Range(0, outline.Count).Min(i => Outlines.DistanceToSegment((v.X, v.Y), outline[i], outline[(i + 1) % outline.Count])) < .01));
            }
            catch (Exception ex) { throw new Exception($"Seed {seed}: {ex.Message}", ex); }
        });
    }
}
