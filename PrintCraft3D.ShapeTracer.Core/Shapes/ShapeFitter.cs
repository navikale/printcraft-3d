using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Shapes;

/// <summary>A traced edge as it will be cut, still in its place on the sheet.</summary>
/// <param name="Middle">The point that <see cref="TracedItem.X"/> and <see cref="TracedItem.Y"/> place.</param>
public sealed record FittedShape(Outline Outline, IReadOnlyList<Outline> Holes, (double X, double Y) Middle);

/// <summary>Makes even shapes of traced edges, which are never quite straight or round.</summary>
public static class ShapeFitter
{
    const double Step = .5, LeastLine = 7, Band = 8;

    /// <summary>How much larger a thing appears than it is, because its edge is nearer to the lens than the paper is.</summary>
    public static double Enlarged(TracedItem item, CameraPose? camera) => camera is null || item.IsDrawn ? 1 : 1 / (1 - Math.Min(.5, item.Thickness * (item.IsWideOnTop ? 1 : .5) / camera.Height));

    /// <summary>Moves places of the photo to where they are on the sheet, around the foot of the camera.</summary>
    public static (double X, double Y) Corrected((double X, double Y) q, TracedItem item, CameraPose? camera)
    {
        if (camera is null) return q;
        double by = 1 / Enlarged(item, camera);
        return (camera.Foot.X + (q.X - camera.Foot.X) * by, camera.Foot.Y + (q.Y - camera.Foot.Y) * by);
    }

    /// <summary>The way back from <see cref="Corrected"/>.</summary>
    public static (double X, double Y) Seen((double X, double Y) q, TracedItem item, CameraPose? camera)
    {
        if (camera is null) return q;
        double by = Enlarged(item, camera);
        return (camera.Foot.X + (q.X - camera.Foot.X) * by, camera.Foot.Y + (q.Y - camera.Foot.Y) * by);
    }

    public static FittedShape Fit(TracedItem item, CameraPose? camera)
    {
        var shape = StraightPaths.Apply(WithoutLines(item, camera), item, camera);
        var holes = item.Holes.Select(h => Loop(h, item, camera)).Where(h => h.Count >= 3).Select(h => item.IsEdited ? h : Smoothed(h, item.Smoothing, hasLines: item.Style == ShapeStyle.Clean)).Where(h => Outlines.Surrounds(shape, h)).ToList();
        var area = Polygons.Bounds(shape);
        return new(shape, holes, (area.X + area.Width / 2, area.Y + area.Height / 2));
    }

    static Outline Loop(IReadOnlyList<double> points, TracedItem item, CameraPose? camera) => Outlines.Clean(TracedInset.ToOutline(points).ConvertAll(q => Corrected(q, item, camera)), 1e-3);

    /// <summary>The outline before the lines that were drawn by hand.</summary>
    public static Outline WithoutLines(TracedItem item, CameraPose? camera)
    {
        var edge = Loop(item.Edge, item, camera);
        var shape = item.Style switch
        {
            ShapeStyle.Circle => Circle(edge),
            ShapeStyle.Rectangle => Rectangle(edge),
            _ => Free(edge)
        };
        return Straightened(shape, item.Straight, item.StraightTurn);

        Outline Free(Outline outline)
        {
            if (item.Style == ShapeStyle.Hull) outline = Outlines.Clean(PaperFinder.Hull(outline), 1e-3);
            // Drawn edges are even already.
            bool isEven = item.IsDrawn || item.IsEdited;
            if (!isEven) outline = Smoothed(outline, item.Smoothing, hasLines: item.Style != ShapeStyle.Traced);
            if (item.IsSymmetric) outline = Symmetric(outline);
            return isEven ? outline : Largest(DistanceField.Closed(new[] { outline }, item.GapWidth)) ?? outline;
        }
    }

    // ---- Straight sides

    public static readonly IReadOnlyList<StraightSides> Sides = new[] { StraightSides.Right, StraightSides.Top, StraightSides.Left, StraightSides.Bottom };

