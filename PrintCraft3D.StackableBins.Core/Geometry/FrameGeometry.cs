using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// The dimensions that make bins of one frame fit each other. Insets are measured inwards from the outside of the walls.
/// The foot stands in the rim of the bin below; both have a 45° slope, on which the upper bin rests and centers itself.
/// </summary>
public sealed class FrameGeometry
{
    /// <summary>Neighboring solids reach this far into each other, so slicers join them.</summary>
    public const double Overlap = .3;
    const double LatchReach = 1.6, LatchGrip = 1.2;

    public FrameGeometry(StackFrame frame)
    {
        Frame = frame;
        FootInset = frame.Wall + frame.Clearance;
        RimLand = Math.Max(.4, frame.Wall * .4);
        OutsideStart = frame.FootHeight + FootInset;
        WallStart = OutsideStart + frame.Wall * (Math.Sqrt(2) - 1);
    }

    public StackFrame Frame { get; }
    /// <summary>How far the foot is set back from the outside.</summary>
    public double FootInset { get; }
    /// <summary>Width of the flat top of the rim.</summary>
    public double RimLand { get; }
    /// <summary>Height at which the slope of the foot reaches the outside of the wall.</summary>
    public double OutsideStart { get; }
    /// <summary>Height from which on both sides of the wall are upright.</summary>
    public double WallStart { get; }

    /// <summary>Height at which the bin above stands, counted from the bottom of this one.</summary>
    public double StackHeight(double height) => height + RimLand - OutsideStart;

    /// <summary>Height at which the wall ends and the rim with its lip begins.</summary>
    public double RimStart(double height) => height - Math.Max(Frame.Wall - RimLand, Frame.LipWidth > 0 ? Frame.LipHeight + Frame.LipWidth : 0) - .5;

    /// <summary>Height up to which the inside is free of the bin above.</summary>
    public double UsableTop(double height) => StackHeight(height) - .3;

    /// <summary>Inset of the inner surface at a height above the bottom.</summary>
    public double InnerInset(double z) => Frame.Wall + Math.Clamp(WallStart - z, 0, FootInset);

    /// <summary>Length of the straight part of a wall, between the rounded corners.</summary>
    public double StraightLength(Walls wall) => LengthOf(wall) - 2 * Frame.CornerRadius;
    public double LengthOf(Walls wall) => wall is Walls.Front or Walls.Back ? Frame.Width : Frame.Depth;

    // ---- Latches. Arms or levers rise from the outside of a bin and hook over catches at the foot of the part above.

    LatchKind Kind => Frame.LatchKind;
    /// <summary>What stands beside a lever or the ear of the part above, and the play between them.</summary>
    public const double LugThickness = 3, LugPlay = .3;
    /// <summary>The axle of a lever is a piece of filament.</summary>
    public const double AxleHole = 1, BarrelRadius = 2.6, LeverThickness = 2.4;
    public const double PinHole = 1.7, PinRadius = 1.5, PinOut = 4, PinUp = 8.1, EarReach = 7.5;
    /// <summary>Half the width of what is between two lugs.</summary>
    public double BetweenLugs => Frame.LatchWidth / 2 - LugThickness - LugPlay;
    /// <summary>Distance between the wall and the axle of a lever.</summary>
    public double AxleOut => ArmGap + LeverThickness / 2;
    /// <summary>How far the lugs of a lever reach out.</summary>
    public double LugReach => ArmGap + LeverThickness + 1.8;
    /// <summary>Height of the axle above the bottom of a bin.</summary>
    public double AxleHeight(double height) => height + HookAboveRim - 19;
    const double SnapUp = 1.1, SnapPlay = .05;
    /// <summary>How far a ridge in the rim reaches into the groove of a foot.</summary>
    double SnapHold => Math.Min(.5, Frame.Wall * .35);
    /// <summary>How far the ridge stands out from the wall.</summary>
    public double SnapDepth => Frame.Clearance + SnapHold;
    /// <summary>Height of the middle of the ridge in a rim.</summary>
    public double SnapRim(double height) => StackHeight(height) + SnapUp;

