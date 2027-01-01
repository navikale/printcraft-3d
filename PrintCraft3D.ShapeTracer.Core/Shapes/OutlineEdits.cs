using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Shapes;

/// <summary>A straight piece of an outline that can be moved as one.</summary>
/// <param name="First">Number of the corner where it begins.</param>
/// <param name="Last">Number of the corner where it ends. Smaller than the first one if it goes over the end of the list.</param>
public readonly record struct StraightEdge(int First, int Last, (double X, double Y) From, (double X, double Y) To)
{
    public double Length => Outlines.Length(From, To);
    public (double X, double Y) Along => ((To.X - From.X) / Length, (To.Y - From.Y) / Length);
}

/// <summary>Something uneven at an edge that can be made even: a small step or bump, or a round or slanted corner.</summary>
/// <param name="Line">The new edge, for showing it: from end to end, or over the new corner.</param>
/// <param name="Changed">The outline after it.</param>
/// <param name="Off">How far the edge is from the new one now, in millimeters.</param>
public sealed record EvenOption(IReadOnlyList<(double X, double Y)> Line, Outline Changed, double Off, bool IsCorner);

/// <summary>Changes an outline by hand: its corners, its straight edges, and what is uneven. All changes give the same list back if they are not possible.</summary>
public static class OutlineEdits
{
    /// <summary>Steps and bumps up to this size count as unevenness, in millimeters.</summary>
    public const double Uneven = 1;
    const double LeastEdge = 4;

    static int Next(int i, int n) => (i + 1) % n;
    static int Before(int i, int n) => (i + n - 1) % n;

    /// <summary>How far the direction changes at a corner, from -180 to 180 degrees.</summary>
    static double TurnAt(Outline o, int i)
    {
        var (a, b, c) = (o[Before(i, o.Count)], o[i], o[Next(i, o.Count)]);
        return Math.IEEERemainder((Math.Atan2(c.Y - b.Y, c.X - b.X) - Math.Atan2(b.Y - a.Y, b.X - a.X)) * 180 / Math.PI, 360);
    }

    public static IReadOnlyList<StraightEdge> EdgesOf(Outline outline)
    {
        int n = outline.Count;
        var result = new List<StraightEdge>();
        if (n < 3) return result;
        int start = Enumerable.Range(0, n).MaxBy(i => Math.Abs(TurnAt(outline, i)));
        for (int i = 0; i < n;)
        {
            // Goes on as long as everything between is on the line.
            int k = i + 1;
            while (k < n && Enumerable.Range(i + 1, k - i).All(m => Outlines.DistanceToSegment(At(m), At(i), At(k + 1)) < .05)) k++;
            double longest = Enumerable.Range(i, k - i).Max(m => Outlines.Length(At(m), At(m + 1)));
            var edge = new StraightEdge((start + i) % n, (start + k) % n, At(i), At(k));
            // Curves are made of short pieces.
            if (edge.Length >= LeastEdge && longest > .7 * edge.Length) result.Add(edge);
            i = k;
        }
        return result;

        (double X, double Y) At(int i) => outline[(start + i) % n];
    }

    /// <summary>Numbers of the corners that can be moved: those that are clearly bent, and are not a part of a curve.</summary>
    public static IReadOnlyList<int> CornersOf(Outline outline) => Enumerable.Range(0, outline.Count)
        .Where(i => Math.Abs(TurnAt(outline, i)) > 20 && Math.Min(Outlines.Length(outline[Before(i, outline.Count)], outline[i]), Outlines.Length(outline[i], outline[Next(i, outline.Count)])) >= .8).ToList();

    /// <summary>Only outlines that do not cross themselves can be cut.</summary>
    static Outline Sound(Outline changed, Outline old)
    {
        var clean = Outlines.Clean(changed, 1e-3);
        return clean.Count >= 3 && Outlines.IsSimple(clean) && Polygons.SignedArea(clean) > 0 == Polygons.SignedArea(old) > 0 && Polygons.Area(clean) >= 4 ? clean : old;
    }

