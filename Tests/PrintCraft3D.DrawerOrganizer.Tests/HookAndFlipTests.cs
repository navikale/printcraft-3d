using PrintCraft3D.DrawerOrganizer.Features.Lids;
using PrintCraft3D.DrawerOrganizer.Geometry;
using Probe = PrintCraft3D.StackableBins.Tests.Probe;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Hooks at the back, lids that flip, and the pins of lids.</summary>
public class HookAndFlipTests
{
    static void AssertApart(Fixture f, Bin bin, IEnumerable<TriangleMesh> parts)
    {
        var probes = parts.Select(m => new Probe(m)).ToList();
        for (int i = 0; i < probes.Count; i++)
            for (int k = 0; k < i; k++) Assert.True(Probe.Interference(probes[i], probes[k], samples: 12000) is var deep && deep < .03, $"Parts {i} and {k} of {probes.Count} of {bin.Name} are in each other by {deep}.");
    }

    [Theory]
    [InlineData(LipContour.Inside, 2)]
    [InlineData(LipContour.Outside, 3)]
    public void Lids_flip_between_the_walls(LipContour lip, double thickness)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Lip, bin.LipWalls, bin.Height) = (lip, LipWalls.All, 90);
        f.Session.Execute(new SetLid(new() { Thickness = thickness, Flip = new() { IsUsed = true } }, AllBins: true));
        int flipping = 0;
        foreach (var bin in f.Project.Bins)
        {
            if (BinLids.FlipOf(bin, f.Project) is not { } flip) continue;
            flipping++;
            var (body, lid) = (f.Module.Meshes.Build(bin, f.Project), f.Module.Meshes.Lids.Build(bin, f.Project)!);
            MeshCheck.AssertPrintable(body, bin.Name);
            MeshCheck.AssertPrintable(lid, "lid");
            var pins = BinLids.Pins(bin, f.Project).ToList();
            Assert.Equal(2, pins.Count);
            foreach (var pin in pins) MeshCheck.AssertPrintable(pin.Printed, pin.Name);
            AssertApart(f, bin, pins.Select(p => p.Placed).Append(body).Append(lid));
            // Neighbors are close, so nothing stands out.
            var outline = Polygons.Bounds(BinOutlines.Rings(bin, f.Project).OuterTop);
            foreach (var v in pins.SelectMany(p => p.Placed.Vertices)) Assert.InRange(v.X, outline.X - .01, outline.Right + .01);
            for (int i = 0; i < lid.Vertices.Count; i++) lid.Vertices[i] = flip.Opened(lid.Vertices[i], flip.Angle);
            Assert.True(Probe.Interference(new(body), new(lid)) < .03, "The open lid is in the bin.");
        }
        Assert.True(flipping > 0);
    }

    [Theory]
    [InlineData(HookKind.Loose)]
    [InlineData(HookKind.Pegboard)]
    [InlineData(HookKind.Cleat)]
    public void Hooks_go_over_the_wall_behind(HookKind kind)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) bin.Height = 60;
        f.Session.Execute(new SetHooks(new() { Kind = kind, Count = 1, Gap = kind == HookKind.Pegboard ? 6 : 20 }, AllBins: true));
        var hung = f.Project.Bins.Where(b => BinHooks.Of(b, f.Project) is not null).ToList();
        Assert.NotEmpty(hung);
        foreach (var bin in hung)
        {
            var body = f.Module.Meshes.Build(bin, f.Project);
            MeshCheck.AssertPrintable(body, bin.Name);
            AssertApart(f, bin, BinHooks.Of(bin, f.Project)!.Loose().Append(body));
        }
        // A bin with another one behind it has none.
        foreach (var bin in f.Project.Bins.Where(b => f.Project.Bins.Any(o => o.Y > b.Y + b.Depth && o.Y < b.Y + b.Depth + 5 && o.X < b.X + 1 && o.X + o.Width > b.X + b.Width - 1))) Assert.NotNull(Conflicts.Hooks(bin, f.Project));
        f.Session.Execute(new SetHooks(null, AllBins: true));
        Assert.All(f.Project.Bins, b => Assert.Null(b.Hooks));
    }

    [Fact]
    public void Hinges_come_with_their_pins()
    {
        using var f = new Fixture();
        f.Session.Execute(new SetLid(new() { Hinge = HingeSide.Back }, AllBins: true));
        var bin = f.Project.Bins.First(b => BinHinge.Of(b, f.Project) is not null);
        var pins = BinLids.Pins(bin, f.Project).ToList();
        Assert.Equal(BinHinge.Of(bin, f.Project)!.Places.Count(), pins.Count);
        foreach (var pin in pins) MeshCheck.AssertPrintable(pin.Printed, pin.Name);
        AssertApart(f, bin, pins.Select(p => p.Placed).Append(f.Module.Meshes.Build(bin, f.Project)).Append(f.Module.Meshes.Lids.Build(bin, f.Project)!));
    }

    [Theory]
    [InlineData(HookKind.Keyholes)]
    [InlineData(HookKind.Magnets)]
    [InlineData(HookKind.PlateAbove)]
    [InlineData(HookKind.PlateSides)]
    public void Bins_can_be_mounted_on_a_wall(HookKind kind)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) (bin.Height, bin.Lip, bin.LipWalls) = (90, LipContour.Outside, LipWalls.All);
        f.Session.Execute(new SetHooks(new() { Kind = kind, Count = 2 }, AllBins: true));
        var mounted = f.Project.Bins.Where(b => BinHooks.Of(b, f.Project) is not null).ToList();
        Assert.True(mounted.Count > 0, string.Join(" ", f.Project.Bins.Select(b => Conflicts.Hooks(b, f.Project))));
        foreach (var bin in mounted)
        {
            var body = f.Module.Meshes.Build(bin, f.Project);
            MeshCheck.AssertPrintable(body, bin.Name);
            Assert.True(body.Vertices.Max(v => v.Y) > bin.Y + bin.Depth + bin.LipWidth + 2);
            Assert.Equal(kind == HookKind.PlateAbove, body.Vertices.Max(v => v.Z) > 100);
            Assert.Equal(kind == HookKind.PlateSides, body.Vertices.Max(v => v.X) > bin.X + bin.Width + 12);
        }
    }

    /// <summary>These hinges are within the bin, so nothing is in the way of the mounting.</summary>
    [Theory]
    [InlineData(HookKind.Keyholes)]
    [InlineData(HookKind.Magnets)]
    [InlineData(HookKind.PlateSides)]
    public void Hinged_lids_go_with_a_mounting(HookKind kind)
    {
        using var f = new Fixture();
        foreach (var bin in f.Project.Bins) bin.Height = 90;
        f.Session.Execute(new SetLid(new() { Hinge = HingeSide.Back }, AllBins: true));
        f.Session.Execute(new SetHooks(new() { Kind = kind, Count = 2 }, AllBins: true));
        var mounted = f.Project.Bins.Where(b => BinHooks.Of(b, f.Project) is not null && BinHinge.Of(b, f.Project) is not null).ToList();
        Assert.True(mounted.Count > 0, string.Join(" ", f.Project.Bins.Select(b => Conflicts.Hooks(b, f.Project))));
        foreach (var bin in mounted) AssertApart(f, bin, BinLids.Pins(bin, f.Project).Select(p => p.Placed).Append(f.Module.Meshes.Build(bin, f.Project)).Append(f.Module.Meshes.Lids.Build(bin, f.Project)!));
    }
}
