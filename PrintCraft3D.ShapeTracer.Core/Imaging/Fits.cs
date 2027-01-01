using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>Simple shapes that lie closest to points.</summary>
static class Fits
{
    /// <param name="Along">Of length 1.</param>
    public static ((double X, double Y) At, (double X, double Y) Along) Line(IReadOnlyCollection<(double X, double Y)> points)
    {
        double x = points.Average(q => q.X), y = points.Average(q => q.Y), xx = 0, yy = 0, xy = 0;
        foreach (var q in points)
        {
            xx += (q.X - x) * (q.X - x);
            yy += (q.Y - y) * (q.Y - y);
            xy += (q.X - x) * (q.Y - y);
        }
        double a = Math.Atan2(2 * xy, xx - yy) / 2;
        return ((x, y), (Math.Cos(a), Math.Sin(a)));
    }

    /// <param name="Error">The distance from the circle that nearly all of the outline keeps. A few points can be spoiled by shadows or dirt.</param>
    public static ((double X, double Y) Middle, double Radius, double Error) Circle(Outline outline)
    {
        var points = Resampled(outline, 1);
        double x = points.Average(q => q.X), y = points.Average(q => q.Y), radius = 0;
        // Moves the middle until the distances to all sides agree.
        for (int round = 0; round < 60; round++)
        {
            radius = points.Average(q => Outlines.Length(q, (x, y)));
            double dx = 0, dy = 0;
            foreach (var q in points)
            {
                double d = Math.Max(1e-9, Outlines.Length(q, (x, y)));
                dx += (d - radius) * (q.X - x) / d;
                dy += (d - radius) * (q.Y - y) / d;
            }
            (x, y) = (x + 2 * dx / points.Count, y + 2 * dy / points.Count);
        }
        return ((x, y), radius, points.Select(q => Math.Abs(Outlines.Length(q, (x, y)) - radius)).OrderBy(d => d).ElementAt(points.Count * 23 / 25));
    }

    /// <summary>The smallest rectangle around an outline.</summary>
    /// <param name="Along">Direction of the long side, in radians.</param>
    public static ((double X, double Y) Middle, double Long, double Short, double Along) Rectangle(Outline outline)
    {
        var hull = PaperFinder.Hull(outline);
        ((double, double), double, double, double) best = default;
        double least = double.MaxValue;
        for (int i = 0; i < hull.Count; i++)
        {
            var (p, q) = (hull[i], hull[(i + 1) % hull.Count]);
            double a = Math.Atan2(q.Y - p.Y, q.X - p.X), cos = Math.Cos(a), sin = Math.Sin(a);
            var turned = Polygons.Bounds(hull.ConvertAll(o => (o.X * cos + o.Y * sin, o.Y * cos - o.X * sin)));
            if (turned.Width * turned.Height >= least) continue;
            least = turned.Width * turned.Height;
            double u = turned.X + turned.Width / 2, v = turned.Y + turned.Height / 2;
            bool isLong = turned.Width >= turned.Height;
            best = ((u * cos - v * sin, u * sin + v * cos), Math.Max(turned.Width, turned.Height), Math.Min(turned.Width, turned.Height), isLong ? a : a + Math.PI / 2);
        }
        return best;
    }

    /// <summary>Points in even steps along an outline.</summary>
    public static Outline Resampled(Outline outline, double step)
    {
        double length = outline.Select((q, i) => Outlines.Length(q, outline[(i + 1) % outline.Count])).Sum();
        int count = Math.Max(8, (int)Math.Round(length / step));
        var result = new Outline(count);
        double way = 0, next = 0;
        for (int i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            double part = Outlines.Length(a, b);
            for (; next < way + part && result.Count < count; next += length / count) result.Add((a.X + (b.X - a.X) * (next - way) / part, a.Y + (b.Y - a.Y) * (next - way) / part));
            way += part;
        }
        return result;
    }
}