    public static Outline CornerMoved(Outline outline, int corner, (double X, double Y) to) => Sound(outline.Select((q, i) => i == corner ? to : q).ToList(), outline);

    /// <summary>Leaves a corner out, so the edge goes straight between its neighbors.</summary>
    public static Outline CornerRemoved(Outline outline, int corner) => Sound(outline.Where((_, i) => i != corner).ToList(), outline);

    /// <param name="edge">Number of the corner before the new one.</param>
    public static Outline CornerAdded(Outline outline, int edge, (double X, double Y) at)
    {
        var points = outline.ToList();
        points.Insert(edge + 1, at);
        return Sound(points, outline);
    }

    /// <summary>Moves a straight edge to its left, or to its right for a negative distance. The edges beside it get longer or shorter.</summary>
    public static Outline EdgeMoved(Outline outline, StraightEdge edge, double by)
    {
        if (Math.Abs(by) < 1e-3) return outline;
        int n = outline.Count;
        var along = edge.Along;
        (double X, double Y) normal = (-along.Y, along.X), from = (edge.From.X + normal.X * by, edge.From.Y + normal.Y * by), to = (edge.To.X + normal.X * by, edge.To.Y + normal.Y * by);
        var points = new Outline();
        points.AddRange(End(outline[Before(edge.First, n)], edge.From, from));
        points.AddRange(End(outline[Next(edge.Last, n)], edge.To, to).Reverse());
        for (int i = Next(edge.Last, n); i != edge.First; i = Next(i, n)) points.Add(outline[i]);
        return Sound(points, outline);

        // Along the edge beside it, or with a step if that one goes on in nearly the same direction or is too short.
        IEnumerable<(double X, double Y)> End((double X, double Y) beside, (double X, double Y) old, (double X, double Y) moved)
        {
            double x = old.X - beside.X, y = old.Y - beside.Y, length = Math.Sqrt(x * x + y * y), across = length < 1e-9 ? 0 : (x * normal.X + y * normal.Y) / length;
            if (length < .8 || Math.Abs(across) < .35 || by / across < -length + .05) return new[] { old, moved };
            double more = by / across / length;
            return new[] { (old.X + x * more, old.Y + y * more) };
        }
    }

    /// <summary>Pulls a part of an outline along, as if it was soft. Corners further away stay as they are.</summary>
    /// <param name="reach">How far along the edge the pull can be felt.</param>
    public static Outline Pulled(Outline outline, (double X, double Y) from, (double X, double Y) to, double reach)
    {
        const double step = .5;
        reach = Math.Max(.5, reach);
        int n = outline.Count;
        var (edge, part, _) = Nearest(outline, from);
        var starts = new double[n + 1];
        for (int i = 0; i < n; i++) starts[i + 1] = starts[i] + Outlines.Length(outline[i], outline[Next(i, n)]);
        double all = starts[n], held = starts[edge] + part * (starts[edge + 1] - starts[edge]);
        double Way(double at) { double way = Math.Abs(at - held); return Math.Min(way, all - way); }
        var points = new Outline();
        for (int i = 0; i < n; i++)
        {
            var (a, b, length) = (outline[i], outline[Next(i, n)], starts[i + 1] - starts[i]);
            var parts = Enumerable.Range(0, Math.Max(1, (int)Math.Ceiling(length / step))).Select(k => k * step / Math.Max(length, 1e-9)).Where(t => t == 0 || t < 1 && Way(starts[i] + t * length) < reach + step);
            if (i == edge) parts = parts.Append(part).Distinct().OrderBy(t => t);
            foreach (double t in parts)
            {
                double way = Way(starts[i] + t * length) / reach, weight = way >= 1 ? 0 : (1 - way * way) * (1 - way * way);
                points.Add((a.X + (b.X - a.X) * t + (to.X - from.X) * weight, a.Y + (b.Y - a.Y) * t + (to.Y - from.Y) * weight));
            }
        }
        var clean = Outlines.Simplify(points, .03);
        if (Outlines.IsSimple(clean)) return clean;
        return DistanceField.Of(new[] { clean }, 2).Contour(0).Where(o => Polygons.SignedArea(o) > 0).MaxBy(Polygons.Area) ?? outline;
    }

