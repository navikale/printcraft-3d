using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Shapes;

/// <summary>A straight line that a part of an edge can follow.</summary>
/// <param name="Side">Where the thing is made larger, in its turned view.</param>
/// <param name="Gain">What it adds, in square millimeters.</param>
public sealed record StraightOption(StraightSides Side, (double X, double Y) From, (double X, double Y) To, double Gain);

/// <summary>Finds every place where a thing can get a straight edge: level or upright along each of its bumps, up to where the line meets the thing again, or where that part of the thing ends.</summary>
public static class StraightOptions
{
    /// <summary>Lines that are shorter or add less are not worth a choice, in millimeters.</summary>
    const double LeastLength = 5, LeastDepth = .5, LeastGain = 8;
    const int Most = 24;

    /// <param name="turn">Of what counts as level, in degrees.</param>
    public static IReadOnlyList<StraightOption> Of(Outline outline, double turn)
    {
        var found = new List<StraightOption>();
        if (outline.Count < 3) return found;
        double area = Polygons.Area(outline);
        for (int i = 0; i < ShapeFitter.Sides.Count; i++)
        {
            // As if it was the right side.
            double back = turn + 90 * i;
            var points = outline.ConvertAll(q => Snapping.Turned(q, -back));
            if (Polygons.SignedArea(points) < 0) points.Reverse();
            points = Outlines.Clean(points, 1e-3);
            var box = Polygons.Bounds(points);
            foreach (var (x, low, high) in Lines(points))
            {
                // This is the whole side, which can be picked as such.
                if (x > box.Right - .5 && low < box.Y + .5 && high > box.Bottom - .5) continue;
                if (high - low < LeastLength) continue;
                var (from, to) = (Snapping.Turned((x, low), back), Snapping.Turned((x, high), back));
                double gain = Polygons.Area(ShapeFitter.WithLine(outline, from, to, isFilled: true)) - area;
                if (gain > LeastGain && gain > LeastDepth * (high - low)) found.Add(new(ShapeFitter.Sides[i], from, to, gain));
            }
        }
        // Of lines that run close beside each other, the one that adds more is enough.
        var result = new List<StraightOption>();
        foreach (var option in found.OrderByDescending(o => o.Gain))
            if (result.Count < Most && !result.Any(o => o.Side == option.Side && IsBeside(option, o))) result.Add(option);
        return result;
    }

    static bool IsBeside(StraightOption option, StraightOption other)
    {
        const double near = 2;
        double length = Outlines.Length(other.From, other.To), ux = (other.To.X - other.From.X) / length, uy = (other.To.Y - other.From.Y) / length;
        return new[] { option.From, option.To }.All(q =>
        {
            var (x, y) = (q.X - other.From.X, q.Y - other.From.Y);
            return Math.Abs(x * uy - y * ux) < near && x * ux + y * uy is var along && along > -near && along < length + near;
        });
    }

    /// <summary>Upright lines that touch the outline at a bump to the right.</summary>
    static IEnumerable<(double X, double Low, double High)> Lines(Outline points)
    {
        const double same = 1e-3;
        int n = points.Count;
        (double X, double Y) At(int i) => points[(i % n + n) % n];
        for (int i = 0; i < n; i++)
        {
            double x = At(i).X;
            // Begins at the first place of a bump that is flat.
            if (At(i - 1).X > x - same) continue;
            int last = i;
            while (last < i + n && Math.Abs(At(last + 1).X - x) <= same) last++;
            if (At(last + 1).X > x) continue;
            // The thing is at the left of its outline, so notches go down here.
            var (before, after) = (At(i - 1), At(last + 1));
            double cross = last == i ? (x - before.X) * (after.Y - At(i).Y) - (At(i).Y - before.Y) * (after.X - x) : At(last).Y - At(i).Y;
            if (cross <= 0) continue;
            yield return (x, End(i, -1), End(last, 1));
        }

        // Up or down from a bump: where the line meets the outline again, or else where this part of it turns back.
        double End(int bump, int way)
        {
            var (x, y) = At(bump);
            double met = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var (p, q) = (At(i), At(i + 1));
                if (p.X > x + 2 * same == q.X > x + 2 * same) continue;
                double off = way * (p.Y + (q.Y - p.Y) * (x + 2 * same - p.X) / (q.X - p.X) - y);
                if (off > .01) met = Math.Min(met, off);
            }
            if (met < double.MaxValue) return y + way * met;
            double most = 0;
            for (int k = 1; k < n; k++)
            {
                double off = way * (At(bump + way * k).Y - y);
                if (off < most - 1) break;
                most = Math.Max(most, off);
            }
            return y + way * most;
        }
    }
}
