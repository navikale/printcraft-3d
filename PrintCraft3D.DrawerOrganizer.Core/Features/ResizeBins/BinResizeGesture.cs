using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>
/// Dragging an edge or a corner of a bin. Every step starts from the layout before the drag, so an edge that was stopped is
/// under the pointer again as soon as the pointer comes back, and nothing that was squeezed on the way stays that way.
/// </summary>
public sealed class BinResizeGesture : IGesture
{
    const double Precision = .01;

    readonly OrganizerDocument document;
    readonly BinResizers resizers;
    readonly OrganizerProject start;
    readonly string before;
    readonly int index;
    readonly double tolerance;
    readonly double[] wanted, reached;
    /// <summary>For each edge, the distance that is known to be too far while the other edge stays where it is.</summary>
    readonly double?[] tooFar;
    readonly List<double>[] lines;
    /// <summary>For each edge, the places in the list of the bins that move with it.</summary>
    readonly HashSet<int>[] moving;
    string? stopped;

    /// <param name="edges">One edge, or two that meet in a corner.</param>
    public BinResizeGesture(OrganizerDocument document, BinResizers resizers, int index, params BinEdge[] edges)
    {
        (this.document, this.resizers, this.index, start, before) = (document, resizers, index, document.Project, document.Snapshot());
        Edges = edges;
        tolerance = LayoutRules.SearchTolerance(start);
        (wanted, reached, tooFar) = (new double[edges.Length], new double[edges.Length], new double?[edges.Length]);
        moving = edges.Select(MovingWith).ToArray();
        lines = edges.Select((edge, i) => EdgeSnapper.Lines(start, StartBin, edge, start.Bins.Where((_, b) => !moving[i].Contains(b))).Append(edge.Position(StartBin)).ToList()).ToArray();
    }

    public Bin Bin => document.Project.Bins[index];
    public IReadOnlyList<BinEdge> Edges { get; }
    /// <summary>What the dragged edges are in line with.</summary>
    public IReadOnlyList<SnapGuide> Guides { get; private set; } = Array.Empty<SnapGuide>();

    Bin StartBin => start.Bins[index];

    HashSet<int> MovingWith(BinEdge edge)
    {
        var result = new HashSet<int> { index };
        if (SharesDivider)
            foreach (var (source, neighbors) in SharedDividers.Participants(start, StartBin, edge)) result.UnionWith(neighbors.Append(source).Select(b => start.Bins.IndexOf(b)));
        return result;
    }

    bool SharesDivider => start.SharedDivider && !StartBin.IsComposite && StartBin.Shape?.LockedRatio is null;

    /// <param name="dx">How far the pointer is from where the drag began.</param>
    /// <param name="dy">How far the pointer is from where the drag began.</param>
    /// <param name="snapReach">Distance at which edges line up with others, or 0 to follow the pointer exactly.</param>
    /// <returns>Why the edge stopped, if it did.</returns>
    public string? MoveTo(double dx, double dy, double snapReach = 0)
    {
        var next = Edges.Select((edge, i) => Snap(edge, lines[i], edge.Axis() == LayoutAxis.X ? dx : dy, snapReach)).ToArray();
        if (next.SequenceEqual(wanted)) return stopped;
        next.CopyTo(wanted, 0);
        stopped = null;
        if (Attempt(wanted) is { } whole) Accept(whole, wanted);
        else
        {
            for (int i = 0; i < Edges.Count; i++) Approach(i);
            stopped = "Resize stopped at the nearest legal position to preserve drawer clearance and bin spacing.";
        }
        Guides = snapReach > 0 ? Edges.SelectMany((edge, i) => EdgeSnapper.Guides(document.Project, Bin.Area, new[] { edge }, StillAreas(i))).ToList() : Array.Empty<SnapGuide>();
        return stopped;
    }

    double Snap(BinEdge edge, List<double> lines, double distance, double reach)
    {
        if (reach <= 0) return distance;
        double from = edge.Position(StartBin), line = lines.MinBy(l => Math.Abs(l - from - distance));
        return Math.Abs(line - from - distance) <= reach ? line - from : distance;
    }

    List<Rect2> StillAreas(int edge) => document.Project.Bins.Where((_, b) => !moving[edge].Contains(b)).SelectMany(b => b.Cells).Select(c => c.Area).ToList();

    /// <summary>Moves one edge as far towards the wanted place as the rules allow. The resizers know about straight edges, everything else needs trying.</summary>
    void Approach(int i)
    {
        var attempt = (double[])reached.Clone();
        attempt[i] = wanted[i];
        if (tooFar[i] is { } known && Math.Sign(known - reached[i]) == Math.Sign(wanted[i] - reached[i]) && Math.Abs(wanted[i] - reached[i]) >= Math.Abs(known - reached[i])) return;
        if (Attempt(attempt) is { } whole)
        {
            Accept(whole, attempt);
            return;
        }
        double legal = reached[i], far = wanted[i];
        OrganizerProject? best = null;
        while (Math.Abs(far - legal) > Precision)
        {
            attempt[i] = (legal + far) / 2;
            if (Attempt(attempt) is { } project) (legal, best) = (attempt[i], project);
            else far = attempt[i];
        }
        attempt[i] = legal;
        if (best is not null) Accept(best, attempt);
        tooFar[i] = far;
    }

    void Accept(OrganizerProject project, double[] distances)
    {
        document.Project = project;
        for (int i = 0; i < reached.Length; i++)
            if (reached[i] != distances[i]) Array.Clear(tooFar);
        distances.CopyTo(reached, 0);
    }

    /// <returns>The layout with the edges at these distances from their start, or null if it breaks a rule.</returns>
    OrganizerProject? Attempt(double[] distances)
    {
        var project = start.Copy();
        var bin = project.Bins[index];
        if (bin.Shape?.LockedRatio is not null) ResizeInProportion(project, bin, distances);
        else
            for (int i = 0; i < distances.Length; i++)
                if (distances[i] != 0) resizers.Resize(project, bin, ResizeStep.Start(bin, Edges[i]), distances[i]);
        project.Normalize();
        PartitionAlignment.AlignToWalls(project);
        PartitionJoins.RefitShaped(project);
        return LayoutRules.IsValid(project, tolerance) ? project : null;
    }

    /// <summary>One edge decides the size of a bin in proportion; at a corner the opposite one stays in place.</summary>
    void ResizeInProportion(OrganizerProject project, Bin bin, double[] distances)
    {
        if (distances[0] == 0) return;
        resizers.Resize(project, bin, ResizeStep.Start(bin, Edges[0]), distances[0]);
        ProportionLock.Follow(bin, Edges[0]);
        if (Edges.Count > 1 && Edges[1].IsLow()) Edges[1].Axis().SetStart(bin, Edges[1].Axis().End(StartBin) - Edges[1].Axis().Size(bin));
    }

    public string? Complete()
    {
        document.RecordIfChanged(before);
        return null;
    }

    public void Cancel() => document.Project = start;

    /// <summary>The dividers that move with the edges, if the project shares dividers.</summary>
    public IEnumerable<(double X1, double Y1, double X2, double Y2)> DividerSegments() =>
        SharesDivider ? Edges.SelectMany(e => SharedDividers.Segments(document.Project, Bin, e)) : Enumerable.Empty<(double, double, double, double)>();
}
