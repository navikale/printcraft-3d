namespace PrintCraft3D.StackableBins.Tests;

/// <summary>Letters are plain blocks; an "o" has a hole.</summary>
sealed class BlockText : ITextOutlines
{
    public IReadOnlyList<Outline> Outline(string text) => text.Where(c => c != ' ').SelectMany((c, i) => c == 'o'
        ? new[] { Outlines.Rectangle(new(i * 8, 0, 6, 10)), Outlines.Rectangle(new(i * 8 + 2, 2, 2, 6)) }
        : new[] { Outlines.Rectangle(new(i * 8, 0, 6, 10)) }).ToList();
}

/// <summary>Finds out where a mesh has material.</summary>
sealed class Probe
{
    readonly List<(int A, int B, int C)>[] cells;
    readonly TriangleMesh mesh;
    readonly double x0, y0;
    readonly int columns, rows;
    const double Cell = 4;

    public Probe(TriangleMesh mesh, int fromVertex = 0, int toVertex = int.MaxValue)
    {
        this.mesh = mesh;
        (x0, y0) = (mesh.Vertices.Min(v => v.X), mesh.Vertices.Min(v => v.Y));
        columns = (int)((mesh.Vertices.Max(v => v.X) - x0) / Cell) + 1;
        rows = (int)((mesh.Vertices.Max(v => v.Y) - y0) / Cell) + 1;
        cells = Enumerable.Range(0, columns * rows).Select(_ => new List<(int, int, int)>()).ToArray();
        foreach (var f in mesh.Faces.Where(f => f.A >= fromVertex && f.A < toVertex))
        {
            var corners = new[] { mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C] };
            for (int y = Row(corners.Min(v => v.Y)); y <= Row(corners.Max(v => v.Y)); y++)
                for (int x = Column(corners.Min(v => v.X)); x <= Column(corners.Max(v => v.X)); x++) cells[y * columns + x].Add(f);
        }
    }

    int Column(double x) => Math.Clamp((int)((x - x0) / Cell), 0, columns - 1);
    int Row(double y) => Math.Clamp((int)((y - y0) / Cell), 0, rows - 1);

    /// <summary>The heights between which there is material above a point.</summary>
    public List<(double From, double To)> Column(double x, double y)
    {
        var crossings = new List<(double Z, int Entering)>();
        if (x < x0 || y < y0 || x > x0 + columns * Cell || y > y0 + rows * Cell) return new();
        foreach (var (ia, ib, ic) in cells[Row(y) * columns + Column(x)])
        {
            var (a, b, c) = (mesh.Vertices[ia], mesh.Vertices[ib], mesh.Vertices[ic]);
            double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (Math.Abs(area) < 1e-10) continue;
            double u = ((b.X - x) * (c.Y - y) - (b.Y - y) * (c.X - x)) / area, v = ((c.X - x) * (a.Y - y) - (c.Y - y) * (a.X - x)) / area;
            if (u >= 0 && v >= 0 && u + v <= 1) crossings.Add((u * a.Z + v * b.Z + (1 - u - v) * c.Z, area < 0 ? 1 : -1));
        }
        var result = new List<(double, double)>();
        int depth = 0;
        double start = 0;
        foreach (var (z, entering) in crossings.OrderBy(q => q.Z).ThenByDescending(q => q.Entering))
        {
            if (depth == 0) start = z;
            depth += entering;
            if (depth == 0) result.Add((start, z));
        }
        return result;
    }

    public bool IsSolid(double x, double y, double z) => Column(x + 1.3e-5, y + .7e-5).Any(s => s.From < z && z < s.To);

    /// <summary>The largest height over which two meshes share space, at random places.</summary>
    public static double Interference(Probe a, Probe b, double dz = 0, int samples = 40000)
    {
        var random = new Random(7);
        double left = Math.Max(a.x0, b.x0), right = Math.Min(a.x0 + a.columns * Cell, b.x0 + b.columns * Cell), front = Math.Max(a.y0, b.y0), back = Math.Min(a.y0 + a.rows * Cell, b.y0 + b.rows * Cell);
        double worst = 0;
        if (right <= left || back <= front) return 0;
        for (int i = 0; i < samples; i++)
        {
            // Most of what can touch is near the walls.
            double x = left + random.NextDouble() * (right - left), y = front + random.NextDouble() * (back - front);
            if (i % 4 == 1) x = left + random.NextDouble() * 9;
            if (i % 4 == 2) y = front + random.NextDouble() * 9;
            if (i % 4 == 3) x = right - random.NextDouble() * 12;
            foreach (var p in a.Column(x, y))
                foreach (var q in b.Column(x, y)) worst = Math.Max(worst, Math.Min(p.To, q.To + dz) - Math.Max(p.From, q.From + dz));
        }
        return worst;
    }
}

