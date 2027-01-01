using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>
/// What holds neighboring bins together: clips over both walls, slots in both walls with a loose key, a rail on one bin that slides into a slot of
/// the other, magnets in pockets, or screws through both walls. A rail that clicks also has a bump that drops into a dent.
/// </summary>
public enum BinJointKind { Clips, Keys, Rails, Magnets, Screws, RailClick }

/// <summary>The joints between neighboring bins, which are found by themselves wherever there is room.</summary>
public sealed record WallClips
{
    public BinJointKind Kind { get; init; }
    /// <summary>Of a clip, along the wall.</summary>
    public double Length { get; init; } = 14;
    /// <summary>How far clips reach down into the bins.</summary>
    public double Reach { get; init; } = 9;
    public double Thickness { get; init; } = 1.2;
    /// <summary>How deep the slots for keys are, from the rim.</summary>
    public double SlotDepth { get; init; } = 20;
    /// <summary>Gap around rails, keys and magnets.</summary>
    public double Play { get; init; } = .2;
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;
    /// <summary>Also puts magnets into walls without a neighbor, such as those that face the drawer.</summary>
    public bool HasMagnetsAllAround { get; init; }
    public double Screw { get; init; } = 3;
    /// <summary>The whole wall gets as thick as magnets need, so no blocks stand out from it on the inside.</summary>
    public bool IsFlat { get; init; }
    /// <summary>Thickness of such a wall.</summary>
    public double JointWall { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public bool HasFlatWall => IsFlat && Kind == BinJointKind.Magnets;
    [System.Text.Json.Serialization.JsonIgnore] public bool HasRail => Kind is BinJointKind.Rails or BinJointKind.RailClick;

    public static WallClips? Limited(WallClips? c) => c is null ? null : new()
    {
        Kind = Enum.IsDefined(c.Kind) ? c.Kind : default, Length = Clamp(c.Length, 6, 60), Reach = Clamp(c.Reach, 4, 30), Thickness = Clamp(c.Thickness, .8, 3), SlotDepth = Clamp(c.SlotDepth, 6, 200),
        Play = Clamp(c.Play, .05, .6), MagnetDiameter = Clamp(c.MagnetDiameter, 3, 14), MagnetThickness = Clamp(c.MagnetThickness, 1, 5), HasMagnetsAllAround = c.HasMagnetsAllAround, Screw = Clamp(c.Screw, 2, 6),
        IsFlat = c.IsFlat, JointWall = c.IsFlat ? Clamp(c.JointWall, SideLink.LeastWall(Clamp(c.MagnetThickness, 1, 5)), 15) : 0
    };
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}

/// <summary>A separate ring around the bottom of every bin, for a second color or a soft stand.</summary>
/// <param name="FloorBefore">The floor gets as thick as the ring needs. This is what it was before.</param>
public sealed record BinRing(double Height, double FloorBefore)
{
    public static BinRing? Limited(BinRing? r) => r is null ? null : r with { Height = double.IsFinite(r.Height) ? Math.Clamp(r.Height, 1.6, 10) : 1.6 };
    /// <summary>The thinnest floor that a ring can be set into.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public double LeastFloor => Height + .8;
    /// <summary>How far the wall is set back for a ring.</summary>
    public static double DepthIn(double wall) => Math.Min(1.2, wall * .6);
}
