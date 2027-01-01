namespace PrintCraft3D.Geometry;

/// <summary>Adds simple closed solids to a mesh. Solids may reach into each other: slicers join them.</summary>
public static class Solids
{
    /// <summary>Extrudes outlines. Holes are part of the outline from the start.</summary>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    public static void Prism(TriangleMesh mesh, Outline outline, IEnumerable<Outline>? holes, Func<double, double, double, V3> place, double from, double to)
    {
        static Outline Turned(Outline o, bool ccw) => Polygons.SignedArea(o) > 0 == ccw ? o : Enumerable.Reverse(o).ToList();
        var rings = new List<Outline> { Turned(outline, true) };
        if (holes is not null) rings.AddRange(holes.Select(h => Turned(h, false)));
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        var points = rings.SelectMany(r => r).ToList();
        foreach (var (a, b, c) in HoledPolygons.Triangulate(rings))
        {
            V3 P(int i, double h) => place(points[i].X, points[i].Y, h);
            mesh.Add(P(a, to), P(b, to), P(c, to));
            mesh.Add(P(a, from), P(c, from), P(b, from));
        }
        foreach (var ring in rings) mesh.AddBand(ring.ConvertAll(q => place(q.X, q.Y, from)), ring.ConvertAll(q => place(q.X, q.Y, to)), false);
    }

    /// <summary>Extrudes an outline in pieces, so that it can follow a curve.</summary>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes, of which the third is the way.</param>
    public static void Sweep(TriangleMesh mesh, Outline section, Func<double, double, double, V3> place, double from, double to, int pieces)
    {
        var ring = Polygons.SignedArea(section) > 0 ? section : Enumerable.Reverse(section).ToList();
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        List<V3> At(int k) => ring.ConvertAll(q => place(q.X, q.Y, from + (to - from) * k / pieces));
        var (first, last) = (At(0), At(pieces));
        foreach (var (a, b, c) in HoledPolygons.Triangulate(new[] { ring }))
        {
            mesh.Add(last[a], last[b], last[c]);
            mesh.Add(first[a], first[c], first[b]);
        }
        for (int k = 0; k < pieces; k++) mesh.AddBand(At(k), At(k + 1), false);
    }

    /// <summary>Extrudes an outline that is seen from above.</summary>
    public static void Upright(TriangleMesh mesh, Outline outline, IEnumerable<Outline>? holes, double from, double to) => Prism(mesh, outline, holes, (x, y, z) => new(x, y, z), from, to);

    /// <summary>Extrudes an outline that is seen from above, with holes that get wider at the upper side.</summary>
    /// <param name="wide">Holes with the same number of points below and above.</param>
    /// <param name="bevel">Height of the part in which they get wider.</param>
    public static void Bevelled(TriangleMesh mesh, Outline outline, IEnumerable<Outline> holes, IEnumerable<(Outline Lower, Outline Upper)> wide, double from, double to, double bevel)
    {
        static Outline Turned(Outline o, bool ccw) => Polygons.SignedArea(o) > 0 == ccw ? o : Enumerable.Reverse(o).ToList();
        var straight = holes.Select(h => Turned(h, false)).Prepend(Turned(outline, true)).ToList();
        var sloped = wide.Select(w => (Lower: Turned(w.Lower, false), Upper: Turned(w.Upper, false))).ToList();
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        void Cap(List<Outline> rings, double z, bool isUp)
        {
            var points = rings.SelectMany(r => r).Select(q => new V3(q.X, q.Y, z)).ToList();
            foreach (var (a, b, c) in HoledPolygons.Triangulate(rings))
                if (isUp) mesh.Add(points[a], points[b], points[c]);
                else mesh.Add(points[a], points[c], points[b]);
        }
        static List<V3> Ring(Outline o, double z) => o.ConvertAll(q => new V3(q.X, q.Y, z));
        Cap(straight.Concat(sloped.Select(s => s.Lower)).ToList(), from, false);
        Cap(straight.Concat(sloped.Select(s => s.Upper)).ToList(), to, true);
        foreach (var ring in straight) mesh.AddBand(Ring(ring, from), Ring(ring, to), false);
        foreach (var (lower, upper) in sloped)
        {
            double middle = bevel > 0 ? to - bevel : to;
            mesh.AddBand(Ring(lower, from), Ring(lower, middle), false);
            if (bevel > 0) mesh.AddBand(Ring(lower, middle), Ring(upper, to), false);
        }
    }