    /// <summary>The outside of a foot, as (inset, z). For snap latches, it has a groove all around.</summary>
    public Outline FootOutside()
    {
        double groove = SnapHold + SnapPlay;
        var result = new Outline { (FootInset, 0), (FootInset, Frame.FootHeight), (0, OutsideStart) };
        if (Kind == LatchKind.Snap && Frame.Latches != LatchSides.None) result.InsertRange(1, new[] { (FootInset, SnapUp - groove), (FootInset + groove, SnapUp), (FootInset, SnapUp + groove) });
        return result;
    }

    /// <summary>How far catches reach out from the wall.</summary>
    public double CatchReach => Kind switch { LatchKind.Pin => EarReach, LatchKind.Snap => 0, _ => Frame.LipWidth + LatchReach };
    /// <summary>Height of a catch above <see cref="OutsideStart"/>.</summary>
    public double CatchHeight => Kind switch { LatchKind.Pin => PinUp + PinHole + 1.8, LatchKind.Snap => 0, _ => CatchReach + 1 };
    public double HookTip => CatchReach - LatchGrip;
    /// <summary>Distance between the wall and the inside of an arm.</summary>
    public double ArmGap => CatchReach + .3;
    /// <summary>Height above the rim at which hooks hold.</summary>
    public double HookAboveRim => RimLand + CatchHeight + .2;
    /// <summary>Height above the rim that arms take up.</summary>
    public double ArmAboveRim => Kind switch { LatchKind.Pin => RimLand + CatchHeight, LatchKind.Snap => 0, _ => HookAboveRim + 5 };

    /// <summary>The middle of each latch along the wall.</summary>
    /// <param name="back">How far latches at the sides are moved towards the back.</param>
    public IEnumerable<double> LatchPositions(Walls wall, double back = 0) =>
        MiddlePositions(wall).Select(u => wall == Walls.Right ? u + back : wall == Walls.Left ? u - back : u);

    IEnumerable<double> MiddlePositions(Walls wall)
    {
        var sides = Frame.Latches switch { LatchSides.LeftAndRight => Walls.Left | Walls.Right, LatchSides.FrontAndBack => Walls.Front | Walls.Back, _ => Walls.None };
        if (!sides.HasFlag(wall)) yield break;
        double length = StraightLength(wall);
        for (int i = 0; i < Frame.LatchesPerSide; i++)
        {
            double u = length * ((i + .5) / Frame.LatchesPerSide - .5);
            if (Frame.LatchWidth + 4 <= length / Frame.LatchesPerSide) yield return u;
        }
    }

    public static readonly Walls[] EachWall = { Walls.Front, Walls.Right, Walls.Back, Walls.Left };

    // ---- Places

    /// <summary>
    /// A place at a wall. Seen from outside, <paramref name="u"/> runs to the right from the middle of the wall;
    /// <paramref name="inset"/> goes inwards from its outside.
    /// </summary>
    public (double X, double Y) At(Walls wall, double u, double inset)
    {
        var (w, d) = (Frame.Width, Frame.Depth);
        return wall switch
        {
            Walls.Front => (w / 2 + u, inset),
            Walls.Right => (w - inset, d / 2 + u),
            Walls.Back => (w / 2 - u, d - inset),
            _ => (inset, d / 2 - u)
        };
    }

    /// <summary>The outline of the frame at an inset, with round corners.</summary>
    public Outline Ring(double inset) => Polygons.RemoveDuplicateVertices(PerimeterPath.Closed(this).Select(s => s(inset)).ToList());

    /// <summary>True if the point lies within the outline at an inset.</summary>
    public bool IsWithin(double x, double y, double inset)
    {
        double r = Math.Max(0, Frame.CornerRadius - inset), px = Math.Min(x, Frame.Width - x) - inset, py = Math.Min(y, Frame.Depth - y) - inset;
        return px >= 0 && py >= 0 && (px >= r || py >= r || (r - px) * (r - px) + (r - py) * (r - py) <= r * r);
    }

    public double AreaWithin(double inset)
    {
        double r = Math.Max(0, Frame.CornerRadius - inset);
        return (Frame.Width - 2 * inset) * (Frame.Depth - 2 * inset) - (4 - Math.PI) * r * r;
    }
}

/// <summary>Routes around the frame. Each station gives a point for every inset, so profiles can be swept along the route.</summary>
static class PerimeterPath
{
    const int CornerSteps = 10;

