using PrintCraft3D.DrawerOrganizer.Features.Clips;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.Labels;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Geometry;
using Probe = PrintCraft3D.StackableBins.Tests.Probe;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Loose lids of bins, and dividing bins evenly.</summary>
public class LidTests
{
    /// <summary>All lids must be printable, and be clear of everything around them.</summary>
    static void AssertFits(Fixture f)
    {
        var bins = f.Project.Bins.Select(b => new Probe(f.Module.Meshes.Build(b, f.Project))).ToList();
        for (int i = 0; i < f.Project.Bins.Count; i++)
        {
            var bin = f.Project.Bins[i];
            var lid = f.Module.Meshes.Lids.Build(bin, f.Project)!;
            MeshCheck.AssertPrintable(lid, $"{bin.Name} {bin.Shape?.Name}");
            var probe = new Probe(lid);
            for (int k = 0; k < bins.Count; k++) Assert.True(Probe.Interference(probe, bins[k], samples: 8000) < .02, $"The lid of {bin.Name} {bin.Shape?.Name} is in {f.Project.Bins[k].Name}.");
            if (f.Module.Meshes.Inserts.Build(bin, f.Project) is { } insert) Assert.True(Probe.Interference(probe, new(insert.Mesh), samples: 8000) < .02);
            Assert.True(lid.Vertices.Min(v => v.Z) < bin.Height - 2, $"The lid of {bin.Name} has no ridge.");
        }
    }

    public static IEnumerable<object[]> Shapes => Enum.GetValues<ShapeKind>().Where(k => k is not (ShapeKind.Custom or ShapeKind.Drawer)).Select(k => new object[] { k });

    [Theory, MemberData(nameof(Shapes))]
    public void Lids_fit_bins_of_any_shape(ShapeKind shape)
    {
        using var f = new Fixture();
        f.Session.Execute(new SetBinShape(shape, AllBins: true));
        int i = 0;
        foreach (var bin in f.Project.Bins)
        {
            (bin.Lip, bin.LipWalls) = (LipContour.Inside, i % 2 == 0 ? LipWalls.All : LipWalls.None);
            bin.Lid = new() { Finish = new() { Top = (LidTop)(i % 7), Text = i == 5 ? "ox" : "", HasHoles = i == 6, OpeningLength = i is 7 or 8 ? 20 : 0 } };
            i++;
        }
        AssertFits(f);
    }

    [Theory]
    [InlineData(false, LabelStyle.Insert, 0, 0)]
    [InlineData(true, LabelStyle.None, 3, 2)]
    [InlineData(true, LabelStyle.RaisedText, 2, 1)]
    [InlineData(false, LabelStyle.None, 1, 1)]
    public void Lids_leave_room_for_labels_partitions_and_inserts(bool isDivided, LabelStyle label, int columns, int rows)
    {
        using var f = new Fixture();
        if (label != LabelStyle.None) f.Session.Execute(new SetLabel(new() { Style = label }, AllBins: true));
        for (int i = 0; i < f.Project.Bins.Count && isDivided; i++)
        {
            f.Session.SelectBin(i);
            f.Session.Execute(new DivideBin(columns, rows));
            Assert.Equal(columns + rows - 2, f.Bin.Partitions.Count);
        }
        if (columns == 1) f.Session.Execute(new SetInsert(new() { IsUsed = true }, AllBins: true));
        f.Session.Execute(new SetLid(new(), AllBins: true));
        AssertFits(f);
        f.AssertValid();
        // Ribs for a press fit reach a little into the walls.
        double before = f.Module.Meshes.Lids.Build(f.Bin, f.Project)!.Vertices.Count;
        f.Session.Execute(new SetLid(new() { Hold = LidHold.PressFit }));
        var lid = f.Module.Meshes.Lids.Build(f.Bin, f.Project)!;
        MeshCheck.AssertPrintable(lid, "Press fit");
        Assert.True(lid.Vertices.Count > before);
        Assert.InRange(Probe.Interference(new(lid), new(f.Module.Meshes.Build(f.Bin, f.Project))), .2, 3);
    }

    [Fact]
    public void A_merged_bin_can_have_a_lid()
    {
        using var f = new Fixture();
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        f.Session.SelectBin(3, extend: true);
        f.Session.Execute(new MergeSelectedBins());
        Assert.True(f.Bin.IsComposite);
        f.Session.Execute(new SetLid(new() { Finish = new() { Top = LidTop.Diamonds } }, AllBins: true));
        AssertFits(f);
    }

    [Fact]
    public void Lids_are_saved_exported_and_undone()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetClips(new()));
        Assert.Equal(12, ClipPlaces.Find(f.Project).Count);
        f.Session.SelectBin(4);
        f.Session.Execute(new SetLid(new() { Thickness = 3 }));
        Assert.Equal(8, ClipPlaces.Find(f.Project).Count);
        Assert.Equal(f.Bin.Lid, ProjectJson.Restore(ProjectJson.Serialize(f.Project)).Bins[4].Lid);
        using var stream = new MemoryStream();
        f.Module.Exporters.Last().Write(stream, f.Project);
        using var zip = new System.IO.Compression.ZipArchive(stream);
        Assert.Contains(zip.Entries, e => e.Name == "B05 lid.stl");
        f.Session.Undo();
        Assert.All(f.Project.Bins, b => Assert.Null(b.Lid));
    }

    [Fact]
    public void Dividing_evenly_replaces_the_partitions()
    {
        using var f = new Fixture();
        f.Session.Execute(new DivideBin(3, 1));
        Assert.Equal(2, f.Bin.Partitions.Count);
        double inside = f.Bin.Width - 2 * f.Bin.WallThickness(f.Project);
        Assert.Equal(inside / 3, f.Bin.Partitions[0].Offset, 6);
        f.Session.Execute(new DivideBin(1, 1));
        Assert.Empty(f.Bin.Partitions);
        f.Session.Execute(new DivideBin(2, 2));
        f.Session.Execute(new DivideBin(12, 12));
        Assert.True(f.Bin.Partitions.Count is 2 or 22);
    }
}
