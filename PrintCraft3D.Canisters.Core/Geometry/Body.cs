namespace PrintCraft3D.Canisters.Geometry;

/// <summary>The outside of a canister without its pattern, as a radius at every angle and height.</summary>
public sealed class Body
{
    /// <summary>The front, where labels are and where one side of a polygon faces.</summary>
    public const double Front = -Math.PI / 2;

    readonly CanisterFrame f;
    readonly CanisterDesign? design;
    readonly double phase;
    double[]? ways;

    /// <param name="design">Null for a plain body, as for a lid.</param>
    /// <param name="phase">Angle by which the shape is turned at the bottom, so it goes on from the canister below.</param>
    /// <param name="round">Height of a rounded edge around the underside. 0 for none.</param>
    public Body(CanisterFrame frame, CanisterDesign? design = null, double phase = 0, double round = 0)
    {
        (f, this.design, this.phase, Round) = (frame, design, phase, round);
        Twist = (design?.Twist ?? 0) * Math.PI / 180;
        if (Twist == 0) return;
        // The surface may lean by 45° at most.
        double steepest = Enumerable.Range(0, 720).Max(i => Math.Abs(Slope(i * Math.PI / 360))), lean = steepest * Math.Abs(Twist) / design!.Height;
        if (lean > 1) Twist /= lean;
    }

    public double Twist { get; }
    /// <summary>Height of the rounded edge around the underside.</summary>
    public double Round { get; }
    /// <summary>The start of a rounded edge, which would hang over too far if it began level.</summary>
    const double RoundStart = 35 * Math.PI / 180;

    /// <summary>How far a rounded edge is set back.</summary>
    /// <param name="height">Height of the whole edge.</param>
    /// <param name="z">Distance from the face at which it begins.</param>
    public static double Rounding(double height, double z)
    {
        if (height <= 0 || z >= height) return 0;
        double r = height / Math.Cos(RoundStart), up = height - Math.Max(0, z);
        return r - Math.Sqrt(r * r - up * up);
    }

    /// <summary>How far the inside is set back above a floor, along with a rounded edge.</summary>
    public double InsideRounding(double aboveFloor) => Rounding(Round, aboveFloor);

    /// <summary>The rounded edge that a canister has room for.</summary>
    public static double RoundOf(CanisterFrame f, CanisterDesign d) => f.EdgeRadius <= 0 || Conflicts.EdgeRadius(f, d) is not null ? 0 : Math.Min(f.EdgeRadius, .3 * (f.IsOpen && d.FrontHeight > 0 ? d.FrontHeight : d.Height));

    /// <summary>How far the outside faces the front or the back, from 0 to 1.</summary>
    public double Facing(double angle, double z)
    {
        double a = angle - PhaseAt(z);
        return Math.Abs(Math.Sin(a - Math.Atan(Slope(a) / Outline(a))));
    }
    public double EndPhase => phase + Twist;

    /// <summary>The smallest radius at the ends of a body.</summary>
    public static double SmallestRadius(CanisterFrame f) => Narrowest(f) / 2 - (f.Shape == BodyShape.Fluted ? f.FluteDepth : 0);
    /// <summary>The width across, in the direction in which it is smallest.</summary>
    public static double Narrowest(CanisterFrame f) => f.Shape is BodyShape.Oval or BodyShape.Rectangle ? Math.Min(f.Size, f.Length) : f.Size;
    public static bool CanShapeNeck(BodyShape shape) => shape is BodyShape.Polygon or BodyShape.Oval or BodyShape.Rectangle;
    public static double LargestRadius(CanisterFrame f) => Enumerable.Range(0, 1440).Max(i => Outline(f, i * Math.PI / 720, 0, f.CornerRadius));

    // ---- The way around the body, measured along its outline from the middle of the front

    public double Length => Ways[^1];
    double[] Ways => ways ??= Measure();

    double[] Measure()
    {
        const int steps = 2880;
        var result = new double[steps + 1];
        double angle = 2 * Math.PI / steps, last = Outline(Front);
        for (int i = 1; i <= steps; i++)
        {
            double r = Outline(Front + i * angle);
            result[i] = result[i - 1] + (f.Shape == BodyShape.Round ? r * angle : Math.Sqrt(Math.Max(0, last * last + r * r - 2 * last * r * Math.Cos(angle))));
            last = r;
        }
        return result;
    }

