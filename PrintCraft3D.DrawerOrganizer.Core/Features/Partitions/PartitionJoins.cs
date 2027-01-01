using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Partitions;

/// <summary>Connects partition ends to walls and to other partitions.</summary>
public static class PartitionJoins
{
    const double MinimumLength = BinPartition.MinimumLength;

    /// <summary>Extends a partition from wall to wall, except at ends that were detached on purpose.</summary>
    public static void Fill(OrganizerProject project, Bin bin, BinPartition part)
    {
        if (Locate(project, bin, part) is not { } place) return;
        double start = part.StartDetachedFromJoin ? Math.Clamp(place.Start, place.Span.Start, place.Span.End) : place.Span.Start;
        double end = part.EndDetachedFromJoin ? Math.Clamp(place.End, place.Span.Start, place.Span.End) : place.Span.End;
        Store(part, place.Origin, start, end);
        part.JoinStateInitialized = true;
    }

    /// <summary>Joins ends that are within the tolerance of a wall or crossing partition.</summary>
    /// <param name="startResized">The user changed the start, so it counts as detached unless it joins something.</param>
    /// <param name="endResized">The user changed the end, so it counts as detached unless it joins something.</param>
    public static void Snap(OrganizerProject project, Bin bin, BinPartition part, double tolerance, bool startResized = false, bool endResized = false)
    {
        if (Locate(project, bin, part) is not { } place) return;
        double start = Math.Clamp(place.Start, place.Span.Start, place.Span.End), end = Math.Clamp(place.End, place.Span.Start, place.Span.End);
        var targets = Targets(project, bin, part, place, tolerance);
        double startTarget = targets.MinBy(t => Math.Abs(start - t)), endTarget = targets.MinBy(t => Math.Abs(end - t));
        bool startJoins = Math.Abs(start - startTarget) <= tolerance, endJoins = Math.Abs(end - endTarget) <= tolerance;
        if (startJoins) start = startTarget;
        if (endJoins) end = endTarget;
        if (startResized) part.StartDetachedFromJoin = !startJoins;
        if (endResized) part.EndDetachedFromJoin = !endJoins;
        Store(part, place.Origin, start, end);
        if (startResized || endResized) part.JoinStateInitialized = true;
    }

    /// <summary>Joins ends like <see cref="Snap"/>, except those that were detached on purpose.</summary>
    public static void Reconnect(OrganizerProject project, Bin bin, BinPartition part, double tolerance)
    {
        double start = part.Start, end = start + part.Length;
        Snap(project, bin, part, tolerance);
        double newStart = part.StartDetachedFromJoin ? start : part.Start, newEnd = part.EndDetachedFromJoin ? end : part.Start + part.Length;
        (part.Start, part.Length) = (newStart, newEnd - newStart);
    }

    /// <summary>Fits the partitions of shaped bins to walls that moved or changed.</summary>
    public static void RefitShaped(OrganizerProject project)
    {
        foreach (var bin in project.Bins.Where(b => b.IsShaped)) Refit(project, bin);
    }

    /// <summary>Runs partitions to the walls again, except for ends that were detached or that meet another partition. Drops those without room.</summary>
    public static void Refit(OrganizerProject project, Bin bin)
    {
        const double touching = .8;
        foreach (var part in bin.Partitions.ToList())
        {
            if (Locate(project, bin, part) is not { } place || place.Span.End - place.Span.Start < MinimumLength)
            {
                bin.Partitions.Remove(part);
                continue;
            }
            // The first two targets are the walls.
            bool MeetsPartition(double end) => Targets(project, bin, part, place, touching).Skip(2).Any(t => Math.Abs(t - end) <= part.EffectiveThickness(project) / 2 + touching);
            double Fit(double end, bool detached, double wall) => detached || MeetsPartition(end) ? Math.Clamp(end, place.Span.Start, place.Span.End) : wall;
            Store(part, place.Origin, Fit(place.Start, part.StartDetachedFromJoin, place.Span.Start), Fit(place.End, part.EndDetachedFromJoin, place.Span.End));
        }
    }

    /// <summary>Joins partitions that continue each other into one.</summary>
    public static List<BinPartition> Coalesce(IEnumerable<BinPartition> partitions)
    {
        const double eps = .2;
        var result = new List<BinPartition>();
        foreach (var part in partitions.OrderBy(p => p.Orientation).ThenBy(p => p.Offset).ThenBy(p => p.Start))
        {
            bool continues = result.LastOrDefault() is { } last && last.Orientation == part.Orientation && last.UseDefaultThickness == part.UseDefaultThickness &&
                Math.Abs(last.Offset - part.Offset) < eps && Math.Abs(last.Thickness - part.Thickness) < eps && Math.Abs(last.Height - part.Height) < eps &&
                part.Start <= last.Start + last.Length + eps && !last.EndDetachedFromJoin && !part.StartDetachedFromJoin;
            if (!continues)
            {
                result.Add(part);
                continue;
            }
            var prior = result[^1];
            double oldEnd = prior.Start + prior.Length, end = part.Start + part.Length;
            prior.Length = Math.Max(oldEnd, end) - prior.Start;
            if (end > oldEnd) prior.EndDetachedFromJoin = part.EndDetachedFromJoin;
        }
        return result;
    }

    /// <summary>A partition's position in drawer coordinates, and the free stretch it stands in.</summary>
    readonly record struct Place(double Axis, double Origin, double Start, double End, (double Start, double End) Span);

    static Place? Locate(OrganizerProject project, Bin bin, BinPartition part)
    {
        var across = LayoutAxis.CrossedBy(part.Orientation);
        double wall = bin.WallThickness(project), axis = across.Start(bin) + wall + part.Offset, origin = across.Other.Start(bin) + wall;
        var spans = BinOutlines.PartitionSpans(bin, project, part.Orientation, axis);
        if (spans.Count == 0) return null;
        double start = origin + part.Start, end = start + part.Length, middle = (start + end) / 2;
        return new(axis, origin, start, end, spans.MinBy(s => middle < s.Start ? s.Start - middle : middle > s.End ? middle - s.End : 0));
    }

    static List<double> Targets(OrganizerProject project, Bin bin, BinPartition part, Place place, double tolerance)
    {
        var across = LayoutAxis.CrossedBy(part.Orientation);
        double wall = bin.WallThickness(project);
        var targets = new List<double> { place.Span.Start, place.Span.End };
        foreach (var other in bin.Partitions.Where(o => o.Orientation != part.Orientation))
        {
            double reach = other.EffectiveThickness(project) / 2 + tolerance, from = across.Start(bin) + wall + other.Start;
            if (place.Axis >= from - reach && place.Axis <= from + other.Length + reach) targets.Add(place.Origin + other.Offset);
        }
        return targets;
    }

    static void Store(BinPartition part, double origin, double start, double end)
    {
        if (end - start < MinimumLength) return;
        part.Start = Math.Max(0, start - origin);
        part.Length = end - start;
    }
}
