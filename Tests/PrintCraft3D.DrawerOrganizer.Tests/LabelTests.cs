using System.IO.Compression;
using PrintCraft3D.DrawerOrganizer.Features.Labels;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Labels on a shelf inside of bins.</summary>
public class LabelTests
{
    static readonly BinLabel Insert = new() { Style = LabelStyle.Insert, Text = "ooo" };
    static readonly LipWalls[] Walls = { LipWalls.Front, LipWalls.Back, LipWalls.Left, LipWalls.Right };

    static void AssertFits(Fixture f, Bin bin)
    {
        var shelf = LabelShelves.Find(bin, f.Project);
        Assert.NotNull(shelf);
        var mesh = f.Module.Meshes.Build(bin, f.Project);
        MeshCheck.AssertPrintable(mesh, $"{bin.Name}, {bin.Label}");
        Assert.True(mesh.Vertices.Max(v => v.Z) <= bin.Height + 1e-6, "The label stands above the rim.");
        if (bin.Label!.Style != LabelStyle.Insert) return;
        var plate = f.Module.Meshes.Labels.Plate(bin, f.Project, out int textStart)!.Value;
        MeshCheck.AssertPrintable(plate.Printed, "Plate");
        MeshCheck.AssertPrintable(plate.Inserted, "Inserted plate");
        Assert.True(textStart > 0 && textStart < plate.Printed.Vertices.Count);
        Assert.True(plate.Inserted.Vertices.Max(v => v.Z) <= bin.Height + 1e-6);
        var inside = BinOutlines.InnerOutline(bin, f.Project);
        Assert.All(plate.Inserted.Vertices, v => Assert.True(Outlines.Contains(inside, (v.X, v.Y))));
        Assert.Equal(0, plate.Printed.Vertices.Min(v => v.Z), 6);
    }

    [Fact]
    public void Every_wall_and_style_can_have_a_label()
    {
        using var f = new Fixture();
        foreach (var lip in new[] { LipContour.Inside, LipContour.Outside })
            foreach (var style in new[] { LabelStyle.Insert, LabelStyle.RaisedText })
                foreach (var wall in Walls)
                {
                    (f.Bin.Lip, f.Bin.LipWalls) = (lip, LipWalls.All);
                    f.Session.Execute(new SetLabel(Insert with { Style = style, Wall = wall }));
                    AssertFits(f, f.Bin);
                    var middle = LabelShelves.Find(f.Bin, f.Project)!.Middle;
                    var area = f.Bin.Area;
                    var (x, y) = ((middle.X - area.X) / area.Width, (middle.Y - area.Y) / area.Height);
                    Assert.Equal(wall, new[] { (y, LipWalls.Front), (1 - y, LipWalls.Back), (x, LipWalls.Left), (1 - x, LipWalls.Right) }.Min().Item2);
                }
        f.Session.Execute(new SetLabel(new()));
        Assert.Null(f.Bin.Label);
        f.Session.Undo();
        Assert.Equal(LipWalls.Right, f.Bin.Label!.Wall);
    }

