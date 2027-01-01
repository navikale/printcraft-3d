using PrintCraft3D.DrawerOrganizer.Domain;
using PrintCraft3D.DrawerOrganizer.Features.BlockedAreas;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.Drawer;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Features.Spacing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Tests;

/// <summary>Bins follow the walls when the drawer is resized.</summary>
public sealed class DrawerSizeTests
{
    static Fixture Grid(double clearance = 1)
    {
        var f = new Fixture();
        f.Session.Execute(new ResizeDrawer(300, 200));
        f.Session.Execute(new ApplyGrid(2, 3, 2));
        f.Session.Execute(new SetClearance(BinEdge.Left, clearance, true));
        f.AssertValid();
        return f;
    }

    static void AssertFills(Fixture f, double clearance)
    {
        f.AssertValid();
        var p = f.Project;
        Assert.Equal(clearance, p.Bins.Min(b => b.X), 6);
        Assert.Equal(clearance, p.Bins.Min(b => b.Y), 6);
        Assert.Equal(p.DrawerWidth - clearance, p.Bins.Max(b => b.Area.Right), 6);
        Assert.Equal(p.DrawerDepth - clearance, p.Bins.Max(b => b.Area.Bottom), 6);
    }

    [Theory, InlineData(330, 180), InlineData(280, 230)]
    public void Bins_beside_the_walls_follow_them(double width, double depth)
    {
        using var f = Grid();
        var before = f.Project.Bins.Select(b => b.Area).ToList();
        f.Session.Execute(new ResizeDrawer(width, depth));
        AssertFills(f, 1);
        // Only the last column and the last row have changed.
        for (int i = 0; i < before.Count; i++)
        {
            var now = f.Project.Bins[i].Area;
            Assert.Equal((before[i].X, before[i].Y), (now.X, now.Y));
            Assert.Equal(before[i].Right > 298 ? width - 1 : before[i].Right, now.Right, 6);
            Assert.Equal(before[i].Bottom > 198 ? depth - 1 : before[i].Bottom, now.Bottom, 6);
        }
        f.Session.Undo();
        Assert.Equal(before, f.Project.Bins.Select(b => b.Area));
    }

    [Theory, InlineData(120, 90), InlineData(900, 700)]
    public void All_bins_share_a_large_change(double width, double depth)
    {
        using var f = Grid();
        // An uneven layout, with a bin over two columns.
        f.Project.Bins[0].Width = f.Project.Bins[1].Area.Right - f.Project.Bins[0].X;
        f.Project.Bins.RemoveAt(1);
        var before = f.Project.Bins.ToDictionary(b => b.Name, b => b.Width);
        f.Session.Execute(new ResizeDrawer(width, depth));
        AssertFills(f, 1);
        var row = f.Project.Bins.Where(b => b.Y > depth / 3).OrderBy(b => b.X).ToList();
        Assert.Equal(3, row.Count);
        // A bin and the gap beside it are in the same proportion as before.
        double Share(Bin b) => (b.Width + f.Project.Gap) / (before[b.Name] + f.Project.Gap);
        Assert.All(row, b => Assert.Equal(Share(row[0]), Share(b), 6));
        for (int i = 1; i < row.Count; i++) Assert.Equal(f.Project.Gap, row[i].X - row[i - 1].Area.Right, 6);
        Assert.Equal(row[1].Area.Right, f.Project.Bins[0].Area.Right, 6);
    }

    [Fact]
    public void Partitions_and_free_bins_stay_and_impossible_sizes_are_refused()
    {
        using var f = Grid();
        var last = f.Project.Bins[2];
        last.Partitions.Add(new() { Offset = 30, Start = 0, Length = last.Depth - 2 * f.Project.Wall });
        f.Session.Execute(new ResizeDrawer(320));
        Assert.Equal(30, f.Project.Bins[2].Partitions[0].Offset, 6);
        f.AssertValid();
        f.Session.Execute(new ResizeDrawer(25, 25));
        f.AssertValid();
        f.Session.Execute(new ResizeDrawer(300, 200));
        f.Session.Execute(new ApplyGrid(2, 12, 2));
        f.Session.Execute(new ResizeDrawer(50));
        Assert.Equal((300.0, 24), (f.Project.DrawerWidth, f.Project.Bins.Count));
        f.AssertValid();
        var free = Grid();
        free.Project.Bins.RemoveRange(1, 5);
        var alone = free.Project.Bins[0].Area;
        free.Session.Execute(new ResizeDrawer(250, 210));
        Assert.Equal(alone, free.Project.Bins[0].Area);
        free.Dispose();
    }

    [Theory, InlineData(330, 220), InlineData(270, 185)]
    public void Bins_follow_the_walls_of_shaped_drawers_too(double width, double depth)
    {
        using var f = Grid();
        f.Session.Execute(new SetDrawerShape(ShapeKind.Corners));
        f.Session.Execute(new ResizeDrawer(width, depth));
        AssertFills(f, 1);
        using var g = Grid();
        g.Session.Execute(new AddBlockedArea(BlockedKind.Circle));
        int count = g.Project.Bins.Count;
        g.Session.Execute(new ResizeDrawer(width, depth));
        g.AssertValid();
        Assert.Equal(count, g.Project.Bins.Count);
        Assert.Equal(width - 1, g.Project.Bins.Max(b => b.Area.Right), 6);
    }
}
