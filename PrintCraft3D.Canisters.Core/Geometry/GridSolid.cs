using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>
/// A solid made of rings with equally many points, each joined to the next. That keeps any surface closed, however rough.
/// Rings go from the underside outwards, up the outside, and back down on the inside.
/// </summary>
sealed class GridSolid
{
    readonly List<V3[]> rings = new();
    readonly List<Func<double, double, double>?> surfaces = new();
    readonly double[] angles;
    readonly int points;
    readonly List<(double X, double Y, IReadOnlyList<(double Radius, double Z)> Profile, bool IsThrough)> openings = new();
    (int Outside, int Inside, Action<TriangleMesh, int> Build)? band;

    /// <param name="angles">Where the points of a ring are.</param>
    public GridSolid(double[] angles) => (this.angles, points) = (angles, angles.Length);
    public GridSolid(int points) : this(Enumerable.Range(0, points).Select(i => 2 * Math.PI * i / points).ToArray()) { }

    /// <summary>Number of rings so far.</summary>
    public int Count => rings.Count;

    /// <summary>Leaves out the faces after two rings, one on the way up and one on the way down, for others that are built in their place.</summary>
    /// <param name="build">Gets the mesh and the first vertex of the first ring.</param>
    public void Replace(int outside, int inside, Action<TriangleMesh, int> build) => band = (outside, inside, build);

    /// <summary>Leaves a round opening in the underside, which must be level.</summary>
    /// <param name="profile">From the underside up.</param>
    /// <param name="isThrough">True if it ends in the last ring, which must be level too.</param>
    public void Open(double x, double y, IReadOnlyList<(double Radius, double Z)> profile, bool isThrough) => openings.Add((x, y, profile, isThrough));

    /// <summary>Adds a level ring of a surface, given as the radius at an angle and a height. Edges that run across the grid stay sharp.</summary>
    /// <param name="turn">Added to the angle of every point.</param>
    public void Ring(Func<double, double, double> surface, double z, double turn = 0)
    {
        Ring(a => (surface(a, z), z), turn);
        surfaces[^1] = surface;
    }

    public void Ring(Func<double, (double Radius, double Z)> at, double turn = 0)
    {
        var ring = new V3[points];
        for (int i = 0; i < points; i++)
        {
            double angle = angles[i] + turn;
            var (r, z) = at(angle);
            ring[i] = new(r * Math.Cos(angle), r * Math.Sin(angle), z);
        }
        rings.Add(ring);
        surfaces.Add(null);
    }

    public void Ring(double radius, double z) => Ring(_ => (radius, z));

