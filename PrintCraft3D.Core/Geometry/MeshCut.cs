namespace PrintCraft3D.Geometry;

/// <summary>Takes boxes out of meshes that are made of closed solids. What is left are closed solids again, which reach into each other.</summary>
public static class MeshCut
{
    const double Overlap = .3;

    /// <param name="box">Seen from above.</param>
    /// <param name="bottom">Height at which the box begins. It is open above.</param>
    public static TriangleMesh Without(TriangleMesh mesh, Rect2 box, double bottom) => Without(mesh, new V3(box.X, box.Y, bottom), new V3(box.Right, box.Bottom, double.PositiveInfinity));

    /// <param name="low">The lowest corner of the box.</param>
    /// <param name="high">The highest corner of the box.</param>
    public static TriangleMesh Without(TriangleMesh mesh, V3 low, V3 high)
    {
        var result = new TriangleMesh();
        var starts = mesh.SolidStarts.Prepend(0).Append(mesh.Vertices.Count).Distinct().ToList();
        for (int s = 0; s + 1 < starts.Count; s++)
        {
            var solid = mesh.Faces.Where(f => f.A >= starts[s] && f.A < starts[s + 1]).Select(f => (mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C])).ToList();
            if (solid.Count == 0) continue;
            var corners = solid.SelectMany(t => new[] { t.Item1, t.Item2, t.Item3 }).ToList();
            if (corners.Max(v => v.X) <= low.X || corners.Min(v => v.X) >= high.X || corners.Max(v => v.Y) <= low.Y || corners.Min(v => v.Y) >= high.Y || corners.Max(v => v.Z) <= low.Z || corners.Min(v => v.Z) >= high.Z)
            {
                Append(solid);
                continue;
            }
            Append(Below(solid, 0, low.X));
            Append(Above(solid, 0, high.X));
            var band = Below(Above(solid, 0, low.X - Overlap), 0, high.X + Overlap);
            Append(Below(band, 1, low.Y));
            Append(Above(band, 1, high.Y));
            var middle = Below(Above(band, 1, low.Y - Overlap), 1, high.Y + Overlap);
            if (corners.Min(v => v.Z) < low.Z) Append(Below(middle, 2, low.Z));
            if (corners.Max(v => v.Z) > high.Z) Append(Above(middle, 2, high.Z));
        }
        return result;

