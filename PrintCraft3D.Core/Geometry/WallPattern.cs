using static PrintCraft3D.Geometry.Relief;

namespace PrintCraft3D.Geometry;

public enum PatternKind { None, Diamonds, Ribs, Spiral, Rings, Waves, Honeycomb, Bumps, Bricks, Weave, CircleHoles, HexHoles, Reeds, Planks, Chevrons, Scales, Tripods, Leather, Slashes }

/// <summary>Where the walls have their pattern: all the way around with the corners, only at the front and the back, or on all flat parts between the corners.</summary>
public enum PatternFaces { Around, FrontAndBack, Flat }

/// <summary>The pattern of a wall. Sizes are in millimeters.</summary>
public sealed record WallPattern
{
    public PatternKind Kind { get; init; } = PatternKind.Diamonds;
    /// <summary>Width of a cell of the pattern, or of a hole.</summary>
    public double Size { get; init; } = 4;
    /// <summary>The least wall between holes.</summary>
    public double Gap { get; init; } = 2;
    public double Depth { get; init; } = .8;
    /// <summary>True if the pattern stands out from the wall instead of being cut into it.</summary>
    public bool IsRaised { get; init; }
    /// <summary>Plain wall below and above the pattern.</summary>
    public double Bottom { get; init; } = 8;
    public double Top { get; init; } = 14;
    public PatternFaces Faces { get; init; }
    /// <summary>True for a pattern on the surface, rather than none or holes.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsRelief => Kind != PatternKind.None && !Patterns.IsHoles(Kind);
}

/// <summary>Surface patterns, as a height from 0 to 1. They repeat after every whole step across.</summary>
public static class Patterns
{
    /// <summary>True for patterns that go through the wall.</summary>
    public static bool IsHoles(PatternKind kind) => kind is PatternKind.CircleHoles or PatternKind.HexHoles;

