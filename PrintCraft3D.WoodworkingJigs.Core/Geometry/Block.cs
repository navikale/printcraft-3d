using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <summary>A hole from above, whose width can change with the depth.</summary>
/// <param name="Rings">From below. All have equally many points and turn to the left.</param>
/// <param name="IsThrough">It begins at the underside. Otherwise the first ring is its floor.</param>
public sealed record Hole(IReadOnlyList<(Outline Ring, double Z)> Rings, bool IsThrough = true)
{
    /// <summary>What it takes of the plate, seen from above.</summary>
    public Rect2 Bounds { get; } = Polygons.Bounds(Rings.SelectMany(r => r.Ring).ToList());
    public Hole Mapped(Func<(double X, double Y), (double X, double Y)> map) => this with { Rings = Rings.Select(r => (Turned(r.Ring.ConvertAll(q => map(q)), true), r.Z)).ToList() };
    internal static Outline Turned(Outline o, bool isLeft) => Polygons.SignedArea(o) > 0 == isLeft ? o : Enumerable.Reverse(o).ToList();
}

/// <summary>Builds plates with holes as one closed solid, so that holes have their exact size.</summary>
static class Block
{
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    public static void Add(TriangleMesh mesh, Outline outline, IReadOnlyList<Hole> holes, double from, double to, Func<double, double, double, V3> place)
    {
        var edge = Hole.Turned(outline, true);
        if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
        static Outline Back(Outline o) => Enumerable.Reverse(o).ToList();
        void Cap(List<Outline> rings, double z, bool isUp)
        {
            var points = rings.SelectMany(r => r).Select(q => place(q.X, q.Y, z)).ToList();
            foreach (var (a, b, c) in Filled(rings))
                if (isUp) mesh.Add(points[a], points[b], points[c]);
                else mesh.Add(points[a], points[c], points[b]);
        }
        List<V3> Ring(Outline o, double z) => o.ConvertAll(q => place(q.X, q.Y, z));
        Cap(holes.Where(h => h.IsThrough).Select(h => Back(h.Rings[0].Ring)).Prepend(edge).ToList(), from, false);
        Cap(holes.Select(h => Back(h.Rings[^1].Ring)).Prepend(edge).ToList(), to, true);
        mesh.AddBand(Ring(edge, from), Ring(edge, to), false);
        foreach (var hole in holes)
        {
            for (int i = 0; i + 1 < hole.Rings.Count; i++) mesh.AddBand(Ring(Back(hole.Rings[i].Ring), hole.Rings[i].Z), Ring(Back(hole.Rings[i + 1].Ring), hole.Rings[i + 1].Z), false);
            if (!hole.IsThrough) Cap(new() { hole.Rings[0].Ring }, hole.Rings[0].Z, true);
        }
    }

    /// <summary>Fills an outline with holes without faces that lie over each other, which could not be cut later.</summary>
    /// <remarks>Holes in a straight row are hard to fill, so they are seen at a slant. Another one is tried where the area is not right.</remarks>
    static List<(int A, int B, int C)> Filled(List<Outline> rings)
    {
        var points = rings.SelectMany(r => r).ToList();
        double area = rings.Sum(Polygons.SignedArea), least = double.PositiveInfinity;
        var best = new List<(int, int, int)>();
        foreach (double angle in new[] { .37, 1.13, 2.21, -.71, 2.9, -1.87, .05, -2.6 })
        {
            var (sin, cos) = Math.SinCos(angle);
            List<(int A, int B, int C)> faces;
            try { faces = HoledPolygons.Triangulate(rings.ConvertAll(r => r.ConvertAll(q => (q.X * cos - q.Y * sin, q.X * sin + q.Y * cos)))); }
            catch (ArgumentException) when (angle != -2.6 || best.Count > 0) { continue; }
            double wrong = Math.Abs(faces.Sum(f => Math.Abs(Cross(points[f.A], points[f.B], points[f.C]))) / 2 - area);
            if (wrong < least) (least, best) = (wrong, faces);
            if (least < 1e-6) break;
        }
        return best;

        static double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
    }

    /// <summary>Letters that are cut into the upper side.</summary>
    /// <returns>The pockets, and what stays within letters such as "o", which has to be added as solids of its own.</returns>
    public static (List<Hole> Pockets, List<Outline> Islands) Engraved(List<Outline> letters, double top, double depth)
    {
        var (pockets, islands) = (new List<Hole>(), new List<Outline>());
        foreach (var (outline, holes) in Lettering.Grouped(letters))
        {
            var ring = Hole.Turned(outline, true);
            pockets.Add(new(new[] { (ring, top - depth), (ring, top) }, IsThrough: false));
            islands.AddRange(holes);
        }
        return (pockets, islands);
    }
}
