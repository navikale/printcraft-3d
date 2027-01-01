using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>
/// The shape of an extended front. Everything at the front leans forward by a distance that grows with the height, corners
/// included. So the side walls stay flat; they only get longer.
/// </summary>
/// <param name="Height">Height of the front wall.</param>
/// <param name="Reach">Distance from the front of the frame at which the rim begins.</param>
/// <param name="Slope">How far the front leans forward for each millimeter of height.</param>
public sealed record FrontCut(FrameGeometry Frame, double Height, double Reach, double Slope, double RimStart)
{
    /// <summary>The steepest lean that prints well without support.</summary>
    public const double SteepestSlope = .8;

    public HingedLid? Lid { get; init; }
    public double Extension => Lean(Height);
    /// <summary>How far the front stands out at a height.</summary>
    public double Lean(double z) => Slope * Math.Clamp(z - Frame.WallStart, 0, Height - Frame.WallStart);

    /// <summary>Place, measured from the front of the frame, at which the side walls begin to rise.</summary>
    public double SideStart => Frame.Frame.CornerRadius - Extension;

    /// <summary>Height at which the edge of a side wall begins. Beside a hinged lid, the walls reach up to it.</summary>
    public double EdgeStart => Lid is null ? Height : Math.Clamp(Lid.InsideAt(SideStart), Height, RimStart - 1);

    /// <summary>Height of the edge of a side wall.</summary>
    public double EdgeHeight(double y) => y >= Reach ? double.MaxValue : y <= SideStart ? Height : EdgeStart + (y - SideStart) * (RimStart - EdgeStart) / (Reach - SideStart);

    /// <summary>Place at which the edge of a side wall gets to a height above the front wall.</summary>
    public double EdgePlace(double z) => z >= RimStart ? Reach : z <= EdgeStart ? SideStart : SideStart + (z - EdgeStart) * (Reach - SideStart) / (RimStart - EdgeStart);

    /// <summary>The highest that something in this part of a wall can be.</summary>
    public double Limit(Walls wall, double from, double to) => wall switch
    {
        Walls.Front => Height,
        Walls.Right => EdgeHeight(Frame.Frame.Depth / 2 + from),
        Walls.Left => EdgeHeight(Frame.Frame.Depth / 2 - to),
        _ => double.MaxValue
    };
}
