namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Moves a bin that is in the way to the closest position where it fits.</summary>
public static class BinSnapper
{
    const double Reach = 10;

    /// <summary>Moves the bounds of a bin that does not fit where it is. The cells of a merged bin do not move.</summary>
    /// <param name="extraReach">How far the bin may move beyond the usual small correction.</param>
    public static void MakeFit(OrganizerProject project, Bin bin, double extraReach = 0)
    {
        var obstacles = Footprints.ObstaclesFor(project, bin);
        bool Legal(double x, double y) => Footprints.IsInBounds(project, bin, x, y) && !Footprints.Conflicts(project, bin, x, y, obstacles);
        if (Legal(bin.X, bin.Y)) return;

        double reach = Reach + extraReach;
        var range = Footprints.RangeOf(project, bin);
        var (xs, ys) = Footprints.PositionsBeside(project, bin, obstacles);
        xs.UnionWith(new[] { range.MinX, range.MaxX, bin.X });
        ys.UnionWith(new[] { range.MinY, range.MaxY, bin.Y });
        if (Closest(bin, xs, ys, (x, y) => range.Contains(x, y, 1e-6) && Legal(x, y)) is { } spot && spot.Distance <= reach * reach) (bin.X, bin.Y) = (spot.X, spot.Y);
        else if (project.HasShapes && ContactFinder.Nearest(bin.X, bin.Y, reach, (x, y) => Footprints.IsFree(project, bin, x, y, obstacles)) is { } contact) (bin.X, bin.Y) = contact;
    }

    /// <summary>Moves a bin that breaks a rule to the closest exact position, if one is within <paramref name="reach"/>.</summary>
    public static bool Repair(OrganizerProject project, Bin bin, double reach)
    {
        const double tolerance = LayoutRules.ExactTolerance;
        var obstacles = Footprints.ObstaclesFor(project, bin);
        bool Legal(double x, double y) => Footprints.IsInBounds(project, bin, x, y, tolerance) && !Footprints.Conflicts(project, bin, x, y, obstacles, tolerance);
        if (Legal(bin.X, bin.Y)) return true;

        var range = Footprints.RangeOf(project, bin);
        var (xs, ys) = Footprints.PositionsBeside(project, bin, obstacles);
        xs.UnionWith(new[] { range.MinX, range.MaxX, bin.X });
        ys.UnionWith(new[] { range.MinY, range.MaxY, bin.Y });
        if (Closest(bin, xs, ys, (x, y) => range.Contains(x, y, tolerance) && Legal(x, y)) is not { } spot || spot.Distance > reach * reach) return false;
        bin.MoveTo(spot.X, spot.Y);
        return true;
    }

    /// <returns>The allowed position nearest to the bin, with the squared distance to it.</returns>
    static (double X, double Y, double Distance)? Closest(Bin bin, IEnumerable<double> xs, IReadOnlyCollection<double> ys, Func<double, double, bool> allowed)
    {
        (double X, double Y, double Distance)? best = null;
        foreach (double x in xs)
            foreach (double y in ys)
            {
                double distance = (x - bin.X) * (x - bin.X) + (y - bin.Y) * (y - bin.Y);
                if ((best is null || distance < best.Value.Distance) && allowed(x, y)) best = (x, y, distance);
            }
        return best;
    }
}
