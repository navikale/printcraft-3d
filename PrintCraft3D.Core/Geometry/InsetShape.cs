using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace PrintCraft3D.Geometry;

/// <summary>
/// The openings of a traced inset, joined with their finger grabs. Things and grabs may overlap in any way: at every depth the opening
/// is a single area, whose corners between a thing and its grab are rounded.
/// </summary>
public sealed class InsetShape
{
    /// <param name="Lower">Goes straight up from the bottom.</param>
    /// <param name="Upper">The same points at the upper side, further out by the bevel.</param>
    public sealed record Opening(Outline Lower, Outline Upper);
    /// <summary>Material that fills the openings between two depths.</summary>
    public sealed record Filling(double From, double To, IReadOnlyList<(Outline Outline, List<Outline> Holes)> Areas);

    const double Blend = 4, Band = 7, Sunk = .3;
    static readonly ConditionalWeakTable<TracedInset, ConcurrentDictionary<double, InsetShape>> known = new();

    readonly IReadOnlyList<(TracedPocket Pocket, DistanceField Field, IReadOnlyList<DistanceField> Kept)> pockets;
    readonly DistanceField top;
    readonly List<Outline> sunk;

    /// <summary>Shapes are kept as long as their inset, because arranging an insert asks for them many times.</summary>
    /// <param name="turn">In degrees, to the left as seen from above.</param>
    public static InsetShape Of(TracedInset inset, double turn = 0) => known.GetValue(inset, _ => new()).GetOrAdd(turn, _ => new(inset, turn));

    InsetShape(TracedInset inset, double turn)
    {
        pockets = inset.Pockets.Select(p => turn == 0 ? p : p.Placed(0, 0, turn)).Select(p => (p, DistanceField.Of(p.Loops.ToList(), Band + p.Clearance), (IReadOnlyList<DistanceField>)p.Kept.Select(a => DistanceField.Of(a.Select(TracedInset.ToOutline).ToList(), Band)).ToList())).ToList();
        Bevel = inset.Bevel;
        if (inset.Block is { } made)
        {
            double x = made.X + made.Width / 2, y = made.Y + made.Height / 2, a = turn * Math.PI / 180;
            Placing = (x * Math.Cos(a) - y * Math.Sin(a), x * Math.Sin(a) + y * Math.Cos(a));
        }
        top = Open(0, 1000, 0);
        var loops = top.Contour(0);
        // Whatever is within another loop is a peg, or a pocket in one.
        var outer = loops.Where(o => !loops.Any(other => other != o && Outlines.Contains(other, o[0]))).ToList();
        Openings = Bevelled(outer);
        Pegs = Lettering.Grouped(loops.Except(outer).ToList());
        Reach = top.Contour(Bevel).Where(o => Polygons.SignedArea(o) > 0).ToList();
        sunk = top.Contour(Sunk).Where(o => Polygons.SignedArea(o) > 0).ToList();
        Bounds = Reach.Count == 0 ? default : Polygons.Bounds(Reach.SelectMany(o => o).ToList());
    }

    public double Bevel { get; }
    /// <summary>The space that the openings take with their bevel.</summary>
    public Rect2 Bounds { get; }
    public (double X, double Y) Middle => (Bounds.X + Bounds.Width / 2, Bounds.Y + Bounds.Height / 2);
    /// <summary>What belongs in the middle of the block that the inset was arranged in. Null if any place is as good.</summary>
    public (double X, double Y)? Placing { get; }
    /// <summary>The outlines that must stay within a block.</summary>
    public IReadOnlyList<Outline> Reach { get; }
    public IReadOnlyList<Opening> Openings { get; }
    /// <summary>What stands within the openings, as high as the block.</summary>
    public IReadOnlyList<(Outline Outline, List<Outline> Holes)> Pegs { get; }

    /// <summary>The openings with some room around them.</summary>
    public List<Outline> Around(double room) => DistanceField.Grown(top.Contour(0), room);

    /// <summary>The area that both open, in square millimeters.</summary>
    public double Shared(InsetShape other)
    {
        var (a, b) = (top, other.top);
        int left = Math.Max(a.Left, b.Left), right = Math.Min(a.Left + a.Columns, b.Left + b.Columns), bottom = Math.Max(a.Bottom, b.Bottom), above = Math.Min(a.Bottom + a.Rows, b.Bottom + b.Rows), nodes = 0;
        for (int y = bottom; y < above; y++)
            for (int x = left; x < right; x++)
                if (a.Values[(y - a.Bottom) * a.Columns + x - a.Left] < 0 && b.Values[(y - b.Bottom) * b.Columns + x - b.Left] < 0) nodes++;
        return nodes * DistanceField.Step * DistanceField.Step;
    }

    /// <summary>The area of the openings, without pegs.</summary>
    public double Area => Openings.Sum(o => Polygons.Area(o.Lower)) - Pegs.Sum(p => Polygons.Area(p.Outline) - p.Holes.Sum(Polygons.Area));

    List<Opening> Bevelled(List<Outline> outer)
    {
        var wide = outer.ConvertAll(o => Bevel > 0 ? Outlines.Offset(o, -Bevel) : new());
        // Without room for the slope, the edge stays as it is.
        bool IsFree(int i) => wide[i].Count >= 3 && !Enumerable.Range(0, outer.Count).Any(k => k != i && Outlines.AreCloserThan(wide[i], wide[k].Count >= 3 ? wide[k] : outer[k], .1));
        return outer.Select((o, i) => new Opening(o, IsFree(i) ? wide[i] : o)).ToList();
    }

