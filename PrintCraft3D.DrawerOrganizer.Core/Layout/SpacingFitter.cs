namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Resizes bins to keep changed gaps and clearances. Each method returns a new project, or null if the bins cannot fit.</summary>
public static class SpacingFitter
{
    const double BandTolerance = 1.5, WallTouch = .5;

    /// <summary>Fits the bins along the walls first, and whole rows and columns only if a wall bin would get too small.</summary>
    /// <param name="previous">The insets the layout was made for.</param>
    public static OrganizerProject? FitClearances(OrganizerProject project, WallInsets previous)
    {
        var fitted = project.Copy();
        return MoveWallEdges(fitted, DrawerArea.Of(fitted, previous)) && FitsDrawer(fitted) ? fitted : FitSpacing(project, previous);
    }

    /// <summary>
    /// Fits the bins to a drawer of another size. Those beside a wall that moved follow it, and the others keep their size.
    /// If that would make a bin less than half or more than twice as large, all bins share the change instead.
    /// </summary>
    /// <param name="previous">The same project before the drawer was resized.</param>
    /// <param name="isShared">True if all bins were resized.</param>
    public static OrganizerProject? FitSize(OrganizerProject project, OrganizerProject previous, out bool isShared)
    {
        // A layout with errors from before must not keep the drawer from being resized.
        bool wasValid = LayoutRules.IsValid(previous);
        bool Fits(OrganizerProject fitted)
        {
            if (fitted.Bins.SelectMany(b => b.Cells).Any(c => c.Width < project.MinimumBinSize - 1e-6 || c.Depth < project.MinimumBinSize - 1e-6)) return false;
            fitted.Normalize();
            return FitsDrawer(fitted) || !wasValid && !fitted.HasShapes;
        }
        var beside = project.Copy();
        bool isBeside = MoveWallEdges(beside, DrawerArea.Of(previous)) && Fits(beside);
        isShared = false;
        if (isBeside && IsModest(beside, previous)) return beside;
        var shared = project.Copy();
        Scale(shared, previous, LayoutAxis.X);
        Scale(shared, previous, LayoutAxis.Y);
        isShared = Fits(shared);
        return isShared ? shared : isBeside ? beside : null;
    }

    static bool IsModest(OrganizerProject project, OrganizerProject previous) =>
        project.Bins.Count == previous.Bins.Count && project.Bins.Zip(previous.Bins).SelectMany(p => p.First.Cells.Zip(p.Second.Cells)).All(p => IsNear(p.First.Width / p.Second.Width) && IsNear(p.First.Depth / p.Second.Depth));
    static bool IsNear(double ratio) => ratio is > .5 and < 2;

    /// <summary>Spreads all edges over the new size. Half a gap belongs to each bin beside it, so gaps and clearances stay exactly as they are.</summary>
    static void Scale(OrganizerProject project, OrganizerProject previous, LayoutAxis axis)
    {
        var (old, now) = (WallInsets.Of(previous), WallInsets.Of(project));
        double gap = project.LayoutGap, start = axis.LowInset(old) - gap / 2, from = axis.LowInset(now) - gap / 2;
        double length = axis.DrawerSize(previous) - axis.HighInset(old) + gap / 2 - start, size = axis.DrawerSize(project) - axis.HighInset(now) + gap / 2 - from;
        if (Math.Abs(size - length) < 1e-9 || length <= 0) return;
        double factor = size / length;
        foreach (var bin in project.Bins)
        {
            foreach (var cell in bin.Cells) Stretch(cell);
            if (bin.IsComposite) Stretch(bin);
        }

        void Stretch(Bin bin)
        {
            double low = axis.Start(bin), high = axis.End(bin), before = axis.Size(bin) - 2 * project.Wall;
            double newLow = from + (low - gap / 2 - start) * factor + gap / 2, newHigh = from + (high + gap / 2 - start) * factor - gap / 2;
            axis.SetStart(bin, newLow);
            axis.SetSize(bin, newHigh - newLow);
            if (before <= 0) return;
            double inside = (newHigh - newLow - 2 * project.Wall) / before;
            foreach (var part in bin.Partitions)
                if (part.Orientation == axis.Crossing) part.Offset *= inside;
                else (part.Start, part.Length) = (part.Start * inside, part.Length * inside);
        }
    }

    /// <summary>Spreads rows and columns over the drawer at the current gap.</summary>
    public static OrganizerProject? FitSpacing(OrganizerProject project, WallInsets? previous = null)
    {
        var fitted = project.Copy();
        return FitBands(fitted, LayoutAxis.X, previous) && FitBands(fitted, LayoutAxis.Y, previous) && FitsDrawer(fitted) ? fitted : null;
    }

    /// <summary>Trims bins at walls that are not straight, and checks the result.</summary>
    static bool FitsDrawer(OrganizerProject project) =>
        (!project.HasShapedDrawer && project.BlockedAreas.Count == 0 || DrawerFitter.Refit(project) is { Moved: 0, Removed: 0 }) && LayoutRules.IsValid(project);

    static bool FitBands(OrganizerProject project, LayoutAxis axis, WallInsets? previous) =>
        Bands(project, axis.Other).All(band => FitBand(project, band.OrderBy(axis.Start).ToList(), axis, previous));

