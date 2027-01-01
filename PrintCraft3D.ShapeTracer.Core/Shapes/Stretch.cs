using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Shapes;

/// <summary>
/// Makes a shape longer at one edge. The edge moves outwards together with the round or slanted corners at its ends, and straight sides
/// connect it to the rest. In a notch it rises between the walls instead, up to where the lower one ends.
/// </summary>
public sealed class Stretch
{
    const double Upright = 89, Slanted = 45, LongSide = 8;

    readonly Outline outline;
    readonly (double X, double Y) normal;
    readonly End first, last;

    /// <param name="Index">The last corner that moves along.</param>
    /// <param name="IsWall">The outline goes outwards from there, so the edge rises along it.</param>
    readonly record struct End(int Index, bool IsWall);

    /// <summary>How far the edge can go.</summary>
    public double Most { get; }

    Stretch(Outline outline, (double X, double Y) normal, End first, End last)
    {
        (this.outline, this.normal, this.first, this.last) = (outline, normal, first, last);
        Most = Math.Min(first.IsWall ? WallHeight(first.Index, -1) : double.MaxValue, last.IsWall ? WallHeight(last.Index, 1) : double.MaxValue);
    }

    /// <summary>Null if there is no edge that could be moved.</summary>
    /// <param name="direction">Changes the direction for a curve, which has none of its own.</param>
    public static Stretch? Of(Outline shape, (double X, double Y) at, Func<(double X, double Y), (double X, double Y)> direction)
    {
        if (shape.Count < 3) return null;
        var outline = shape.ToList();
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        int n = outline.Count;
        var edges = OutlineEdits.EdgesOf(outline);
        var (edge, _, on) = OutlineEdits.Nearest(outline, at);
        var straight = edges.Where(e => Outlines.DistanceToSegment(on, e.From, e.To) < .06).Select(e => (StraightEdge?)e).FirstOrDefault();
        var (from, to) = straight is { } known ? (known.First, known.Last) : (edge, (edge + 1) % n);
        double length = Outlines.Length(outline[from], outline[to]);
        if (length < 1e-6) return null;
        (double X, double Y) normal = ((outline[to].Y - outline[from].Y) / length, -(outline[to].X - outline[from].X) / length);
        if (straight is null) normal = direction(normal);
        var sides = edges.Where(e => e.Length > LongSide).ToList();
        var (first, last) = (Walked(from, -1), Walked(to, 1));
        // Something has to stay where it is.
        return ((last.Index - first.Index + n) % n) + 2 > n || (from - first.Index + n) % n + (to - from + n) % n + (last.Index - to + n) % n >= n ? null : new(outline, normal, first, last);

        // From one end of the edge around its corner, up to where the side begins.
        End Walked(int start, int way)
        {
            double most = straight is null ? Angle(way > 0 ? from : to, way) : 0;
            for (int i = start, steps = 0; ; steps++)
            {
                double angle = Angle(i, way);
                if (i == start && angle < most - 1) return new(i, true);
                bool isSide = angle > Slanted && sides.Any(e => (way > 0 ? e.First : e.Last) == i);
                if (angle >= Upright || angle < most - 5 || isSide || steps >= n) return new(i, false);
                most = Math.Max(most, angle);
                i = (i + way + n) % n;
            }
        }

        // How far the piece after a corner is turned away from the edge, back towards the shape.
        double Angle(int i, int way)
        {
            var (a, b) = (outline[i], outline[(i + way + n) % n]);
            double x = b.X - a.X, y = b.Y - a.Y, along = (x * -normal.Y + y * normal.X) * way, outwards = x * normal.X + y * normal.Y;
            return Math.Atan2(-outwards, along) * 180 / Math.PI;
        }
    }

    double Height((double X, double Y) q, int from) => (q.X - outline[from].X) * normal.X + (q.Y - outline[from].Y) * normal.Y;

    double WallHeight(int from, int way)
    {
        double height = 0;
        for (int k = 1; k < outline.Count; k++)
        {
            double next = Height(outline[((from + way * k) % outline.Count + outline.Count) % outline.Count], from);
            if (next < height - 1e-6) break;
            height = Math.Max(height, next);
        }
        return height;
    }

    /// <summary>The edge with its sides after it was moved, and the numbers of the corners between which the rest of the shape goes on.</summary>
    public (Outline Front, int Next, int Before) At(double by)
    {
        int n = outline.Count;
        (double X, double Y) Moved(int i) => (outline[i].X + normal.X * by, outline[i].Y + normal.Y * by);
        var (start, next) = Met(last, 1);
        var (end, before) = Met(first, -1);
        var front = new Outline { end };
        for (int i = first.Index; ; i = (i + 1) % n)
        {
            // Beside a wall, the edge ends there.
            if (!(i == first.Index && first.IsWall || i == last.Index && last.IsWall)) front.Add(Moved(i));
            if (i == last.Index) break;
        }
        front.Add(start);
        return (front, next, before);

        // Where the moved edge ends, and the corner after that.
        ((double X, double Y) Point, int Corner) Met(End side, int way)
        {
            int beside = (side.Index + way + n) % n;
            if (!side.IsWall) return (outline[side.Index], beside);
            var a = outline[side.Index];
            for (int k = 1; k < n; k++, beside = (beside + way + n) % n)
            {
                var b = outline[beside];
                double low = Height(a, side.Index), high = Height(b, side.Index);
                if (high >= by - 1e-9)
                {
                    double t = high - low < 1e-9 ? 1 : Math.Clamp((by - low) / (high - low), 0, 1);
                    return ((a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t), beside);
                }
                a = b;
            }
            return (a, beside);
        }
    }

    /// <summary>The whole shape after it, or null if it would cross itself.</summary>
    public Outline? Changed(double by)
    {
        int n = outline.Count;
        var (points, next, before) = At(by);
        for (int i = next, k = 0; k < n; i = (i + 1) % n, k++)
        {
            points.Add(outline[i]);
            if (i == before) break;
        }
        var clean = Outlines.Clean(points, 1e-3);
        return clean.Count >= 3 && Outlines.IsSimple(clean) && Polygons.SignedArea(clean) > 0 ? clean : null;
    }
}
