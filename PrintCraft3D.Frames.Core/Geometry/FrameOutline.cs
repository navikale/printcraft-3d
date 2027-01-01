using System.Collections.Concurrent;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Geometry;

/// <summary>The shapes of what goes into frames, around the origin and counter-clockwise.</summary>
public static class FrameShapes
{
    const int Round = 120;

    public static Outline Content(FrameDesign f)
    {
        double w = f.Width, h = f.Height;
        switch (f.Shape)
        {
            case FrameShape.Oval: return Outlines.Ellipse(new(-w / 2, -h / 2, w, h), Round);
            case FrameShape.Polygon:
                // With a flat side below.
                return Fitted(Enumerable.Range(0, f.Sides).Select(k => -Math.PI / 2 + Math.PI / f.Sides + k * 2 * Math.PI / f.Sides).Select(a => (Math.Cos(a), Math.Sin(a))), w, h);
            case FrameShape.Arch:
            {
                double rise = Math.Min(w / 2, h * .7), spring = h / 2 - rise;
                return new[] { (-w / 2, -h / 2), (w / 2, -h / 2) }.Concat(Enumerable.Range(0, Round / 2 + 1).Select(k => k * 2 * Math.PI / Round).Select(a => (w / 2 * Math.Cos(a), spring + rise * Math.Sin(a)))).ToList();
            }
            case FrameShape.Heart:
                // A small radius at the tip keeps the frame around it from getting a long spike.
                return RoundCorners(Fitted(Outlines.Simplify(Enumerable.Range(0, 240).Select(k => -k * 2 * Math.PI / 240).Select(t => (16 * Math.Pow(Math.Sin(t), 3), 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t))).ToList(), .02), w, h), .8);
            default:
                var box = Outlines.Rectangle(new(-w / 2, -h / 2, w, h));
                return f.ContentRadius > 0 ? RoundCorners(box, f.ContentRadius) : box;
        }
    }

    static Outline Fitted(IEnumerable<(double X, double Y)> shape, double width, double height)
    {
        var points = shape.ToList();
        var b = Polygons.Bounds(points);
        return points.ConvertAll(q => ((q.X - b.X - b.Width / 2) * width / b.Width, (q.Y - b.Y - b.Height / 2) * height / b.Height));
    }

    /// <summary>Rounds sharp corners, and leaves curves as they are.</summary>
    public static Outline RoundCorners(Outline outline, double radius)
    {
        const double sharp = .3, step = Math.PI / 24;
        var result = new Outline();
        for (int i = 0; i < outline.Count; i++)
        {
            var (a, b, c) = (outline[(i + outline.Count - 1) % outline.Count], outline[i], outline[(i + 1) % outline.Count]);
            double before = Outlines.Length(a, b), after = Outlines.Length(b, c), from = Math.Atan2(b.Y - a.Y, b.X - a.X), turn = Math.IEEERemainder(Math.Atan2(c.Y - b.Y, c.X - b.X) - from, 2 * Math.PI);
            double r = turn < sharp ? 0 : Math.Min(radius, .45 * Math.Min(before, after) / Math.Tan(turn / 2)), cut = r * Math.Tan(turn / 2);
            if (r < .05) { result.Add(b); continue; }
            var (sin, cos) = Math.SinCos(from);
            // The middle of the arc is to the left of where it starts.
            double x = b.X - cut * cos - r * sin, y = b.Y - cut * sin + r * cos;
            int pieces = Math.Max(2, (int)Math.Ceiling(turn / step));
            for (int k = 0; k <= pieces; k++) result.Add((x + r * Math.Sin(from + turn * k / pieces), y - r * Math.Cos(from + turn * k / pieces)));
        }
        return result;
    }
}

/// <summary>
/// The way around the outer edge of a frame, counter-clockwise from the middle of the lower side. An inset goes inwards from the edge.
/// Every place on it has a point at every inset, so cross sections can be swept along it.
/// </summary>
public sealed class FrameOutline
{
    readonly double[] ways;
    readonly ConcurrentDictionary<double, Outline> rings = new();

    public FrameOutline(Outline points)
    {
        Points = points;
        ways = new double[points.Count + 1];
        for (int i = 0; i < points.Count; i++) ways[i + 1] = ways[i] + Outlines.Length(points[i], points[(i + 1) % points.Count]);
    }

    public Outline Points { get; }
    public double Length => ways[^1];
    public Rect2 Bounds => Polygons.Bounds(Points);

