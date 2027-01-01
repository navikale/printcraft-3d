using System.Globalization;
using System.IO;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Infrastructure;

/// <summary>Reads closed shapes from a text DXF drawing. Separate lines and arcs are joined where their ends meet.</summary>
static class DxfOutlines
{
    const double JoinTolerance = .05, ArcStep = Math.PI / 48;

    sealed class Entity
    {
        public string Type = "";
        public List<(int Code, string Value)> Values = new();
        public double Number(int code, double otherwise = 0) => Values.Where(v => v.Code == code).Select(v => ToNumber(v.Value)).DefaultIfEmpty(otherwise).First();
        public List<double> All(int code) => Values.Where(v => v.Code == code).Select(v => ToNumber(v.Value)).ToList();
        public bool IsClosed => ((int)Number(70) & 1) != 0;
    }

    static double ToNumber(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value
        : throw new InvalidDataException("This is not a valid DXF file.");

    public static List<Outline> Read(IEnumerable<string> lines)
    {
        var (entities, scale) = Parse(lines);
        var closed = new List<Outline>();
        var open = new List<Outline>();
        for (int i = 0; i < entities.Count; i++)
        {
            var e = entities[i];
            var path = new Outline();
            bool isClosed = false;
            switch (e.Type)
            {
                case "LINE": path = new() { (e.Number(10), e.Number(20)), (e.Number(11), e.Number(21)) }; break;
                case "CIRCLE": (path, isClosed) = (Arc(e, 0, 2 * Math.PI), true); break;
                case "ARC":
                    double from = e.Number(50) * Math.PI / 180, to = e.Number(51) * Math.PI / 180;
                    path = Arc(e, from, to > from ? to : to + 2 * Math.PI);
                    break;
                case "ELLIPSE": (path, isClosed) = Ellipse(e); break;
                case "SPLINE": (path, isClosed) = (Spline(e), e.IsClosed); break;
                case "LWPOLYLINE": (path, isClosed) = (Bulged(LightVertices(e), e.IsClosed), e.IsClosed); break;
                case "POLYLINE":
                    var vertices = new List<(double, double, double)>();
                    for (; i + 1 < entities.Count && entities[i + 1].Type == "VERTEX"; i++) vertices.Add((entities[i + 1].Number(10), entities[i + 1].Number(20), entities[i + 1].Number(42)));
                    (path, isClosed) = (Bulged(vertices, e.IsClosed), e.IsClosed);
                    break;
            }
            path = path.ConvertAll(q => (q.X * scale, q.Y * scale));
            if (path.Count < 2) continue;
            if (isClosed || path.Count > 2 && Outlines.Length(path[0], path[^1]) <= JoinTolerance) closed.Add(path);
            else open.Add(path);
        }
        closed.AddRange(Join(open));
        return closed;
    }

    static (List<Entity> Entities, double Scale) Parse(IEnumerable<string> lines)
    {
        var entities = new List<Entity>();
        double scale = 1;
        string section = "", variable = "";
        Entity? current = null;
        bool namesSection = false;
        using var e = lines.GetEnumerator();
        while (e.MoveNext())
        {
            if (!int.TryParse(e.Current.Trim(), out int code) || !e.MoveNext())
            {
                if (entities.Count == 0) throw new InvalidDataException("This is not a text DXF file. Save it as ASCII DXF.");
                break;
            }
            var value = e.Current.Trim();
            if (code == 0)
            {
                current = null;
                namesSection = value == "SECTION";
                if (value == "ENDSEC") section = "";
                else if (section == "ENTITIES") entities.Add(current = new() { Type = value });
            }
            else if (code == 2 && namesSection) (section, namesSection) = (value, false);
            else if (section == "HEADER" && code == 9) variable = value;
            else if (section == "HEADER" && code == 70 && variable == "$INSUNITS") scale = value switch { "1" => 25.4, "2" => 304.8, "5" => 10, "6" => 1000, _ => 1 };
            else current?.Values.Add((code, value));
        }
        return (entities, scale);
    }

    static Outline Sweep(double from, double to, Func<double, (double, double)> at)
    {
        int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(to - from) / ArcStep));
        return Enumerable.Range(0, steps + 1).Select(i => at(from + (to - from) * i / steps)).ToList();
    }

    static Outline Arc(Entity e, double from, double to) => Sweep(from, to, a => (e.Number(10) + e.Number(40) * Math.Cos(a), e.Number(20) + e.Number(40) * Math.Sin(a)));

    static (Outline Path, bool IsClosed) Ellipse(Entity e)
    {
        double x = e.Number(11), y = e.Number(21), ratio = e.Number(40, 1), from = e.Number(41), to = e.Number(42, 2 * Math.PI);
        if (to <= from) to += 2 * Math.PI;
        return (Sweep(from, to, a => (e.Number(10) + x * Math.Cos(a) - y * ratio * Math.Sin(a), e.Number(20) + y * Math.Cos(a) + x * ratio * Math.Sin(a))), to - from > 2 * Math.PI - 1e-4);
    }

    static List<(double, double, double)> LightVertices(Entity e)
    {
        var result = new List<(double X, double Y, double Bulge)>();
        foreach (var (code, value) in e.Values)
            if (code == 10) result.Add((ToNumber(value), 0, 0));
            else if (code == 20 && result.Count > 0) result[^1] = result[^1] with { Y = ToNumber(value) };
            else if (code == 42 && result.Count > 0) result[^1] = result[^1] with { Bulge = ToNumber(value) };
        return result;
    }

    /// <summary>A polyline whose segments may be arcs. The bulge is the tangent of a quarter of the arc's angle.</summary>
    static Outline Bulged(List<(double X, double Y, double Bulge)> vertices, bool isClosed)
    {
        var path = new Outline();
        for (int i = 0; i < vertices.Count; i++)
        {
            var (a, b) = (vertices[i], vertices[(i + 1) % vertices.Count]);
            path.Add((a.X, a.Y));
            if (Math.Abs(a.Bulge) < 1e-6 || i == vertices.Count - 1 && !isClosed) continue;
            double offset = (1 / a.Bulge - a.Bulge) / 4, cx = (a.X + b.X) / 2 - (b.Y - a.Y) * offset, cy = (a.Y + b.Y) / 2 + (b.X - a.X) * offset;
            double radius = Outlines.Length((cx, cy), (a.X, a.Y)), start = Math.Atan2(a.Y - cy, a.X - cx);
            path.AddRange(Sweep(start, start + 4 * Math.Atan(a.Bulge), t => (cx + radius * Math.Cos(t), cy + radius * Math.Sin(t))).Skip(1).SkipLast(1));
        }
        return path;
    }

    static Outline Spline(Entity e)
    {
        int degree = (int)e.Number(71, 3);
        var (xs, ys, knots, weights) = (e.All(10), e.All(20), e.All(40), e.All(41));
        int n = Math.Min(xs.Count, ys.Count);
        if (degree < 1 || n <= degree || knots.Count < n + degree + 1) return new();
        if (weights.Count != n) weights = Enumerable.Repeat(1.0, n).ToList();
        int steps = Math.Min(2000, 16 * n);
        double low = knots[degree], high = knots[n];
        return Enumerable.Range(0, steps + 1).Select(i => At(low + (high - low) * i / steps)).ToList();

        // De Boor's algorithm.
        (double, double) At(double t)
        {
            int k = degree;
            while (k < n - 1 && t >= knots[k + 1]) k++;
            var d = Enumerable.Range(0, degree + 1).Select(j => k - degree + j).Select(j => (X: xs[j] * weights[j], Y: ys[j] * weights[j], W: weights[j])).ToArray();
            for (int r = 1; r <= degree; r++)
                for (int j = degree; j >= r; j--)
                {
                    double from = knots[j + k - degree], span = knots[j + 1 + k - r] - from, u = span <= 0 ? 0 : (t - from) / span;
                    d[j] = (d[j - 1].X + (d[j].X - d[j - 1].X) * u, d[j - 1].Y + (d[j].Y - d[j - 1].Y) * u, d[j - 1].W + (d[j].W - d[j - 1].W) * u);
                }
            return (d[degree].X / d[degree].W, d[degree].Y / d[degree].W);
        }
    }

    /// <summary>Chains paths that share end points, and returns the chains that close.</summary>
    static IEnumerable<Outline> Join(List<Outline> paths)
    {
        while (paths.Count > 0)
        {
            var chain = paths[^1];
            paths.RemoveAt(paths.Count - 1);
            while (chain.Count < 3 || Outlines.Length(chain[0], chain[^1]) > JoinTolerance)
            {
                int next = paths.FindIndex(o => Outlines.Length(o[0], chain[^1]) <= JoinTolerance || Outlines.Length(o[^1], chain[^1]) <= JoinTolerance);
                if (next < 0) break;
                var path = paths[next];
                paths.RemoveAt(next);
                if (Outlines.Length(path[0], chain[^1]) > JoinTolerance) path.Reverse();
                chain.AddRange(path.Skip(1));
            }
            if (chain.Count >= 3 && Outlines.Length(chain[0], chain[^1]) <= JoinTolerance) yield return chain;
        }
    }
}
