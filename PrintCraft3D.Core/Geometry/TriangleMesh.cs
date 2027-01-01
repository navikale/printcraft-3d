namespace PrintCraft3D.Geometry;

public readonly record struct V3(double X, double Y, double Z)
{
    public static V3 Cross(V3 a, V3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
}

public sealed class TriangleMesh
{
    public List<V3> Vertices { get; } = new();
    public List<(int A, int B, int C)> Faces { get; } = new();

    /// <summary>First vertex of every closed solid after the first; solids may overlap.</summary>
    public List<int> SolidStarts { get; } = new();

    /// <summary>Adds a triangle, unless two of its corners coincide. Without a thin triangle, its neighbors would no longer share edges.</summary>
    public void Add(V3 a, V3 b, V3 c)
    {
        static bool Coincide(V3 p, V3 q) => Math.Abs(p.X - q.X) < 1e-6 && Math.Abs(p.Y - q.Y) < 1e-6 && Math.Abs(p.Z - q.Z) < 1e-6;
        if (Coincide(a, b) || Coincide(b, c) || Coincide(c, a)) return;
        int i = Vertices.Count;
        Vertices.Add(a);
        Vertices.Add(b);
        Vertices.Add(c);
        Faces.Add((i, i + 1, i + 2));
    }

    /// <summary>Adds the solids of another mesh.</summary>
    public void Append(TriangleMesh other)
    {
        if (other.Vertices.Count == 0) return;
        int first = Vertices.Count;
        if (first > 0) SolidStarts.Add(first);
        SolidStarts.AddRange(other.SolidStarts.Where(s => s > 0).Select(s => s + first));
        Vertices.AddRange(other.Vertices);
        Faces.AddRange(other.Faces.Select(q => (q.A + first, q.B + first, q.C + first)));
    }

    /// <summary>Adds a flat polygon facing up, or down for the underside of a solid.</summary>
    public void AddCap(Outline polygon, double z, bool facingDown)
    {
        foreach (var f in Polygons.Triangulate(polygon))
        {
            V3 At(int i) => new(polygon[i].X, polygon[i].Y, z);
            if (facingDown) Add(At(f.A), At(f.C), At(f.B));
            else Add(At(f.A), At(f.B), At(f.C));
        }
    }

    /// <summary>Adds the band between two rings with the same number of points.</summary>
    /// <param name="reverse">Turns the surface to the other side, for walls seen from within the ring.</param>
    public void AddBand(IReadOnlyList<V3> from, IReadOnlyList<V3> to, bool reverse)
    {
        for (int i = 0; i < from.Count; i++)
        {
            int j = (i + 1) % from.Count;
            if (reverse)
            {
                Add(from[i], to[j], from[j]);
                Add(from[i], to[i], to[j]);
            }
            else
            {
                Add(from[i], from[j], to[j]);
                Add(from[i], to[j], to[i]);
            }
        }
    }

    /// <summary>Adds an upright prism as a separate closed solid.</summary>
    public void AddPrism(Outline polygon, double z0, double z1)
    {
        if (polygon.Count < 3 || z1 <= z0) return;
        SolidStarts.Add(Vertices.Count);
        var points = polygon.ToList();
        if (Polygons.SignedArea(points) < 0) points.Reverse();
        AddCap(points, z0, true);
        AddCap(points, z1, false);
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var c = points[(i + 1) % points.Count];
            V3 a0 = new(a.X, a.Y, z0), c0 = new(c.X, c.Y, z0), a1 = new(a.X, a.Y, z1), c1 = new(c.X, c.Y, z1);
            Add(a0, c0, c1);
            Add(a0, c1, a1);
        }
    }
}
