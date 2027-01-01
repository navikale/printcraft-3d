namespace PrintCraft3D.Geometry;

/// <summary>What the side of a lid has for the fingers.</summary>
public enum LidGrip { Smooth, Ribs, Scallops, Diamonds, Panels }
public enum LidTop { Plain, Stripes, Rings, Rays, Diamonds, Tripods, Leather }

/// <summary>The look of a lid, which can be chosen in the same way in all tools. Sizes are in millimeters.</summary>
public sealed record LidFinish
{
    public LidTop Top { get; init; }
    /// <summary>Cut into the top, in place of its pattern.</summary>
    public string Text { get; init; } = "";
    public bool HasHoles { get; init; }
    public double HoleSize { get; init; } = 4;
    /// <summary>Size of a rounded opening in the middle, such as for tissues. 0 for none.</summary>
    public double OpeningLength { get; init; }
    public double OpeningWidth { get; init; } = 30;

    /// <summary>How far the edge stands out. The grip is cut into what stands out.</summary>
    public double Overhang { get; init; }
    public LidGrip Grip { get; init; }
    /// <summary>Repeats of the grip all around.</summary>
    public int GripCount { get; init; } = 40;
    public double GripDepth { get; init; } = 1.2;
    /// <summary>Adds a ring of soft material.</summary>
    public bool HasSeal { get; init; }

    /// <summary>The finish with every value within what can be built.</summary>
    public static LidFinish Limited(LidFinish? f)
    {
        static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        if (f is null) return new();
        return f with
        {
            Top = Enum.IsDefined(f.Top) ? f.Top : default, Text = f.Text?.Trim() ?? "", HoleSize = Clamp(f.HoleSize, 1, 15), OpeningLength = f.OpeningLength < 5 ? 0 : Clamp(f.OpeningLength, 5, 500), OpeningWidth = Clamp(f.OpeningWidth, 5, 500),
            Overhang = f.Overhang < .2 ? 0 : Clamp(f.Overhang, .4, 8), Grip = Enum.IsDefined(f.Grip) ? f.Grip : default, GripCount = Math.Clamp(f.GripCount, 3, 200), GripDepth = Clamp(f.GripDepth, .2, 6)
        };
    }
}

/// <summary>Repeating shapes, as a height or depth from 0 to 1.</summary>
public static class Relief
{
    public static double Part(double x) => x - Math.Floor(x);
    public static double Peak(double x) => 1 - Math.Abs(2 * Part(x) - 1);
    public static double Wave(double x) => .5 - .5 * Math.Cos(2 * Math.PI * x);
    /// <summary>Small pyramids, as from a knurling tool.</summary>
    public static double Diamonds(double x, double y) => Math.Min(Peak(x + y), Peak(x - y));
    /// <summary>How many cells of about a size go around.</summary>
    public static int Cells(double radius, double size) => Math.Max(3, (int)Math.Round(2 * Math.PI * radius / size));

    /// <summary>Depth of the grip of a lid.</summary>
    /// <param name="angle">Way around the lid, of which 2π are the whole.</param>
    /// <param name="radius">That of a circle as long as the way around.</param>
    public static double Grip(LidGrip grip, int count, double angle, double z, double radius)
    {
        double x = count * angle / (2 * Math.PI);
        switch (grip)
        {
            case LidGrip.Ribs: return 1 - Wave(x);
            case LidGrip.Scallops: return Math.Pow(Wave(x), 1.5);
            case LidGrip.Diamonds:
            {
                double cells = Cells(radius, 3), size = 2 * Math.PI * radius / cells;
                return 1 - Diamonds(cells * angle / (2 * Math.PI), z / size);
            }
            case LidGrip.Panels:
            {
                // Smooth hollows for the fingers, between them panels with small pyramids.
                double at = Part(x + .25), cells = Cells(radius, 3), size = 2 * Math.PI * radius / cells;
                if (at < .5) return Math.Pow(Math.Sin(2 * Math.PI * at), 2);
                return at is > .57 and < .93 ? .75 - .55 * Diamonds(cells * angle / (2 * Math.PI), z / size) : 0;
            }
            default: return 0;
        }
    }
}
