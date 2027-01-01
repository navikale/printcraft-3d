using System.IO.Compression;
using PrintCraft3D.DrawerOrganizer.Features.Clips;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Clips between neighboring bins, and loose inserts.</summary>
public class ClipAndInsertTests
{
    static readonly InsertDesign Mixed = new() { IsUsed = true, Sections = new InsertSection[] { new() { Diameter = 7.6, Count = 5 }, new() { Kind = InsertCell.Slots, Diameter = 11.6, Thickness = 3, Count = 2, IsBelow = true }, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 2 } } };

    [Fact]
    public void One_choice_sets_what_is_inside()
    {
        using var f = new Fixture();
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        var kinds = new[] { InsideKind.Empty, InsideKind.Fixed, InsideKind.Block };
        foreach (var from in kinds)
            foreach (var to in kinds)
            {
                f.Session.Execute(new SetInside(from));
                f.Session.Execute(new SetInside(to));
                foreach (int i in new[] { 0, 1 }) Assert.Equal((to, to == InsideKind.Fixed ? 1 : 0), (SetInside.Of(f.Project.Bins[i]), f.Project.Bins[i].Partitions.Count));
            }
        f.Session.SelectBin(0);
        f.Session.Execute(new SetInside(InsideKind.Fixed));
        f.Session.Execute(new SetAllPartitions(Height: 12));
        f.Session.Execute(new DivideBin(3, 2));
        Assert.Equal(new[] { 12.0, 12, 12 }, f.Project.Bins[0].Partitions.Select(p => p.Height));
    }

    [Theory]
    [InlineData(LipContour.Inside, LipWalls.Left)]
    [InlineData(LipContour.Inside, LipWalls.All)]
    [InlineData(LipContour.Outside, LipWalls.All)]
    [InlineData(LipContour.Inside, LipWalls.None)]
    public void Clips_join_all_neighbors(LipContour lip, LipWalls walls)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls) = (lip, walls);
        // Outside lips need larger gaps.
        f.Session.Execute(new Features.Spacing.SetGap(1.2));
        f.Session.Execute(new SetClips(new()));
        var places = ClipPlaces.Find(f.Project);
        // A grid of 3 × 3 has 6 walls between neighbors in each direction.
        Assert.Equal(12, places.Count);
        var bins = f.Project.Bins.ToDictionary(b => b, b => f.Module.Meshes.Build(b, f.Project));
        foreach (var place in places)
        {
            var clip = ClipPlaces.Placed(f.Project.Clips!, place);
            MeshCheck.AssertPrintable(clip, "Clip");
            foreach (var bin in new[] { place.First, place.Second })
            {
                // Its legs are inside of both bins, and its bridge lies on the rims.
                var inside = BinOutlines.Rings(bin, f.Project).InnerTop;
                Assert.Contains(clip.Vertices, v => v.Z < bin.Height - 5 && Outlines.Contains(inside, (v.X, v.Y)));
            }
            Assert.Equal(place.Rim + f.Project.Clips!.Thickness, clip.Vertices.Max(v => v.Z), 6);
            Assert.All(clip.Vertices.Where(v => v.Z < place.Rim - .1), v => Assert.DoesNotContain(f.Project.Bins, b => Outlines.Contains(BinOutlines.Rings(b, f.Project).OuterTop, (v.X, v.Y)) && !Outlines.Contains(BinOutlines.Rings(b, f.Project).InnerTop, (v.X, v.Y))));
        }
    }

    [Fact]
    public void Bins_get_larger_for_a_traced_shape_if_neighbors_have_room()
    {
        using var f = new Fixture();
        var container = f.Session.Container!;
        var (before, now) = (f.Bin.Area, container.Size());
        InsertDesign Design(double width, double depth) => new InsertDesign().Adding(InsertSection.Of(TracedInset.Limited(new() { Name = "Bar", Pockets = new[] { new TracedPocket { Points = TracedInset.ToPoints(Outlines.Rectangle(new(0, 0, width, depth))), Depth = 6 } } })!), 0);
        var design = Design(now.Width + 6, 20);
        // Neighbors make room by moving the divider they share.
        f.Session.Execute(new Features.ResizeBins.SetSharedDivider(true));
        var size = InsertFit.Enlarged(design, 0, container, now, 0)!.Value;
        container.Apply(design, size);
        Assert.True(f.Bin.Width > before.Width + 6);
        f.AssertValid();
        var notes = new List<string>();
        Assert.NotNull(new BinInserts(new BlockText()).Build(f.Bin, f.Project, notes));
        Assert.Empty(notes);
        f.Session.Undo();
        Assert.Equal((before, true), (f.Bin.Area, f.Bin.Insert is not { IsUsed: true }));
        // Nothing is larger than the drawer.
        Assert.Null(InsertFit.Enlarged(Design(900, 900), 0, f.Session.Container!, now, 0));
    }

    [Fact]
    public void Clips_need_equal_heights_and_keep_clear_of_partitions()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetClips(new()));
        f.Project.Bins[4].ChangeHeight(20);
        Assert.Equal(8, ClipPlaces.Find(f.Project).Count);
        f.Session.Execute(new SetClips(null));
        Assert.Empty(ClipPlaces.Find(f.Project));
    }

    [Fact]
    public void Mixed_inserts_go_into_bins_of_any_outline()
    {
        using var f = new Fixture();
        foreach (int i in new[] { 1, 2, 4 }) f.Project.Bins[i].LipWalls = LipWalls.All;
        f.Session.Execute(new SetClips(new() { Reach = 6 }), new SetInsert(Mixed, AllBins: true));
        foreach (var bin in f.Project.Bins)
        {
            var notes = new List<string>();
            var insert = f.Module.Meshes.Inserts.Build(bin, f.Project, notes);
            Assert.NotNull(insert);
            MeshCheck.AssertPrintable(insert.Mesh, bin.Name);
            var inside = BinOutlines.Rings(bin, f.Project).InnerTop;
            Assert.All(insert.Mesh.Vertices, v => Assert.True(Outlines.Contains(inside, (v.X, v.Y)) && v.Z <= bin.Height - 6 && v.Z >= f.Project.Floor));
        }
        using var stream = new MemoryStream();
        f.Module.Exporters.Last().Write(stream, f.Project);
        using var zip = new ZipArchive(stream);
        Assert.Contains(zip.Entries, e => e.Name == "B01 insert.stl");
        Assert.Contains(zip.Entries, e => e.Name.StartsWith("Clip "));
        var copy = ProjectJson.Restore(ProjectJson.Serialize(f.Project));
        Assert.Equal((f.Project.Bins[0].Insert, f.Project.Clips), (copy.Bins[0].Insert, copy.Clips));
    }
}
