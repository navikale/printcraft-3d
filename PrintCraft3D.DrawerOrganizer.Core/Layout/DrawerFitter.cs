using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Fits bins to drawers that are not rectangular or have blocked areas.</summary>
public static class DrawerFitter
{
    /// <summary>Pieces of a grid cell smaller than this share are left out.</summary>
    const double SmallestShare = .1, MoveReach = 60;

    /// <summary>The bins for one cell of a grid: the whole cell if it fits, or else what is left of it.</summary>
    /// <param name="trim">Cut the cell where it does not fit, instead of leaving it out.</param>
    public static List<Bin> Fill(OrganizerProject project, Rect2 cell, bool trim)
    {
        var result = new List<Bin>();
        var free = AvoidBlocked(project, cell);
        double smallest = cell.Width * cell.Height * SmallestShare;
        if (Math.Min(free.Width, free.Height) < project.MinimumBinSize || free.Width * free.Height < smallest || !trim && free != cell) return result;
        var whole = project.NewBin(free.X, free.Y, free.Width, free.Height);
        if (Footprints.IsInBounds(project, whole, whole.X, whole.Y)) result.Add(whole);
        else if (trim)
            foreach (var piece in DrawerArea.Of(project).Pieces(free).Where(o => Polygons.Area(o) >= smallest))
            {
                var bounds = Polygons.Bounds(piece);
                if (Math.Min(bounds.Width, bounds.Height) < project.MinimumBinSize) continue;
                var bin = project.NewBin(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                bin.Shape = ShapeFor(piece, bounds);
                if (Footprints.IsInBounds(project, bin, bin.X, bin.Y)) result.Add(bin);
            }
        return result;
    }

    /// <summary>The shape for a bin that was cut to the drawer: none if what is left is still a rectangle.</summary>
    public static FootprintShape? ShapeFor(Outline piece, Rect2 bounds) =>
        bounds.Width * bounds.Height - Polygons.Area(piece) < .5 ? null : new() { Kind = ShapeKind.Drawer };

    /// <summary>Makes bins that follow the drawer plain again where nothing of them is cut off, so they get ordinary walls and lips.</summary>
    public static void Unshape(OrganizerProject project)
    {
        foreach (var bin in project.Bins.Where(b => b.FollowsDrawer))
        {
            var outline = DrawerArea.Of(project).Trim(bin.Area);
            if (outline.Count < 3 || ShapeFor(outline, bin.Area) is not null) continue;
            var shape = bin.Shape;
            bin.Shape = null;
            // A plain bin keeps its distances from its rectangle, which reaches further than the rounded outline.
            if (Footprints.Conflicts(project, bin, bin.X, bin.Y, Footprints.ObstaclesFor(project, bin))) bin.Shape = shape;
        }
    }

    /// <summary>Cuts a rectangle to its largest part beside the blocked areas.</summary>
    static Rect2 AvoidBlocked(OrganizerProject project, Rect2 area)
    {
        double gap = project.LayoutGap;
        foreach (var o in BlockedSpace.AsObstacles(project))
        {
            if (!area.IsCloserThan(gap, o, .001)) continue;
            double left = o.X - gap, right = o.Right + gap, front = o.Y - gap, back = o.Bottom + gap;
            area = new[]
            {
                area with { Width = Math.Max(0, left - area.X) }, new Rect2(right, area.Y, Math.Max(0, area.Right - right), area.Height),
                area with { Height = Math.Max(0, front - area.Y) }, new Rect2(area.X, back, area.Width, Math.Max(0, area.Bottom - back))
            }.MaxBy(r => r.Width * r.Height);
        }
        return area;
    }

    /// <summary>What happened to the bins that no longer fit.</summary>
    public sealed record Result(int Trimmed, int Moved, int Removed)
    {
        public override string ToString()
        {
            var parts = new[] { (Trimmed, "trimmed"), (Moved, "moved"), (Removed, "removed") }.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}").ToList();
            return parts.Count == 0 ? "All bins still fit." : $"Bins that no longer fit: {string.Join(", ", parts)}.";
        }
    }

    /// <summary>Trims, moves or, if nothing else helps, removes bins that are outside the drawer or on a blocked area.</summary>
    /// <param name="previous">The outlines before the drawer changed, if it did.</param>
    public static Result Refit(OrganizerProject project, IReadOnlyDictionary<Bin, Outline>? previous = null)
    {
        if (previous is not null)
            foreach (var bin in project.Bins.Where(b => b.FollowsDrawer))
            {
                // Where a wall disappeared, a bin must not grow into another one.
                if (!Footprints.Conflicts(project, bin, bin.X, bin.Y, Footprints.ObstaclesFor(project, bin)) || previous[bin].Count < 3) continue;
                var bounds = Polygons.Bounds(previous[bin]);
                bin.Shape = FootprintShape.FromPoints(previous[bin], bounds);
                SetBounds(bin, bounds);
            }
        int trimmed = 0, moved = 0, removed = 0;
        foreach (var bin in project.Bins.ToList())
        {
            if (Footprints.IsInBounds(project, bin, bin.X, bin.Y)) continue;
            if ((!bin.HasOutline || bin.FollowsDrawer) && Fill(project, bin.Area, trim: true).FirstOrDefault() is { } part)
            {
                SetBounds(bin, part.Area);
                // A bin that followed the walls still does, with corners that other bins may rely on being round.
                if (!bin.FollowsDrawer) bin.Shape = part.Shape;
                trimmed++;
                continue;
            }
            var others = Footprints.ObstaclesFor(project, bin);
            if (ContactFinder.Nearest(bin.X, bin.Y, MoveReach, (x, y) => Footprints.IsFree(project, bin, x, y, others)) is { } spot)
            {
                bin.MoveTo(spot.X, spot.Y);
                moved++;
                continue;
            }
            project.Bins.Remove(bin);
            removed++;
        }
        if (removed > 0) project.RenumberBins();
        return new(trimmed, moved, removed);
    }

    /// <summary>Makes the width and depth of bins that follow the drawer those of the part that is really there.</summary>
    public static void Tighten(OrganizerProject project)
    {
        foreach (var bin in project.Bins.Where(b => b.FollowsDrawer))
        {
            var outline = BinOutlines.Sharp(bin, project);
            if (outline.Count < 3) continue;
            var (now, bounds) = (bin.Area, Polygons.Bounds(outline));
            if (new[] { now.X - bounds.X, now.Y - bounds.Y, now.Right - bounds.Right, now.Bottom - bounds.Bottom }.Any(d => Math.Abs(d) > .01)) SetBounds(bin, bounds);
        }
    }

    /// <summary>Changes the bounds of a bin. Its partitions stay where they are in the drawer.</summary>
    public static void SetBounds(Bin bin, Rect2 bounds)
    {
        foreach (var part in bin.Partitions)
        {
            bool vertical = part.Orientation == PartitionOrientation.Vertical;
            part.Offset -= vertical ? bounds.X - bin.X : bounds.Y - bin.Y;
            part.Start -= vertical ? bounds.Y - bin.Y : bounds.X - bin.X;
        }
        (bin.X, bin.Y, bin.Width, bin.Depth) = (bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    /// <summary>True if the bin is inside the drawer and keeps the gap to all others.</summary>
    public static bool Fits(OrganizerProject project, Bin bin) =>
        Footprints.IsInBounds(project, bin, bin.X, bin.Y) && !Footprints.Conflicts(project, bin, bin.X, bin.Y, Footprints.ObstaclesFor(project, bin));
}
