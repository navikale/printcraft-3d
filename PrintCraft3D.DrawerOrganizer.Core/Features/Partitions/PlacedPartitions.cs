using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Partitions;

/// <summary>
/// Remembers where the partitions of a merged bin stand in the drawer while its outline changes. Any step in the outline can
/// cut through them, so the outline decides how far they reach, not the bin's width and depth.
/// </summary>
public sealed class PlacedPartitions
{
    const double Touching = .8;

    readonly record struct Place(BinPartition Part, double Axis, double Start, double End, bool StartAtWall, bool EndAtWall);

    readonly OrganizerProject project;
    readonly Bin bin;
    readonly List<Place> places;

    public PlacedPartitions(OrganizerProject project, Bin bin)
    {
        (this.project, this.bin) = (project, bin);
        places = bin.Partitions.Select(part =>
        {
            var (axisOrigin, origin) = Origins(part);
            double axis = axisOrigin + part.Offset, start = origin + part.Start, end = start + part.Length;
            var spans = BinOutlines.PartitionSpans(bin, project, part.Orientation, axis);
            return new Place(part, axis, start, end, spans.Any(s => Math.Abs(s.Start - start) <= Touching), spans.Any(s => Math.Abs(s.End - end) <= Touching));
        }).ToList();
    }

    /// <summary>
    /// Stands the partitions where they were. Ends at a wall follow it, a step in the way cuts them off or in two,
    /// and those that are left without room are dropped.
    /// </summary>
    public void PutBack()
    {
        var more = new List<BinPartition>();
        foreach (var place in places)
        {
            var spans = Reached(project, bin, place.Part, place.Axis, place.Start, place.End);
            if (spans.Count == 0)
            {
                bin.Partitions.Remove(place.Part);
                continue;
            }
            for (int i = 0; i < spans.Count; i++)
            {
                bool first = i == 0, last = i == spans.Count - 1;
                var part = first ? place.Part : place.Part.Clone();
                double start = first && !place.StartAtWall ? Math.Max(place.Start, spans[i].Start) : spans[i].Start;
                double end = last && !place.EndAtWall ? Math.Min(place.End, spans[i].End) : spans[i].End;
                var (axisOrigin, origin) = Origins(part);
                (part.Offset, part.Start, part.Length) = (place.Axis - axisOrigin, Math.Max(0, start - origin), end - start);
                if (!first)
                {
                    part.Name = BinPartition.NameAt(bin.Partitions.Count + more.Count);
                    part.StartDetachedFromJoin = false;
                    more.Add(part);
                }
            }
            if (spans.Count > 1)
            {
                more[^1].EndDetachedFromJoin = place.Part.EndDetachedFromJoin;
                foreach (var part in more.TakeLast(spans.Count - 1).SkipLast(1).Append(place.Part)) part.EndDetachedFromJoin = false;
            }
        }
        bin.Partitions.AddRange(more);
    }

    /// <summary>Cuts off what stands outside of merged bins, such as in files saved before partitions were cut at steps.</summary>
    public static void Trim(OrganizerProject project)
    {
        foreach (var bin in project.Bins.Where(b => b.IsComposite && !b.IsShaped))
        {
            var partitions = new PlacedPartitions(project, bin);
            if (partitions.places.Any(p => Reached(project, bin, p.Part, p.Axis, p.Start, p.End) is var spans &&
                (spans.Count > 1 || spans.Count == 1 && (p.Start < spans[0].Start - Touching || p.End > spans[0].End + Touching)))) partitions.PutBack();
        }
    }

    /// <summary>The free stretches that a partition takes up a part of.</summary>
    static List<(double Start, double End)> Reached(OrganizerProject project, Bin bin, BinPartition part, double axis, double start, double end) =>
        BinOutlines.PartitionSpans(bin, project, part.Orientation, axis).Where(s => Math.Min(end, s.End) - Math.Max(start, s.Start) >= BinPartition.MinimumLength).ToList();

    (double Across, double Along) Origins(BinPartition part)
    {
        var across = LayoutAxis.CrossedBy(part.Orientation);
        double wall = bin.WallThickness(project);
        return (across.Start(bin) + wall, across.Other.Start(bin) + wall);
    }
}
