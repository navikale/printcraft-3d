using PrintCraft3D.DrawerOrganizer.Features.Clips;
using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.Labels;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;
using Probe = PrintCraft3D.StackableBins.Tests.Probe;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Joints that are built into the walls of neighboring bins, and base rings.</summary>
public class BinJointTests
{
    static TriangleMesh Moved(TriangleMesh source, double dx, double dy, double dz)
    {
        var mesh = new TriangleMesh();
        mesh.Vertices.AddRange(source.Vertices.Select(v => new V3(v.X + dx, v.Y + dy, v.Z + dz)));
        mesh.Faces.AddRange(source.Faces);
        mesh.SolidStarts.AddRange(source.SolidStarts);
        return mesh;
    }

    static double Meets(TriangleMesh a, TriangleMesh b, double dx = 0, double dy = 0, double up = 0) => Probe.Interference(new(a), new(Moved(b, dx, dy, up)), samples: 12000);

    static void AssertJoins(Fixture f, int least)
    {
        var p = f.Project;
        var places = ClipPlaces.Find(p);
        Assert.True(places.Count >= least, $"There are {places.Count} joints.");
        var meshes = p.Bins.ToDictionary(b => b, b => f.Module.Meshes.Build(b, p));
        var rings = p.Bins.ToDictionary(b => b, b => OutlineBinMesher.BaseRing(b, p));
        foreach (var (bin, mesh) in meshes)
        {
            MeshCheck.AssertPrintable(mesh, bin.Name);
            foreach (var loose in new[] { rings[bin], f.Module.Meshes.Inserts.Build(bin, p)?.Mesh, f.Module.Meshes.Lids.Build(bin, p) }.OfType<TriangleMesh>())
            {
                MeshCheck.AssertPrintable(loose, bin.Name);
                Assert.True(Meets(mesh, loose) < .02, $"{bin.Name} has something loose in its walls.");
            }
        }
        foreach (var place in places)
        {
            var (a, b) = (meshes[place.First], meshes[place.Second]);
            foreach (double up in new[] { 0, 4, 15.0 }) Assert.True(Meets(a, b, up: -up) < (p.Clips!.Kind == BinJointKind.RailClick && up > 0 ? 4 : .02), $"{place.First.Name} collides with {place.Second.Name}, {up} mm up.");
            foreach (var ring in new[] { rings[place.First], rings[place.Second] }.OfType<TriangleMesh>()) Assert.True(Math.Max(Meets(a, ring), Meets(b, ring)) < .02);
            if (p.Clips!.Kind == BinJointKind.Keys)
            {
                var key = BinJoints.PlacedKey(p.Clips, place, p);
                MeshCheck.AssertPrintable(key, "Key");
                MeshCheck.AssertPrintable(BinJoints.Key(p.Clips, place, p), "Printed key");
                foreach (var (bin, away) in new[] { (a, -1.0), (b, 1) })
                {
                    foreach (double up in new[] { 0, 5.0 }) Assert.True(Meets(bin, key, up: up) < .02, "The key does not fit.");
                    Assert.True(Meets(key, bin, place.IsAcross ? away * place.A.Outwards : 0, place.IsAcross ? 0 : away * place.A.Outwards) > 1, "The key does not hold.");
                }
            }
            if (p.Clips.HasRail) Assert.True(Meets(a, b, place.IsAcross ? place.A.Outwards : 0, place.IsAcross ? 0 : place.A.Outwards) > 1, "The rail does not hold.");
        }
    }