    /// <summary>The way to an angle of the shape before it is turned.</summary>
    public double Along(double angle)
    {
        double turns = (angle - Front) / (2 * Math.PI), whole = Math.Floor(turns), at = (turns - whole) * (Ways.Length - 1);
        int i = Math.Min((int)at, Ways.Length - 2);
        return whole * Length + Ways[i] + (Ways[i + 1] - Ways[i]) * (at - i);
    }

    /// <summary>The way to an angle from the front, to either side.</summary>
    public double FromFront(double angle)
    {
        double along = Along(angle);
        return along - Length * Math.Round(along / Length);
    }

    /// <summary>The opposite of <see cref="Along"/>.</summary>
    public double AngleAt(double along)
    {
        double whole = Math.Floor(along / Length), rest = along - whole * Length;
        int i = Array.BinarySearch(Ways, rest);
        if (i < 0) i = ~i - 1;
        i = Math.Clamp(i, 0, Ways.Length - 2);
        return Front + 2 * Math.PI * (whole + (i + (rest - Ways[i]) / (Ways[i + 1] - Ways[i])) / (Ways.Length - 1));
    }

    public double Radius(double angle, double z) => z < Round ? Inset(angle, z, 0) : Plain(angle, z);
    double Plain(double angle, double z) => Outline(angle - PhaseAt(z)) + Bulge(z);

    /// <summary>The radius a distance below the surface, measured square to it.</summary>
    public double Inset(double angle, double z, double distance)
    {
        distance += Rounding(Round, z);
        if (f.Shape is BodyShape.Polygon or BodyShape.Rectangle) return Outline(f, angle - PhaseAt(z), distance, Math.Max(0, f.CornerRadius - distance)) + Bulge(z);
        double r = Plain(angle, z), slope = Slope(angle - PhaseAt(z)) / r;
        return r - distance * Math.Sqrt(1 + slope * slope);
    }

    /// <summary>How far the shape is turned at a height.</summary>
    public double PhaseAt(double z) => f.Shape == BodyShape.Round ? 0 : design is null ? phase : phase + Twist * Math.Clamp(z / design.Height, 0, 1);
    double Slope(double angle) => (Outline(angle + 1e-4) - Outline(angle - 1e-4)) / 2e-4;

    double Bulge(double z)
    {
        if (design is null || design.Form == BodyForm.Straight) return 0;
        double s = Math.Sin(Math.PI * Math.Clamp(z / design.Height, 0, 1));
        return (design.Form == BodyForm.Barrel ? 1 : -1) * design.FormAmount * s * s;
    }

    double Outline(double angle) => Outline(f, angle, 0, f.CornerRadius);

    /// <summary>The outline of a shape, made smaller on every side.</summary>
    public static double Outline(CanisterFrame f, double angle, double inset, double cornerRadius)
    {
        double a = f.Size / 2 - inset;
        switch (f.Shape)
        {
            case BodyShape.Polygon:
                double half = Math.PI / f.Sides, corner = Math.Min(cornerRadius, a * .95), from = angle - Front;
                from = Math.Abs(from - 2 * half * Math.Round(from / (2 * half)));
                if (a * Math.Tan(from) <= (a - corner) * Math.Tan(half)) return a / Math.Cos(from);
                double center = (a - corner) / Math.Cos(half), beside = center * Math.Sin(half - from);
                return center * Math.Cos(half - from) + Math.Sqrt(Math.Max(0, corner * corner - beside * beside));
            case BodyShape.Fluted:
                return a - f.FluteDepth * (.5 - .5 * Math.Cos(f.Flutes * (angle - Front)));
            case BodyShape.Oval:
                double b = f.Length / 2 - inset, x = Math.Cos(angle) / b, y = Math.Sin(angle) / a;
                return 1 / Math.Sqrt(x * x + y * y);
            case BodyShape.Rectangle:
            {
                double across = f.Length / 2 - inset, round = Math.Min(cornerRadius, Math.Min(a, across)), cos = Math.Abs(Math.Cos(angle)), sin = Math.Abs(Math.Sin(angle));
                if (cos > 1e-12 && across / cos * sin <= a - round) return across / cos;
                if (sin > 1e-12 && a / sin * cos <= across - round) return a / sin;
                double centerX = across - round, centerY = a - round, along = cos * centerX + sin * centerY, aside = sin * centerX - cos * centerY;
                return along + Math.Sqrt(Math.Max(0, round * round - aside * aside));
            }
            default:
                return a;
        }
    }
}
