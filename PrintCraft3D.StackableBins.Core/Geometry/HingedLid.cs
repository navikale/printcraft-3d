using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// Where the lid of an extended front goes. It lies between the side walls and turns on two pins in them. Level, it is still
/// below whatever stands on the bin. Its own directions are along, from the pins to the front edge, and up from the panel.
/// </summary>
/// <param name="PivotY">Place of the pins, measured from the front of the frame.</param>
public sealed record HingedLid(double PivotY, double PivotZ, double Length, double ClosedAngle)
{
    /// <summary>The inside of the panel is this far below the middle of the pins. Pins and panel lie on the print bed together.</summary>
    public const double Below = 1.7;
    public const double PinRadius = 2, HoleRadius = 2.3, KnuckleRadius = 3.2, SidePlay = .4;
    /// <summary>Distance of the pins behind the place where the rim begins.</summary>
    public const double BehindReach = 5;
    const double Clear = .6, StopFrom = 7.5, StopTo = 10.5, StopHeight = 1.6;

    /// <param name="frontY">Outside of the front wall at its top.</param>
    /// <param name="frontZ">Height of the front wall.</param>
    public static HingedLid Create(double pivotY, double pivotZ, double frontY, double frontZ)
    {
        double dy = pivotY - frontY, dz = pivotZ - frontZ - .2, distance = Math.Sqrt(dy * dy + dz * dz);
        return new(pivotY, pivotZ, Math.Sqrt(distance * distance - Below * Below), Math.Atan2(dz, dy) - Math.Asin(Below / distance));
    }

    /// <summary>Place of a point of the lid that is turned down from level by an angle.</summary>
    public (double Y, double Z) At(double along, double up, double angle) =>
        (PivotY - along * Math.Cos(angle) - up * Math.Sin(angle), PivotZ - along * Math.Sin(angle) + up * Math.Cos(angle));

    /// <summary>Height of the inside of the closed lid.</summary>
    public double InsideAt(double y) => PivotZ - (PivotY - y) * Math.Tan(ClosedAngle) - Below / Math.Cos(ClosedAngle);

    /// <summary>The space below the pins that the lid needs to turn.</summary>
    public double TurnFrom => PivotY - KnuckleRadius - Clear;
    public double TurnTo => PivotY + KnuckleRadius + Clear;
    public double TurnBottom => Math.Min(PivotZ - KnuckleRadius, InsideAt(TurnFrom)) - Clear;

    /// <summary>The highest that something inside the bin can be.</summary>
    public double Limit(double y) => y >= TurnTo ? double.MaxValue : y >= TurnFrom ? TurnBottom : Math.Min(InsideAt(y) - Clear, TurnBottom);

    /// <summary>Bumps on the side walls that the lid snaps over, to stay open. Given as (y, z).</summary>
    public Rect2 Stop => new(PivotY - StopTo, PivotZ - Below - .1 - StopHeight, StopTo - StopFrom, StopHeight);
    /// <summary>True if the closed lid lies below the bumps.</summary>
    public bool ClearsStop(double thickness) => PivotZ - StopFrom * Math.Tan(ClosedAngle) + (thickness - Below) / Math.Cos(ClosedAngle) < Stop.Y - .2;
}
