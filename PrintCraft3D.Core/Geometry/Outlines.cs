namespace PrintCraft3D.Geometry;

/// <summary>Operations on simple polygons of any shape. Outlines run counter-clockwise, so the inside is on the left of every edge.</summary>
public static class Outlines
{
    public static Outline Rectangle(Rect2 r) => new() { (r.X, r.Y), (r.Right, r.Y), (r.Right, r.Bottom), (r.X, r.Bottom) };

    public static Outline Ellipse(Rect2 r, int segments = 72)
    {
        var result = new Outline(segments);
        for (int i = 0; i < segments; i++)
        {
            double a = 2 * Math.PI * i / segments;
            result.Add((r.X + r.Width / 2 * (1 + Math.Cos(a)), r.Y + r.Height / 2 * (1 + Math.Sin(a))));
        }
        return result;
    }

    public static Outline Translate(Outline outline, double dx, double dy) => outline.ConvertAll(q => (q.X + dx, q.Y + dy));

    /// <summary>The outline counter-clockwise, without repeated vertices and without vertices on a straight line.</summary>
    public static Outline Clean(IReadOnlyList<(double X, double Y)> outline, double tolerance = 1e-4)
    {
        var points = outline.ToList();
        if (Polygons.SignedArea(points) < 0) points.Reverse();
        for (bool changed = true; changed && points.Count > 2;)
        {
            changed = false;
            for (int i = 0; i < points.Count && points.Count > 2; i++)
            {
                var (a, b, c) = (points[(i + points.Count - 1) % points.Count], points[i], points[(i + 1) % points.Count]);
                if (Length(a, b) > tolerance && DistanceToSegment(b, a, c) > tolerance) continue;
                points.RemoveAt(i--);
                changed = true;
            }
        }
        return points.Count < 3 ? new() : points;
    }

    /// <summary>Drops vertices that are closer than the tolerance to the simpler outline without them.</summary>
    public static Outline Simplify(Outline outline, double tolerance)
    {
        var points = Clean(outline);
        if (points.Count < 4) return points;
        // Start with two vertices that are far apart, then add the ones that stick out most.
        int far = Enumerable.Range(0, points.Count).MaxBy(i => Length(points[0], points[i]));
        var keep = new SortedSet<int> { 0, far };
        Refine(0, far);
        Refine(far, points.Count);
        return keep.Count < 3 ? points : keep.Select(i => points[i]).ToList();

        void Refine(int from, int to)
        {
            if (to - from < 2) return;
            var (a, b) = (points[from], points[to % points.Count]);
            int farthest = Enumerable.Range(from + 1, to - from - 1).MaxBy(i => DistanceToSegment(points[i], a, b));
            if (DistanceToSegment(points[farthest], a, b) <= tolerance) return;
            keep.Add(farthest);
            Refine(from, farthest);
            Refine(farthest, to);
        }
    }

    /// <summary>Moves all edges inwards, or outwards for a negative distance. See <see cref="Offset(Outline, Func{double, double, double}, bool)"/>.</summary>
    public static Outline Offset(Outline outline, double inset, bool check = true) => Offset(outline, (_, _) => inset, check);