    /// <summary>Groups the bins that share both edges on the given axis.</summary>
    static List<List<Bin>> Bands(OrganizerProject project, LayoutAxis axis)
    {
        var bands = new List<List<Bin>>();
        foreach (var bin in project.Bins.Where(b => !b.IsComposite).OrderBy(axis.Start).ThenBy(axis.Other.Start))
        {
            var band = bands.FirstOrDefault(g => Math.Abs(axis.Start(g[0]) - axis.Start(bin)) <= BandTolerance && Math.Abs(axis.Size(g[0]) - axis.Size(bin)) <= BandTolerance);
            if (band is null) bands.Add(new() { bin });
            else band.Add(bin);
        }
        return bands;
    }

    static bool FitBand(OrganizerProject project, List<Bin> band, LayoutAxis axis, WallInsets? previous)
    {
        var (oldLow, oldHigh) = BandWalls(DrawerArea.Of(project, previous ?? WallInsets.Of(project)));
        var (start, end) = BandWalls(DrawerArea.Of(project));
        double gap = project.LayoutGap, min = project.MinimumBinSize, usable = end - start - gap * (band.Count - 1);
        if (usable < min * band.Count) return false;

        double first = axis.Start(band[0]), last = axis.End(band[^1]), sum = band.Sum(axis.Size), total = sum + gap * (band.Count - 1);
        double tolerance = Math.Max(.5, gap * .25);
        bool touchesStart = Math.Abs(first - oldLow) <= tolerance || first <= start + tolerance;
        bool touchesEnd = Math.Abs(last - oldHigh) <= tolerance || last >= end - tolerance;
        if (touchesStart && touchesEnd)
        {
            double extra = usable - sum;
            if (extra < 0 && !Shrink(band, -extra, axis, min)) return false;
            if (extra >= 0) foreach (var bin in band) axis.SetSize(bin, axis.Size(bin) + extra / band.Count);
            Reflow(band, start, axis, gap);
            return true;
        }
        if (total > usable)
        {
            if (!Shrink(band, total - usable, axis, min)) return false;
            total = usable;
        }
        Reflow(band, touchesStart ? start : touchesEnd ? end - total : Math.Clamp(first, start, end - total), axis, gap);
        return true;

        (double Low, double High) BandWalls(DrawerArea area) => (band.Max(b => area.Walls(axis, b).Low), band.Min(b => area.Walls(axis, b).High));
    }

    /// <summary>Takes the amount from the bins in proportion to what each can give.</summary>
    static bool Shrink(List<Bin> band, double amount, LayoutAxis axis, double min)
    {
        double Spare(Bin b) => Math.Max(0, axis.Size(b) - min);
        double capacity = band.Sum(Spare);
        if (capacity + 1e-6 < amount) return false;
        foreach (var bin in band) axis.SetSize(bin, Math.Max(min, axis.Size(bin) - (capacity > 0 ? amount * Spare(bin) / capacity : 0)));
        return true;
    }

    static void Reflow(List<Bin> band, double start, LayoutAxis axis, double gap)
    {
        foreach (var bin in band)
        {
            axis.SetStart(bin, start);
            start += axis.Size(bin) + gap;
        }
    }

    /// <summary>Moves every edge that sits on, or beyond, a drawer wall clearance to the current clearance. Edges between bins stay put.</summary>
    /// <param name="before">The drawer that the layout was made for.</param>
    static bool MoveWallEdges(OrganizerProject project, DrawerArea before)
    {
        var after = DrawerArea.Of(project);
        foreach (var bin in project.Bins)
        {
            var area = bin.Area;
            foreach (var cell in bin.Cells)
            {
                var (left, right) = MoveEdges(cell, LayoutAxis.X);
                var (front, back) = MoveEdges(cell, LayoutAxis.Y);
                // Merged bins may contain thin cells between two others; only what got smaller can be too small.
                if ((left, right) != (0, 0) && cell.Width < project.MinimumBinSize || (front, back) != (0, 0) && cell.Depth < project.MinimumBinSize) return false;
                KeepPartitions(project, cell, left, right, front, back);
            }
            if (!bin.IsComposite) continue;
            bin.FitBoundsToCells();
            KeepPartitions(project, bin, bin.X - area.X, bin.Area.Right - area.Right, bin.Y - area.Y, bin.Area.Bottom - area.Bottom);
        }
        return true;

        (double Low, double High) MoveEdges(Bin cell, LayoutAxis axis)
        {
            double low = axis.Start(cell), high = axis.End(cell), newLow = low, newHigh = high;
            var (oldLow, oldHigh) = before.Walls(axis, cell);
            var (lowWall, highWall) = after.Walls(axis, cell);
            if (low <= oldLow + WallTouch || low < lowWall) newLow = lowWall;
            if (high >= oldHigh - WallTouch || high > highWall) newHigh = highWall;
            axis.SetStart(cell, newLow);
            axis.SetSize(cell, newHigh - newLow);
            return (newLow - low, newHigh - high);
        }
    }

    /// <summary>After the bin's edges moved by the given amounts, keeps partitions where they were and those that met a wall still meeting it.</summary>
    static void KeepPartitions(OrganizerProject project, Bin bin, double left, double right, double front, double back)
    {
        const double eps = .25;
        foreach (var part in bin.Partitions)
        {
            bool vertical = part.Orientation == PartitionOrientation.Vertical;
            double across = vertical ? left : front, low = vertical ? front : left, high = vertical ? back : right;
            double oldSpan = (vertical ? bin.Depth : bin.Width) - 2 * project.Wall - high + low;
            double start = part.Start, end = part.Start + part.Length;
            bool atStart = start <= eps, atEnd = end >= oldSpan - eps;
            part.Offset -= across;
            end = atEnd ? end - low + high : end - low;
            part.Start = Math.Max(0, atStart ? start : start - low);
            part.Length = end - part.Start;
        }
    }
}