    static (double X, double Y) Turned((double X, double Y) q, double degrees)
    {
        double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        return (q.X * cos - q.Y * sin, q.X * sin + q.Y * cos);
    }

    /// <summary>Goes straight across at some sides, and fills what is between that line and the outline.</summary>
    public static Outline Straightened(Outline outline, StraightSides sides, double turn)
    {
        foreach (var side in Sides.Where(s => sides.HasFlag(s)))
        {
            var (line, others) = Side(outline, side, turn);
            // The outline goes on from the end of the line to where it begins.
            outline = Outlines.Clean(others.Concat(line).ToList(), 1e-3);
        }
        return outline;
    }

    /// <summary>Where a side goes if it is straight: from one end of the outline over both corners to the other end.</summary>
    public static Outline StraightSide(Outline outline, StraightSides side, double turn) => Side(outline, side, turn).Line;

    static (Outline Line, Outline Others) Side(Outline outline, StraightSides side, double turn)
    {
        // As if it was the right side.
        double back = turn + 90 * Enumerable.Range(0, Sides.Count).First(i => Sides[i] == side);
        var points = outline.ConvertAll(q => Turned(q, -back));
        if (Polygons.SignedArea(points) < 0) points.Reverse();
        // Of ends that are straight already, the corner at this side counts.
        int low = Enumerable.Range(0, points.Count).MinBy(i => (Math.Round(points[i].Y, 5), -points[i].X)), high = Enumerable.Range(0, points.Count).MaxBy(i => (Math.Round(points[i].Y, 5), points[i].X));
        double end = points.Max(q => q.X);
        var line = new Outline { points[low], (end, points[low].Y), (end, points[high].Y), points[high] };
        var rest = new Outline();
        for (int i = (high + 1) % points.Count; i != low; i = (i + 1) % points.Count) rest.Add(points[i]);
        return (line.ConvertAll(q => Turned(q, back)), rest.ConvertAll(q => Turned(q, back)));
    }

    /// <summary>How far straight sides should be turned: like the thing, or like the sheet if the thing lies nearly so and has no clear direction.</summary>
    public static double StraightTurn(Outline outline)
    {
        static double Off(double degrees) => degrees - 90 * Math.Round(degrees / 90);
        var (_, length, width, along) = Fits.Rectangle(outline);
        double box = Off(along * 180 / Math.PI), axis = Off(FingerGrabs.Axis(outline).Angle * 180 / Math.PI);
        // The smallest box around a hammer is slanted, but its handle tells where it points. Things that are like a box have its direction.
        bool isBox = Polygons.Area(outline) > .85 * length * width, isClear = isBox || Math.Abs(Off(box - axis)) < 2;
        double turn = isClear ? box : axis;
        return Math.Abs(turn) < (isClear ? 1.5 : 7) ? 0 : Math.Round(turn, 1);
    }

    // ---- Lines drawn by hand

    /// <summary>An end of a line this close to the edge is meant to be on it.</summary>
    const double LineReach = 3;

    /// <summary>An outline that follows a line instead of its own edge between both ends. It stays as it is if the line does not have two ends at the edge.</summary>
    /// <param name="isFilled">Only adds to the outline, and goes square from the ends of the line to the edge.</param>
    public static Outline WithLine(Outline outline, (double X, double Y) from, (double X, double Y) to, bool isFilled = false) => WithPath(outline, new[] { from, to }, isFilled);

