using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.MergeBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.SplitBins;

/// <summary>Divides the selected bin into two equal bins, side by side for vertical and front to back for horizontal.</summary>
public sealed record SplitBin(PartitionOrientation Orientation) : ICommand;

public sealed class SplitBinFeature : IFeature<OrganizerDocument>, ICommandHandler<SplitBin, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(SplitBin command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } selected) return CommandResult.Done;
        var project = document.Project;
        var axis = LayoutAxis.CrossedBy(command.Orientation);
        var source = selected.Clone();
        MergedPartitions.EnsureConverted(project, source);
        double size = (axis.Size(source) - project.LayoutGap) / 2;
        if (size < project.MinimumBinSize) return CommandResult.Rejected("This bin is too small to split into two bins with the current wall thickness and gap.");

        var first = Cut(project, source, axis, axis.Start(source), size);
        var second = Cut(project, source, axis, axis.Start(source) + size + project.LayoutGap, size);
        if (first is null || second is null) return CommandResult.Rejected("One half of this shape would fall apart. Split it in the other direction.");
        if (source.IsComposite && !(first.IsComposite && second.IsComposite)) return CommandResult.Rejected("The merged bin cannot be divided evenly at its center.");

        var bins = project.Bins.ToList();
        int index = bins.IndexOf(selected);
        var name = selected.Name;
        project.Bins.RemoveAt(index);
        project.Bins.InsertRange(index, new[] { first, second });
        if (!LayoutRules.IsValid(project))
        {
            project.Bins = bins;
            return CommandResult.Rejected("The split would violate a drawer clearance or bin gap, so the original bin was kept.");
        }
        project.RenumberBins();
        document.SelectOnly(index);
        document.SelectedPartitionIndex = -1;
        return CommandResult.Applied($"Split {name} into two independent {(axis == LayoutAxis.X ? "left/right" : "front/back")} bins.");
    }

    /// <summary>The part of a bin between two lines, with its share of the cells and partitions.</summary>
    /// <returns>Null if that part of a shaped bin is not in one piece.</returns>
    static Bin? Cut(OrganizerProject project, Bin source, LayoutAxis axis, double start, double size)
    {
        var part = source.Clone();
        axis.SetStart(part, start);
        axis.SetSize(part, size);
        if (source.IsShaped)
        {
            var pieces = Outlines.Clip(BinOutlines.Sharp(source, project), part.Area);
            if (pieces.Count != 1) return null;
            var bounds = Polygons.Bounds(pieces[0]);
            (part.X, part.Y, part.Width, part.Depth) = (bounds.X, bounds.Y, bounds.Width, bounds.Height);
            if (!source.FollowsDrawer) part.Shape = FootprintShape.FromPoints(pieces[0], bounds);
        }
        part.Partitions = ClipPartitions(project, source, part);
        if (!source.IsComposite) return part;
        part.CompositeBins = source.Cells.Select(c => ClipCell(c, part)).OfType<Bin>().ToList();
        part.CompositeJoinGap = source.JoinGap(project);
        part.CompositePartitionsConverted = true;
        return part;
    }

    static Bin? ClipCell(Bin cell, Bin area)
    {
        if (LayoutAxis.X.Overlap(cell, area) < .05 || LayoutAxis.Y.Overlap(cell, area) < .05) return null;
        var clipped = cell.Clone();
        clipped.Partitions.Clear();
        clipped.CompositeBins = null;
        foreach (var axis in new[] { LayoutAxis.X, LayoutAxis.Y })
        {
            axis.SetStart(clipped, Math.Max(axis.Start(cell), axis.Start(area)));
            axis.SetSize(clipped, axis.Overlap(cell, area));
        }
        return clipped;
    }

    static List<BinPartition> ClipPartitions(OrganizerProject project, Bin source, Bin area)
    {
        double sourceWall = source.WallThickness(project), wall = area.WallThickness(project);
        var result = new List<BinPartition>();
        foreach (var part in source.Partitions)
        {
            var across = LayoutAxis.CrossedBy(part.Orientation);
            var along = across.Other;
            double position = across.Start(source) + sourceWall + part.Offset, low = across.Start(area) + wall, high = across.End(area) - wall;
            if (position < low - part.Thickness / 2 || position > high + part.Thickness / 2) continue;
            double from = along.Start(source) + sourceWall + part.Start, to = from + part.Length;
            double start = Math.Max(from, along.Start(area) + wall), end = Math.Min(to, along.End(area) - wall);
            if (end - start < BinPartition.MinimumLength) continue;
            var clipped = part.Clone();
            clipped.Name = BinPartition.NameAt(result.Count);
            clipped.Offset = position - low;
            clipped.Start = start - along.Start(area) - wall;
            clipped.Length = end - start;
            // An end that was cut off meets the new wall, so only an end that was kept can stay detached.
            clipped.StartDetachedFromJoin = start <= from + .01 && part.StartDetachedFromJoin;
            clipped.EndDetachedFromJoin = end >= to - .01 && part.EndDetachedFromJoin;
            clipped.JoinStateInitialized = true;
            result.Add(clipped);
        }
        return result;
    }
}
