namespace PrintCraft3D.Geometry;

/// <summary>
/// How neighbors hold on to each other. A rail slides into a groove of the next one. With keys, both have grooves, and a loose piece slides into
/// the two. Magnets are glued into round pockets.
/// A rail that clicks also has a bump that drops into a dent at the end of the way, so it holds in every direction.
/// </summary>
public enum SideJointKind { Rail, Keys, Magnets, RailClick }

/// <summary>The design of the joints between neighbors, which must be the same for all that shall fit each other.</summary>
public sealed record SideLink
{
    public SideJointKind Kind { get; init; }
    /// <summary>Gap around a rail, a key or a magnet.</summary>
    public double Play { get; init; } = .3;
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;
    /// <summary>Magnets go into the wall itself, which stays flat, instead of into pads that stand out.</summary>
    public bool IsFlat { get; init; }
    /// <summary>Thickness of the wall at the sides with flat joints. It grows to the outside, so the room inside stays.</summary>
    public double JointWall { get; init; }

    /// <summary>The thinnest wall that holds a magnet with something behind it.</summary>
    public static double LeastWall(double magnet) => magnet + .9;
    [System.Text.Json.Serialization.JsonIgnore] public bool HasFlatWall => IsFlat && Kind == SideJointKind.Magnets;

    public static SideLink Limited(SideLink? s) => s is null ? new() : new()
    {
        Kind = Enum.IsDefined(s.Kind) ? s.Kind : default, Play = Clamp(s.Play, .1, .8), MagnetDiameter = Clamp(s.MagnetDiameter, 3, 14), MagnetThickness = Clamp(s.MagnetThickness, 1, 5),
        IsFlat = s.IsFlat, JointWall = s.IsFlat ? Clamp(s.JointWall, LeastWall(Clamp(s.MagnetThickness, 1, 5)), 15) : 0
    };
    [System.Text.Json.Serialization.JsonIgnore] public bool HasRail => Kind is SideJointKind.Rail or SideJointKind.RailClick;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;

    /// <summary>What to do with the printed parts.</summary>
    public string Guide(bool isFromBehind = false) => Kind switch
    {
        SideJointKind.Keys => $"Neighbors: put them side by side and slide a key into both grooves from {(isFromBehind ? "behind" : "above")}.",
        SideJointKind.Magnets => $"Neighbors: glue a magnet of {MagnetDiameter:0.##} x {MagnetThickness:0.##} mm into every pocket at the sides. All magnets on right sides must show the same pole, and those on left sides the other one.",
        _ => $"Neighbors: {(isFromBehind ? "slide the rail on the right side of one into the groove on the left side of the next from behind" : "lower the rail on the right side of one into the groove on the left side of the next")}{(Kind == SideJointKind.RailClick ? ", until it clicks" : "")}."
    };
}