    /// <summary>The place of an outline that is closest: the number of the corner before it, and how far it is to the next one, from 0 to 1.</summary>
    public static (int Edge, double Part, (double X, double Y) At) Nearest(Outline outline, (double X, double Y) q)
    {
        (int, double, (double, double)) best = default;
        double least = double.MaxValue;
        for (int i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[Next(i, outline.Count)]);
            double x = b.X - a.X, y = b.Y - a.Y, all = x * x + y * y, t = all < 1e-12 ? 0 : Math.Clamp(((q.X - a.X) * x + (q.Y - a.Y) * y) / all, 0, 1);
            var on = (a.X + x * t, a.Y + y * t);
            double distance = Outlines.Length(on, q);
            if (distance < least) (least, best) = (distance, (i, t, on));
        }
        return best;
    }

    // ---- Uneven places

    /// <summary>Everything uneven that can be made even with one click.</summary>
    /// <param name="turn">Of what counts as level, in degrees.</param>
    public static IReadOnlyList<EvenOption> Options(Outline outline, double turn) => Waves(outline, turn).Concat(Corners(outline)).ToList();

    /// <summary>Makes all edges straight that have only small steps and bumps. Corners stay as they are.</summary>
    /// <param name="count">How many places were changed.</param>
    public static Outline Evened(Outline outline, double turn, out int count)
    {
        for (count = 0; count < 60 && Waves(outline, turn).FirstOrDefault() is { } wave; count++) outline = wave.Changed;
        return outline;
    }

    /// <summary>Edges that are straight but for small steps and bumps, the longest straight pieces first.</summary>
    static IEnumerable<EvenOption> Waves(Outline outline, double turn)
    {
        const double leastSeed = 3, least = 6, slope = 2.5, leastOff = .08;
        int n = outline.Count;
        if (n < 4) yield break;
        var isUsed = new bool[n];
        foreach (int seed in Enumerable.Range(0, n).Where(i => Outlines.Length(outline[i], outline[Next(i, n)]) >= leastSeed).OrderByDescending(i => Outlines.Length(outline[i], outline[Next(i, n)])))
        {
            if (isUsed[seed]) continue;
            var (a, b) = (outline[seed], outline[Next(seed, n)]);
            double angle = Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI, off = Math.IEEERemainder(angle - turn, 90);
            if (Math.Abs(off) < slope) angle -= off;
            var (ux, uy) = (Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
            (double X, double Y) middle = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            (double Along, double Off) On(int i) { var q = outline[(i % n + n) % n]; return ((q.X - middle.X) * ux + (q.Y - middle.Y) * uy, (q.Y - middle.Y) * ux - (q.X - middle.X) * uy); }

            // From the straight piece on in both directions, up to the last place that is nearly parallel to it.
            var (last, lastTurn) = Reach(seed + 1, 1);
            var (first, firstTurn) = Reach(seed, -1);
            int count = last - first;
            if (count < 2 || count > n - 2) continue;
            // What bends all the way to one side is a curve. Steps and bumps bend back again.
            var bends = Enumerable.Range(first + 1, count - 1).Select(i => TurnAt(outline, (i % n + n) % n)).ToList();
            if (Math.Abs(lastTurn - firstTurn) > slope * .8 || Math.Min(bends.Where(t => t > 0).Sum(), -bends.Where(t => t < 0).Sum()) < 3) continue;
            double most = Enumerable.Range(first, count + 1).Max(i => Math.Abs(On(i).Off)), low = On(first).Along, high = On(last).Along;
            if (most < leastOff || high - low < least || high - low < 8 * most) continue;
            for (int i = first; i < last; i++) isUsed[(i % n + n) % n] = true;
            (double X, double Y) from = (middle.X + low * ux, middle.Y + low * uy), to = (middle.X + high * ux, middle.Y + high * uy);
            var points = new Outline { from, to };
            for (int i = last + 1; i < first + n; i++) points.Add(outline[(i % n + n) % n]);
            var changed = Sound(points, outline);
            if (!ReferenceEquals(changed, outline)) yield return new(new[] { from, to }, changed, most, false);

            // Also how far the last parallel piece is turned.
            (int Index, double Turn) Reach(int start, int way)
            {
                int good = start;
                double turned = 0, farthest = way * On(start).Along;
                for (int i = start; Math.Abs(i - start) < n - 2; i += way)
                {
                    var (here, next) = (On(i), On(i + way));
                    double along = way * (next.Along - here.Along), rise = next.Off - here.Off;
                    if (Math.Abs(next.Off) > Uneven || way * next.Along < farthest - Uneven) break;
                    farthest = Math.Max(farthest, way * next.Along);
                    double tilt = Math.Atan2(way * rise, along) * 180 / Math.PI;
                    if (along > .3 && Math.Abs(tilt) < slope && way * next.Along >= farthest - 1e-6) (good, turned) = (i + way, tilt);
                }
                return (good, turned);
            }
        }
    }

    /// <summary>Round and slanted corners between two straight edges, which can become sharp.</summary>
    static IEnumerable<EvenOption> Corners(Outline outline)
    {
        const double most = 45;
        var edges = EdgesOf(outline);
        int n = outline.Count;
        // Curves have many short edges, of which none is a side by itself.
        foreach (var edge in edges.Where(e => e.Length >= 5))
        {
            // The next one that is long enough. What is slanted or slightly bent between both is a part of the corner.
            (EvenOption Option, double Length)? best = null;
            double between = 0;
            foreach (var next in edges.Where(e => e != edge && e.Length >= 5).OrderBy(e => (e.First - edge.Last + n) % n).Take(4))
            {
                if (between > Math.Min(edge.Length, next.Length)) break;
                bool isBeside = next.First == edge.Last;
                between = Math.Max(between, next.Length);
                var (u, v) = (edge.Along, next.Along);
                double cross = u.X * v.Y - u.Y * v.X, turn = Math.Atan2(cross, u.X * v.X + u.Y * v.Y) * 180 / Math.PI;
                if (isBeside && Math.Abs(turn) > 80) break;
                if (isBeside || Math.Abs(turn) is < 50 or > 130) continue;
                double along = ((next.From.X - edge.To.X) * v.Y - (next.From.Y - edge.To.Y) * v.X) / cross;
                (double X, double Y) corner = (edge.To.X + u.X * along, edge.To.Y + u.Y * along);
                double back = (next.From.X - corner.X) * v.X + (next.From.Y - corner.Y) * v.Y;
                if (along < .2 || back < .2 || along > most || back > most || best is { } known && known.Length >= next.Length) continue;
                var points = new Outline { corner };
                for (int i = next.First; i != edge.Last; i = Next(i, n)) points.Add(outline[i]);
                points.Add(edge.To);
                var changed = Sound(points, outline);
                double gain = Math.Abs(Polygons.Area(changed) - Polygons.Area(outline));
                // Something else than a corner, such as a whole end of the tool, would be filled up.
                if (ReferenceEquals(changed, outline) || gain < .3 || gain > along * back * .6) continue;
                best = (new(new[] { edge.To, corner, next.From }, changed, Outlines.Length(corner, Nearest(outline, corner).At), true), next.Length);
            }
            if (best is { } found) yield return found.Option;
        }
    }
}