    /// <param name="across">Way around the wall, in cells.</param>
    /// <param name="up">Way up the wall, in cells.</param>
    public static double Wall(PatternKind kind, double across, double up) => kind switch
    {
        PatternKind.Diamonds => Diamonds(across, up),
        PatternKind.Ribs => Wave(across),
        PatternKind.Spiral => Wave(across + up * .6),
        PatternKind.Rings => Wave(up),
        PatternKind.Waves => Wave(across + .3 * Math.Sin(up * Math.PI / 2)),
        PatternKind.Honeycomb => Honeycomb(across, up),
        PatternKind.Bumps => Bumps(across, up),
        PatternKind.Bricks => Bricks(across, up),
        PatternKind.Weave => Weave(across, up),
        PatternKind.Reeds => Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * Part(across) - 1, 2))),
        PatternKind.Planks => Plank(across),
        PatternKind.Chevrons => Wave(across + 2 * Math.Abs(Part(up / 4) - .5)),
        PatternKind.Scales => Scales(across, up),
        PatternKind.Tripods => Tripods(across, up),
        PatternKind.Leather => Leather(across, up),
        PatternKind.Slashes => Math.Clamp((.42 - Math.Abs(Part(across + 1.4 * up) - .5)) / .16, 0, 1),
        _ => 0
    };

    /// <summary>Patterns that are the same at every height.</summary>
    public static bool IsUpright(PatternKind kind) => kind is PatternKind.Ribs or PatternKind.Reeds or PatternKind.Planks;

    /// <summary>Patterns with many small shapes in one cell, which should be large and needs many points.</summary>
    public static bool IsLarge(PatternKind kind) => kind is PatternKind.Tripods or PatternKind.Leather;
    /// <summary>The size to start with when the pattern of a wall is changed.</summary>
    public static double SizeFor(PatternKind kind, WallPattern before, double large = 20, double small = 8) => IsLarge(kind) ? Math.Max(large, before.Size) : IsLarge(before.Kind) ? small : before.Size;

    /// <summary>The distance between points at which a pattern is still sharp.</summary>
    /// <param name="cell">Width of a cell.</param>
    public static double Step(PatternKind kind, double cell) => IsLarge(kind) ? Math.Clamp(cell / 60, .3, .6) : kind == PatternKind.Slashes ? Math.Clamp(cell / 30, .25, .8)
        : Math.Clamp(cell / (kind is PatternKind.Diamonds or PatternKind.Rings or PatternKind.Spiral or PatternKind.Waves or PatternKind.Chevrons ? 6 : 10), .25, 1.5);

    /// <summary>How much of a pattern there is where a wall faces a way.</summary>
    /// <param name="toFront">How far the way outwards points to the front or the back, from 0 to 1.</param>
    public static double Share(PatternFaces faces, double toFront) => faces != PatternFaces.FrontAndBack ? 1 : Math.Clamp((Math.Abs(toFront) - .72) / .16, 0, 1);

    /// <summary>The outline of one of the interlocking shapes with three arms, around the origin. Neighbors above each other are 1 apart, and columns <see cref="TripodColumn"/>.</summary>
    /// <param name="inset">Makes it smaller on every side.</param>
    public static Outline Tripod(double inset)
    {
        const double full = TripodHalf;
        double half = full - inset, notch = half / full / 3, tip = 2.0 / 3 - inset * 2 / Math.Sqrt(3), shoulder = tip - half / Math.Sqrt(3);
        var result = new Outline();
        for (int k = 0; k < 3; k++)
        {
            double a = -Math.PI / 2 + k * 2 * Math.PI / 3, cos = Math.Cos(a), sin = Math.Sin(a);
            foreach (var (along, aside) in new[] { (shoulder, -half), (tip, 0), (shoulder, half) }) result.Add((along * cos - aside * sin, along * sin + aside * cos));
            // The notch before the next arm, into which that of a neighbor points.
            result.Add((notch * Math.Cos(a + Math.PI / 3), notch * Math.Sin(a + Math.PI / 3)));
        }
        return result;
    }
    const double TripodHalf = .28867513459481287;
    public const double TripodColumn = .8660254037844386;

    /// <summary>Shapes with three arms that lock into each other. Every arm is a low roof with its ridge along the middle, and ends in a point. Grooves are between them. Two columns make a cell.</summary>
    static double Tripods(double x, double y)
    {
        const double groove = .055, eaves = .45;
        double px = x * 2 * TripodColumn, py = y * 2 * TripodColumn, best = 0;
        int column = (int)Math.Round(px / TripodColumn);
        for (int i = column - 1; i <= column + 1; i++)
        {
            double shift = i % 2 == 0 ? 0 : .5;
            int row = (int)Math.Round(py - shift);
            for (int j = row - 1; j <= row + 1; j++)
            {
                double dx = px - i * TripodColumn, dy = py - shift - j;
                foreach (var (ax, ay) in Arms)
                {
                    double along = dx * ax + dy * ay, aside = Math.Abs(dx * ay - dy * ax), left = (2.0 / 3 - aside / Math.Sqrt(3) - along) * TripodColumn;
                    if (along >= 0 && aside < TripodHalf && left > 0) best = Math.Max(best, Math.Min(1 - (1 - eaves) * aside / TripodHalf, Math.Min(TripodHalf - aside, left) / groove));
                }
            }
        }
        return best;
    }
    static readonly (double X, double Y)[] Arms = { (0, -1), (TripodColumn, .5), (-TripodColumn, .5) };

    /// <summary>How many grains of leather are side by side in a cell.</summary>
    const int Grains = 6;

    /// <summary>The middle of a grain. Grains are a grid whose places are moved at random, but always in the same way.</summary>
    internal static (double X, double Y) Grain(int column, int row) => (column + .5 + .8 * (Random(column, row, 1) - .5), row + .5 + .8 * (Random(column, row, 2) - .5));
    static double Random(int a, int b, int c)
    {
        uint h = unchecked((uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u);
        h = unchecked((h ^ h >> 13) * 1274126177u);
        return ((h ^ h >> 16) & 0xffff) / 65535.0;
    }

    /// <summary>Uneven rounded grains with creases between them, as leather has.</summary>
    static double Leather(double x, double y)
    {
        double px = x * Grains, py = y * Grains, first = double.MaxValue, second = double.MaxValue, height = 1;
        int column = (int)Math.Floor(px), row = (int)Math.Floor(py);
        for (int i = column - 2; i <= column + 2; i++)
            for (int j = row - 2; j <= row + 2; j++)
            {
                // The grains repeat after every cell across.
                int own = (i % Grains + Grains) % Grains;
                var at = Grain(own, j);
                double dx = px - at.X - (i - own), dy = py - at.Y, d = dx * dx + dy * dy;
                if (d < first) (second, first, height) = (first, d, .8 + .2 * Random(own, j, 3));
                else if (d < second) second = d;
            }
        double t = 1 - Math.Clamp((Math.Sqrt(second) - Math.Sqrt(first)) / .5, 0, 1);
        return height * (1 - t * t);
    }

    static double Honeycomb(double x, double y)
    {
        double row = Math.Sqrt(3), nearest = double.MaxValue;
        foreach (double shift in new[] { 0, .5 })
        {
            double dx = Math.Abs(x - shift - Math.Round(x - shift)), dy = Math.Abs(y - shift * row - row * Math.Round((y - shift * row) / row));
            nearest = Math.Min(nearest, Math.Max(dx, dx * .5 + dy * row / 2));
        }
        return Math.Clamp((.5 - nearest) / .18, 0, 1);
    }

    static double Bumps(double x, double y)
    {
        double row = Math.Floor(y), dx = Part(x + (row % 2 == 0 ? 0 : .5)) - .5, dy = Part(y) - .5;
        return Math.Sqrt(Math.Max(0, 1 - (dx * dx + dy * dy) / .18));
    }

    static double Bricks(double x, double y)
    {
        double row = Math.Floor(y * 2), dx = .5 - Math.Abs(Part(x + (row % 2 == 0 ? 0 : .5)) - .5), dy = .5 - Math.Abs(Part(y * 2) - .5);
        return Math.Clamp(Math.Min(dx / .12, dy / .24), 0, 1);
    }

    /// <summary>Boards with narrow grooves between them, a little rounded.</summary>
    static double Plank(double x)
    {
        double beside = Math.Min(Part(x), 1 - Part(x));
        return .75 * Math.Clamp(beside / .06, 0, 1) + .25 * Math.Sqrt(1 - Math.Pow(1 - 2 * beside, 2));
    }

    /// <summary>Round scales in shifted rows, of which each covers the one above.</summary>
    static double Scales(double x, double y)
    {
        double v = 2 * y, row = Math.Floor(v), best = 0;
        for (int k = 0; k < 2; k++)
        {
            double from = row - k, dx = Part(x + (from % 2 == 0 ? 0 : .5)) - .5, r = Math.Sqrt(dx * dx + Math.Pow((v - from - 1) / 2, 2));
            if (r <= .5 && v - from <= 1) return .35 + 1.3 * r;
            if (r <= .5) best = Math.Max(best, .35 + 1.3 * r);
        }
        return Math.Min(best, 1);
    }

    static double Weave(double x, double y)
    {
        // Strands in both directions, of which the upper one shows. Two make a cell, so the pattern closes.
        double u = 2 * x, v = 2 * y;
        bool isLevel = ((long)Math.Floor(u) + (long)Math.Floor(v)) % 2 == 0;
        var (along, beside) = isLevel ? (Part(u), Part(v)) : (Part(v), Part(u));
        return Math.Sin(Math.PI * along) * .5 * Math.Clamp(Math.Min(beside, 1 - beside) / .15, 0, 1) + .5 * Math.Clamp(Math.Min(beside, 1 - beside) / .15, 0, 1);
    }

    /// <summary>Depth of the top of a lid, from 0 to 1.</summary>
    public static double Top(LidTop top, double x, double y) => top switch
    {
        LidTop.Stripes => Peak((x + y) / 6),
        LidTop.Rings => Peak(Math.Sqrt(x * x + y * y) / 5),
        LidTop.Rays => Wave(24 * Math.Atan2(y, x) / (2 * Math.PI)) * Math.Clamp((Math.Sqrt(x * x + y * y) - 8) / 6, 0, 1),
        LidTop.Diamonds => 1 - Diamonds(x / 5, y / 5),
        LidTop.Tripods => 1 - Tripods(x / 18, y / 18),
        LidTop.Leather => 1 - Leather(x / 24, y / 24),
        _ => 0
    };
}