        void Append(List<(V3 A, V3 B, V3 C)> solid)
        {
            if (solid.Count == 0) return;
            if (result.Vertices.Count > 0) result.SolidStarts.Add(result.Vertices.Count);
            foreach (var (a, b, c) in solid) result.Add(a, b, c);
        }
    }

    /// <summary>The part of a mesh within an upright box that is open below and above.</summary>
    /// <param name="box">Seen from above.</param>
    public static TriangleMesh Within(TriangleMesh mesh, Rect2 box)
    {
        var result = new TriangleMesh();
        var starts = mesh.SolidStarts.Prepend(0).Append(mesh.Vertices.Count).Distinct().ToList();
        for (int s = 0; s + 1 < starts.Count; s++)
        {
            var solid = mesh.Faces.Where(f => f.A >= starts[s] && f.A < starts[s + 1]).Select(f => (A: mesh.Vertices[f.A], B: mesh.Vertices[f.B], C: mesh.Vertices[f.C])).ToList();
            foreach (var (axis, low, high) in new[] { (0, box.X, box.Right), (1, box.Y, box.Bottom) })
            {
                double Of(V3 v) => axis == 0 ? v.X : v.Y;
                if (solid.Any(t => Math.Min(Of(t.A), Math.Min(Of(t.B), Of(t.C))) < low)) solid = Above(solid, axis, low);
                if (solid.Any(t => Math.Max(Of(t.A), Math.Max(Of(t.B), Of(t.C))) > high)) solid = Below(solid, axis, high);
            }
            if (solid.Count == 0) continue;
            if (result.Vertices.Count > 0) result.SolidStarts.Add(result.Vertices.Count);
            foreach (var (a, b, c) in solid) result.Add(a, b, c);
        }
        return result;
    }

    static List<(V3 A, V3 B, V3 C)> Above(List<(V3 A, V3 B, V3 C)> solid, int axis, double at) => Keep(solid, axis, at, 1);
    static List<(V3 A, V3 B, V3 C)> Below(List<(V3 A, V3 B, V3 C)> solid, int axis, double at) => Keep(solid, axis, at, -1);

    /// <summary>The part of a closed solid on one side of a plane, closed again.</summary>
    static List<(V3 A, V3 B, V3 C)> Keep(List<(V3 A, V3 B, V3 C)> solid, int axis, double at, int side)
    {
        double Of(V3 v) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
        // The plane goes through no corner, so every triangle is either cut in two edges or not at all.
        while (solid.Any(t => Math.Abs(Of(t.A) - at) < 1e-4 || Math.Abs(Of(t.B) - at) < 1e-4 || Math.Abs(Of(t.C) - at) < 1e-4)) at += 2.7e-4;
        bool IsKept(V3 v) => (Of(v) - at) * side > 0;
        var result = new List<(V3, V3, V3)>();
        var next = new Dictionary<V3, Stack<V3>>();
        var crossings = new List<V3>();
        foreach (var (a, b, c) in solid)
        {
            int count = (IsKept(a) ? 1 : 0) + (IsKept(b) ? 1 : 0) + (IsKept(c) ? 1 : 0);
            if (count == 3) result.Add((a, b, c));
            if (count is 0 or 3) continue;
            // The corner that is alone on its side comes first.
            var (p, q, r) = IsKept(a) == (count == 1) && IsKept(b) == IsKept(c) ? (a, b, c) : IsKept(b) == (count == 1) && IsKept(a) == IsKept(c) ? (b, c, a) : (c, a, b);
            var (u, v) = (Crossing(p, q), Crossing(p, r));
            if (count == 1) result.Add((p, u, v));
            else result.AddRange(new[] { (u, q, r), (u, r, v) });
            // The open edge of what is left goes from u to v, or back.
            if (u == v) continue;
            var (from, to) = count == 1 ? (v, u) : (u, v);
            if (!next.TryGetValue(from, out var following)) next[from] = following = new();
            following.Push(to);
        }

        // Closes the openings. The edges of the cap run against those of the faces beside it.
        var loops = new List<Outline>();
        while (next.Count > 0)
        {
            var loop = new Outline();
            var start = next.Keys.First();
            for (var v = start; next.TryGetValue(v, out var following);)
            {
                loop.Add(Flat(v));
                (var here, v) = (v, following.Pop());
                if (following.Count == 0) next.Remove(here);
                if (v == start) break;
            }
            if (loop.Count >= 3) loops.Add(loop);
        }
        foreach (var (outline, holes) in Lettering.Grouped(loops))
        {
            var rings = holes.Select(h => Turned(h, false)).Prepend(Turned(outline, true)).ToList();
            var points = rings.SelectMany(r => r).ToList();
            foreach (var (a, b, c) in HoledPolygons.Triangulate(rings)) result.Add(side < 0 ? (Solid(points[a]), Solid(points[b]), Solid(points[c])) : (Solid(points[a]), Solid(points[c]), Solid(points[b])));
        }
        return result;

        // Always from the same end, so both triangles at an edge get the same point.
        V3 Crossing(V3 p, V3 q)
        {
            if (Of(p) > Of(q)) (p, q) = (q, p);
            double t = (at - Of(p)) / (Of(q) - Of(p)), x = p.X + (q.X - p.X) * t, y = p.Y + (q.Y - p.Y) * t, z = p.Z + (q.Z - p.Z) * t;
            var point = axis switch { 0 => new V3(at, y, z), 1 => new(x, at, z), _ => new(x, y, at) };
            // Points that are as good as the same become one, since faces between them would be lost.
            foreach (var other in crossings) if (Math.Abs(other.X - point.X) + Math.Abs(other.Y - point.Y) + Math.Abs(other.Z - point.Z) < 5e-5) return other;
            crossings.Add(point);
            return point;
        }
        // Seen against the axis, so that turning to the left faces along it.
        (double X, double Y) Flat(V3 v) => axis switch { 0 => (v.Y, v.Z), 1 => (v.Z, v.X), _ => (v.X, v.Y) };
        V3 Solid((double X, double Y) q) => axis switch { 0 => new(at, q.X, q.Y), 1 => new(q.Y, at, q.X), _ => new(q.X, q.Y, at) };
        static Outline Turned(Outline o, bool isLeft) => Polygons.SignedArea(o) > 0 == isLeft ? o : Enumerable.Reverse(o).ToList();
    }
}
