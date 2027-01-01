namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Finds the bins on both sides of a divider that moves as one.</summary>
public static class SharedDividers
{
    /// <summary>Bins whose edge lies on the same line as the selected one, each with the neighbors across the gap.</summary>
    public static List<(Bin Source, List<Bin> Neighbors)> Participants(OrganizerProject project, Bin selected, BinEdge edge)
    {
        var axis = edge.Axis();
        double gap = project.LayoutGap, tolerance = Math.Max(.75, Math.Min(1.5, gap * .1 + .25)), line = edge.Position(selected);
        var simple = project.Bins.Where(b => !b.IsComposite && b.Shape?.LockedRatio is null).ToList();
        bool FacesAcross(Bin source, Bin other) =>
            Math.Abs(edge.IsLow() ? axis.End(other) + gap - axis.Start(source) : axis.End(source) + gap - axis.Start(other)) <= tolerance;
        return simple.Where(b => Math.Abs(edge.Position(b) - line) <= tolerance)
            .Select(source => (Source: source, Neighbors: simple.Where(o => o != source && axis.Other.Overlap(source, o) > .01 && FacesAcross(source, o)).ToList()))
            .Where(p => p.Neighbors.Count > 0).ToList();
    }

    /// <summary>The divider that would move with the edge, as line segments for views to highlight.</summary>
    public static List<(double X1, double Y1, double X2, double Y2)> Segments(OrganizerProject project, Bin selected, BinEdge edge)
    {
        var axis = edge.Axis();
        var raw = new List<(double At, double From, double To)>();
        foreach (var (source, neighbors) in Participants(project, selected, edge))
            foreach (var other in neighbors)
            {
                double from = Math.Max(axis.Other.Start(source), axis.Other.Start(other)), to = Math.Min(axis.Other.End(source), axis.Other.End(other));
                if (to - from <= .01) continue;
                raw.Add((edge.IsLow() ? (axis.End(other) + axis.Start(source)) / 2 : (axis.End(source) + axis.Start(other)) / 2, from, to));
            }

        // Pieces that are only one gap apart read as one divider.
        var joined = new List<(double From, double To)>();
        foreach (var (_, from, to) in raw.OrderBy(s => s.From))
            if (joined.Count > 0 && from <= joined[^1].To + project.LayoutGap + .5) joined[^1] = (joined[^1].From, Math.Max(joined[^1].To, to));
            else joined.Add((from, to));
        double line = raw.Select(s => s.At).DefaultIfEmpty().Average();
        return joined.Select(s => axis == LayoutAxis.X ? (line, s.From, line, s.To) : (s.From, line, s.To, line)).ToList();
    }
}
