using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>A line through edges that are in line with each other, for views to show.</summary>
public readonly record struct SnapGuide(double X1, double Y1, double X2, double Y2);

/// <summary>Where the edges of bins line up: with the same edge of another bin, one gap beside a bin, or at a wall.</summary>
public static class EdgeSnapper
{
    const double InLine = .02;

    /// <summary>The coordinates at which an edge lines up with something.</summary>
    /// <param name="others">The bins that stay where they are.</param>
    public static List<double> Lines(OrganizerProject project, Bin bin, BinEdge edge, IEnumerable<Bin> others)
    {
        var axis = edge.Axis();
        double gap = project.LayoutGap;
        var area = DrawerArea.Of(project);
        var (low, high) = area.Walls(axis, bin);
        var lines = new List<double> { edge.IsLow() ? low : high };
        foreach (var o in others.SelectMany(b => b.Cells).Select(c => c.Area))
        {
            lines.Add(edge.IsLow() ? axis.Start(o) : axis.End(o));
            lines.Add(Beside(axis, edge, o, gap));
        }
        lines.AddRange(BlockedSpace.AsObstacles(project).Select(o => Beside(axis, edge, o, gap)));
        if (project.HasShapedDrawer) lines.AddRange(axis == LayoutAxis.X ? area.CornerLines().Xs : area.CornerLines().Ys);
        return lines;
    }

    static double Beside(LayoutAxis axis, BinEdge edge, Rect2 obstacle, double gap) => edge.IsLow() ? axis.End(obstacle) + gap : axis.Start(obstacle) - gap;

    /// <summary>For each edge that is in line with other bins, a line to the closest of them.</summary>
    public static List<SnapGuide> Guides(OrganizerProject project, Rect2 area, IEnumerable<BinEdge> edges, IReadOnlyCollection<Rect2> others)
    {
        var result = new List<SnapGuide>();
        foreach (var edge in edges)
        {
            var axis = edge.Axis();
            var along = axis.Other;
            double at = edge.IsLow() ? axis.Start(area) : axis.End(area), from = along.Start(area), to = along.End(area);
            // Bins right beside this edge touch its divider, which needs no line to be seen.
            var inLine = others.Where(o => Math.Abs((edge.IsLow() ? axis.Start(o) : axis.End(o)) - at) < InLine ||
                Math.Abs(Beside(axis, edge, o, project.LayoutGap) - at) < InLine && Distance(o) > 0).ToList();
            if (inLine.Count == 0) continue;
            var closest = inLine.MinBy(Distance);
            (from, to) = (Math.Min(from, along.Start(closest)), Math.Max(to, along.End(closest)));
            result.Add(axis == LayoutAxis.X ? new(at, from, at, to) : new(from, at, to, at));

            double Distance(Rect2 o) => Math.Max(along.Start(o) - along.End(area), along.Start(area) - along.End(o));
        }
        return result;
    }
}