    [Theory]
    [InlineData(BinJointKind.Keys, LipContour.Inside, LipWalls.All, false)]
    [InlineData(BinJointKind.Keys, LipContour.Outside, LipWalls.All, true)]
    [InlineData(BinJointKind.Rails, LipContour.Inside, LipWalls.Left, true)]
    [InlineData(BinJointKind.Rails, LipContour.Outside, LipWalls.All, false)]
    [InlineData(BinJointKind.Magnets, LipContour.Inside, LipWalls.All, true)]
    [InlineData(BinJointKind.Magnets, LipContour.Inside, LipWalls.All, true, true)]
    [InlineData(BinJointKind.Magnets, LipContour.Outside, LipWalls.None, false, true)]
    [InlineData(BinJointKind.RailClick, LipContour.Inside, LipWalls.Left, true)]
    [InlineData(BinJointKind.RailClick, LipContour.Outside, LipWalls.All, false)]
    [InlineData(BinJointKind.Screws, LipContour.Inside, LipWalls.None, false)]
    [InlineData(BinJointKind.Screws, LipContour.Outside, LipWalls.All, true)]
    public void Neighbors_of_different_heights_join(BinJointKind kind, LipContour lip, LipWalls walls, bool hasRing, bool isFlat = false)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls) = (lip, walls);
        f.Session.Execute(new Features.Spacing.SetGap(1.2));
        f.Project.Bins[4].ChangeHeight(24);
        if (hasRing) f.Session.Execute(new SetBaseRing(2.4));
        f.Session.Execute(new SetClips(new() { Kind = kind, IsFlat = isFlat }));
        AssertJoins(f, 12);
    }

    [Theory]
    [InlineData(BinJointKind.Keys)]
    [InlineData(BinJointKind.Rails)]
    [InlineData(BinJointKind.Magnets)]
    [InlineData(BinJointKind.Magnets, true)]
    public void Joints_keep_clear_of_what_is_in_the_bins(BinJointKind kind, bool isFlat = false)
    {
        using var f = new Fixture();
        f.Session.Execute(new SetClips(new() { Kind = kind, IsFlat = isFlat }), new SetBaseRing(3));
        f.Session.SelectBin(0);
        f.Session.SelectBin(1, extend: true);
        f.Session.SelectBin(3, extend: true);
        f.Session.Execute(new MergeSelectedBins());
        f.Session.SelectBin(f.Project.Bins.Count - 1);
        f.Session.Execute(new DivideBin(2, 1));
        f.Session.SelectBin(1);
        f.Session.Execute(new SetLabel(new() { Style = LabelStyle.Insert }));
        f.Session.SelectBin(2);
        f.Session.Execute(new SetInsert(new() { IsUsed = true }));
        f.Session.Execute(new SetLid(new(), AllBins: true));
        AssertJoins(f, 6);
        f.AssertValid();
    }

    [Fact]
    public void Magnets_lie_in_walls_that_stay_flat()
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) bin.LipWalls = LipWalls.None;
        f.Session.Execute(new SetClips(new() { Kind = BinJointKind.Magnets, IsFlat = true, JointWall = 3.4 }));
        foreach (var bin in f.Project.Bins)
        {
            var mesh = f.Module.Meshes.Build(bin, f.Project);
            var probe = new Probe(mesh);
            foreach (var side in BinJoints.Of(bin, f.Project).Select(q => q.Side))
            {
                double Solid(double d, double u) { var (x, y) = side.IsAcross ? (side.Outside + side.Outwards * d, side.Along + u) : (side.Along + u, side.Outside + side.Outwards * d); return probe.Column(x + 1e-5, y + 1.3e-5).Sum(q => q.To - q.From); }
                Assert.True(Solid(-.3, 0) < bin.Height - 5, "There is no pocket.");
                // The same thickness all along the wall, and nothing in front of it.
                foreach (double u in new[] { 0, 8, -8, .45 * (side.To - side.From) + (side.From + side.To) / 2 - side.Along }) Assert.True(Solid(-3.3, u) > bin.Height - .5, $"The wall is not thick {u} mm beside a magnet.");
                foreach (double u in new[] { 0, 8.0 }) Assert.True(Solid(-3.6, u) < bin.Height / 2, "Something stands out into the bin.");
            }
        }
    }

    [Theory]
    [InlineData(LipContour.Inside, LipWalls.All, false)]
    [InlineData(LipContour.Outside, LipWalls.All, true)]
    [InlineData(LipContour.Inside, LipWalls.None, false)]
    public void Magnets_can_be_on_all_sides(LipContour lip, LipWalls walls, bool hasRing)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls) = (lip, walls);
        f.Session.Execute(new Features.Spacing.SetGap(1.2));
        if (hasRing) f.Session.Execute(new SetBaseRing(2.4));
        f.Session.Execute(new SetClips(new() { Kind = BinJointKind.Magnets }));
        int before = BinJoints.Magnets(f.Project);
        f.Session.Execute(new SetClips(new() { Kind = BinJointKind.Magnets, HasMagnetsAllAround = true }));
        f.Session.SelectBin(0);
        f.Session.Execute(new SetLid(new()), new SetInsert(new() { IsUsed = true }));
        // The 12 walls of a grid of 3 × 3 that face the drawer.
        Assert.Equal(before + before / 2, BinJoints.Magnets(f.Project));
        foreach (var bin in f.Project.Bins)
        {
            var joints = BinJoints.Of(bin, f.Project);
            Assert.Equal(4, joints.Select(q => (q.Side.IsAcross, q.Side.Outwards)).Distinct().Count());
            var mesh = new Probe(f.Module.Meshes.Build(bin, f.Project));
            foreach (var side in joints.Select(q => q.Side))
            {
                // The pocket is open to the outside, with a wall behind it.
                bool IsSolid(double d) { var (x, y) = side.IsAcross ? (side.Outside + side.Outwards * d, side.Along) : (side.Along, side.Outside + side.Outwards * d); return mesh.Column(x + 1e-5, y + 1e-5).Sum(q => q.To - q.From) > bin.Height - 1; }
                Assert.False(IsSolid(-.3));
                Assert.False(IsSolid(-1.9));
                Assert.True(IsSolid(-2.6));
            }
        }
        AssertJoins(f, 12);
    }

    [Fact]
    public void Joints_and_rings_are_saved_exported_and_undone()
    {
        using var f = new Fixture();
        double floor = f.Project.Floor;
        f.Session.Execute(new SetClips(new() { Kind = BinJointKind.Keys, SlotDepth = 15 }));
        f.Session.Execute(new SetBaseRing(3));
        Assert.Equal(3.8, f.Project.Floor, 6);
        var copy = ProjectJson.Restore(ProjectJson.Serialize(f.Project));
        Assert.Equal((f.Project.Clips, f.Project.BaseRing), (copy.Clips, copy.BaseRing));
        using var stream = new MemoryStream();
        f.Module.Exporters.Last().Write(stream, f.Project);
        using var zip = new System.IO.Compression.ZipArchive(stream);
        Assert.Contains(zip.Entries, e => e.Name == "Side key.stl");
        Assert.Contains(zip.Entries, e => e.Name == "B01 base ring.stl");
        f.Session.Execute(new SetBaseRing(null));
        Assert.Equal(floor, f.Project.Floor);
        f.Session.Undo();
        Assert.NotNull(f.Project.BaseRing);
        f.Session.Undo();
        f.Session.Undo();
        Assert.Null(f.Project.Clips);
    }
}