    /// <summary>Extrudes an outline that is seen from the front, given as (x, z), from the front to the back.</summary>
    public static void FrontToBack(TriangleMesh mesh, Outline outline, IEnumerable<Outline>? holes, double from, double to) => Prism(mesh, outline, holes, (x, z, d) => new(x, -d, z), -to, -from);

    /// <summary>Extrudes an outline that is seen from the right, given as (y, z), from the left to the right.</summary>
    public static void LeftToRight(TriangleMesh mesh, Outline outline, IEnumerable<Outline>? holes, double from, double to) => Prism(mesh, outline, holes, (y, z, x) => new(x, y, z), from, to);

    /// <summary>Turns a profile around an axis.</summary>
    /// <param name="profile">Radius and height, from the lower end to the upper one. Both ends are closed with flat faces.</param>
    /// <param name="place">Gets a place with the axis along Z, and must keep the orientation.</param>
    public static void Lathe(TriangleMesh mesh, IReadOnlyList<(double Radius, double Z)> profile, Func<double, double, double, V3> place, int points = 48)
    {
        Loft(mesh, profile.Select(q => Enumerable.Range(0, points).Select(k => k * 2 * Math.PI / points).Select(a => place(q.Radius * Math.Cos(a), q.Radius * Math.Sin(a), q.Z)).ToList()).ToList());
    }

    /// <summary>Joins outlines of equally many points at different heights. They can have any shape, unlike in a loft.</summary>
    /// <param name="layers">From below. All of them turn to the left.</param>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    public static void Stacked(TriangleMesh mesh, IReadOnlyList<(Outline Outline, double Z)> layers, Func<double, double, double, V3> place)
    {
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        var rings = layers.Select(l => l.Outline.ConvertAll(q => place(q.X, q.Y, l.Z))).ToList();
        for (int i = 0; i + 1 < rings.Count; i++) mesh.AddBand(rings[i], rings[i + 1], false);
        foreach (var (a, b, c) in HoledPolygons.Triangulate(new[] { layers[0].Outline })) mesh.Add(rings[0][a], rings[0][c], rings[0][b]);
        foreach (var (a, b, c) in HoledPolygons.Triangulate(new[] { layers[^1].Outline })) mesh.Add(rings[^1][a], rings[^1][b], rings[^1][c]);
    }

    /// <summary>Joins rings of equally many points, and the last one to the first, as around a tire.</summary>
    /// <param name="rings">From the inside below outwards, up, and back to the inside. Each turns to the left as seen from above.</param>
    public static void Tube(TriangleMesh mesh, IReadOnlyList<List<V3>> rings)
    {
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        for (int i = 0; i < rings.Count; i++) mesh.AddBand(rings[i], rings[(i + 1) % rings.Count], false);
    }

    /// <summary>Joins rings of equally many points. The first and the last ring are flat, and closed with faces around their middle.</summary>
    /// <param name="rings">From below outwards, up, and possibly down again on the inside. Each turns to the left as seen from above.</param>
    public static void Loft(TriangleMesh mesh, IReadOnlyList<List<V3>> rings)
    {
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        for (int i = 0; i + 1 < rings.Count; i++) mesh.AddBand(rings[i], rings[i + 1], false);
        static V3 Middle(List<V3> ring) => new(ring.Average(v => v.X), ring.Average(v => v.Y), ring.Average(v => v.Z));
        var (low, high, points) = (Middle(rings[0]), Middle(rings[^1]), rings[0].Count);
        for (int k = 0; k < points; k++)
        {
            int next = (k + 1) % points;
            mesh.Add(low, rings[0][next], rings[0][k]);
            mesh.Add(high, rings[^1][k], rings[^1][next]);
        }
    }
}