    public static List<Func<double, (double X, double Y)>> Closed(FrameGeometry g) => FrameGeometry.EachWall.SelectMany(wall => Side(g, wall).Concat(Corner(g, wall))).ToList();

    /// <summary>Only the corner after a wall, reaching a little into the straight walls beside it.</summary>
    public static List<Func<double, (double X, double Y)>> CornerPiece(FrameGeometry g, Walls wall)
    {
        var following = Next(wall);
        var path = new List<Func<double, (double X, double Y)>> { Station(g, wall, g.StraightLength(wall) / 2 - FrameGeometry.Overlap), Station(g, wall, g.StraightLength(wall) / 2) };
        path.AddRange(Corner(g, wall));
        path.Add(Station(g, following, -g.StraightLength(following) / 2));
        path.Add(Station(g, following, -g.StraightLength(following) / 2 + FrameGeometry.Overlap));
        return path;
    }

    /// <summary>The rim behind an extended front, as one piece or cut further by gaps.</summary>
    public static List<List<Func<double, (double X, double Y)>>> Behind(FrameGeometry g, double reach, IReadOnlyList<(Walls Wall, double From, double To)> gaps)
    {
        double side = g.StraightLength(Walls.Right) / 2, front = g.StraightLength(Walls.Front) / 2, start = reach - g.Frame.Depth / 2;
        var all = gaps.Append((Walls.Front, -front, front)).Append((Walls.Right, -side, start)).Append((Walls.Left, -start, side)).OrderBy(q => q.Item1).ThenBy(q => q.Item2).ToList();
        // Each piece begins behind a gap. The two front corners, behind the front and the left gap, have no rim.
        return Between(g, all).Where((_, i) => all[i].Item1 != Walls.Front && !(all[i].Item1 == Walls.Left && all[i].Item3 >= side)).ToList();
    }

    /// <summary>The pieces that are left of the route when gaps are cut into the walls. Without gaps, there is no open piece.</summary>
    public static List<List<Func<double, (double X, double Y)>>> Between(FrameGeometry g, IReadOnlyList<(Walls Wall, double From, double To)> gaps)
    {
        var pieces = new List<List<Func<double, (double X, double Y)>>>();
        if (gaps.Count == 0) return pieces;
        var beginning = new List<Func<double, (double X, double Y)>>();
        var current = beginning;
        foreach (var wall in FrameGeometry.EachWall)
        {
            double half = g.StraightLength(wall) / 2;
            current.Add(Station(g, wall, -half));
            foreach (var gap in gaps.Where(q => q.Wall == wall).OrderBy(q => q.From))
            {
                current.Add(Station(g, wall, gap.From));
                current = new() { Station(g, wall, gap.To) };
                pieces.Add(current);
            }
            current.Add(Station(g, wall, half));
            current.AddRange(Corner(g, wall));
        }
        // The last piece runs on into the first.
        current.AddRange(beginning);
        return pieces;
    }

    static IEnumerable<Func<double, (double X, double Y)>> Side(FrameGeometry g, Walls wall)
    {
        yield return Station(g, wall, -g.StraightLength(wall) / 2);
        yield return Station(g, wall, g.StraightLength(wall) / 2);
    }

    static Func<double, (double X, double Y)> Station(FrameGeometry g, Walls wall, double u) => inset =>
    {
        // Further in than the corner radius, the corner is sharp and the straight part gets shorter.
        double limit = g.LengthOf(wall) / 2 - Math.Max(g.Frame.CornerRadius, inset);
        return g.At(wall, Math.Clamp(u, -limit, limit), inset);
    };

    /// <summary>The points between the end of a wall and the start of the next.</summary>
    static IEnumerable<Func<double, (double X, double Y)>> Corner(FrameGeometry g, Walls wall)
    {
        for (int i = 1; i < CornerSteps; i++)
        {
            double angle = Math.PI / 2 * i / CornerSteps;
            yield return inset =>
            {
                double center = Math.Max(g.Frame.CornerRadius, inset), r = Math.Max(0, g.Frame.CornerRadius - inset);
                return g.At(wall, g.LengthOf(wall) / 2 - center + r * Math.Sin(angle), center - r * Math.Cos(angle));
            };
        }
    }

    static Walls Next(Walls wall) => wall == Walls.Left ? Walls.Front : (Walls)((int)wall * 2);
}
