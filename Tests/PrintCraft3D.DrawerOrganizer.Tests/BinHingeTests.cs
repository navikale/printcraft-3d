using PrintCraft3D.DrawerOrganizer.Features.Inserts;
using PrintCraft3D.DrawerOrganizer.Features.Labels;
using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;
using Probe = PrintCraft3D.StackableBins.Tests.Probe;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Lids that turn on hinges, and settings that do not go together.</summary>
public class BinHingeTests
{
    [Theory]
    [InlineData(HingeSide.Back, LipContour.Inside, 2, LidHold.Loose)]
    [InlineData(HingeSide.Front, LipContour.Outside, 1.6, LidHold.PressFit)]
    [InlineData(HingeSide.Left, LipContour.Inside, 5, LidHold.Loose)]
    [InlineData(HingeSide.Right, LipContour.Inside, 2, LidHold.PressFit)]
    public void Hinges_stay_within_the_bin_and_open(HingeSide side, LipContour lip, double thickness, LidHold hold)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls, bin.Insert) = (lip, LipWalls.All, new() { IsUsed = true });
        f.Session.Execute(new SetLid(new() { Hinge = side, Thickness = thickness, Hold = hold }, AllBins: true));
        int hinged = 0;
        foreach (var bin in f.Project.Bins)
        {
            if (BinHinge.Of(bin, f.Project) is not { } hinge) continue;
            hinged++;
            var body = f.Module.Meshes.Build(bin, f.Project);
            var lid = f.Module.Meshes.Lids.Build(bin, f.Project)!;
            MeshCheck.AssertPrintable(body, bin.Name);
            MeshCheck.AssertPrintable(lid, $"{bin.Name} lid");
            // The ribs of a press fit are meant to press against the walls.
            bin.Lid = bin.Lid! with { Hold = LidHold.Loose };
            lid = f.Module.Meshes.Lids.Build(bin, f.Project)!;
            var probe = new Probe(body);
            Assert.True(Probe.Interference(probe, new(lid), samples: 8000) < .02, $"The lid of {bin.Name} is in it.");
            if (f.Module.Meshes.Inserts.Build(bin, f.Project) is { } insert)
            {
                Assert.True(Probe.Interference(probe, new(insert.Mesh), samples: 8000) < .02);
                Assert.True(Probe.Interference(new(lid), new(insert.Mesh), samples: 8000) < .02);
            }
            // Nothing stands out towards the neighbors.
            var outline = Polygons.Bounds(BinOutlines.Rings(bin, f.Project).OuterTop);
            foreach (var v in body.Vertices.Concat(lid.Vertices)) Assert.True(v.X > outline.X - .01 && v.X < outline.Right + .01 && v.Y > outline.Y - .01 && v.Y < outline.Bottom + .01);
            for (int i = 0; i < lid.Vertices.Count; i++) lid.Vertices[i] = hinge.Shape.Opened(lid.Vertices[i], side, hinge.At, 95);
            Assert.True(Probe.Interference(probe, new(lid), samples: 8000) < .02, $"The open lid of {bin.Name} is in it.");
        }
        Assert.True(hinged > 0);
    }

    [Theory]
    [InlineData(HingeSide.Back, LidLatchKind.Snap, LipContour.Inside, 2)]
    [InlineData(HingeSide.Left, LidLatchKind.Snap, LipContour.Outside, 1.6)]
    [InlineData(HingeSide.Front, LidLatchKind.Magnets, LipContour.Inside, 5)]
    [InlineData(HingeSide.Right, LidLatchKind.Magnets, LipContour.Outside, 1.6)]
    public void Latches_stay_within_the_bin(HingeSide side, LidLatchKind kind, LipContour lip, double thickness)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls) = (lip, LipWalls.All);
        f.Session.Execute(new SetLid(new() { Hinge = side, Thickness = thickness, Latch = new() { Kind = kind, Count = 2 } }, AllBins: true));
        int latched = 0;
        foreach (var bin in f.Project.Bins)
        {
            if (BinHinge.LatchOf(bin, f.Project) is not { } latch) continue;
            latched++;
            var (body, lid) = (f.Module.Meshes.Build(bin, f.Project), f.Module.Meshes.Lids.Build(bin, f.Project)!);
            MeshCheck.AssertPrintable(body, bin.Name);
            MeshCheck.AssertPrintable(lid, $"{bin.Name} lid");
            var (below, above) = (new Probe(body), new Probe(lid));
            Assert.True(Probe.Interference(below, above, samples: 20000) < .02, $"The lid of {bin.Name} is in it.");
            var outline = Polygons.Bounds(BinOutlines.Rings(bin, f.Project).OuterTop);
            foreach (var v in body.Vertices.Concat(lid.Vertices)) Assert.True(v.X > outline.X - .01 && v.X < outline.Right + .01 && v.Y > outline.Y - .01 && v.Y < outline.Bottom + .01);
            if (kind == LidLatchKind.Snap) Assert.True(Math.Max(Probe.Interference(below, above, 1), Probe.Interference(below, above, -1)) > .2);
            else foreach (double u in latch.Places)
            {
                // The pockets face each other, open and in line.
                var middle = latch.Hinge.LatchPlace(-latch.Shape.PocketOut, 0, u);
                var solids = below.Column(middle.X, middle.Y).Concat(above.Column(middle.X, middle.Y)).OrderBy(q => q.From).ToList();
                double floor = solids.Where(q => q.To < bin.Height).Max(q => q.To), ceiling = solids.Where(q => q.From > floor).Min(q => q.From);
                Assert.InRange(ceiling - floor, 4.4, 4.8);
            }
            // Turned open, only the ridges touched each other on the way.
            for (int i = 0; i < lid.Vertices.Count; i++) lid.Vertices[i] = latch.Hinge.Shape.Opened(lid.Vertices[i], side, latch.Hinge.At, 95);
            Assert.True(Probe.Interference(below, new(lid), samples: 8000) < .02);
        }
        Assert.True(latched > 0);
    }

    [Fact]
    public void Conflicts_have_a_reason()
    {
        using var f = new Fixture();
        var (bin, p) = (f.Bin, f.Project);
        Assert.Null(Conflicts.Insert(bin, p));
        f.Session.Execute(new SetLabel(new() { Style = LabelStyle.Insert, Wall = LipWalls.Front }));
        Assert.NotNull(Conflicts.Insert(f.Bin, f.Project));
        Assert.NotNull(Conflicts.Hinge(f.Bin, f.Project, HingeSide.Front));
        Assert.Null(Conflicts.Hinge(f.Bin, f.Project, HingeSide.Back));
        f.Session.Execute(new SetLabel(new()));
        f.Session.Execute(new SetInsert(new() { IsUsed = true }));
        Assert.NotNull(Conflicts.Label(f.Bin, LabelStyle.Insert));
        Assert.Null(Conflicts.Label(f.Bin, LabelStyle.None));
        Assert.Null(Conflicts.Joint(f.Project, BinJointKind.Clips));
        f.Session.Execute(new SetLid(new(), AllBins: true));
        Assert.NotNull(Conflicts.Joint(f.Project, BinJointKind.Clips));
        Assert.Null(Conflicts.Joint(f.Project, BinJointKind.Rails));
        f.Session.Execute(new SetInsert(new()));
        Assert.NotNull(Conflicts.Latch(f.Bin, f.Project, LidLatchKind.Snap));
        f.Session.Execute(new SetLid(new() { Hinge = HingeSide.Back }));
        Assert.Null(Conflicts.Latch(f.Bin, f.Project, LidLatchKind.Snap));
        Assert.Contains("mm beside it", Conflicts.Latch(f.Bin, f.Project, LidLatchKind.Lever));
    }

    [Theory]
    [InlineData(HingeSide.Back, LidLatchKind.SpringArm)]
    [InlineData(HingeSide.Front, LidLatchKind.Lever)]
    [InlineData(HingeSide.Left, LidLatchKind.Lever)]
    [InlineData(HingeSide.Right, LidLatchKind.SpringArm)]
    public void Arms_and_levers_need_room_beside_the_bin(HingeSide side, LidLatchKind kind)
    {
        using var f = new Fixture();
        var (bin, p) = (f.Bin, f.Project);
        // A bin of its own in the middle of a large drawer
        p.Bins.RemoveAll(b => b != bin);
        (p.DrawerWidth, p.DrawerDepth, bin.Width, bin.Depth, bin.Height) = (300, 300, 90, 80, 40);
        bin.MoveTo(100, 100);
        foreach (var lip in new[] { LipContour.Inside, LipContour.Outside })
        {
            (bin.Lip, bin.LipWalls, bin.Lid) = (lip, LipWalls.All, new() { Hinge = side, Latch = new() { Kind = kind, Count = 1 } });
            Assert.Null(Conflicts.Latch(bin, p, kind));
            var (body, lid, levers) = (f.Module.Meshes.Build(bin, p), f.Module.Meshes.Lids.Build(bin, p)!, BinLids.Levers(bin, p).ToList());
            MeshCheck.AssertPrintable(body, "bin");
            MeshCheck.AssertPrintable(lid, "lid");
            Assert.Equal(kind == LidLatchKind.Lever ? 1 : 0, levers.Count);
            Probe below = new(body), above = new(lid);
            Assert.True(Probe.Interference(below, above) < .02);
            foreach (var lever in levers.Select(l => new Probe(l)))
            {
                Assert.True(Probe.Interference(lever, below) < .02 && Probe.Interference(lever, above) < .02);
                Assert.True(Math.Max(Probe.Interference(lever, above, 1), Probe.Interference(lever, above, -1)) > .3);
            }
            if (kind == LidLatchKind.SpringArm) Assert.True(Math.Max(Probe.Interference(below, above, 1), Probe.Interference(below, above, -1)) > .3);
            using var kit = new MemoryStream();
            new PrintCraft3D.DrawerOrganizer.Features.Export.PrintKitExporter(f.Module.Meshes).Write(kit, p);
            using var zip = new System.IO.Compression.ZipArchive(kit);
            Assert.Equal(levers.Count, zip.Entries.Count(e => e.Name.Contains("lever")));
        }

        // What comes close takes the latch away, at that side only.
        var beside = BinHinge.LatchOf(bin, p)!.Value.Hinge.LatchPlace(3, 0, 0);
        var other = p.NewBin(0, 0, 40, 40);
        other.Name = "Other";
        other.MoveTo(side switch { HingeSide.Left => bin.X + bin.Width + 5, HingeSide.Right => bin.X - 45, _ => bin.X + 25 }, side switch { HingeSide.Front => bin.Y + bin.Depth + 5, HingeSide.Back => bin.Y - 45, _ => bin.Y + 20 });
        p.Bins.Add(other);
        Assert.Contains("Other is too close", Conflicts.Latch(bin, p, kind));
        Assert.Null(BinHinge.LatchOf(bin, p));
        p.Bins.Remove(other);
        p.BlockedAreas.Add(new(BlockedKind.Rectangle, beside.X - 1, beside.Y - 1, 2, 2, 0));
        Assert.Contains("blocked area", Conflicts.Latch(bin, p, kind));
        p.BlockedAreas.Clear();
        bin.MoveTo(side == HingeSide.Right ? 0 : side == HingeSide.Left ? 210 : 100, side == HingeSide.Back ? 0 : side == HingeSide.Front ? 220 : 100);
        Assert.Contains("wall of the drawer", Conflicts.Latch(bin, p, kind));
    }
}
