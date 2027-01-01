using System.Text.Json.Serialization;

namespace PrintCraft3D.Geometry;

/// <summary>A round hollow and a bar reach straight down. A scoop is a bowl that gets shallow towards its edge.</summary>
public enum GrabKind { Round, Bar, Scoop }

/// <summary>Room for fingers beside a thing, so it can be lifted out of its pocket.</summary>
public sealed record FingerGrab
{
    public GrabKind Kind { get; init; } = GrabKind.Bar;
    /// <summary>The middle, in the plane of the pocket.</summary>
    public double X { get; init; }
    public double Y { get; init; }
    /// <summary>Diameter of a round one, or width of a bar.</summary>
    public double Width { get; init; } = 20;
    /// <summary>Of a bar, with its round ends.</summary>
    public double Length { get; init; } = 50;
    /// <summary>Of a bar, in degrees from the direction to the right.</summary>
    public double Angle { get; init; }
    /// <summary>0 for as deep as the pocket.</summary>
    public double Depth { get; init; }
}

/// <summary>The place of a single thing: its outline seen from above, and how deep it lies.</summary>
public sealed record TracedPocket
{
    public string Name { get; init; } = "";
    /// <summary>The outline of the thing in millimeters: x and y of every point in turn.</summary>
    public IReadOnlyList<double> Points { get; init; } = Array.Empty<double>();
    /// <summary>Openings in the thing, which pegs reach into.</summary>
    public IReadOnlyList<IReadOnlyList<double>> Holes { get; init; } = Array.Empty<IReadOnlyList<double>>();
    /// <summary>0 for the whole height of the block.</summary>
    public double Depth { get; init; }
    /// <summary>Room around the thing on every side.</summary>
    public double Clearance { get; init; } = .6;
    public IReadOnlyList<FingerGrab> Grabs { get; init; } = Array.Empty<FingerGrab>();
    /// <summary>Areas where the material stays, such as the wall to another pocket. Each has an outline and its holes, and cuts back the grabs too.</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> Kept { get; init; } = Array.Empty<IReadOnlyList<IReadOnlyList<double>>>();

    [JsonIgnore] public Outline Outline => TracedInset.ToOutline(Points);
    [JsonIgnore] public IEnumerable<Outline> Loops => Holes.Select(TracedInset.ToOutline).Prepend(Outline);

    public bool Equals(TracedPocket? o) => o is not null && (Name, Depth, Clearance) == (o.Name, o.Depth, o.Clearance) && Points.SequenceEqual(o.Points) && Grabs.SequenceEqual(o.Grabs) &&
        AreSame(Holes, o.Holes) && AreSame(Kept, o.Kept);
    public override int GetHashCode() => HashCode.Combine(Name, Depth, Clearance, Points.Count, Grabs.Count);

    public static bool AreSame(IReadOnlyList<IReadOnlyList<double>> a, IReadOnlyList<IReadOnlyList<double>> b) => a.Count == b.Count && a.Zip(b).All(p => p.First.SequenceEqual(p.Second));
    public static bool AreSame(IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> a, IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> b) => a.Count == b.Count && a.Zip(b).All(p => AreSame(p.First, p.Second));

    /// <summary>The pocket cut off at the edge of a convex area, with its grabs. The same if it is within.</summary>
    public TracedPocket Within(Outline area)
    {
        var space = InsetShape.SpaceOf(this).Inflate(.8);
        if (Outlines.Rectangle(space).All(q => Outlines.Contains(area, q))) return this;
        // The material needs to reach just a little beyond the pocket.
        space = space.Inflate(2);
        var wall = new List<IReadOnlyList<double>> { TracedInset.ToPoints(Outlines.Rectangle(space.Inflate(4))) };
        if (Outlines.Clip(area, space).FirstOrDefault() is { Count: >= 3 } free && Polygons.Area(free) >= 4) wall.Add(TracedInset.ToPoints(free));
        return this with { Kept = Kept.Append(wall).ToArray() };
    }

    /// <summary>Turns the pocket around the origin, after mirroring it left to right if wanted, and then moves it.</summary>
    public TracedPocket Placed(double x, double y, double degrees, bool isMirrored = false)
    {
        double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a), side = isMirrored ? -1 : 1;
        (double X, double Y) Place((double X, double Y) q) => (q.X * side * cos - q.Y * sin + x, q.X * side * sin + q.Y * cos + y);
        IReadOnlyList<double> Moved(IReadOnlyList<double> points) => TracedInset.ToPoints(TracedInset.ToOutline(points).ConvertAll(Place));
        return this with
        {
            Points = Moved(Points), Holes = Holes.Select(Moved).ToArray(), Kept = Kept.Select(area => area.Select(Moved).ToArray()).ToArray(),
            Grabs = Grabs.Select(g =>
            {
                var at = Place((g.X, g.Y));
                return g with { X = at.X, Y = at.Y, Angle = (isMirrored ? 180 - g.Angle : g.Angle) + degrees };
            }).ToArray()
        };
    }
}

