using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

// Stored as numbers in project files: only add to the end.
/// <summary><see cref="Drawer"/> is for bins only: the part of their rectangle that lies inside the drawer.</summary>
public enum ShapeKind { Rectangle, Corners, LShape, TShape, UShape, Trapezoid, Triangle, Ellipse, Capsule, Polygon, Custom, Drawer }

public enum CornerStyle { Square, Round, Chamfer, Notch }

public sealed record ShapeCorner(CornerStyle Style = CornerStyle.Square, double Width = 0, double Depth = 0);

/// <summary>A vertex of a custom outline, as a fraction of the width and depth.</summary>
public sealed record ShapePoint(double X, double Y);

/// <summary>
/// The outline of a drawer or bin within its width and depth. Values are replaced, never changed, so shapes can be shared and
/// compared by reference. Sizes are in millimeters and refer to the shape before it was mirrored and turned.
/// </summary>
public sealed record FootprintShape
{
    public const int MinimumSides = 5, MaximumSides = 12;

    public ShapeKind Kind { get; init; }
    /// <summary>Front left, front right, back right, back left.</summary>
    public IReadOnlyList<ShapeCorner>? Corners { get; init; }
    /// <summary>Width of the part cut out of an L, T (on each side) or U, or the back width of a trapezoid.</summary>
    public double CutWidth { get; init; }
    public double CutDepth { get; init; }
    /// <summary>Left edge of a U's opening or a trapezoid's back, or the tip of a triangle. Centered if not set.</summary>
    public double? CutOffset { get; init; }
    public int Sides { get; init; } = 6;
    public IReadOnlyList<ShapePoint>? Points { get; init; }
    /// <summary>Mirrored left to right, before turning.</summary>
    public bool Mirrored { get; init; }
    /// <summary>Counter-clockwise turns by 90°.</summary>
    public int Turns { get; init; }
    /// <summary>Width divided by depth, if that must not change.</summary>
    public double? LockedRatio { get; init; }

    [JsonIgnore] public bool IsPlain => Kind switch
    {
        ShapeKind.Rectangle => true,
        ShapeKind.Corners => Corners is not { Count: 4 } || Corners.All(c => c.Style == CornerStyle.Square),
        ShapeKind.Custom => Points is not { Count: >= 3 },
        _ => !Enum.IsDefined(Kind)
    };
    [JsonIgnore] bool IsTurnedSideways => (Turns & 1) != 0;

    [JsonIgnore] public string Name => Kind switch
    {
        ShapeKind.Corners => "shaped corners", ShapeKind.LShape => "L shape", ShapeKind.TShape => "T shape", ShapeKind.UShape => "U shape", ShapeKind.Trapezoid => "trapezoid",
        ShapeKind.Triangle => "triangle", ShapeKind.Ellipse => "circle / oval", ShapeKind.Capsule => "capsule", ShapeKind.Polygon => $"{Sides}-sided", ShapeKind.Custom => "custom outline",
        ShapeKind.Drawer => "follows drawer", _ => "rectangle"
    };

    /// <summary>A shape with sizes that suit the given space.</summary>
    public static FootprintShape Preset(ShapeKind kind, double width, double depth)
    {
        double corner = Math.Round(Math.Min(width, depth) * .25, 1);
        double Part(double size, double share) => Math.Round(size * share, 1);
        return kind switch
        {
            ShapeKind.Corners => new() { Kind = kind, Corners = Enumerable.Repeat(new ShapeCorner(CornerStyle.Round, corner, corner), 4).ToList() },
            ShapeKind.LShape => new() { Kind = kind, CutWidth = Part(width, .45), CutDepth = Part(depth, .45) },
            ShapeKind.TShape => new() { Kind = kind, CutWidth = Part(width, .28), CutDepth = Part(depth, .5) },
            ShapeKind.UShape => new() { Kind = kind, CutWidth = Part(width, .34), CutDepth = Part(depth, .5) },
            ShapeKind.Trapezoid => new() { Kind = kind, CutWidth = Part(width, .6) },
            _ => new() { Kind = kind }
        };
    }