    /// <summary>The same for several lines, which go from corner to corner. Only the first and the last place are at the edge.</summary>
    public static Outline WithPath(Outline outline, IReadOnlyList<(double X, double Y)> path, bool isFilled = false)
    {
        var (from, to) = (path[0], path[^1]);
        double length = Outlines.Length(from, path[1]);
        if (length < 1 && path.Count == 2) return outline;
        var a = isFilled ? Square(from, path[1]) : End(from, path[1]);
        length = Outlines.Length(to, path[^2]);
        var b = isFilled ? Square(to, path[^2]) : End(to, path[^2]);
        if (Outlines.Length(a.Point, b.Point) < .5) return outline;
        // The line, with a short way to the edge where it ends beside it.
        var line = new Outline { a.Point, a.IsOnLine ? a.Point : from };
        line.AddRange(path.Skip(1).Take(path.Count - 2));
        line.Add(b.IsOnLine ? b.Point : to);
        line.Add(b.Point);
        double old = Polygons.Area(outline);
        // Either of the two parts of the edge can give way. It is the one that changes less.
        var ways = new[] { Between(b.Edge, a.Edge, b.At > a.At).Concat(line), Between(a.Edge, b.Edge, a.At > b.At).Concat(Enumerable.Reverse(line)) };
        var best = ways.Select(w => Outlines.Clean(w.ToList(), 1e-3)).Where(w => w.Count >= 3).MinBy(w => isFilled ? -Polygons.Area(w) : Math.Abs(Polygons.Area(w) - old));
        if (best is null || isFilled && Polygons.Area(best) <= old) return outline;
        if (!Outlines.IsSimple(best)) best = Largest(DistanceField.Of(new[] { best }, 2).Contour(0));
        return best is null || Polygons.Area(best) < old / 4 ? outline : best;

        // The corners after one place of the edge, up to another one.
        IEnumerable<(double X, double Y)> Between(int first, int last, bool isAround)
        {
            int n = outline.Count, count = (last - first + n) % n;
            if (count == 0 && isAround) count = n;
            for (int k = 1; k <= count; k++) yield return outline[(first + k) % n];
        }

        // The place of the edge that is square to one end of the line, or the closest one if there is none.
        ((double X, double Y) Point, int Edge, double At, bool IsOnLine) Square((double X, double Y) end, (double X, double Y) other)
        {
            double ux = (other.X - end.X) / length, uy = (other.Y - end.Y) / length;
            ((double X, double Y) Point, int Edge, double At, bool IsOnLine) near = default, level = default;
            double least = double.MaxValue, first = double.MaxValue;
            for (int i = 0; i < outline.Count; i++)
            {
                var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
                double x = q.X - p.X, y = q.Y - p.Y, all = x * x + y * y;
                if (all < 1e-12) continue;
                double t = Math.Clamp(((end.X - p.X) * x + (end.Y - p.Y) * y) / all, 0, 1);
                var on = (X: p.X + t * x, Y: p.Y + t * y);
                if (Outlines.Length(on, end) < least) (least, near) = (Outlines.Length(on, end), (on, i, i + t, true));
                // How far both ends of this piece are along the line. An edge that turns back right there counts too.
                double g = (p.X - end.X) * ux + (p.Y - end.Y) * uy, h = (q.X - end.X) * ux + (q.Y - end.Y) * uy;
                double s = g > 0 != h > 0 ? g / (g - h) : Math.Abs(g) < Math.Abs(h) ? 0 : 1;
                double off = Math.Abs(g + s * (h - g));
                if (off > .3) continue;
                on = (p.X + s * x, p.Y + s * y);
                // Exactly square is better than nearly so, however far it is.
                double cost = Outlines.Length(on, end) + (off > .02 ? 1e4 : 0);
                if (cost < first) (first, level) = (cost, (on, i, i + s, false));
            }
            return least < .3 || first == double.MaxValue ? near with { IsOnLine = least < .3 } : level;
        }

        // Where the edge is left at one end of the line.
        ((double X, double Y) Point, int Edge, double At, bool IsOnLine) End((double X, double Y) end, (double X, double Y) other)
        {
            double ux = (other.X - end.X) / length, uy = (other.Y - end.Y) / length;
            ((double X, double Y) Point, int Edge, double At, bool IsOnLine) near = default, met = default;
            double least = double.MaxValue, first = double.MaxValue;
            bool isInside = Outlines.Contains(outline, end);
            for (int i = 0; i < outline.Count; i++)
            {
                var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
                double x = q.X - p.X, y = q.Y - p.Y, all = x * x + y * y;
                if (all < 1e-12) continue;
                double t = Math.Clamp(((end.X - p.X) * x + (end.Y - p.Y) * y) / all, 0, 1);
                var on = (X: p.X + t * x, Y: p.Y + t * y);
                if (Outlines.Length(on, end) < least) (least, near) = (Outlines.Length(on, end), (on, i, i + t, false));
                // How far both ends of this piece are beside the line.
                double g = (p.X - end.X) * uy - (p.Y - end.Y) * ux, h = (q.X - end.X) * uy - (q.Y - end.Y) * ux;
                if (g > 0 == h > 0) continue;
                double s = g / (g - h);
                on = (p.X + s * x, p.Y + s * y);
                double along = (on.X - end.X) * ux + (on.Y - end.Y) * uy;
                // A line that ends within the thing begins where it comes out. Others may be a bit too short, or begin a bit early.
                bool isMeant = Math.Abs(along) < LineReach || along > 0 && along < (isInside ? length : length / 3);
                if (isMeant && Math.Abs(along) < first) (first, met) = (Math.Abs(along), (on, i, i + s, true));
            }
            // Close to the edge, a line that runs along it meets it by chance somewhere else.
            return least < .05 || first == double.MaxValue || first > LineReach && least < LineReach ? near with { IsOnLine = least < .05 } : met;
        }
    }

