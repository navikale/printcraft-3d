using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>The positions that keep a whole bin inside the drawer.</summary>
public readonly record struct PositionRange(double MinX, double MaxX, double MinY, double MaxY)
{
    public bool IsEmpty => MinX > MaxX || MinY > MaxY;
    public bool Contains(double x, double y, double tolerance) => x >= MinX - tolerance && x <= MaxX + tolerance && y >= MinY - tolerance && y <= MaxY + tolerance;
}

/// <summary>An occupied part of the drawer: a rectangle, or the outline within it if there is one.</summary>
public readonly record struct Piece(Rect2 Area, Outline? Outline = null)
{
    public bool IsCloserThan(double gap, Piece other, double tolerance)
    {
        if (!Area.IsCloserThan(gap, other.Area, tolerance)) return false;
        if (Outline is null && other.Outline is null) return true;
        // Without a gap, outlines that touch must not count as overlapping.
        var own = Outline ?? Outlines.Rectangle(Area);
        if (gap <= tolerance) own = Outlines.Offset(own, tolerance - gap + 1e-4, check: false);
        return Outlines.AreCloserThan(own, other.Outline ?? Outlines.Rectangle(other.Area), gap - tolerance);
    }
}

/// <summary>Where a bin, including a merged one, could stand as a rigid shape.</summary>
public static class Footprints
{
    const double BoundsTolerance = .05;

    /// <summary>The space the bin would occupy at another position.</summary>
    public static List<Piece> At(OrganizerProject project, Bin bin, double x, double y)
    {
        double dx = x - bin.X, dy = y - bin.Y;
        if (bin.IsComposite) return bin.Cells.Select(c => new Piece(new Rect2(c.X + dx, c.Y + dy, c.Width, c.Depth))).ToList();
        return new() { new Piece(new(x, y, bin.Width, bin.Depth), bin.IsShaped ? BinOutlines.OuterOutline(bin, project, x, y) : null) };
    }

    public static List<Piece> Of(OrganizerProject project, Bin bin) => At(project, bin, bin.X, bin.Y);

    /// <summary>The space taken by every bin other than this one.</summary>
    public static List<Piece> ObstaclesFor(OrganizerProject project, Bin bin) => project.Bins.Where(o => o != bin).SelectMany(o => Of(project, o)).ToList();

    public static PositionRange RangeOf(OrganizerProject project, Bin bin)
    {
        var insets = WallInsets.Of(project);
        var cells = bin.Cells;
        return new(insets.Left - cells.Min(c => c.X - bin.X), project.DrawerWidth - insets.Right - cells.Max(c => c.X - bin.X + c.Width),
            insets.Front - cells.Min(c => c.Y - bin.Y), project.DrawerDepth - insets.Back - cells.Max(c => c.Y - bin.Y + c.Depth));
    }

    /// <summary>True if the bin is inside the drawer, clear of blocked areas, and wide enough to print there.</summary>
    public static bool IsInBounds(OrganizerProject project, Bin bin, double x, double y, double tolerance = BoundsTolerance)
    {
        var insets = WallInsets.Of(project);
        foreach (var cell in bin.Cells)
            if (!LayoutRules.IsInside(project, insets, new(cell.X + x - bin.X, cell.Y + y - bin.Y, cell.Width, cell.Depth), tolerance)) return false;
        if (!BinOutlines.IsPrintable(bin, project, x, y)) return false;
        if (project.HasShapedDrawer && !bin.FollowsDrawer && !Outlines.IsInside(BinOutlines.OuterOutline(bin, project, x, y), DrawerArea.Of(project).Usable, tolerance)) return false;
        return project.BlockedAreas.Count == 0 || !At(project, bin, x, y).Any(c => BlockedSpace.IsHit(project, c, tolerance));
    }

    public static bool Conflicts(OrganizerProject project, Bin bin, double x, double y, IEnumerable<Piece> obstacles, double tolerance = LayoutRules.SpacingTolerance)
    {
        double gap = project.LayoutGap;
        var cells = At(project, bin, x, y);
        return obstacles.Any(o => cells.Any(c => c.IsCloserThan(gap, o, tolerance)));
    }

    /// <summary>True if the bin keeps every distance exactly. For searching positions, which would otherwise use up the tolerance.</summary>
    public static bool IsFree(OrganizerProject project, Bin bin, double x, double y, IEnumerable<Piece> obstacles) =>
        !Conflicts(project, bin, x, y, obstacles, LayoutRules.ExactTolerance) && IsInBounds(project, bin, x, y, LayoutRules.ExactTolerance);

    /// <summary>The coordinates at which an edge of the bin is in line with the same edge of an obstacle.</summary>
    public static (HashSet<double> Xs, HashSet<double> Ys) PositionsInLine(Bin bin, IEnumerable<Piece> obstacles)
    {
        var (xs, ys) = (new HashSet<double>(), new HashSet<double>());
        foreach (var (area, _) in obstacles)
        {
            xs.UnionWith(new[] { area.X, area.Right - bin.Width });
            ys.UnionWith(new[] { area.Y, area.Bottom - bin.Depth });
        }
        return (xs, ys);
    }

    /// <summary>The coordinates at which a cell of the bin sits exactly one gap beside an obstacle, or at a blocked area or a corner of the drawer.</summary>
    public static (HashSet<double> Xs, HashSet<double> Ys) PositionsBeside(OrganizerProject project, Bin bin, IReadOnlyCollection<Piece> obstacles)
    {
        double gap = project.LayoutGap;
        var (xs, ys) = (new HashSet<double>(), new HashSet<double>());
        var areas = obstacles.Select(o => o.Area).Concat(BlockedSpace.AsObstacles(project)).ToList();
        var (wallXs, wallYs) = project.HasShapedDrawer ? DrawerArea.Of(project).CornerLines() : (new(), new());
        foreach (var cell in bin.Cells)
        {
            double ox = cell.X - bin.X, oy = cell.Y - bin.Y;
            foreach (var o in areas)
            {
                xs.Add(o.X + o.Width + gap - ox);
                xs.Add(o.X - cell.Width - gap - ox);
                ys.Add(o.Y + o.Height + gap - oy);
                ys.Add(o.Y - cell.Depth - gap - oy);
            }
            foreach (double x in wallXs) xs.UnionWith(new[] { x - ox, x - cell.Width - ox });
            foreach (double y in wallYs) ys.UnionWith(new[] { y - oy, y - cell.Depth - oy });
        }
        return (xs, ys);
    }
}