    /// <summary>The distance to the opening at some depth.</summary>
    /// <param name="whole">Height of the block above its floor.</param>
    /// <param name="depth">Of all pockets, or 0 for the depth that each has.</param>
    DistanceField Open(double at, double whole, double depth)
    {
        var parts = pockets.SelectMany(p => p.Pocket.Grabs.Select(g => Around(g)).Append(Polygons.Bounds(p.Pocket.Outline).Inflate(p.Pocket.Clearance))).ToList();
        double around = Math.Max(Bevel, Sunk) + 3 * DistanceField.Step;
        var area = parts.Aggregate((a, b) => Rect2.Between((Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), (Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)))).Inflate(around);
        var result = new DistanceField(area, (float)Band);
        foreach (var (pocket, field, kept) in pockets)
        {
            double own = Deep(depth > 0 ? depth : pocket.Depth, whole);
            var grabs = pocket.Grabs.Select(g => (Grab: g, Depth: g.Depth > 0 ? Deep(g.Depth, whole) : own)).Where(g => g.Depth > at).Select(g => At(g.Grab, g.Depth, at)).ToList();
            bool isOpen = own > at;
            if (!isOpen && grabs.Count == 0) continue;
            Parallel.For(0, result.Rows, y =>
            {
                for (int x = 0; x < result.Columns; x++)
                {
                    double value = Band;
                    if (isOpen)
                    {
                        int i = result.Left + x - field.Left, j = result.Bottom + y - field.Bottom;
                        if (i >= 0 && j >= 0 && i < field.Columns && j < field.Rows) value = field.Values[j * field.Columns + i] - pocket.Clearance;
                    }
                    var q = result.At(x, y);
                    foreach (var grab in grabs) value = Joined(value, grab(q));
                    foreach (var wall in kept)
                    {
                        int i = result.Left + x - wall.Left, j = result.Bottom + y - wall.Bottom;
                        if (i >= 0 && j >= 0 && i < wall.Columns && j < wall.Rows) value = Math.Max(value, -wall.Values[j * wall.Columns + i]);
                    }
                    int node = y * result.Columns + x;
                    if (value < result.Values[node]) result.Values[node] = (float)value;
                }
            });
        }
        return result;
    }

    /// <summary>The nearer of two distances, with a rounded corner where both are alike.</summary>
    static double Joined(double a, double b)
    {
        double h = Math.Max(Blend - Math.Abs(a - b), 0) / Blend;
        return Math.Min(a, b) - h * h * Blend / 4;
    }

    static double Deep(double depth, double whole) => depth <= 0 || depth > whole - .4 ? whole : depth;

    /// <summary>The space that a pocket can take with its grabs.</summary>
    internal static Rect2 SpaceOf(TracedPocket p) => p.Grabs.Select(Around).Append(Polygons.Bounds(p.Outline).Inflate(p.Clearance)).Aggregate((a, b) => Rect2.Between((Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), (Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom))));

    static Rect2 Around(FingerGrab g)
    {
        // Where a grab ends right at the edge of a thing, the rounding reaches a little beyond both.
        double half = (g.Kind == GrabKind.Bar ? Math.Max(g.Length, g.Width) : g.Width) / 2 + Blend / 4;
        return new(g.X - half, g.Y - half, 2 * half, 2 * half);
    }

    static Func<(double X, double Y), double> At(FingerGrab g, double depth, double at)
    {
        double radius = g.Width / 2, straight = g.Kind == GrabKind.Bar ? Math.Max(0, (g.Length - g.Width) / 2) : 0, a = g.Angle * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a);
        if (g.Kind == GrabKind.Scoop) radius *= Math.Sqrt(Math.Max(0, 1 - at / depth * (at / depth)));
        return q =>
        {
            double dx = q.X - g.X, dy = q.Y - g.Y, u = Math.Max(0, Math.Abs(dx * cos + dy * sin) - straight), v = dy * cos - dx * sin;
            return Math.Sqrt(u * u + v * v) - radius;
        };
    }

    /// <summary>What fills the openings again below shallow pockets, from above to below. Depths count from the upper side.</summary>
    public IReadOnlyList<Filling> Fillings(double whole, double depth)
    {
        var depths = new SortedSet<double> { 0, whole };
        bool hasScoop = false;
        foreach (var (pocket, _, _) in pockets)
        {
            double own = Deep(depth > 0 ? depth : pocket.Depth, whole);
            depths.Add(own);
            foreach (var g in pocket.Grabs)
            {
                double deep = g.Depth > 0 ? Deep(g.Depth, whole) : own;
                depths.Add(deep);
                if (g.Kind != GrabKind.Scoop) continue;
                hasScoop = true;
                int steps = Math.Clamp((int)Math.Ceiling(deep / .8), 4, 24);
                for (int i = 1; i < steps; i++) depths.Add(deep * i / steps);
            }
        }
        // Steps that are thinner than a printed layer are not worth a solid.
        var levels = new List<double>();
        foreach (double d in depths) if (levels.Count == 0 || d - levels[^1] > .15) levels.Add(d);
        levels[^1] = whole;
        return Enumerable.Range(0, levels.Count - 1).Where(i => i > 0 || hasScoop).AsParallel().AsOrdered().Select(i =>
        {
            var open = Open((levels[i] + levels[i + 1]) / 2, whole, depth).Contour(0);
            return new Filling(Math.Max(levels[i], Bevel), levels[i + 1], Lettering.Grouped(sunk.Concat(open).ToList()));
        }).Where(f => f.To > f.From + .05).ToList();
    }
}