    public FootprintShape Turned()
    {
        if (Corners is { Count: 4 } c)
        {
            // Every corner keeps the name of the place where it is seen.
            var sideways = new[] { c[3], c[0], c[1], c[2] }.Select(o => o with { Width = o.Depth, Depth = o.Width });
            return this with { Corners = sideways.ToList(), LockedRatio = 1 / LockedRatio };
        }
        var turned = this with { Turns = (Turns + 1) % 4, LockedRatio = 1 / LockedRatio };
        return turned.WithUprightCut();
    }

    /// <summary>Mirrors what is seen, whichever way the shape is turned.</summary>
    /// <param name="sideways">Left to right instead of front to back.</param>
    public FootprintShape Flipped(bool sideways) => Corners is { Count: 4 } c
        ? this with { Corners = sideways ? new[] { c[1], c[0], c[3], c[2] } : new[] { c[3], c[2], c[1], c[0] } }
        : (this with { Mirrored = !Mirrored, Turns = ((sideways ? 0 : 2) - Turns + 8) % 4 }).WithUprightCut();

    /// <summary>An L turned sideways is also a mirrored L with width and depth swapped, which keeps the two sizes meaning what they say.</summary>
    FootprintShape WithUprightCut() => Kind != ShapeKind.LShape || !IsTurnedSideways ? this
        : this with { Turns = (Turns + (Mirrored ? 1 : 3)) % 4, Mirrored = !Mirrored, CutWidth = CutDepth, CutDepth = CutWidth };

    /// <summary>The same outline as a list of points.</summary>
    public static FootprintShape FromPoints(IEnumerable<(double X, double Y)> outline, Rect2 bounds) => new()
    {
        Kind = ShapeKind.Custom, Points = outline.Select(q => new ShapePoint((q.X - bounds.X) / bounds.Width, (q.Y - bounds.Y) / bounds.Height)).ToList()
    };

    /// <summary>The outline, counter-clockwise and with sharp corners, within a rectangle that starts at 0, 0.</summary>
    public Outline Outline(double width, double depth)
    {
        var (w, d) = IsTurnedSideways ? (depth, width) : (width, depth);
        var result = Upright(w, d);
        if (Mirrored) result = result.ConvertAll(q => (w - q.X, q.Y));
        for (int i = 0; i < Turns % 4; i++)
        {
            double height = d;
            result = result.ConvertAll(q => (height - q.Y, q.X));
            (w, d) = (d, w);
        }
        return Outlines.Clean(result);
    }

    Outline Upright(double w, double d)
    {
        // Keeps enough material beside a cut when the shape is made smaller.
        double cutWidth = Math.Clamp(CutWidth, 0, w * .95), cutDepth = Math.Clamp(CutDepth, 0, d * .95);
        double From(double size) => Math.Clamp(CutOffset ?? (w - size) / 2, 0, w - size);
        switch (Kind)
        {
            case ShapeKind.Corners: return WithCorners(w, d);
            case ShapeKind.LShape: return new() { (0, 0), (w, 0), (w, d - cutDepth), (w - cutWidth, d - cutDepth), (w - cutWidth, d), (0, d) };
            case ShapeKind.TShape:
                double side = Math.Min(cutWidth, w * .475);
                return new() { (side, 0), (w - side, 0), (w - side, cutDepth), (w, cutDepth), (w, d), (0, d), (0, cutDepth), (side, cutDepth) };
            case ShapeKind.UShape:
                double from = From(cutWidth);
                return new() { (0, 0), (w, 0), (w, d), (from + cutWidth, d), (from + cutWidth, d - cutDepth), (from, d - cutDepth), (from, d), (0, d) };
            case ShapeKind.Trapezoid:
                double back = From(cutWidth);
                return new() { (0, 0), (w, 0), (back + cutWidth, d), (back, d) };
            case ShapeKind.Triangle: return new() { (0, 0), (w, 0), (From(0), d) };
            case ShapeKind.Ellipse: return Outlines.Ellipse(new(0, 0, w, d), Math.Max(w, d) > 150 ? 120 : 72);
            case ShapeKind.Capsule:
                double r = Math.Min(w, d) / 2;
                return Rounded(w, d, Enumerable.Repeat(new ShapeCorner(CornerStyle.Round, r, r), 4).ToList(), 18);
            case ShapeKind.Polygon:
                int sides = Math.Clamp(Sides, MinimumSides, MaximumSides);
                var round = Enumerable.Range(0, sides).Select(i => (2 * i + 1) * Math.PI / sides - Math.PI / 2).Select(a => (X: Math.Cos(a), Y: Math.Sin(a))).ToList();
                var bounds = Polygons.Bounds(round);
                return round.ConvertAll(q => ((q.X - bounds.X) / bounds.Width * w, (q.Y - bounds.Y) / bounds.Height * d));
            case ShapeKind.Custom when Points is { Count: >= 3 } points: return points.Select(q => (q.X * w, q.Y * d)).ToList();
            default: return Outlines.Rectangle(new(0, 0, w, d));
        }
    }

