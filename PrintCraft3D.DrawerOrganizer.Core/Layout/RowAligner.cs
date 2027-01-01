namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>
/// Small placement errors leave neighboring bins almost, but not quite, on the same front and back dividers. Aligns bins that
/// stand side by side at the configured gap and whose depth edges already agree within a tolerance.
/// </summary>
public static class RowAligner
{
    // Covers the small dimension drift shown to users at the current precision, such as a 1 mm depth offset.
    const double Tolerance = 1.5;

    public static void Align(OrganizerProject project)
    {
        var bins = project.Bins.Where(b => !b.IsComposite).ToList();
        var area = DrawerArea.Of(project);
        var changes = new List<(Bin Bin, double Y, double Depth)>();
        foreach (var row in Rows(bins, project.LayoutGap))
        {
            if (Spread(row, b => b.Y) > Tolerance || Spread(row, b => b.Y + b.Depth) > Tolerance) continue;
            var (frontWall, backWall) = area.Walls(LayoutAxis.Y, row[0]);
            double front = row.Average(b => b.Y), back = row.Average(b => b.Y + b.Depth);
            if (Math.Abs(front - frontWall) <= Tolerance) front = frontWall;
            if (Math.Abs(back - backWall) <= Tolerance) back = backWall;
            if (back - front <= project.MinimumBinSize) continue;
            changes.AddRange(row.Select(b => (b, front, back - front)));
        }
        if (changes.Count == 0) return;

        var before = changes.Select(c => (c.Bin, c.Bin.Y, c.Bin.Depth)).ToList();
        Apply(changes);
        if (!LayoutRules.IsValid(project)) Apply(before);
    }

    static void Apply(List<(Bin Bin, double Y, double Depth)> changes)
    {
        foreach (var (bin, y, depth) in changes) (bin.Y, bin.Depth) = (y, depth);
    }

    static double Spread(List<Bin> row, Func<Bin, double> edge) => row.Max(edge) - row.Min(edge);

    /// <summary>Groups of two or more bins that are connected side by side.</summary>
    static List<List<Bin>> Rows(List<Bin> bins, double gap)
    {
        var parent = Enumerable.Range(0, bins.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        for (int i = 0; i < bins.Count; i++)
            for (int j = i + 1; j < bins.Count; j++)
                if (AreSideBySide(bins[i], bins[j], gap)) parent[Root(j)] = Root(i);
        return Enumerable.Range(0, bins.Count).GroupBy(Root).Where(g => g.Count() > 1).Select(g => g.Select(i => bins[i]).ToList()).ToList();
    }

    static bool AreSideBySide(Bin a, Bin b, double gap)
    {
        double between = a.X <= b.X ? b.X - (a.X + a.Width) : a.X - (b.X + b.Width);
        return Math.Abs(between - gap) <= Tolerance && Math.Abs(a.Y - b.Y) <= Tolerance && Math.Abs(a.Y + a.Depth - (b.Y + b.Depth)) <= Tolerance;
    }
}