    /// <summary>Puts a drawn line where it is probably meant: level or upright, along the outermost places of the edge, and with its ends on the edge.</summary>
    /// <param name="turn">Of what counts as level, in degrees.</param>
    /// <param name="reach">The most to move the line, in millimeters.</param>
    public static ((double X, double Y) From, (double X, double Y) To) Snapped(Outline outline, (double X, double Y) from, (double X, double Y) to, double turn, double reach)
    {
        double angle = Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI - turn, even = 90 * Math.Round(angle / 90);
        if (Math.Abs(angle - even) > 10) return (OnEdge(from), OnEdge(to));
        // As if the line went to the right.
        double back = turn + even;
        var (a, b) = (Turned(from, -back), Turned(to, -back));
        var points = Fits.Resampled(outline, Step).ConvertAll(q => Turned(q, -back));
        const int window = 6;
        int n = points.Count;
        // The thing is at the side where more of it is.
        int inside = new[] { 3.0, 6, 10, 16 }.Sum(d => new[] { .2, .5, .8 }.Sum(t =>
        {
            double x = a.X + (b.X - a.X) * t;
            return (Outlines.Contains(points, (x, a.Y - d)) ? 1 : 0) - (Outlines.Contains(points, (x, a.Y + d)) ? 1 : 0);
        }));
        int outward = inside >= 0 ? 1 : -1;
        bool IsOutermost(int i) => Enumerable.Range(-window, 2 * window + 1).All(k => outward * (points[((i + k) % n + n) % n].Y - points[i].Y) <= 1e-6);
        double wide = 2.5 * reach;
        // One that is drawn through the thing is not moved further into it.
        bool isThrough = Enumerable.Range(0, 11).Count(i => Outlines.Contains(points, (a.X + (b.X - a.X) * (i + .5) / 11, a.Y))) > 4;
        var places = Enumerable.Range(0, n).Where(i => Math.Abs(points[i].Y - a.Y) <= reach && (!isThrough || outward * (points[i].Y - a.Y) >= 0) && points[i].X > a.X - wide && points[i].X < b.X + wide && IsOutermost(i)).Select(i => points[i]).ToList();
        double level = places.Count == 0 ? a.Y : places.MaxBy(q => outward * q.Y).Y;
        double Along(double end) => places.Where(q => Math.Abs(q.Y - level) < .02 && Math.Abs(q.X - end) < wide).Select(q => q.X).DefaultIfEmpty(end).MinBy(x => Math.Abs(x - end));
        var (first, last) = (Along(a.X), Along(b.X));
        if (last - first < 1) (first, last) = (a.X, b.X);
        return (Turned((first, level), back), Turned((last, level), back));

        (double X, double Y) OnEdge((double X, double Y) q)
        {
            var near = Fits.Resampled(outline, Step).MinBy(o => Outlines.Length(o, q));
            return Outlines.Length(near, q) <= reach ? near : q;
        }
    }

