namespace PrintCraft3D.Geometry;

/// <summary>Solids with a changing outline, and pockets that start at their lower side.</summary>
public static class Shapes
{
    /// <summary>A rectangle with round corners around a point. It always has the same number of points.</summary>
    public static Outline Rounded(double x, double y, double halfWidth, double halfDepth, double radius)
    {
        const int pieces = 8;
        var result = new Outline();
        for (int k = 0; k < 4; k++)
        {
            double cx = x + (k is 0 or 3 ? 1 : -1) * (halfWidth - radius), cy = y + (k < 2 ? 1 : -1) * (halfDepth - radius);
            for (int i = 0; i <= pieces; i++)
            {
                double a = (k + (double)i / pieces) * Math.PI / 2;
                result.Add((cx + radius * Math.Cos(a), cy + radius * Math.Sin(a)));
            }
        }
        return result;
    }

    public static Outline Circle(double x, double y, double radius) => Outlines.Ellipse(new(x - radius, y - radius, 2 * radius, 2 * radius), 40);
    public static Outline Mirrored(Outline o) => o.Select(q => (q.X, -q.Y)).Reverse().ToList();

    /// <summary>Joins layers. In each, the first ring is the outside, and the others are holes that go all the way.</summary>
    /// <param name="pockets">Steps of pockets from the lower side, each narrower than the one before, with their depth from there.</param>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    public static void Levels(TriangleMesh mesh, IReadOnlyList<(double H, IReadOnlyList<Outline> Rings)> levels, IEnumerable<(Outline Edge, double Depth)[]>? pockets, Func<double, double, double, V3> place)
    {
        static Outline Turned(Outline o, bool ccw) => Polygons.SignedArea(o) > 0 == ccw ? o : Enumerable.Reverse(o).ToList();
        static List<Outline> Set(IReadOnlyList<Outline> rings) => rings.Select((r, i) => Turned(r, i == 0)).ToList();
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        var steps = pockets?.ToList() ?? new();
        List<V3> At(Outline o, double h) => o.ConvertAll(q => place(q.X, q.Y, h));
        void Cap(IReadOnlyList<Outline> rings, double h, bool isUp)
        {
            var points = rings.SelectMany(r => At(r, h)).ToList();
            foreach (var (a, b, c) in HoledPolygons.Triangulate(rings)) if (isUp) mesh.Add(points[a], points[b], points[c]); else mesh.Add(points[a], points[c], points[b]);
        }
        double from = levels[0].H;
        Cap(Set(levels[0].Rings).Concat(steps.Select(s => Turned(s[0].Edge, false))).ToList(), from, false);
        Cap(Set(levels[^1].Rings), levels[^1].H, true);
        for (int i = 0; i + 1 < levels.Count; i++)
            foreach (var (low, high) in Set(levels[i].Rings).Zip(Set(levels[i + 1].Rings))) mesh.AddBand(At(low, levels[i].H), At(high, levels[i + 1].H), false);
        foreach (var pocket in steps)
        {
            double at = 0;
            for (int k = 0; k < pocket.Length; k++)
            {
                var edge = Turned(pocket[k].Edge, false);
                mesh.AddBand(At(edge, from + at), At(edge, from + pocket[k].Depth), false);
                at = pocket[k].Depth;
                var ceiling = new List<Outline> { Turned(pocket[k].Edge, true) };
                if (k + 1 < pocket.Length) ceiling.Add(Turned(pocket[k + 1].Edge, false));
                Cap(ceiling, from + at, false);
            }
        }
    }
}