    /// <summary>The outer edge, starting where it crosses the middle below.</summary>
    public static FrameOutline StartingBelow(Outline outline)
    {
        int n = outline.Count, best = 0;
        double lowest = double.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % n]);
            if (a.X > 0 || b.X <= 0) continue;
            double y = a.Y + (b.Y - a.Y) * -a.X / (b.X - a.X);
            if (y < lowest) (lowest, best) = (y, i);
        }
        var turned = Enumerable.Range(1, n).Select(k => outline[(best + k) % n]).Prepend((0, lowest)).ToList();
        return new(Polygons.RemoveDuplicateVertices(turned));
    }

    double Within(double way) => way - Length * Math.Floor(way / Length);

    /// <summary>The edge that a place is on, and how far along it is.</summary>
    (int Edge, double Share) Locate(double way)
    {
        way = Within(way);
        int at = Array.BinarySearch(ways, way);
        int edge = Math.Clamp(at >= 0 ? at : ~at - 1, 0, Points.Count - 1);
        double length = ways[edge + 1] - ways[edge];
        return (edge, length < 1e-9 ? 0 : (way - ways[edge]) / length);
    }

    public Outline Ring(double inset) => rings.GetOrAdd(inset, d => d == 0 ? Points : Outlines.Offset(Points, d, check: false));
    /// <summary>The outline at an inset, without repeated points. Empty if nothing is left there.</summary>
    public Outline Inside(double inset)
    {
        var ring = Ring(inset);
        return ring.Count < 3 ? new() : Outlines.Clean(ring, .002);
    }

    public (double X, double Y) At(double way, double inset)
    {
        var (edge, share) = Locate(way);
        var ring = Ring(inset);
        var (a, b) = (ring[edge], ring[(edge + 1) % ring.Count]);
        return (a.X + (b.X - a.X) * share, a.Y + (b.Y - a.Y) * share);
    }

    /// <summary>Places beside a point of the edge: along it, and square inwards.</summary>
    public Func<double, double, (double X, double Y)> Beside(double way)
    {
        var (edge, share) = Locate(way);
        var (a, b) = (Points[edge], Points[(edge + 1) % Points.Count]);
        double length = Outlines.Length(a, b), x = (b.X - a.X) / length, y = (b.Y - a.Y) / length, px = a.X + (b.X - a.X) * share, py = a.Y + (b.Y - a.Y) * share;
        return (along, inwards) => (px + along * x - inwards * y, py + along * y + inwards * x);
    }

    /// <summary>The way to the point of the edge that is nearest.</summary>
    public double Nearest((double X, double Y) q)
    {
        double best = double.MaxValue, way = 0;
        for (int i = 0; i < Points.Count; i++)
        {
            var (a, b) = (Points[i], Points[(i + 1) % Points.Count]);
            double dx = b.X - a.X, dy = b.Y - a.Y, share = Math.Clamp(((q.X - a.X) * dx + (q.Y - a.Y) * dy) / Math.Max(1e-12, dx * dx + dy * dy), 0, 1), distance = Outlines.Length(q, (a.X + dx * share, a.Y + dy * share));
            if (distance < best) (best, way) = (distance, ways[i] + share * (ways[i + 1] - ways[i]));
        }
        return way;
    }

    /// <summary>The same way with more points on it.</summary>
    public FrameOutline With(IEnumerable<double> places)
    {
        var added = places.Select(Within).Where(w => !ways.Any(v => Math.Abs(v - w) < 1e-6)).Distinct().Select(w => (Way: w, At: At(w, 0)));
        return new(Enumerable.Range(0, Points.Count).Select(i => (Way: ways[i], At: Points[i])).Concat(added).OrderBy(q => q.Way).Select(q => q.At).ToList());
    }

    /// <summary>Index of the point at a place that is known to have one.</summary>
    public int IndexOf(double way)
    {
        way = Within(way);
        return Enumerable.Range(0, ways.Length).MinBy(i => Math.Abs(ways[i] - way)) % Points.Count;
    }

    /// <summary>True if the frame runs straight enough at a place to be cut square there.</summary>
    public bool IsSquare(double way, double half, double inset)
    {
        var tried = With(new[] { way - half, way, way + half });
        if (tried.Ring(inset).Count == 0) return false;
        var beside = tried.Beside(way);
        foreach (double by in new[] { -half, 0, half })
        {
            var (p, q) = (tried.At(way + by, inset), beside(by, inset));
            // Curves bend away a little.
            if (Outlines.Length(p, q) > (by == 0 ? .01 : .1 + half * .35)) return false;
        }
        return true;
    }
}