    /// <summary>Width divided by depth of a circle, or of a polygon with equal sides.</summary>
    [JsonIgnore] public double RegularRatio
    {
        get
        {
            if (Kind != ShapeKind.Polygon) return 1;
            int sides = Math.Clamp(Sides, MinimumSides, MaximumSides);
            var bounds = Polygons.Bounds(Enumerable.Range(0, sides).Select(i => (2 * i + 1) * Math.PI / sides - Math.PI / 2).Select(a => (Math.Cos(a), Math.Sin(a))).ToList());
            return IsTurnedSideways ? bounds.Height / bounds.Width : bounds.Width / bounds.Height;
        }
    }

    Outline WithCorners(double w, double d) => Corners is { Count: 4 } corners ? Rounded(w, d, corners, 12) : Outlines.Rectangle(new(0, 0, w, d));

    static Outline Rounded(double w, double d, IReadOnlyList<ShapeCorner> corners, int segments)
    {
        double Fit(double size, double other, double available) => size + other > available ? size * available / (size + other) : size;
        ShapeCorner At(int i) => corners[i % 4] is { Style: not CornerStyle.Square, Width: > 0, Depth: > 0 } c ? c : new();
        var result = new Outline();
        for (int i = 0; i < 4; i++)
        {
            var corner = At(i);
            bool right = i is 1 or 2, atBack = i >= 2;
            var (x, y) = (right ? w : 0, atBack ? d : 0);
            // The neighbor along the front or back, and the one along the side.
            double cw = Fit(corner.Width, At(i ^ 1).Width, w), cd = Fit(corner.Depth, At(3 - i).Depth, d);
            double ix = right ? -cw : cw, iy = atBack ? -cd : cd;
            // Counter-clockwise, front left and back right are entered along the side, the others along the front or back.
            var (enter, leave) = i is 0 or 2 ? ((x, y + iy), (x + ix, y)) : ((x + ix, y), (x, y + iy));
            switch (corner.Style)
            {
                case CornerStyle.Chamfer: result.Add(enter); result.Add(leave); break;
                case CornerStyle.Notch: result.Add(enter); result.Add((x + ix, y + iy)); result.Add(leave); break;
                case CornerStyle.Round:
                    double start = Math.PI + i * Math.PI / 2;
                    for (int k = 0; k <= segments; k++)
                    {
                        double a = start + k * Math.PI / 2 / segments;
                        result.Add((x + ix + cw * Math.Cos(a), y + iy + cd * Math.Sin(a)));
                    }
                    break;
                default: result.Add((x, y)); break;
            }
        }
        return result;
    }
}

public enum BlockedKind { Rectangle, Circle }

/// <summary>A place in the drawer that bins must keep free, such as a screw, a post or a rail.</summary>
public sealed record BlockedArea(BlockedKind Kind, double X, double Y, double Width, double Depth, double Clearance)
{
    [JsonIgnore] public Rect2 Area => new(X, Y, Width, Depth);
    [JsonIgnore] public Outline Outline => Kind == BlockedKind.Circle ? Outlines.Ellipse(Area, 48) : Outlines.Rectangle(Area);
}