    /// <summary>Moves the ends of a line to where the thing has an edge square to it, or ends in that direction.</summary>
    /// <returns>Also whether each end has met one.</returns>
    public static ((double X, double Y) From, (double X, double Y) To, bool IsFromMet, bool IsToMet) Squared(Outline outline, (double X, double Y) from, (double X, double Y) to, double reach)
    {
        double angle = Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;
        var (a, b) = (Turned(from, -angle), Turned(to, -angle));
        var edges = Features.Snapping.LinesOf(new[] { outline.ConvertAll(q => Turned(q, -angle)) }, 0).Where(l => l.IsUpright && l.Side != 0).Select(l => l.At).ToList();
        (double At, bool IsMet) Met(double x) => edges.Where(e => Math.Abs(e - x) <= reach).OrderBy(e => Math.Abs(e - x)).Select(e => (e, true)).FirstOrDefault((x, false));
        var (first, last) = (Met(a.X), Met(b.X));
        return last.At - first.At < 1 ? (from, to, false, false) : (Turned((first.At, a.Y), angle), Turned((last.At, b.Y), angle), first.IsMet, last.IsMet);
    }

    static Outline? Largest(IEnumerable<Outline> loops) => loops.Where(o => Polygons.SignedArea(o) > 0).MaxBy(Polygons.Area);

    static Outline Circle(Outline edge)
    {
        var (middle, radius, _) = Fits.Circle(edge);
        return Outlines.Ellipse(new(middle.X - radius, middle.Y - radius, 2 * radius, 2 * radius), 96);
    }

    /// <summary>A rectangle around the edge, with corners as round as those of the thing.</summary>
    static Outline Rectangle(Outline edge)
    {
        var (middle, length, width, along) = Fits.Rectangle(edge);
        // Round corners take (4 - π) r² from the area.
        double radius = Math.Sqrt(Math.Max(0, length * width - Polygons.Area(edge)) / (4 - Math.PI));
        var shape = Polygons.RoundPolygon(Outlines.Rectangle(new(-length / 2, -width / 2, length, width)), Math.Min(radius, width * .49), 12);
        return shape.ConvertAll(q => (middle.X + q.X * Math.Cos(along) - q.Y * Math.Sin(along), middle.Y + q.X * Math.Sin(along) + q.Y * Math.Cos(along)));
    }

    // ---- Smooth curves and straight lines

    /// <param name="hasLines">Puts straight lines where the edge is nearly straight, and keeps the corners between them.</param>
    internal static Outline Smoothed(Outline edge, double amount, bool hasLines)
    {
        var points = Fits.Resampled(edge, Step);
        int n = points.Count;
        if (n < 24) return edge;
        // Going twice as far and back again keeps curves from shrinking.
        var once = Blurred(points, amount);
        var twice = Blurred(once, amount);
        var smooth = points.Select((_, i) => (X: 2 * once[i].X - twice[i].X, Y: 2 * once[i].Y - twice[i].Y)).ToList();
        var result = hasLines ? WithLines(points, smooth, amount) : smooth;
        var clean = Outlines.Simplify(result, .02);
        return clean.Count >= 3 && Outlines.IsSimple(clean) ? clean : Largest(DistanceField.Grown(new[] { clean.Count >= 3 ? clean : edge }, 0)) ?? edge;
    }

    /// <summary>The mean of the points nearby, along the edge.</summary>
    static Outline Blurred(Outline points, double sigma)
    {
        if (sigma < .1) return points;
        int n = points.Count, reach = Math.Min(n / 3, (int)Math.Ceiling(3 * sigma / Step));
        var weights = Enumerable.Range(-reach, 2 * reach + 1).Select(k => Math.Exp(-k * Step * k * Step / (2 * sigma * sigma))).ToArray();
        double all = weights.Sum();
        return Enumerable.Range(0, n).Select(i =>
        {
            double x = 0, y = 0;
            for (int k = -reach; k <= reach; k++)
            {
                var q = points[((i + k) % n + n) % n];
                x += q.X * weights[k + reach];
                y += q.Y * weights[k + reach];
            }
            return (x / all, y / all);
        }).ToList();
    }