    /// <summary>
    /// Moves each edge inwards by a distance that may depend on its inward normal. The result has one vertex for every vertex of the
    /// outline, so that bands can connect the two; where an edge shrinks to nothing, its vertices coincide.
    /// </summary>
    /// <param name="check">Return an empty outline if the result would cross itself, which means the shape is too narrow.</param>
    public static Outline Offset(Outline outline, Func<double, double, double> inset, bool check = true)
    {
        int n = outline.Count;
        if (n < 3) return new();
        var directions = new (double X, double Y)[n];
        var distances = new double[n];
        for (int i = 0; i < n; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % n]);
            double length = Length(a, b);
            if (length < 1e-9) return new();
            directions[i] = ((b.X - a.X) / length, (b.Y - a.Y) / length);
            distances[i] = inset(-directions[i].Y, directions[i].X);
        }

        // Edges move from time 0 to 1. A corner between two edges moves in a straight line until a neighboring edge vanishes.
        Corner Meet(int e, int f, (double X, double Y) at, double time)
        {
            var (u, v) = (directions[e], directions[f]);
            double cross = u.X * v.Y - u.Y * v.X;
            if (Math.Abs(cross) < 1e-7)
            {
                var move = (X: -u.Y * distances[e], Y: u.X * distances[e]);
                return new(at.X - move.X * time, at.Y - move.Y * time, move.X, move.Y);
            }
            // Solves n_e * q = c_e and n_f * q = c_f, for the positions at time 0 and for the velocity.
            (double X, double Y) Solve(double ce, double cf) => ((ce * v.X - cf * u.X) / cross, (ce * v.Y - cf * u.Y) / cross);
            double LineOf(int edge) => -directions[edge].Y * outline[edge].X + directions[edge].X * outline[edge].Y;
            var start = Solve(LineOf(e), LineOf(f));
            var speed = Solve(distances[e], distances[f]);
            return new(start.X, start.Y, speed.X, speed.Y);
        }

        var edges = Enumerable.Range(0, n).ToList();
        // corners[k] is where edges[k] starts.
        var corners = edges.Select(i => Meet((i + n - 1) % n, i, outline[i], 0)).ToList();
        double now = 0;
        while (true)
        {
            int next = -1;
            double nextTime = 1;
            for (int k = 0; k < edges.Count; k++)
            {
                var (a, b, u) = (corners[k], corners[(k + 1) % edges.Count], directions[edges[k]]);
                double length = (b.X - a.X) * u.X + (b.Y - a.Y) * u.Y, change = (b.Dx - a.Dx) * u.X + (b.Dy - a.Dy) * u.Y;
                if (change >= -1e-12) continue;
                double time = Math.Max(now, -length / change);
                if (time < nextTime) (next, nextTime) = (k, time);
            }
            if (next < 0) break;
            if (edges.Count <= 3) return new();
            now = nextTime;
            var at = corners[next].At(now);
            edges.RemoveAt(next);
            corners.RemoveAt(next);
            int after = next % edges.Count, before = (after + edges.Count - 1) % edges.Count;
            var (d, e) = (directions[edges[before]], directions[edges[after]]);
            // Two edges facing each other have met: nothing is left between them.
            if (Math.Abs(d.X * e.Y - d.Y * e.X) < 1e-7 && d.X * e.X + d.Y * e.Y < 0) return new();
            corners[after] = Meet(edges[before], edges[after], at, now);
        }

        var result = new Outline(n);
        int current = 0;
        for (int i = 0; i < n; i++)
        {
            while (current < edges.Count && edges[current] < i) current++;
            var q = corners[current % edges.Count].At(1);
            result.Add(q);
        }
        if (!check) return result;
        var distinct = Polygons.RemoveDuplicateVertices(result);
        return distinct.Count >= 3 && Polygons.SignedArea(distinct) > .01 && IsSimple(distinct) ? result : new();
    }

    readonly record struct Corner(double X, double Y, double Dx, double Dy)
    {
        public (double X, double Y) At(double time) => (X + Dx * time, Y + Dy * time);
    }

    /// <summary>True if no two edges cross or touch, apart from neighbors sharing a vertex.</summary>
    public static bool IsSimple(IReadOnlyList<(double X, double Y)> outline)
    {
        int n = outline.Count;
        if (n < 3) return false;
        for (int i = 0; i < n; i++)
            for (int j = i + 2; j < n; j++)
                if ((i != 0 || j != n - 1) && SegmentsMeet(outline[i], outline[i + 1], outline[j], outline[(j + 1) % n])) return false;
        return true;
    }

    public static bool Contains(Outline outline, (double X, double Y) q)
    {
        bool inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            var (a, b) = (outline[i], outline[j]);
            if (a.Y > q.Y != b.Y > q.Y && q.X < (b.X - a.X) * (q.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>True if the outline lies within the other one. It may reach over the edge by the tolerance.</summary>
    public static bool IsInside(Outline outline, Outline container, double tolerance)
    {
        if (outline.Count < 3 || container.Count < 3) return false;
        var core = Offset(outline, Math.Max(tolerance, 1e-4), check: false);
        return core.Count >= 3 && Contains(container, core[0]) && !EdgesMeet(core, container);
    }

    /// <summary>True if an outline lies within another one, and nowhere touches it.</summary>
    public static bool Surrounds(Outline container, Outline outline) => outline.Count >= 3 && container.Count >= 3 && Contains(container, outline[0]) && !EdgesMeet(outline, container);

    static bool EdgesMeet(Outline a, Outline b)
    {
        var area = Polygons.Bounds(a);
        for (int j = 0; j < b.Count; j++)
        {
            var (c, d) = (b[j], b[(j + 1) % b.Count]);
            if (!area.IntersectsWith(Rect2.Between(c, d))) continue;
            for (int i = 0; i < a.Count; i++)
                if (SegmentsMeet(a[i], a[(i + 1) % a.Count], c, d)) return true;
        }
        return false;
    }

    /// <summary>True if less than the distance separates the two areas, or if they overlap.</summary>
    public static bool AreCloserThan(Outline a, Outline b, double distance)
    {
        if (a.Count < 3 || b.Count < 3) return false;
        if (EdgesMeet(a, b) || Contains(a, b[0]) || Contains(b, a[0])) return true;
        if (distance <= 0) return false;
        var near = Polygons.Bounds(b).Inflate(distance);
        for (int i = 0; i < a.Count; i++)
        {
            var (p, q) = (a[i], a[(i + 1) % a.Count]);
            if (!near.IntersectsWith(Rect2.Between(p, q))) continue;
            for (int j = 0; j < b.Count; j++)
            {
                var (r, s) = (b[j], b[(j + 1) % b.Count]);
                if (Math.Min(r.X, s.X) - Math.Max(p.X, q.X) >= distance || Math.Min(p.X, q.X) - Math.Max(r.X, s.X) >= distance ||
                    Math.Min(r.Y, s.Y) - Math.Max(p.Y, q.Y) >= distance || Math.Min(p.Y, q.Y) - Math.Max(r.Y, s.Y) >= distance) continue;
                if (DistanceToSegment(p, r, s) < distance || DistanceToSegment(q, r, s) < distance || DistanceToSegment(r, p, q) < distance || DistanceToSegment(s, p, q) < distance) return true;
            }
        }
        return false;
    }

    /// <summary>The parts of an area that lie within a rectangle, largest first.</summary>
    public static List<Outline> Clip(Outline outline, Rect2 window)
    {
        IEnumerable<Outline> pieces = new[] { outline };
        pieces = pieces.SelectMany(o => Cut(o, q => q.X - window.X)).ToList();
        pieces = pieces.SelectMany(o => Cut(o, q => window.Right - q.X)).ToList();
        pieces = pieces.SelectMany(o => Cut(o, q => q.Y - window.Y)).ToList();
        pieces = pieces.SelectMany(o => Cut(o, q => window.Bottom - q.Y)).ToList();
        return pieces.Select(o => Clean(o)).Where(o => o.Count >= 3 && Polygons.Area(o) > .01).OrderByDescending(Polygons.Area).ToList();
    }

    /// <summary>Cuts an area along an axis-parallel line and returns the parts where the side is positive.</summary>
    static List<Outline> Cut(Outline outline, Func<(double X, double Y), double> side)
    {
        int n = outline.Count;
        var kept = outline.Select(q => side(q) >= 0).ToArray();
        if (kept.All(k => k)) return new() { outline };
        if (!kept.Any(k => k)) return new();

        // Follow the outline from each crossing into the kept side to the next crossing out of it.
        var chains = new List<Outline>();
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            if (kept[i] || !kept[j]) continue;
            var chain = new Outline { Crossing(outline[i], outline[j]) };
            for (; kept[j]; j = (j + 1) % n) chain.Add(outline[j]);
            chain.Add(Crossing(outline[(j + n - 1) % n], outline[j]));
            chains.Add(chain);
        }
        // Along the cutting line the area lies between the first and second crossing, the third and fourth, and so on.
        var ends = chains.SelectMany((c, k) => new[] { (Chain: k, IsStart: true, At: c[0]), (Chain: k, IsStart: false, At: c[^1]) }).OrderBy(e => e.At.X + e.At.Y).ToList();
        var following = new int[chains.Count];
        for (int i = 0; i + 1 < ends.Count; i += 2)
        {
            var (a, b) = (ends[i], ends[i + 1]);
            // Crossings in the same place can come in either order.
            if (a.IsStart == b.IsStart)
            {
                int swap = ends.FindIndex(i + 2, e => e.IsStart != a.IsStart);
                if (swap < 0) return new();
                (ends[i + 1], ends[swap]) = (ends[swap], ends[i + 1]);
                b = ends[i + 1];
            }
            if (a.IsStart) following[b.Chain] = a.Chain;
            else following[a.Chain] = b.Chain;
        }
        var result = new List<Outline>();
        var used = new bool[chains.Count];
        for (int i = 0; i < chains.Count; i++)
        {
            if (used[i]) continue;
            var piece = new Outline();
            for (int k = i; !used[k]; k = following[k])
            {
                used[k] = true;
                piece.AddRange(chains[k]);
            }
            result.Add(piece);
        }
        return result;

        (double X, double Y) Crossing((double X, double Y) a, (double X, double Y) b)
        {
            double sa = side(a), t = sa / (sa - side(b));
            return (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }
    }

    public static double Length((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    public static double DistanceToSegment((double X, double Y) q, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, squared = dx * dx + dy * dy;
        double t = squared < 1e-18 ? 0 : Math.Clamp(((q.X - a.X) * dx + (q.Y - a.Y) * dy) / squared, 0, 1);
        return Length(q, (a.X + dx * t, a.Y + dy * t));
    }

    static bool SegmentsMeet((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y)) return false;
        static double Side((double X, double Y) p, (double X, double Y) q, (double X, double Y) r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);
        double s1 = Side(a, b, c), s2 = Side(a, b, d), s3 = Side(c, d, a), s4 = Side(c, d, b);
        return (s1 <= 0 && s2 >= 0 || s1 >= 0 && s2 <= 0) && (s3 <= 0 && s4 >= 0 || s3 >= 0 && s4 <= 0);
    }
}
