using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.MergeBins;

/// <summary>Carries partitions over into a merged bin, and turns the places where its cells meet into partitions.</summary>
public static class MergedPartitions
{
    const double Facing = .2, Tolerance = .25;

    /// <summary>Copies the partitions of the original bins to the same place in the merged one.</summary>
    public static List<BinPartition> Transfer(OrganizerProject project, IEnumerable<Bin> originals, Bin merged)
    {
        var result = new List<BinPartition>();
        foreach (var original in originals)
            foreach (var part in original.Partitions)
            {
                var across = LayoutAxis.CrossedBy(part.Orientation);
                double Shift(LayoutAxis axis) => axis.Start(original) + original.WallThickness(project) - (axis.Start(merged) + merged.WallThickness(project));
                var copy = part.Clone();
                copy.Offset += Shift(across);
                copy.Start += Shift(across.Other);
                copy.Name = BinPartition.NameAt(merged.Partitions.Count + result.Count);
                result.Add(copy);
            }
        return result;
    }

    /// <summary>Adds a partition wherever two cells of the merged bin face each other.</summary>
    public static int AddSeams(OrganizerProject project, Bin merged) =>
        AddSeams(project, merged, merged.Cells.Select(c => (IReadOnlyList<Bin>)new[] { c }).ToList(), merged.JoinGap(project));

    /// <summary>
    /// Adds partitions where one group of cells meets another, so that the inside of a bin that was merged before stays as it is.
    /// Each reaches only as far as the groups face each other: running on would divide the cells beyond.
    /// </summary>
    public static int AddSeams(OrganizerProject project, Bin merged, IReadOnlyList<IReadOnlyList<Bin>> groups, double gap)
    {
        var carriedOver = merged.Partitions.ToList();
        var seams = Seams(project, merged, groups, gap);
        merged.Partitions.AddRange(seams);
        double reach = project.Wall + gap;
        foreach (var seam in seams) PartitionJoins.Snap(project, merged, seam, reach, startResized: true, endResized: true);
        // What ended at a wall of its bin now ends at the partition in that wall's place.
        foreach (var part in carriedOver) PartitionJoins.Reconnect(project, merged, part, reach);
        merged.Partitions = PartitionJoins.Coalesce(merged.Partitions);
        return merged.Partitions.Count(seams.Contains);
    }

    static List<BinPartition> Seams(OrganizerProject project, Bin merged, IReadOnlyList<IReadOnlyList<Bin>> groups, double gap)
    {
        var result = new List<BinPartition>();
        double wall = merged.WallThickness(project);
        for (int i = 0; i < groups.Count; i++)
            for (int j = i + 1; j < groups.Count; j++)
                foreach (var axis in new[] { LayoutAxis.X, LayoutAxis.Y })
                    foreach (var (center, start, end, height) in SharedEdges(groups[i], groups[j], axis, gap))
                        result.Add(new()
                        {
                            Name = BinPartition.NameAt(merged.Partitions.Count + result.Count), Orientation = axis.Crossing, Offset = center - axis.Start(merged) - wall,
                            Start = start - axis.Other.Start(merged) - wall, Length = end - start,
                            Thickness = project.Wall, Height = Math.Max(2, height - project.Floor), UseDefaultThickness = true
                        });
        return result;
    }

    /// <summary>The lines along which two groups face each other. Pieces that continue each other are one line.</summary>
    static List<(double Center, double Start, double End, double Height)> SharedEdges(IReadOnlyList<Bin> group, IReadOnlyList<Bin> others, LayoutAxis axis, double gap)
    {
        var edges = new List<(double Center, double Start, double End, double Height)>();
        foreach (var a in group)
            foreach (var b in others)
            {
                if (axis.Other.Overlap(a, b) <= Facing) continue;
                bool Follows(Bin first, Bin second) => Math.Abs(axis.End(first) + gap - axis.Start(second)) < Tolerance;
                double? center = Follows(a, b) ? (axis.End(a) + axis.Start(b)) / 2 : Follows(b, a) ? (axis.End(b) + axis.Start(a)) / 2 : null;
                if (center is null) continue;
                double start = Math.Max(axis.Other.Start(a), axis.Other.Start(b));
                edges.Add((center.Value, start, start + axis.Other.Overlap(a, b), Math.Min(a.Height, b.Height)));
            }

        var result = new List<(double Center, double Start, double End, double Height)>();
        foreach (var edge in edges.OrderBy(e => e.Start))
        {
            int k = result.FindIndex(r => Math.Abs(r.Center - edge.Center) < Tolerance && edge.Start <= r.End + Tolerance);
            if (k < 0) result.Add(edge);
            else result[k] = (result[k].Center, result[k].Start, Math.Max(result[k].End, edge.End), Math.Min(result[k].Height, edge.Height));
        }
        return result;
    }

    /// <summary>Upgrades merged bins from files in which the cells still had their own partitions.</summary>
    public static void EnsureConverted(OrganizerProject project, Bin merged)
    {
        if (!merged.IsComposite || merged.CompositePartitionsConverted) return;
        merged.CompositeJoinGap = merged.JoinGap(project);
        merged.Partitions.AddRange(Transfer(project, merged.Cells, merged));
        AddSeams(project, merged);
        merged.CompositePartitionsConverted = true;
    }
}
