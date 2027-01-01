namespace PrintCraft3D.Canisters.Geometry;

/// <summary>
/// The neck of a canister, and the socket that goes over it. If the neck has the shape of the body, its measures are those
/// where it is narrowest, and <see cref="At"/> gives the rest. Both are given as radii at an angle and a height above the
/// shoulder. The socket is the neck grown by the clearance, along the whole way on which it is closed.
/// </summary>
public sealed class Joint
{
    public const double RimGap = .4, SealThickness = 1.2, RingDepth = 1.4;
    const double Bead = .6, BeadBase = .5, DetentHeight = .5;

    readonly CanisterFrame f;
    readonly double lugHalf, lugMiddle, lugFlat, corner;

    public Joint(CanisterFrame frame, double smallestRadius)
    {
        f = frame;
        Outer = Widest(f, smallestRadius);
        if (f.NeckWidth > 0) Outer = Math.Min(Outer, f.NeckWidth / 2);
        Core = Outer - f.Depth;
        Inner = Core - f.Wall;
        corner = Math.Max(f.CornerRadius - (Body.Narrowest(f) / 2 - Inner), 1.5);
        lugHalf = Math.Min(24, 360.0 / f.Lugs * .22) / 2 * Math.PI / 180;
        lugFlat = Math.Min(.8, (f.NeckHeight - 2 * f.Depth - 2) / 4);
        lugMiddle = f.NeckHeight * .5;
    }

    static double Widest(CanisterFrame f, double smallestRadius) => smallestRadius - Math.Max(1.6, f.Wall) - (f.HasBaseRing ? RingDepth : 0) - f.Clearance;
    /// <summary>The largest radius that a neck can have on a body.</summary>
    public static double WidestNeck(CanisterFrame f) => Widest(f, Body.SmallestRadius(f));
    /// <summary>True for joints that are closed by turning, which need a round neck.</summary>
    public static bool Turns(JointKind kind) => kind is JointKind.Thread or JointKind.TwistLock;

    /// <summary>The radius at an angle for one that is given where the neck is narrowest.</summary>
    public double At(double angle, double radius) => f.HasShapedNeck ? Body.Outline(f, angle, Body.Narrowest(f) / 2 - radius, Math.Max(.3, corner + radius - Inner)) : radius;

    /// <summary>Radius of the neck over its ridges, below them, and inside.</summary>
    public double Outer { get; }
    public double Core { get; }
    public double Inner { get; }
    /// <summary>The smallest radius of the socket.</summary>
    public double SocketCore => Core + f.Clearance;
    public double SocketDepth => f.NeckHeight + RimGap;
    /// <summary>Height that a full turn gains.</summary>
    public double Lead => f.Pitch * f.Starts;

    public double Neck(double angle, double z) => At(angle, Core + Math.Max(0, Math.Min(Ridge(angle, z, isSocket: false), f.NeckHeight - .4 - z)));

    /// <summary>The socket widens towards its entrance, which helps to find the neck.</summary>
    public double Socket(double angle, double z) => At(angle, SocketCore + Math.Max(Ridge(angle, z, isSocket: true), f.Depth + .4 - z));

    double Ridge(double angle, double z, bool isSocket)
    {
        switch (f.Joint)
        {
            case JointKind.Thread:
                // Flanks at 45° need no support, whichever way up a part is printed.
                double along = z - Lead * angle / (2 * Math.PI), from = Math.Abs(along - f.Pitch * Math.Round(along / f.Pitch)), crest = (f.Pitch - 2 * f.Depth) / 4;
                return Math.Clamp(f.Depth + crest - from, 0, f.Depth);
            case JointKind.TwistLock:
                return isSocket ? Channel(angle, z) : f.Depth * Math.Min(Across(angle, lugHalf, 0), Along(z));
            case JointKind.Snap:
                return Math.Max(0, f.Depth - BeadBase + Math.Max(0, Bead - Math.Abs(z - f.NeckHeight / 2)));
            default:
                return f.Depth;
        }
    }

    double Along(double z) => Math.Clamp((f.Depth + lugFlat - Math.Abs(z - lugMiddle)) / f.Depth, 0, 1);

    /// <summary>1 within an angle to both sides of the nearest lug, falling to 0 beside it.</summary>
    double Across(double angle, double half, double margin)
    {
        double sector = 2 * Math.PI / f.Lugs, from = Math.Abs(angle - sector * Math.Round(angle / sector));
        return Math.Clamp(((half - from) * Core + margin) / f.Depth, 0, 1);
    }

    double Channel(double angle, double z)
    {
        const double margin = 1;
        double turn = f.Turn * Math.PI / 180, slope = f.Depth / Core;
        // Lugs come in at one end of the channel and turn to the other. Turning clockwise closes, like a thread.
        double entrance = Across(angle + turn, lugHalf + slope, margin), channel = Across(angle + turn / 2, lugHalf + turn / 2 + slope, margin);
        double depth = f.Depth * Math.Max(Math.Min(channel, Along(z)), z < lugMiddle ? entrance : Math.Min(entrance, Along(z)));
        // The lugs snap past a small ridge just before the end.
        double sector = 2 * Math.PI / f.Lugs, ridge = angle + lugHalf + 2.6 / Core, from = Math.Abs(ridge - sector * Math.Round(ridge / sector)) * Core;
        return Math.Max(0, Math.Min(depth, f.Depth - Math.Max(0, DetentHeight - from)));
    }
}
