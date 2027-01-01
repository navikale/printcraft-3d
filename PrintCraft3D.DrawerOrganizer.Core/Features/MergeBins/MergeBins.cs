using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;
using PrintCraft3D.Interaction;

namespace PrintCraft3D.DrawerOrganizer.Features.MergeBins;

/// <summary>Joins the selected bins into one.</summary>
public sealed record MergeSelectedBins : ICommand;

public sealed class MergeBinsFeature : IFeature<OrganizerDocument>, ICommandHandler<MergeSelectedBins, OrganizerDocument>
{
    const double Tolerance = .2;
    const string Title = "Merge selected bins";
    readonly IUserInteraction user;
    readonly IRegionOperations regions;
    public MergeBinsFeature(IUserInteraction user, IRegionOperations regions) => (this.user, this.regions) = (user, regions);

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(MergeSelectedBins command, OrganizerDocument document)
    {
        var project = document.Project;
        var chosen = document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).OrderBy(i => i).Select(i => project.Bins[i]).ToList();
        if (chosen.Count < 2)
            return CommandResult.Cancelled("Ctrl-click at least two bins, then choose Merge selected bins.", new(Title, "Select at least two bins before merging."));

        var parts = chosen.Select(b => new Part(project, b)).ToList();
        var cells = parts.SelectMany(p => p.Cells).ToList();
        var rectangle = CombineToRectangle(cells, project.LayoutGap);
        if (chosen.Any(b => b.IsShaped) && (rectangle is null || chosen.Any(b => b.IsShaped && !b.FollowsDrawer))) return MergeShaped(document, chosen);
        if (rectangle is null && !AreConnected(parts, project.LayoutGap))
        {
            const string reason = "The selected bins are separated by a gap, so they cannot form one merged shape. Select a connected group of bins.";
            return CommandResult.Cancelled(reason, new("Cannot merge this selection", reason));
        }
        if (rectangle is null && parts.Any(p => p.WasMerged)) rectangle = FilledRectangle(cells, project.LayoutGap);
        return rectangle is null ? MergeStepped(document, chosen, parts) : MergeRectangular(document, chosen, parts, rectangle.Value);
    }

    /// <summary>One of the bins to merge, as it was before.</summary>
    sealed class Part
    {
        public Part(OrganizerProject project, Bin bin)
        {
            Original = WithoutLip(bin);
            WasMerged = bin.IsComposite;
            Cells = new() { Original };
            if (!WasMerged) return;
            MergedPartitions.EnsureConverted(project, Original);
            Cells = Original.Leaves().Select(WithoutLip).ToList();
            foreach (var cell in Cells) cell.Partitions.Clear();
            // Cells a different gap apart would no longer be recognized as neighbors, so what is between them becomes cells too.
            Cells.AddRange(BinOutlines.GapFillers(Cells, Original.JoinGap(project)).Select(r => new Bin
            {
                X = r.X0, Y = r.Y0, Width = r.X1 - r.X0, Depth = r.Y1 - r.Y0, Height = Original.Height, LipWalls = LipWalls.None, LipWidth = 0, LipHeight = 0
            }).Where(f => !Cells.Any(c => Covers(c, f))).ToList());
        }

        static bool Covers(Bin cell, Bin filler) => new[] { LayoutAxis.X, LayoutAxis.Y }.All(axis => axis.Overlap(cell, filler) >= axis.Size(filler) - .01);

        public Bin Original { get; }
        public bool WasMerged { get; }
        public List<Bin> Cells { get; }
    }

    CommandResult MergeRectangular(OrganizerDocument document, List<Bin> chosen, List<Part> parts, Rect2 rectangle)
    {
        var answer = user.Ask(Title, "Keep the original bin boundaries as internal partitions?\n\nYes: one bin with dividers between the original compartments.\nNo: merge without adding those dividers.\nCancel: leave the selected bins unchanged.\n\nAny partitions you added manually will be kept either way.");
        if (answer == Answer.Cancel) return CommandResult.Cancelled();
        var project = document.Project;
        var originals = parts.Select(p => p.Original).ToList();
        var merged = chosen[0];
        (merged.X, merged.Y, merged.Width, merged.Depth) = (rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
        merged.CompositeBins = null;
        merged.Shape = chosen.Any(b => b.FollowsDrawer) ? new() { Kind = ShapeKind.Drawer } : null;
        merged.Partitions = new();
        merged.Partitions = MergedPartitions.Transfer(project, originals, merged);
        int dividers = answer == Answer.Yes ? AddSeams(project, parts, merged) : 0;
        Replace(document, chosen, merged);
        return CommandResult.Applied(answer == Answer.Yes
            ? $"Merged into one bin with {dividers} divider(s) preserving the original compartments."
            : "Merged into one bin without adding dividers for the original boundaries.");
    }

    CommandResult MergeStepped(OrganizerDocument document, List<Bin> chosen, List<Part> parts)
    {
        var answer = user.Ask(Title, "Join the adjacent bin walls into one editable partition wall?\n\nYes: create partition walls where bins meet.\nNo: leave the merged interior open.\nCancel: leave the bins unchanged.");
        if (answer == Answer.Cancel) return CommandResult.Cancelled();
        var project = document.Project;
        var merged = chosen[0];
        merged.CompositeBins = parts.SelectMany(p => p.Cells).ToList();
        merged.CompositeJoinGap = project.LayoutGap;
        merged.FitBoundsToCells();
        merged.Height = merged.Cells.Max(c => c.Height);
        merged.Partitions = new();
        merged.Partitions = MergedPartitions.Transfer(project, parts.Select(p => p.Original), merged);
        if (answer == Answer.Yes) AddSeams(project, parts, merged);
        foreach (var part in merged.Partitions) part.JoinStateInitialized = true;
        merged.CompositePartitionsConverted = true;
        Replace(document, chosen, merged);
        return CommandResult.Applied("Merged the connected stepped bins as one composite, preserving the original footprint and compartments.");
    }

    /// <summary>Joins outlines of any shape into a custom one.</summary>
    CommandResult MergeShaped(OrganizerDocument document, List<Bin> chosen)
    {
        var project = document.Project;
        var area = chosen.Select(b => regions.FromOutline(BinOutlines.Sharp(b, project))).Aggregate(regions.Union);
        // Growing and shrinking again closes the gaps between the bins and leaves everything else as it was.
        double reach = project.LayoutGap / 2 + .05;
        var grown = regions.Union(area, regions.BoundaryBand(area, reach));
        var outlines = regions.ToOutlines(regions.Subtract(grown, regions.BoundaryBand(grown, reach))).Select(o => Outlines.Simplify(o, .03)).Where(o => Polygons.Area(o) > 1).ToList();
        if (outlines.Count != 1 || !Outlines.IsSimple(outlines[0]))
        {
            const string reason = "The selected bins do not touch along a wall, or enclose an empty space, so they cannot form one shape.";
            return CommandResult.Cancelled(reason, new("Cannot merge this selection", reason));
        }

        var before = document.Snapshot();
        var originals = chosen.Select(b => b.Clone()).ToList();
        foreach (var original in originals) MergedPartitions.EnsureConverted(project, original);
        var (merged, bounds) = (chosen[0], Polygons.Bounds(outlines[0]));
        (merged.X, merged.Y, merged.Width, merged.Depth, merged.CompositeBins) = (bounds.X, bounds.Y, bounds.Width, bounds.Height, null);
        merged.Shape = FootprintShape.FromPoints(outlines[0], bounds);
        merged.Height = originals.Max(b => b.Height);
        merged.Partitions = new();
        merged.Partitions = MergedPartitions.Transfer(project, originals, merged);
        foreach (var part in merged.Partitions) part.StartDetachedFromJoin = part.EndDetachedFromJoin = true;
        Replace(document, chosen, merged);
        if (DrawerFitter.Fits(project, merged)) return CommandResult.Applied("Merged into one bin with a custom outline. Its points can be dragged in the top view.");
        document.Project = ProjectJson.Restore(before);
        const string narrow = "The bins meet in a place that is too narrow for the walls. Move them closer together along a longer side, or make the walls thinner.";
        return CommandResult.Cancelled(narrow, new("Cannot merge this selection", narrow));
    }

    static int AddSeams(OrganizerProject project, List<Part> parts, Bin merged) =>
        MergedPartitions.AddSeams(project, merged, parts.Select(p => (IReadOnlyList<Bin>)p.Cells).ToList(), project.LayoutGap);

    static void Replace(OrganizerDocument document, List<Bin> chosen, Bin merged)
    {
        var project = document.Project;
        merged.TakeLipFrom(project);
        project.Bins.RemoveAll(b => b != merged && chosen.Contains(b));
        project.RenumberBins();
        document.SelectOnly(project.Bins.IndexOf(merged));
        document.SelectedPartitionIndex = -1;
    }

    static Bin WithoutLip(Bin bin)
    {
        var copy = bin.Clone();
        (copy.LipWalls, copy.LipWidth, copy.LipHeight, copy.CompositeLipConfigured) = (LipWalls.None, 0, 0, false);
        return copy;
    }

    static bool IsClose(double a, double b) => Math.Abs(a - b) < Tolerance;

    /// <summary>True if the bins are one gap apart along the axis.</summary>
    static bool AreNeighbors(Bin a, Bin b, LayoutAxis axis, double gap) => IsClose(axis.End(a) + gap, axis.Start(b)) || IsClose(axis.End(b) + gap, axis.Start(a));

    /// <summary>True if the bins are neighbors and share both edges on the other axis, so that together they form a rectangle.</summary>
    static bool FormRectangle(Bin a, Bin b, LayoutAxis axis, double gap) =>
        IsClose(axis.Other.Start(a), axis.Other.Start(b)) && IsClose(axis.Other.Size(a), axis.Other.Size(b)) && AreNeighbors(a, b, axis, gap);

    /// <summary>Joins pairs of bins until one rectangle is left, or returns null if the shape is stepped.</summary>
    static Rect2? CombineToRectangle(List<Bin> sources, double gap)
    {
        var work = sources.Select(s => s.Clone()).ToList();
        while (work.Count > 1)
        {
            var pair = (from i in Enumerable.Range(0, work.Count)
                        from j in Enumerable.Range(i + 1, work.Count - i - 1)
                        where FormRectangle(work[i], work[j], LayoutAxis.X, gap) || FormRectangle(work[i], work[j], LayoutAxis.Y, gap)
                        select (A: work[i], B: work[j])).FirstOrDefault();
            if (pair.A is null) return null;
            foreach (var axis in new[] { LayoutAxis.X, LayoutAxis.Y })
            {
                double start = Math.Min(axis.Start(pair.A), axis.Start(pair.B)), end = Math.Max(axis.End(pair.A), axis.End(pair.B));
                axis.SetStart(pair.A, start);
                axis.SetSize(pair.A, end - start);
            }
            work.Remove(pair.B);
        }
        return work[0].Area;
    }

    /// <summary>The rectangle the cells fill completely, or null if their outline has steps.</summary>
    static Rect2? FilledRectangle(List<Bin> cells, double gap)
    {
        var outline = BinOutlines.CompositeOutline(cells, gap);
        return outline.Count == 4 ? Polygons.Bounds(outline) : null;
    }

    static bool AreConnected(List<Part> parts, double gap)
    {
        bool Adjacent(Part p, Part q) => p.Cells.Any(a => q.Cells.Any(b =>
            new[] { LayoutAxis.X, LayoutAxis.Y }.Any(axis => axis.Other.Overlap(a, b) > Tolerance && AreNeighbors(a, b, axis, gap))));
        var reached = new HashSet<Part> { parts[0] };
        var pending = new Queue<Part>(reached);
        while (pending.TryDequeue(out var next))
            foreach (var other in parts.Where(p => !reached.Contains(p) && Adjacent(next, p)).ToList())
            {
                reached.Add(other);
                pending.Enqueue(other);
            }
        return reached.Count == parts.Count;
    }
}
