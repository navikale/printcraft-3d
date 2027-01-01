namespace PrintCraft3D.Geometry;

/// <summary>What a loose block goes into, such as a box or a bin.</summary>
/// <param name="Name">What the user knows it as.</param>
/// <param name="Size">Its width and depth, as the user enters them.</param>
/// <param name="Room">The outline that a block would have if the container had a size. Null if it cannot have that size.</param>
/// <param name="Apply">Sets the block, and the size of the container unless it is null, as one step.</param>
/// <param name="Remark">What else changes along with the size.</param>
public sealed record InsertContainer(string Name, Func<(double Width, double Depth)> Size, Func<double, double, Outline?> Room, Action<InsertDesign, (double Width, double Depth)?> Apply, string Remark = "");

/// <summary>Finds ways to go on when a section has no room in its block.</summary>
public static class InsertFit
{
    /// <summary>True if a section has room for all of its cells, and takes none from others.</summary>
    /// <param name="lacking">How many sections had no room before.</param>
    public static bool Fits(InsertDesign design, int section, Outline? room, int lacking)
    {
        if (room is not { Count: >= 3 }) return false;
        var missing = InsertBlock.Lacking(design, room);
        return !missing.Contains(section) && missing.Count <= lacking;
    }

    /// <summary>The size of a container that has room, with as little added as possible. Null if there is none.</summary>
    public static (double Width, double Depth)? Enlarged(InsertDesign design, int section, InsertContainer container, (double Width, double Depth) size, int lacking)
    {
        const double most = 200, step = 5;
        if (container.Room(size.Width, size.Depth) is not { Count: >= 3 } now) return null;
        var (has, least) = (Polygons.Bounds(now), InsertBlock.Least(design));
        double width = Math.Ceiling(size.Width + Math.Max(0, least.Width - has.Width) - 1e-6), depth = Math.Ceiling(size.Depth + Math.Max(0, least.Height - has.Height) - 1e-6);
        // What is not changed keeps its size to the fraction.
        (width, depth) = (least.Width > has.Width ? width : size.Width, least.Height > has.Height ? depth : size.Depth);
        (double Width, double Depth)? best = null;
        foreach (var (across, along) in new[] { (1, 0), (0, 1), (1, 1) })
        {
            bool Holds(double by) => Fits(design, section, container.Room(width + across * by, depth + along * by), lacking);
            double found = 0;
            while (found <= most && !Holds(found)) found += step;
            if (found > most) continue;
            while (found >= 1 && Holds(found - 1)) found--;
            var way = (Width: width + across * found, Depth: depth + along * found);
            if (best is not { } b || way.Width * way.Depth < b.Width * b.Depth - 1e-6) best = way;
        }
        return best;
    }

    /// <summary>The design with a traced section cut off where the block ends or other cells begin. Null if too little would be left.</summary>
    /// <param name="Left">The part of the opening that stays, from 0 to 1.</param>
    public static (InsertDesign Design, double Left)? Trimmed(InsertDesign design, int section, Outline? room, int lacking)
    {
        var s = design.Sections[section];
        if (room is not { Count: >= 3 } || s.Shape is not { } inset || s.Count != 1) return null;
        // Its walls are along the block, so it is turned for good.
        if (s.Turn != 0) inset = inset.Turned(s.Turn);
        var (shape, free) = (InsetShape.Of(inset), InsertBlock.Free(design, room, section));
        if (free.Width < 5 || free.Height < 5 || shape.Area < 1) return null;
        var middle = design.Sections.Count == 1 ? shape.Placing ?? shape.Middle : shape.Middle;
        var within = Outlines.Offset(room, 1 + inset.Bevel + .1);
        if (within.Count < 3) return null;
        var bounds = Polygons.Bounds(room);
        within = Outlines.Translate(within, middle.X - bounds.X - bounds.Width / 2, middle.Y - bounds.Y - bounds.Height / 2);
        foreach (double less in new[] { 0, 1, 2.5, 5, 9 })
        {
            var window = new Rect2(middle.X - free.Width / 2, middle.Y - free.Height / 2, free.Width, free.Height).Inflate(-inset.Bevel - .1 - less);
            if (window.Width < 3 || window.Height < 3 || Outlines.Clip(within, window).FirstOrDefault() is not { Count: >= 3 } usable) return null;
            var cut = inset with
            {
                Pockets = inset.Pockets.Select(p => p.Within(usable)).ToArray(),
                Block = design.Sections.Count == 1 ? new Rect2(middle.X - bounds.Width / 2, middle.Y - bounds.Height / 2, bounds.Width, bounds.Height) : null
            };
            // Pockets of which nothing is left would only be in the way.
            cut = cut with { Pockets = cut.Pockets.Where(p => InsetShape.Of(new() { Bevel = 0, Pockets = new[] { p } }).Area > 10).ToArray() };
            if (cut.Pockets.Count == 0) return null;
            double left = InsetShape.Of(cut).Area / shape.Area;
            if (left < .08) return null;
            var changed = InsertDesign.Limited(design with { Sections = design.Sections.Select((o, i) => i == section ? s with { Shape = cut, Turn = 0 } : o).ToArray() });
            if (Fits(changed, section, room, lacking)) return (changed, Math.Min(1, left));
        }
        return null;
    }
}