    /// <param name="Count">Points from the first one, which may go past the end of the list.</param>
    sealed record Line(int First, int Count, (double X, double Y) At, double Angle);

    static Outline WithLines(Outline points, Outline smooth, double amount)
    {
        int n = points.Count;
        double tolerance = .22 + .18 * amount;
        var lines = Lines(points, tolerance);
        if (lines.Count == 0) return smooth;
        lines = Aligned(lines);
        var result = new Outline();
        // Begins at a line, so none is split.
        for (int l = 0; l < lines.Count; l++)
        {
            var (line, after, before) = (lines[l], lines[(l + 1) % lines.Count], lines[(l + lines.Count - 1) % lines.Count]);
            int end = line.First + line.Count, gap = Gap(line, after);
            // A line ends where it meets the next one, or fades into a curve.
            int fadeIn = IsCorner(before, line) ? 0 : Fade, fadeOut = IsCorner(line, after) ? 0 : Fade;
            for (int k = 0; k < line.Count; k++)
            {
                var own = smooth[(line.First + k) % n];
                double along = (own.X - line.At.X) * Math.Cos(line.Angle) + (own.Y - line.At.Y) * Math.Sin(line.Angle);
                double weight = Math.Min(fadeIn == 0 ? 1 : Math.Min(1, (k + 1.0) / fadeIn), fadeOut == 0 ? 1 : Math.Min(1, (line.Count - k + 0.0) / fadeOut));
                weight = weight * weight * (3 - 2 * weight);
                // Smoothing has cut the corners between lines, so points close to them are left out.
                if (fadeIn == 0 && k * Step < 2.5 * amount || fadeOut == 0 && (line.Count - k) * Step < 2.5 * amount) continue;
                (double X, double Y) on = (line.At.X + along * Math.Cos(line.Angle), line.At.Y + along * Math.Sin(line.Angle));
                result.Add((own.X + (on.X - own.X) * weight, own.Y + (on.Y - own.Y) * weight));
            }
            if (fadeOut == 0)
            {
                var corner = points[(end + gap / 2) % n];
                if (Meet(line, after) is { } meet && Outlines.Length(meet, corner) < 1.5 + amount) result.Add(meet);
                else for (int k = 0; k <= gap; k++) result.Add(points[(end + k) % n]);
            }
            else for (int k = 0; k < gap; k++) result.Add(smooth[(end + k) % n]);
        }
        return result;

        // Lines with nearly the same direction are parts of a gentle curve.
        bool IsCorner(Line a, Line b) => Gap(a, b) <= Near && Math.Abs(Math.Sin(b.Angle - a.Angle)) > .25;
        int Gap(Line a, Line b) => lines.Count == 1 ? n - a.Count : ((b.First - a.First - a.Count) % n + n) % n;
    }

    /// <summary>Lines this many points apart meet in a corner. Lines fade into curves over some points.</summary>
    const int Near = 5, Fade = 8;
    /// <summary>In radians, from one end of a line to the other.</summary>
    const double MostBend = .05;

    static (double X, double Y)? Meet(Line a, Line b)
    {
        double ux = Math.Cos(a.Angle), uy = Math.Sin(a.Angle), vx = Math.Cos(b.Angle), vy = Math.Sin(b.Angle), cross = ux * vy - uy * vx;
        if (Math.Abs(cross) < .12) return null;
        double t = ((b.At.X - a.At.X) * vy - (b.At.Y - a.At.Y) * vx) / cross;
        return (a.At.X + ux * t, a.At.Y + uy * t);
    }