static class MeshCheck
{
    /// <summary>Every solid must be closed and face outwards, and hang together with the others.</summary>
    /// <param name="mayBeApart">For letters, which are apart from each other.</param>
    public static void AssertPrintable(TriangleMesh mesh, string name, bool mayBeApart = false)
    {
        var starts = mesh.SolidStarts.Prepend(0).Append(mesh.Vertices.Count).ToList();
        var probes = new List<Probe>();
        for (int s = 0; s + 1 < starts.Count; s++)
        {
            var edges = new Dictionary<((long, long, long), (long, long, long)), int>();
            double volume = 0;
            int faces = 0;
            foreach (var f in mesh.Faces.Where(f => f.A >= starts[s] && f.A < starts[s + 1]))
            {
                faces++;
                var (a, b, c) = (mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C]);
                var n = V3.Cross(b, c);
                volume += (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
                foreach (var (p, q) in new[] { (Key(a), Key(b)), (Key(b), Key(c)), (Key(c), Key(a)) })
                {
                    if (p == q) continue;
                    edges[(p, q)] = edges.GetValueOrDefault((p, q)) + 1;
                    edges[(q, p)] = edges.GetValueOrDefault((q, p)) - 1;
                }
            }
            int open = edges.Values.Count(v => v != 0);
            Assert.True(open == 0, $"{name}: solid {s} of {faces} faces has {open} open edges.");
            Assert.True(volume > 0, $"{name}: solid {s} has volume {volume}.");
            probes.Add(new(mesh, starts[s], starts[s + 1]));
        }

        var joined = new HashSet<int> { 0 };
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (int s in Enumerable.Range(0, probes.Count).Where(s => !joined.Contains(s)).ToList())
                if (joined.Any(o => Touches(s, o) || Touches(o, s))) grew = joined.Add(s);
        }
        Assert.True(mayBeApart || joined.Count == probes.Count, $"{name}: solids {string.Join(", ", Enumerable.Range(0, probes.Count).Except(joined))} are loose.");

        // True if a point just inside the surface of one solid lies in the other.
        bool Touches(int s, int other)
        {
            var faces = mesh.Faces.Where(f => f.A >= starts[s] && f.A < starts[s + 1]).ToList();
            foreach (var f in faces)
            {
                var (a, b, c) = (mesh.Vertices[f.A], mesh.Vertices[f.B], mesh.Vertices[f.C]);
                var n = V3.Cross(b - a, c - a);
                double length = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                if (length < 1e-6) continue;
                foreach (var (u, v) in new[] { (.33, .33), (.9, .05), (.05, .9), (.05, .05) })
                {
                    double x = a.X + (b.X - a.X) * u + (c.X - a.X) * v - n.X / length * .02, y = a.Y + (b.Y - a.Y) * u + (c.Y - a.Y) * v - n.Y / length * .02, z = a.Z + (b.Z - a.Z) * u + (c.Z - a.Z) * v - n.Z / length * .02;
                    if (probes[other].IsSolid(x, y, z)) return true;
                }
            }
            return false;
        }
        static (long, long, long) Key(V3 v) => ((long)Math.Round(v.X * 1e5), (long)Math.Round(v.Y * 1e5), (long)Math.Round(v.Z * 1e5));
    }
}