    /// <summary>Adds the solid to a mesh.</summary>
    /// <param name="isTube">Joins the last ring to the first. Otherwise both are closed in the middle.</param>
    public void AddTo(TriangleMesh mesh, bool isTube)
    {
        int first = mesh.Vertices.Count;
        if (first > 0) mesh.SolidStarts.Add(first);
        foreach (var ring in rings) mesh.Vertices.AddRange(ring);
        for (int r = 0; r < rings.Count - (isTube ? 0 : 1); r++)
        {
            if (r == band?.Outside || r == band?.Inside) continue;
            int a = first + r * points, b = first + (r + 1) % rings.Count * points;
            for (int i = 0; i < points; i++)
            {
                int k = (i + 1) % points;
                if (surfaces[r] is { } surface && ReferenceEquals(surface, surfaces[(r + 1) % rings.Count]) && IsOtherWay(surface, a + i, a + k, b + k, b + i))
                {
                    Face(a + i, a + k, b + i);
                    Face(a + k, b + k, b + i);
                    continue;
                }
                Face(a + i, a + k, b + k);
                Face(a + i, b + k, b + i);
            }
        }
        band?.Build(mesh, first);
        if (isTube) return;
        if (openings.Count > 0)
        {
            CloseAroundOpenings();
            return;
        }
        int bottom = mesh.Vertices.Count, last = first + (rings.Count - 1) * points;
        mesh.Vertices.Add(new(0, 0, rings[0].Average(v => v.Z)));
        mesh.Vertices.Add(new(0, 0, rings[^1].Average(v => v.Z)));
        for (int i = 0; i < points; i++)
        {
            int k = (i + 1) % points;
            Face(bottom, first + k, first + i);
            Face(bottom + 1, last + i, last + k);
        }

        void CloseAroundOpenings()
        {
            const int around = 48;
            var (low, high) = (new List<int>(), new List<int>());
            foreach (var (x, y, profile, isThrough) in openings)
            {
                int start = mesh.Vertices.Count;
                foreach (var (r, z) in profile) mesh.Vertices.AddRange(Enumerable.Range(0, around).Select(i => 2 * Math.PI * i / around).Select(a => new V3(x + r * Math.Cos(a), y + r * Math.Sin(a), z)));
                for (int j = 0; j + 1 < profile.Count; j++)
                    for (int i = 0; i < around; i++)
                    {
                        int k = (i + 1) % around, a = start + j * around;
                        Face(a + i, a + around + k, a + k);
                        Face(a + i, a + around + i, a + around + k);
                    }
                low.Add(start);
                int end = start + (profile.Count - 1) * around;
                if (isThrough)
                {
                    high.Add(end);
                    continue;
                }
                int middle = mesh.Vertices.Count;
                mesh.Vertices.Add(new(x, y, profile[^1].Z));
                for (int i = 0; i < around; i++) Face(middle, end + (i + 1) % around, end + i);
            }
            Close(first, low, isUp: false);
            Close(first + (rings.Count - 1) * points, high, isUp: true);

            void Close(int ring, List<int> holes, bool isUp)
            {
                var indices = new List<int[]> { Enumerable.Range(ring, points).ToArray() };
                indices.AddRange(holes.Select(h => Enumerable.Range(0, around).Select(i => h + around - 1 - i).ToArray()));
                var flat = indices.SelectMany(i => i).ToArray();
                foreach (var (a, b, c) in HoledPolygons.Triangulate(indices.ConvertAll(r => r.Select(i => (mesh.Vertices[i].X, mesh.Vertices[i].Y)).ToList())))
                    if (isUp) Face(flat[a], flat[b], flat[c]);
                    else Face(flat[a], flat[c], flat[b]);
            }
        }

        // True if the diagonal from p1 to p3 is closer to the surface than the one from p0 to p2.
        bool IsOtherWay(Func<double, double, double> surface, int p0, int p1, int p2, int p3)
        {
            var (v0, v1, v2, v3) = (mesh.Vertices[p0], mesh.Vertices[p1], mesh.Vertices[p2], mesh.Vertices[p3]);
            double x = (v0.X + v2.X) / 2, y = (v0.Y + v2.Y) / 2, u = (v1.X + v3.X) / 2, v = (v1.Y + v3.Y) / 2, wanted = surface(Math.Atan2(y, x), (v0.Z + v2.Z) / 2);
            return Math.Abs(Math.Sqrt(u * u + v * v) - wanted) < Math.Abs(Math.Sqrt(x * x + y * y) - wanted) - 1e-6;
        }

        void Face(int a, int b, int c) => mesh.Faces.Add((a, b, c));
    }

    /// <summary>Adds a closed plate, given by the points of a grid on both of its sides.</summary>
    /// <param name="at">Gets the side, -1 or 1, and the place in the grid.</param>
    public static void Slab(TriangleMesh mesh, int columns, int rows, Func<int, int, int, V3> at)
    {
        int first = mesh.Vertices.Count, face = mesh.Faces.Count;
        if (first > 0) mesh.SolidStarts.Add(first);
        foreach (int side in new[] { -1, 1 }) for (int j = 0; j < rows; j++) for (int i = 0; i < columns; i++) mesh.Vertices.Add(at(side, i, j));
        int P(int side, int i, int j) => first + side * columns * rows + j * columns + i;
        void Quad(int a, int b, int c, int d)
        {
            mesh.Faces.Add((a, b, c));
            mesh.Faces.Add((a, c, d));
        }
        for (int j = 0; j + 1 < rows; j++)
        {
            for (int i = 0; i + 1 < columns; i++)
            {
                Quad(P(0, i, j), P(0, i + 1, j), P(0, i + 1, j + 1), P(0, i, j + 1));
                Quad(P(1, i, j), P(1, i, j + 1), P(1, i + 1, j + 1), P(1, i + 1, j));
            }
            Quad(P(0, 0, j), P(0, 0, j + 1), P(1, 0, j + 1), P(1, 0, j));
            Quad(P(0, columns - 1, j), P(1, columns - 1, j), P(1, columns - 1, j + 1), P(0, columns - 1, j + 1));
        }
        for (int i = 0; i + 1 < columns; i++)
        {
            Quad(P(0, i, 0), P(1, i, 0), P(1, i + 1, 0), P(0, i + 1, 0));
            Quad(P(0, i, rows - 1), P(0, i + 1, rows - 1), P(1, i + 1, rows - 1), P(1, i, rows - 1));
        }
        // Which side faces outwards depends on the direction of the plate.
        double volume = 0;
        for (int i = face; i < mesh.Faces.Count; i++)
        {
            var (a, b, c) = mesh.Faces[i];
            var (p, n) = (mesh.Vertices[a], V3.Cross(mesh.Vertices[b], mesh.Vertices[c]));
            volume += p.X * n.X + p.Y * n.Y + p.Z * n.Z;
        }
        if (volume < 0) for (int i = face; i < mesh.Faces.Count; i++) mesh.Faces[i] = (mesh.Faces[i].A, mesh.Faces[i].C, mesh.Faces[i].B);
    }
}
