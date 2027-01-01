namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Keeps partitions of merged bins in line with the walls they continue.</summary>
public static class PartitionAlignment
{
    /// <summary>
    /// A merged bin's dividers sit on the old gap between bins, so one that runs into the corner of a step lies slightly
    /// beside the wall that carries on from it. Moves such partitions sideways until both faces form one straight line.
    /// </summary>
    public static void AlignToWalls(OrganizerProject project)
    {
        foreach (var bin in project.Bins)
            if (bin.IsComposite)
                foreach (var part in bin.Partitions) AlignToWall(bin, part, project);
    }

    static void AlignToWall(Bin b, BinPartition part, OrganizerProject p)
    {
        const double touching = .8;
        double wall = b.WallThickness(p), thickness = part.EffectiveThickness(p);
        bool vertical = part.Orientation == PartitionOrientation.Vertical;
        double axisOrigin = (vertical ? b.X : b.Y) + wall, alongOrigin = (vertical ? b.Y : b.X) + wall;
        double axis = axisOrigin + part.Offset, start = alongOrigin + part.Start, end = start + part.Length;
        double radius = BinOutlines.CornerRadius(b, p);
        var spans = BinOutlines.PartitionSpans(b, p, part.Orientation, axis);
        bool startAtWall = spans.Any(s => Math.Abs(s.Start - start) < touching), endAtWall = spans.Any(s => Math.Abs(s.End - end) < touching);

        // The outline runs counter-clockwise, so the bin's interior is on the left of every edge.
        var outline = BinOutlines.CompositeOutline(b, p);
        double? best = null;
        for (int i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var c = outline[(i + 1) % outline.Count];
            if (Math.Abs(vertical ? c.X - a.X : c.Y - a.Y) > .01) continue;
            double from = vertical ? a.Y : a.X, to = vertical ? c.Y : c.X;
            double side = vertical ? -Math.Sign(to - from) : Math.Sign(to - from);
            double low = Math.Min(from, to), high = Math.Max(from, to);
            bool continuesEnd = endAtWall && Math.Abs(low - end) <= radius + wall && high > end + wall;
            bool continuesStart = startAtWall && Math.Abs(high - start) <= radius + wall && low < start - wall;
            if (!continuesEnd && !continuesStart) continue;
            double target = (vertical ? a.X : a.Y) + side * (wall - thickness / 2), shift = target - axis;
            // When resizing turns a step around, the wall to follow is on the other side of the gap.
            if (Math.Abs(shift) > (wall + thickness) / 2 + b.JoinGap(p) + .1) continue;
            if (best is null || Math.Abs(shift) < Math.Abs(best.Value)) best = shift;
        }
        if (best is not { } move || Math.Abs(move) < .001) return;

        var moved = BinOutlines.PartitionSpans(b, p, part.Orientation, axis + move);
        double newStart = startAtWall ? Nearest(moved.Select(s => s.Start), start) : start, newEnd = endAtWall ? Nearest(moved.Select(s => s.End), end) : end;
        if (newEnd - newStart < BinPartition.MinimumLength) return;
        foreach (var other in b.Partitions)
        {
            if (other.Orientation == part.Orientation) continue;
            double otherAxis = (vertical ? b.Y : b.X) + wall + other.Offset;
            if (otherAxis < start - touching || otherAxis > end + touching) continue;
            // Ends that stop at this partition follow it; ends that stop at a wall stay.
            double s0 = axisOrigin + other.Start, e0 = s0 + other.Length;
            var limits = BinOutlines.PartitionSpans(b, p, other.Orientation, otherAxis);
            if (Math.Abs(s0 - axis) <= thickness / 2 + touching && !limits.Any(s => Math.Abs(s.Start - s0) < .05)) s0 += move;
            if (Math.Abs(e0 - axis) <= thickness / 2 + touching && !limits.Any(s => Math.Abs(s.End - e0) < .05)) e0 += move;
            if (e0 - s0 >= BinPartition.MinimumLength) { other.Start = Math.Max(0, s0 - axisOrigin); other.Length = e0 - axisOrigin - other.Start; }
        }
        part.Offset += move;
        part.Start = Math.Max(0, newStart - alongOrigin);
        part.Length = newEnd - alongOrigin - part.Start;

        static double Nearest(IEnumerable<double> values, double to) => values.OrderBy(v => Math.Abs(v - to)).DefaultIfEmpty(to).First();
    }
}