    /// <summary>The longest stretches that stay close to a straight line, one after the other around the edge.</summary>
    static List<Line> Lines(Outline points, double tolerance)
    {
        int n = points.Count, least = (int)(LeastLine / Step);
        var free = Enumerable.Repeat(true, n).ToArray();
        var found = new List<Line>();
        // From every start, as far as the line holds. Long ones are taken first.
        var reach = Enumerable.Range(0, n).AsParallel().AsOrdered().Select(i => Reach(i)).ToArray();
        foreach (int i in Enumerable.Range(0, n).Where(i => reach[i] >= least).OrderByDescending(i => reach[i]))
        {
            int first = i, count = reach[i];
            while (count > 0 && !free[first % n]) (first, count) = (first + 1, count - 1);
            int kept = 0;
            while (kept < count && free[(first + kept) % n]) kept++;
            // Lines that run into round corners are cut back to where they are straight. Curves are cut back to nothing.
            while (kept >= least && Bend(first, kept) > MostBend) (first, kept) = (first + Math.Max(1, kept / 20), kept - 2 * Math.Max(1, kept / 20));
            if (kept < least) continue;
            var part = Enumerable.Range(first, kept).Select(k => points[k % n]).ToList();
            // The ends bend towards what comes next.
            int cut = Math.Min(4, kept / 8);
            var (at, along) = Fits.Line(part.GetRange(cut, kept - 2 * cut));
            double angle = Math.Atan2(along.Y, along.X);
            var (a, b) = (part[0], part[^1]);
            if ((b.X - a.X) * along.X + (b.Y - a.Y) * along.Y < 0) angle += Math.PI;
            for (int k = 0; k < kept; k++) free[(first + k) % n] = false;
            found.Add(new(first % n, kept, at, angle));
        }
        return found.OrderBy(l => l.First).ToList();

        // The angle between the first and the last part of a stretch.
        double Bend(int first, int count)
        {
            var (a, b) = (Way(first, count * 2 / 5), Way(first + count - count * 2 / 5, count * 2 / 5));
            return Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y));
        }
        (double X, double Y) Way(int first, int count)
        {
            var along = Fits.Line(Enumerable.Range(first, count).Select(k => points[k % n]).ToList()).Along;
            var (from, to) = (points[first % n], points[(first + count - 1) % n]);
            return (to.X - from.X) * along.X + (to.Y - from.Y) * along.Y < 0 ? (-along.X, -along.Y) : along;
        }

        int Reach(int first)
        {
            int good = 0;
            for (int count = least; count < n * 3 / 4; count += Math.Max(1, count / 12))
            {
                var (a, b) = (points[first], points[(first + count - 1) % n]);
                // A long curve can stay close to its chord. It is told by leaving it to one side only.
                double most = 0, sum = 0, all = 0;
                for (int k = 1; k + 1 < count; k++)
                {
                    var q = points[(first + k) % n];
                    double side = ((b.X - a.X) * (q.Y - a.Y) - (b.Y - a.Y) * (q.X - a.X)) / Math.Max(1e-9, Outlines.Length(a, b));
                    most = Math.Max(most, Math.Abs(side));
                    sum += side;
                    all++;
                }
                double mean = Math.Abs(sum / all);
                if (most > 2 * tolerance || mean > .6 * tolerance || mean > .02 * count * Step) break;
                good = count;
            }
            return good;
        }
    }

    /// <summary>Lines that are almost parallel or at a right angle to the longest one become so exactly.</summary>
    static List<Line> Aligned(List<Line> lines)
    {
        double main = lines.MaxBy(l => l.Count)!.Angle;
        return lines.ConvertAll(l =>
        {
            double off = l.Angle - main, exact = Math.Round(off / (Math.PI / 2)) * Math.PI / 2;
            return Math.Abs(off - exact) < 1.6 * Math.PI / 180 ? l with { Angle = main + exact } : l;
        });
    }

    // ---- Symmetry

    /// <summary>The line about which both halves of an edge are most alike.</summary>
    /// <param name="Difference">Mean distance between one half and the mirrored other one.</param>
    internal static ((double X, double Y) At, double Angle, double Difference) Mirror(Outline edge)
    {
        var field = DistanceField.Of(new[] { edge }, Band);
        var points = Fits.Resampled(edge, Math.Max(1, Polygons.Bounds(edge).Width / 150));
        var (middle, along) = FingerGrabs.Axis(edge);
        double Difference(double angle, double side)
        {
            var at = (X: middle.X - Math.Sin(angle) * side, Y: middle.Y + Math.Cos(angle) * side);
            return points.Average(q => Math.Abs(field.Distance(Mirrored(q, at, angle))));
        }
        var best = new[] { along, along + Math.PI / 2 }.Select(start =>
        {
            double angle = start, side = 0, least = Difference(angle, side);
            for (double turn = 3 * Math.PI / 180, move = 2; move > .01;)
            {
                var next = new[] { (angle + turn, side), (angle - turn, side), (angle, side + move), (angle, side - move) }.Select(t => (Angle: t.Item1, Side: t.Item2, Value: Difference(t.Item1, t.Item2))).MinBy(t => t.Value);
                if (next.Value < least) (angle, side, least) = next;
                else (turn, move) = (turn / 2, move / 2);
            }
            return (Angle: angle, Side: side, Value: least);
        }).MinBy(t => t.Value);
        return ((middle.X - Math.Sin(best.Angle) * best.Side, middle.Y + Math.Cos(best.Angle) * best.Side), best.Angle, best.Value);
    }

    static (double X, double Y) Mirrored((double X, double Y) q, (double X, double Y) at, double angle)
    {
        double cos = Math.Cos(2 * angle), sin = Math.Sin(2 * angle), x = q.X - at.X, y = q.Y - at.Y;
        return (at.X + x * cos + y * sin, at.Y + x * sin - y * cos);
    }

    /// <summary>The mean of an edge and its mirror image.</summary>
    static Outline Symmetric(Outline edge)
    {
        var (at, angle, _) = Mirror(edge);
        var field = DistanceField.Of(new[] { edge }, Band);
        var mean = new DistanceField(Polygons.Bounds(edge.Concat(edge.ConvertAll(q => Mirrored(q, at, angle))).ToList()).Inflate(4 * DistanceField.Step), (float)Band);
        Parallel.For(0, mean.Rows, y =>
        {
            for (int x = 0; x < mean.Columns; x++)
            {
                var q = mean.At(x, y);
                mean.Values[y * mean.Columns + x] = (float)((field.Distance(q) + field.Distance(Mirrored(q, at, angle))) / 2);
            }
        });
        return Largest(mean.Contour(0)) ?? edge;
    }

    // ---- What suits a new thing

    /// <summary>Picks the simplest shape that comes close to the edge.</summary>
    public static TracedItem Suited(TracedItem item)
    {
        var edge = Outlines.Clean(TracedInset.ToOutline(item.Edge), 1e-3);
        double size = Math.Sqrt(Polygons.Area(edge)), near = .35 + .006 * size;
        if (Fits.Circle(edge) is var circle && circle.Error < near) return item with { Style = ShapeStyle.Circle };
        if (Farthest(edge, Rectangle(edge)) < near + .15) return item with { Style = ShapeStyle.Rectangle };
        return item with { Style = ShapeStyle.Clean, IsSymmetric = item.Holes.Count == 0 && Mirror(edge).Difference < .25 + .003 * size };
    }

    static double Farthest(Outline edge, Outline shape)
    {
        var field = DistanceField.Of(new[] { shape }, Band);
        return Fits.Resampled(edge, 1).Max(q => Math.Abs(field.Distance(q)));
    }

    /// <summary>A thing whose edge is just this one, as it was changed by hand. What was straightened before is a part of it.</summary>
    /// <param name="outline">The edge as it is cut.</param>
    public static TracedItem Edited(TracedItem item, Outline outline, IEnumerable<Outline> holes, CameraPose? camera)
    {
        IReadOnlyList<double> Seen(Outline loop) => TracedInset.ToPoints(loop.ConvertAll(q => ShapeFitter.Seen(q, item, camera)));
        // Exact forms and equal halves would undo the change.
        return item with { Edge = Seen(outline), Holes = holes.Where(h => Outlines.Surrounds(outline, h)).Select(Seen).ToArray(), IsEdited = true, Form = null, Style = ShapeStyle.Traced, IsSymmetric = false, Straight = 0, StraightTurn = 0, StraightLines = Array.Empty<StraightLine>() };
    }
}