    [Fact]
    public void Raised_letters_can_be_printed_separately()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetLabel(Insert with { Style = LabelStyle.RaisedText }));
        int joined = f.Module.Meshes.Build(f.Bin, f.Project).Vertices.Count;
        Assert.Null(f.Module.Meshes.Labels.Plate(f.Bin, f.Project, out _));
        f.Session.Execute(new SetLabel(f.Bin.Label! with { HasLooseLetters = true }));
        var letters = f.Module.Meshes.Labels.Plate(f.Bin, f.Project, out _)!.Value;
        MeshCheck.AssertPrintable(letters.Printed, "Letters");
        Assert.Equal((0, .6), (letters.Printed.Vertices.Min(v => v.Z), Math.Round(letters.Printed.Vertices.Max(v => v.Z), 6)));
        Assert.Equal(joined - letters.Printed.Vertices.Count, f.Module.Meshes.Build(f.Bin, f.Project).Vertices.Count);
        Assert.Equal(f.Bin.Height, letters.Inserted.Vertices.Max(v => v.Z), 6);
    }

    [Fact]
    public void Labels_keep_clear_of_partitions()
    {
        using var f = new Fixture();
        f.Session.Execute(new AddPartition(PartitionOrientation.Vertical));
        f.Session.Execute(new SetLabel(Insert with { Width = 300 }));
        AssertFits(f, f.Bin);
        var shelf = LabelShelves.Find(f.Bin, f.Project)!;
        var (strip, _) = PartitionSolids.Strips(f.Bin, f.Project, f.Bin.WallThickness(f.Project)).Single();
        Assert.True(Math.Abs(shelf.Origin.X - strip.X - strip.Width / 2) > shelf.Plate.Width / 2 + strip.Width / 2);
    }

    [Fact]
    public void Shaped_and_merged_bins_and_all_bins_can_have_labels()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetLabel(Insert, AllBins: true));
        Assert.All(f.Project.Bins, b => Assert.Equal((LabelStyle.Insert, ""), (b.Label!.Style, b.Label.Text)));
        foreach (var kind in Enum.GetValues<ShapeKind>())
        {
            f.Bin.Shape = new() { Kind = kind };
            foreach (var wall in Walls)
            {
                f.Bin.Label = Insert with { Wall = wall };
                if (LabelShelves.Find(f.Bin, f.Project) is not null) AssertFits(f, f.Bin);
            }
        }
        f.Bin.Shape = null;
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        f.Session.Execute(new MergeSelectedBins());
        Assert.NotNull(f.Bin.Label);
        AssertFits(f, f.Bin);
    }

    [Theory]
    [InlineData(ShapeKind.Ellipse)]
    [InlineData(ShapeKind.Capsule)]
    public void Labels_follow_curved_walls_or_are_straight(ShapeKind kind)
    {
        using var f = new Fixture();
        f.Bin.Shape = new() { Kind = kind };
        foreach (var style in new[] { LabelStyle.Insert, LabelStyle.RaisedText })
            foreach (bool isStraight in new[] { false, true })
                foreach (var wall in Walls)
                {
                    f.Session.Execute(new SetLabel(Insert with { Style = style, Wall = wall, IsStraight = isStraight, Width = 24, HasLooseLetters = wall == LipWalls.Back }));
                    var shelf = LabelShelves.Find(f.Bin, f.Project);
                    Assert.True(shelf is not null, $"{kind}, {wall}, straight {isStraight}");
                    AssertFits(f, f.Bin);
                    if (shelf.Curve is not null) Assert.Equal(!isStraight, shelf.IsBent);
                    if (f.Module.Meshes.Labels.Plate(f.Bin, f.Project, out _) is not { } plate) continue;
                    MeshCheck.AssertPrintable(plate.Printed, "Printed label");
                    Assert.Equal((0, 0), (Math.Round(plate.Printed.Vertices.Min(v => v.X), 6), Math.Round(plate.Printed.Vertices.Min(v => v.Z), 6)));
                    // No part of the wall is in the place of the plate, and it stays level.
                    Assert.InRange(plate.Printed.Vertices.Max(v => v.Z), .5, 2.3);
                    if (style == LabelStyle.Insert && shelf.Curve is not null) Assert.Equal(!isStraight, plate.Printed.Vertices.Max(v => v.Y) > shelf.Plate.Height + .5);
                }
        if (kind == ShapeKind.Ellipse) Assert.NotNull(LabelShelves.Find(f.Bin, f.Project)!.Curve);
    }

    [Fact]
    public void Plates_are_exported_and_bins_without_room_are_reported()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetLabel(Insert));
        foreach (var exporter in f.Module.Exporters.Where(e => e.Format.Extension == "zip"))
        {
            using var stream = new MemoryStream();
            exporter.Write(stream, f.Project);
            using var zip = new ZipArchive(stream);
            Assert.NotNull(zip.GetEntry($"{f.Bin.Name} label.stl"));
        }
        f.Bin.ChangeHeight(8);
        Assert.Null(LabelShelves.Find(f.Bin, f.Project));
        f.Session.Execute(new SetLabel(Insert with { Width = 30 }));
        MeshCheck.AssertPrintable(f.Module.Meshes.Build(f.Bin, f.Project), "Low bin");
    }
}