/// <summary>Pockets for one or more things, in fixed places to each other. It can be a part of any insert.</summary>
public sealed record TracedInset
{
    public const int MostPockets = 40, MostGrabs = 12;
    const double Largest = 1000;

    public string Name { get; init; } = "";
    /// <summary>Slope around the upper edge of the pockets, which leads things in. 0 for none.</summary>
    public double Bevel { get; init; } = .8;
    public IReadOnlyList<TracedPocket> Pockets { get; init; } = Array.Empty<TracedPocket>();

    /// <summary>The outside of the block that the pockets were arranged in. Null if they can go anywhere.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Rect2? Block { get; init; }

    [JsonIgnore] public bool HasGrabs => Pockets.Any(p => p.Grabs.Count > 0);

    public bool Equals(TracedInset? o) => o is not null && (Name, Bevel, Block) == (o.Name, o.Bevel, o.Block) && Pockets.SequenceEqual(o.Pockets);
    public override int GetHashCode() => HashCode.Combine(Name, Bevel, Pockets.Count);

    public TracedInset Mirrored() => this with { Pockets = Pockets.Select(p => p.Placed(0, 0, 0, isMirrored: true)).ToArray(), Block = Block is { } b ? b with { X = -b.Right } : null };

    /// <summary>Turns it for good. A block that does not stand upright afterwards is forgotten.</summary>
    public TracedInset Turned(double degrees)
    {
        Rect2? block = null;
        if (Block is { } b && degrees % 90 == 0)
        {
            var turned = Outlines.Rectangle(b);
            for (int k = (int)(degrees / 90 % 4 + 4) % 4; k > 0; k--) turned = turned.ConvertAll(q => (-q.Y, q.X));
            block = Polygons.Bounds(turned);
        }
        return this with { Pockets = Pockets.Select(p => p.Placed(0, 0, degrees)).ToArray(), Block = block };
    }

    /// <summary>Gives every pocket a bar for the fingers, or takes all of them away.</summary>
    public TracedInset WithGrabs(bool hasGrabs) => this with { Pockets = Pockets.Select(p => p with { Grabs = hasGrabs ? new[] { FingerGrabs.Across(p.Outline) } : Array.Empty<FingerGrab>() }).ToArray() };

    public static Outline ToOutline(IReadOnlyList<double> points)
    {
        var result = new Outline(points.Count / 2);
        for (int i = 0; i + 1 < points.Count; i += 2) result.Add((points[i], points[i + 1]));
        return result;
    }

    /// <summary>Rounded to a thousandth, which keeps files short.</summary>
    public static double[] ToPoints(Outline outline) => outline.SelectMany(q => new[] { Math.Round(q.X, 3), Math.Round(q.Y, 3) }).ToArray();

    /// <summary>The inset with every value within what can be built. Null if no usable pocket is left.</summary>
    public static TracedInset? Limited(TracedInset? inset)
    {
        if (inset is null) return null;
        static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        static IReadOnlyList<double>? Usable(IReadOnlyList<double>? points)
        {
            if (points is null || points.Count > 20000 || points.Any(v => !double.IsFinite(v) || Math.Abs(v) > Largest)) return null;
            var clean = Outlines.Clean(ToOutline(points), 1e-3);
            return clean.Count >= 3 && Polygons.Area(clean) >= 4 ? points : null;
        }
        static IReadOnlyList<IReadOnlyList<double>>[] Areas(IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>>? areas) =>
            (areas ?? Array.Empty<IReadOnlyList<IReadOnlyList<double>>>()).Where(a => a is not null).Take(MostPockets).Select(a => (IReadOnlyList<IReadOnlyList<double>>)a.Where(o => Usable(o) is not null).ToArray()).Where(a => a.Count > 0).ToArray();
        var pockets = (inset.Pockets ?? Array.Empty<TracedPocket>()).Where(p => p is not null && Usable(p.Points) is not null).Take(MostPockets).Select(p => p with
        {
            Name = (p.Name ?? "").Trim(), Depth = p.Depth < .5 ? 0 : Clamp(p.Depth, .5, 500), Clearance = Clamp(p.Clearance, 0, 10),
            Kept = Areas(p.Kept), Holes = (p.Holes ?? Array.Empty<IReadOnlyList<double>>()).Where(h => Usable(h) is not null).ToArray(),
            Grabs = (p.Grabs ?? Array.Empty<FingerGrab>()).Where(g => g is not null).Take(MostGrabs).Select(FingerGrabs.Limited).ToArray()
        }).ToArray();
        return pockets.Length == 0 ? null : inset with { Name = string.IsNullOrWhiteSpace(inset.Name) ? "Traced shape" : inset.Name.Trim(), Bevel = inset.Bevel < .1 ? 0 : Clamp(inset.Bevel, .2, 4), Pockets = pockets,
            Block = inset.Block is { Width: >= 5 and <= 2000, Height: >= 5 and <= 2000 } b && Math.Abs(b.X) <= 2000 && Math.Abs(b.Y) <= 2000 ? b : null };
    }
}

