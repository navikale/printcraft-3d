namespace PrintCraft3D.Geometry;

/// <summary>Places the outlines of a text for lettering on a part.</summary>
public static class Lettering
{
    /// <summary>Scales a text to an area and puts it in the middle.</summary>
    /// <param name="isStretched">Fills the whole area.</param>
    public static List<Outline> Fitted(IReadOnlyList<Outline> letters, Rect2 area, bool isStretched = false)
    {
        var outlines = letters.Where(o => o.Count >= 3).ToList();
        if (outlines.Count == 0) return new();
        var all = Polygons.Bounds(outlines.SelectMany(o => o).ToList());
        if (all.Width <= 0 || all.Height <= 0) return new();
        double across = area.Width / all.Width, up = area.Height / all.Height;
        if (!isStretched) across = up = Math.Min(across, up);
        var (x, y) = (area.X + (area.Width - all.Width * across) / 2, area.Y + (area.Height - all.Height * up) / 2);
        return outlines.Select(o => Outlines.Clean(o.ConvertAll(q => (x + (q.X - all.X) * across, y + (q.Y - all.Y) * up)), .005)).Where(o => o.Count >= 3).ToList();
    }

    /// <summary>Letters as a part of their own, which is printed flat on its back and glued on.</summary>
    /// <param name="placed">The outlines in their places, which the part keeps.</param>
    public static (TriangleMesh Printed, TriangleMesh Placed) Loose(List<Outline> placed, double height, Func<double, double, double, V3> place, double longest = double.MaxValue)
    {
        var (printed, inPlace) = (new TriangleMesh(), new TriangleMesh());
        foreach (var (outline, holes) in Grouped(placed, longest))
        {
            Solids.Prism(printed, outline, holes, (x, y, z) => new(x, y, z), 0, height);
            Solids.Prism(inPlace, outline, holes, place, 0, height);
        }
        return (printed, inPlace);
    }

    /// <summary>Finds the holes of every letter.</summary>
    /// <param name="longest">Splits longer edges, so letters can follow a curved wall.</param>
    public static List<(Outline Outline, List<Outline> Holes)> Grouped(List<Outline> placed, double longest = double.MaxValue)
    {
        // An outline within an odd number of others is a hole.
        var depth = placed.Select(o => placed.Count(other => other != o && Outlines.Contains(other, o[0]))).ToList();
        return Enumerable.Range(0, placed.Count).Where(i => depth[i] % 2 == 0).Select(i => (Split(placed[i]),
            placed.Where((o, k) => depth[k] == depth[i] + 1 && Outlines.Contains(placed[i], o[0])).Select(Split).ToList())).ToList();

        Outline Split(Outline o) => o.SelectMany((p, i) =>
        {
            var q = o[(i + 1) % o.Count];
            int parts = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(q.X - p.X), Math.Abs(q.Y - p.Y) / 2) / longest));
            return Enumerable.Range(0, parts).Select(k => (p.X + (q.X - p.X) * k / parts, p.Y + (q.Y - p.Y) * k / parts));
        }).ToList();
    }
}
