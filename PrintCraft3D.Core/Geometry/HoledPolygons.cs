namespace PrintCraft3D.Geometry;

/// <summary>Triangulates polygons with holes. No vertex is ever left out, so solids built from the triangles stay closed.</summary>
public static class HoledPolygons
{
    /// <param name="rings">The counter-clockwise outer boundary, followed by clockwise holes that touch neither it nor each other.</param>
    /// <returns>Counter-clockwise triangles. Indices count through all rings in order.</returns>
    public static List<(int A, int B, int C)> Triangulate(IReadOnlyList<Outline> rings) => new EarClipper(rings).Run();

    /// <summary>Ear clipping on a linked list, with holes joined to the boundary by bridges.</summary>
    sealed class EarClipper
    {
        readonly List<(double X, double Y)> at = new();
        // A bridge visits its two vertices twice, so several nodes can stand for one vertex.
        readonly List<int> vertex = new(), previous = new(), next = new();
        readonly int start;
        List<int>[] cells = Array.Empty<List<int>>();
        double cellSize, minX, minY;
        int columns, rows;

        public EarClipper(IReadOnlyList<Outline> rings)
        {
            var first = new List<int>();
            foreach (var ring in rings)
            {
                int offset = vertex.Count;
                first.Add(offset);
                for (int i = 0; i < ring.Count; i++)
                {
                    at.Add(ring[i]);
                    vertex.Add(offset + i);
                    previous.Add(offset + (i + ring.Count - 1) % ring.Count);
                    next.Add(offset + (i + 1) % ring.Count);
                }
            }
            start = 0;
            // From left to right, so that whatever a hole sees on its left is joined already.
            var holes = Enumerable.Range(1, Math.Max(0, rings.Count - 1)).Where(r => rings[r].Count >= 3)
                .Select(r => Enumerable.Range(first[r], rings[r].Count).MinBy(i => (at[i].X, at[i].Y)));
            foreach (int hole in holes.OrderBy(i => at[i].X).ThenBy(i => at[i].Y).ToList()) Join(FindBridge(hole), hole);
        }

        (double X, double Y) P(int node) => at[vertex[node]];

        static double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        double Turn(int node) => Cross(P(previous[node]), P(node), P(next[node]));

        static bool InTriangle((double X, double Y) q, (double X, double Y) a, (double X, double Y) b, (double X, double Y) c)
        {
            const double tolerance = 1e-10;
            return Cross(a, b, q) >= -tolerance && Cross(b, c, q) >= -tolerance && Cross(c, a, q) >= -tolerance;
        }