public static class FingerGrabs
{
    /// <summary>How far a bar reaches beyond a thing on both sides, for the tip of a finger.</summary>
    const double Fingertip = 13;

    public static FingerGrab Limited(FingerGrab g)
    {
        static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        double width = Clamp(g.Width, 6, 100);
        return g with { Kind = Enum.IsDefined(g.Kind) ? g.Kind : default, X = Clamp(g.X, -2000, 2000), Y = Clamp(g.Y, -2000, 2000), Width = width, Length = Clamp(g.Length, width, 400), Angle = double.IsFinite(g.Angle) ? Math.Round(g.Angle % 360, 3) : 0, Depth = g.Depth < .5 ? 0 : Clamp(g.Depth, 2, 500) };
    }

    /// <summary>A bar for thumb and finger across the middle of a thing, where it does not tip when it is lifted.</summary>
    public static FingerGrab Across(Outline outline)
    {
        var (middle, along) = Axis(outline);
        // Seen along the thing, the bar lies where a line across its middle enters and leaves it.
        (double X, double Y) across = (-Math.Sin(along), Math.Cos(along));
        double from = double.MaxValue, to = double.MinValue, half = 0;
        for (int i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            double Ahead((double X, double Y) q) => (q.X - middle.X) * across.Y - (q.Y - middle.Y) * across.X;
            double Beside((double X, double Y) q) => (q.X - middle.X) * across.X + (q.Y - middle.Y) * across.Y;
            double u = Ahead(a), v = Ahead(b);
            half = Math.Max(half, Math.Abs(u));
            if (u > 0 == v > 0) continue;
            double at = Beside(a) + (Beside(b) - Beside(a)) * u / (u - v);
            (from, to) = (Math.Min(from, at), Math.Max(to, at));
        }
        if (from > to) (from, to) = (-10, 10);
        double centre = (from + to) / 2;
        return Limited(new()
        {
            Kind = GrabKind.Bar, X = Math.Round(middle.X + across.X * centre, 2), Y = Math.Round(middle.Y + across.Y * centre, 2),
            Width = Math.Round(Math.Clamp(half * .6, 12, 22), 1), Length = Math.Round(to - from + 2 * Fingertip, 1), Angle = Math.Round(along * 180 / Math.PI + 90, 2)
        });
    }

    /// <summary>The middle of an area, and the direction in which it is longest.</summary>
    public static ((double X, double Y) Middle, double Angle) Axis(Outline outline)
    {
        double area = 0, x = 0, y = 0, xx = 0, yy = 0, xy = 0;
        // Close to the outline, so nothing is lost by rounding.
        var o = outline[0];
        for (int i = 0; i < outline.Count; i++)
        {
            var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
            double ax = p.X - o.X, ay = p.Y - o.Y, bx = q.X - o.X, by = q.Y - o.Y, cross = ax * by - bx * ay;
            area += cross / 2;
            x += (ax + bx) * cross / 6;
            y += (ay + by) * cross / 6;
            xx += (ax * ax + ax * bx + bx * bx) * cross / 12;
            yy += (ay * ay + ay * by + by * by) * cross / 12;
            xy += (ax * by + 2 * ax * ay + 2 * bx * by + bx * ay) * cross / 24;
        }
        if (Math.Abs(area) < 1e-9) return (o, 0);
        x /= area;
        y /= area;
        return ((x + o.X, y + o.Y), Math.Atan2(2 * (xy / area - x * y), xx / area - x * x - (yy / area - y * y)) / 2);
    }
}
