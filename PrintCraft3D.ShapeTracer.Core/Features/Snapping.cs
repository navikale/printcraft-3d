using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>A straight edge, the end or the middle of a cutout, which others can line up with.</summary>
/// <param name="IsUpright">True for a line from below to above, false for one from left to right. Seen in the turned view.</param>
/// <param name="At">Its place across.</param>
/// <param name="Side">1 if the cutout ends there to the right or above, -1 to the left or below, 0 for its middle.</param>
/// <param name="IsBin">It belongs to the bin, so nothing goes beyond it.</param>
public readonly record struct SnapLine(bool IsUpright, double At, int Side, double From, double To, bool IsBin = false);

/// <summary>Finds what a cutout can line up with while it is moved or resized: straight edges of others, their ends and middles, and the bin.</summary>
public sealed class Snapping
{
    const double LeastEdge = 8;

    readonly IReadOnlyList<SnapLine> others;
    readonly double gap;

    /// <param name="cutouts">The openings of all other cutouts.</param>
    /// <param name="bin">Where cutouts can be in the bin. Null if it follows them.</param>
    /// <param name="angle">Direction that counts as from left to right, in degrees.</param>
    /// <param name="gap">Distance to keep between two cutouts beside each other.</param>
    public Snapping(IEnumerable<Outline> cutouts, Outline? bin, double angle, double gap)
    {
        (Angle, this.gap) = (angle, gap);
        others = LinesOf(cutouts, angle).Concat(bin is null ? Array.Empty<SnapLine>() : LinesOf(new[] { bin }, angle).Select(l => l with { IsBin = true })).ToList();
    }

    public double Angle { get; }

    public static (double X, double Y) Turned((double X, double Y) q, double degrees)
    {
        double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        return (q.X * cos - q.Y * sin, q.X * sin + q.Y * cos);
    }

    /// <summary>The end of a straight line. It goes along one of some directions, or square to it, if it nearly does so already.</summary>
    /// <param name="directions">In degrees.</param>
    public static (double X, double Y) Straight((double X, double Y) from, (double X, double Y) to, IEnumerable<double> directions)
    {
        const double reach = 4;
        double x = to.X - from.X, y = to.Y - from.Y, angle = Math.Atan2(y, x) * 180 / Math.PI;
        double off = directions.Select(d => Math.IEEERemainder(d - angle, 90)).DefaultIfEmpty(90).MinBy(Math.Abs);
        if (Math.Abs(off) > reach) return to;
        double length = Math.Sqrt(x * x + y * y) * Math.Cos(off * Math.PI / 180);
        var way = Turned((length, 0), angle + off);
        return (from.X + way.X, from.Y + way.Y);
    }

    /// <summary>The direction of the longest straight edge, from -45 to 45 degrees. 0 if there is none.</summary>
    public static double Direction(IEnumerable<Outline> outlines)
    {
        var (from, to) = outlines.SelectMany(Edges).DefaultIfEmpty().MaxBy(e => Outlines.Length(e.From, e.To));
        if (Outlines.Length(from, to) < LeastEdge) return 0;
        double a = Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI % 90;
        a = a > 45 ? a - 90 : a <= -45 ? a + 90 : a;
        return Math.Abs(a) < .5 ? 0 : a;
    }

    static IEnumerable<((double X, double Y) From, (double X, double Y) To)> Edges(Outline outline)
    {
        // Begins at a corner, so no edge is split by where the outline happens to begin.
        int first = Enumerable.Range(0, outline.Count).MaxBy(i => outline[i].X * 1.01 + outline[i].Y);
        var points = Outlines.Simplify(outline.Skip(first).Concat(outline.Take(first)).ToList(), .2);
        for (int i = 0; i < points.Count; i++) yield return (points[i], points[(i + 1) % points.Count]);
    }

    /// <summary>All lines of cutouts in a turned view. Their ends and middles only count if they are not turned.</summary>
    public static IReadOnlyList<SnapLine> LinesOf(IEnumerable<Outline> outlines, double angle)
    {
        var result = new List<SnapLine>();
        double off = Math.Abs(angle % 90);
        bool isStraight = Math.Min(off, 90 - off) < .3;
        foreach (var outline in outlines.Where(o => o.Count >= 3))
        {
            var turned = outline.ConvertAll(q => Turned(q, -angle));
            if (Polygons.SignedArea(turned) < 0) turned.Reverse();
            foreach (var (a, b) in Edges(turned))
            {
                double x = Math.Abs(b.X - a.X), y = Math.Abs(b.Y - a.Y), length = Math.Max(x, y);
                if (length < LeastEdge || Math.Min(x, y) > .3 + length * .01) continue;
                // The inside is at the left of an edge.
                result.Add(y > x ? new(true, (a.X + b.X) / 2, b.Y > a.Y ? 1 : -1, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)) : new(false, (a.Y + b.Y) / 2, b.X < a.X ? 1 : -1, Math.Min(a.X, b.X), Math.Max(a.X, b.X)));
            }
            if (!isStraight) continue;
            var ends = Polygons.Bounds(turned);
            foreach (int side in new[] { -1, 0, 1 })
            {
                result.Add(new(true, ends.X + ends.Width * (side + 1) / 2, side, ends.Y, ends.Bottom));
                result.Add(new(false, ends.Y + ends.Height * (side + 1) / 2, side, ends.X, ends.Right));
            }
        }
        return result;
    }

    /// <summary>How far to go on so that one of the own lines lines up with another. Null if nothing is near enough.</summary>
    /// <param name="own">Where the lines were at the beginning.</param>
    /// <param name="moved">How far they are from there.</param>
    /// <param name="reach">The most to go on.</param>
    /// <returns>Also the line that was met, and where the own line goes.</returns>
    public (double By, SnapLine Line, double At)? Nearest(bool isUpright, IEnumerable<SnapLine> own, double moved, double reach)
    {
        (double By, SnapLine Line, double At)? best = null;
        double least = double.MaxValue;
        foreach (var line in own.Where(l => l.IsUpright == isUpright))
            foreach (var other in others.Where(o => o.IsUpright == isUpright))
            {
                double at;
                if (line.Side == other.Side) at = other.At;
                // Beside each other, with a wall between them.
                else if (line.Side == -other.Side && !other.IsBin) at = other.At + other.Side * gap;
                else continue;
                double by = at - line.At - moved;
                if (Math.Abs(by) > reach) continue;
                // What is alike goes to the nearer one, and edges go before middles.
                double apart = Math.Max(0, Math.Max(other.From - line.To, line.From - other.To)), cost = Math.Abs(by) + Math.Min(.2, apart * .002) + (line.Side == 0 ? .1 : 0);
                if (cost >= least) continue;
                (least, best) = (cost, (by, other, at));
            }
        return best;
    }
}