        /// <summary>Finds a node that can be seen from the leftmost vertex of a hole.</summary>
        int FindBridge(int hole)
        {
            var h = P(hole);
            int best = -1;
            double reach = double.NegativeInfinity;
            int node = start;
            do
            {
                var (a, b) = (P(node), P(next[node]));
                if (a.Y >= h.Y && b.Y <= h.Y && a.Y != b.Y)
                {
                    double x = a.X + (h.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                    if (x <= h.X && x > reach) (reach, best) = (x, a.X < b.X ? node : next[node]);
                }
                node = next[node];
            } while (node != start);
            if (best < 0) throw new ArgumentException("A hole lies outside of the polygon.");

            // The end of the edge that was hit may be hidden behind other vertices. The one with the flattest line of sight is not.
            var m = P(best);
            var hit = (reach, h.Y);
            var (a1, c1) = h.Y < m.Y ? (h, hit) : (hit, h);
            double flattest = double.PositiveInfinity;
            node = start;
            do
            {
                var q = P(node);
                if (q.X <= h.X && q.X >= m.X && q.X != h.X && (InTriangle(q, a1, m, c1) || InTriangle(q, c1, m, a1)) && Sees(node, h))
                {
                    double slope = Math.Abs(h.Y - q.Y) / (h.X - q.X);
                    if (slope < flattest || slope == flattest && q.X > P(best).X) (flattest, best) = (slope, node);
                }
                node = next[node];
            } while (node != start);
            return best;
        }

        /// <summary>True if the line from the node to the point starts inside the polygon.</summary>
        bool Sees(int node, (double X, double Y) q)
        {
            var (p, before, after) = (P(node), P(previous[node]), P(next[node]));
            return Cross(before, p, after) > 0
                ? Cross(p, q, after) <= 0 && Cross(p, before, q) <= 0
                : Cross(p, q, before) > 0 || Cross(p, after, q) > 0;
        }

        void Join(int a, int b)
        {
            int a2 = Copy(a), b2 = Copy(b), afterA = next[a], beforeB = previous[b];
            Link(a, b);
            Link(a2, afterA);
            Link(b2, a2);
            Link(beforeB, b2);

            int Copy(int node)
            {
                vertex.Add(vertex[node]);
                previous.Add(-1);
                next.Add(-1);
                return vertex.Count - 1;
            }
        }

        void Link(int a, int b) => (next[a], previous[b]) = (b, a);

        public List<(int A, int B, int C)> Run()
        {
            var result = new List<(int, int, int)>();
            int left = vertex.Count;
            if (left < 3) return result;
            Index();
            int node = start, misses = 0, pass = 0;
            while (left > 3)
            {
                if (IsEar(node, pass))
                {
                    var (before, after) = (previous[node], next[node]);
                    result.Add((vertex[before], vertex[node], vertex[after]));
                    Link(before, after);
                    next[node] = -1;
                    left--;
                    // Skipping one vertex keeps the triangles from fanning out into slivers.
                    node = next[after];
                    (misses, pass) = (0, 0);
                    continue;
                }
                node = next[node];
                if (++misses <= left) continue;
                misses = 0;
                pass++;
            }
            result.Add((vertex[previous[node]], vertex[node], vertex[next[node]]));
            return result;
        }

        /// <param name="pass">0 for proper ears, 1 for vertices on a straight line, 2 for the best that is left, 3 for anything.</param>
        bool IsEar(int node, int pass)
        {
            double turn = Turn(node);
            if (pass > 0) return pass switch { 1 => Math.Abs(turn) <= 1e-9, 2 => turn > 0, _ => true };
            return turn > 1e-9 && !HasVertexInside(node);
        }

        bool HasVertexInside(int node)
        {
            var (a, b, c) = (P(previous[node]), P(node), P(next[node]));
            var (x0, y0) = Cell(Math.Min(a.X, Math.Min(b.X, c.X)), Math.Min(a.Y, Math.Min(b.Y, c.Y)));
            var (x1, y1) = Cell(Math.Max(a.X, Math.Max(b.X, c.X)), Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    foreach (int other in cells[y * columns + x])
                    {
                        if (next[other] < 0) continue;
                        var q = P(other);
                        if (q != a && q != b && q != c && InTriangle(q, a, b, c) && Turn(other) <= 1e-9) return true;
                    }
            return false;
        }

        void Index()
        {
            (minX, minY) = (at.Min(q => q.X), at.Min(q => q.Y));
            double width = Math.Max(1e-6, at.Max(q => q.X) - minX), height = Math.Max(1e-6, at.Max(q => q.Y) - minY);
            cellSize = Math.Max(Math.Sqrt(width * height / at.Count) * 2, Math.Max(width, height) / 512);
            (columns, rows) = ((int)(width / cellSize) + 1, (int)(height / cellSize) + 1);
            cells = new List<int>[columns * rows];
            for (int i = 0; i < cells.Length; i++) cells[i] = new();
            for (int i = 0; i < vertex.Count; i++)
            {
                var (x, y) = Cell(P(i).X, P(i).Y);
                cells[y * columns + x].Add(i);
            }
        }

        (int X, int Y) Cell(double x, double y) => (Math.Clamp((int)((x - minX) / cellSize), 0, columns - 1), Math.Clamp((int)((y - minY) / cellSize), 0, rows - 1));
    }
}
