using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Domain;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Shapes;

/// <summary>An item with one more line, its outline, and where the new line goes.</summary>
public sealed record DrawnPath(TracedItem Item, Outline Outline, (double X, double Y) From, (double X, double Y) To);

/// <summary>Lines drawn by hand that go on from each other, with corners that may be beside the thing.</summary>
public static class StraightPaths
{
    /// <summary>An end that is this far outside of the edge is free, so another line can go on from it.</summary>
    const double Free = 1;

    /// <summary>First line and number of lines of each path.</summary>
    public static IReadOnlyList<(int First, int Count)> Of(IReadOnlyList<StraightLine> lines)
    {
        var paths = new List<(int First, int Count)>();
        for (int i = 0; i < lines.Count; i++)
            if (i > 0 && lines[i].IsContinued) paths[^1] = (paths[^1].First, paths[^1].Count + 1);
            else paths.Add((i, 1));
        return paths;
    }

    /// <summary>The lines without the whole path that one of them belongs to.</summary>
    public static IReadOnlyList<StraightLine> Without(IReadOnlyList<StraightLine> lines, int index) => lines.Where((_, i) => !Of(lines).Any(p => index >= p.First && index < p.First + p.Count && i >= p.First && i < p.First + p.Count)).ToArray();

    static List<(double X, double Y)> Points(TracedItem item, (int First, int Count) path, CameraPose? camera) => item.StraightLines.Skip(path.First).Take(path.Count).Select(l => (l.ToX, l.ToY)).Prepend((item.StraightLines[path.First].FromX, item.StraightLines[path.First].FromY)).Select(q => ShapeFitter.Corrected(q, item, camera)).ToList();

    public static Outline Apply(Outline outline, TracedItem item, CameraPose? camera)
    {
        foreach (var path in Of(item.StraightLines)) outline = ShapeFitter.WithPath(outline, Points(item, path, camera), item.StraightLines[path.First].IsFilled);
        return outline;
    }

    /// <summary>Ends of drawn lines that are beside the thing. The next line can go on from there.</summary>
    /// <param name="plain">See <see cref="ShapeFitter.WithoutLines"/>.</param>
    public static IReadOnlyList<(double X, double Y)> FreeEnds(Outline plain, TracedItem item, CameraPose? camera) =>
        Of(item.StraightLines).Where(p => !item.StraightLines[p.First].IsFilled).Select(p => Points(item, p, camera)).SelectMany(p => new[] { p[0], p[^1] }).Where(q => IsFree(plain, q)).ToList();

    static bool IsFree(Outline plain, (double X, double Y) q) => !Outlines.Contains(plain, q) && Enumerable.Range(0, plain.Count).Min(i => Outlines.DistanceToSegment(q, plain[i], plain[(i + 1) % plain.Count])) > Free;

    /// <summary>Adds a line. If it begins or ends close to a free end of others, they meet in a corner.</summary>
    /// <param name="reach">How close, in millimeters.</param>
    /// <returns>Null if the line does not change the outline.</returns>
    public static DrawnPath? With(Outline plain, TracedItem item, (double X, double Y) from, (double X, double Y) to, double reach, bool isFilled, CameraPose? camera)
    {
        var paths = Of(item.StraightLines).Select(p => (Points: Points(item, p, camera), item.StraightLines[p.First].IsFilled)).ToList();
        int before = isFilled ? -1 : Near(from, -1), after = isFilled ? -1 : Near(to, before);
        var points = new List<(double X, double Y)> { from, to };
        if (before >= 0)
        {
            var old = paths[before].Points;
            if (!IsEnd(old[^1], from)) old = Enumerable.Reverse(old).ToList();
            points[0] = Corner(old[^2], old[^1], from, to);
            points.InsertRange(0, old.SkipLast(1));
        }
        int line = points.Count - 2;
        if (after >= 0)
        {
            var old = paths[after].Points;
            if (!IsEnd(old[0], to)) old = Enumerable.Reverse(old).ToList();
            points[^1] = Corner(old[1], old[0], to, points[^2]);
            points.AddRange(old.Skip(1));
        }
        var (first, last) = (points[line], points[line + 1]);
        if (Outlines.Length(first, last) < 1) return null;
        // The path stays where the first of its lines was, since others can end at it.
        int at = new[] { before, after }.Where(i => i >= 0).DefaultIfEmpty(paths.Count).Min();
        foreach (int i in new[] { before, after }.Where(i => i >= 0).OrderDescending()) paths.RemoveAt(i);
        paths.Insert(at, (points, isFilled));

        var outline = plain;
        for (int i = 0; i < paths.Count; i++)
        {
            var next = ShapeFitter.WithPath(outline, paths[i].Points, paths[i].IsFilled);
            if (i == at && ReferenceEquals(next, outline)) return null;
            outline = next;
        }
        var lines = paths.SelectMany(p =>
        {
            var seen = p.Points.ConvertAll(q => ShapeFitter.Seen(q, item, camera)).ConvertAll(q => (X: Math.Round(q.X, 3), Y: Math.Round(q.Y, 3)));
            return Enumerable.Range(0, seen.Count - 1).Select(i => new StraightLine(seen[i].X, seen[i].Y, seen[i + 1].X, seen[i + 1].Y, p.IsFilled, IsContinued: i > 0));
        });
        return new(item with { StraightLines = lines.ToArray() }, outline, first, last);

        bool IsEnd((double X, double Y) end, (double X, double Y) q) => Outlines.Length(end, q) <= reach && IsFree(plain, end);
        int Near((double X, double Y) q, int other) => paths.FindIndex(p => !p.IsFilled && paths.IndexOf(p) != other && (IsEnd(p.Points[0], q) || IsEnd(p.Points[^1], q)));

        // Where both lines meet, unless that is far from their ends.
        (double X, double Y) Corner((double X, double Y) start, (double X, double Y) end, (double X, double Y) q, (double X, double Y) far)
        {
            double ux = end.X - start.X, uy = end.Y - start.Y, vx = far.X - q.X, vy = far.Y - q.Y, cross = ux * vy - uy * vx;
            if (Math.Abs(cross) < .17 * Outlines.Length(start, end) * Outlines.Length(q, far)) return end;
            double t = ((q.X - start.X) * vy - (q.Y - start.Y) * vx) / cross;
            var meet = (X: start.X + t * ux, Y: start.Y + t * uy);
            return t > 0 && Outlines.Length(meet, end) <= 2 * reach && Outlines.Length(meet, q) <= 2 * reach ? meet : end;
        }
    }
}
