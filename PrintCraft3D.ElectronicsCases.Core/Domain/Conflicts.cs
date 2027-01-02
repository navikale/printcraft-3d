using PrintCraft3D.ElectronicsCases.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    /// <summary>What is in the way of a mounting that only cases have.</summary>
    public static string? Mounting(Enclosure e, Fixing fixing) => new EnclosureLayout(e with { Fixing = fixing }).MountObstacle;
    /// <summary>What is in the way of a mounting that all tools have.</summary>
    public static string? Mounting(Enclosure e, HookDesign design) => new EnclosureLayout(e with { Fixing = Fixing.Wall, Hooks = design }).MountObstacle;
    public static string? Hinge(Enclosure e, HingeSide side) => new EnclosureLayout(e with { Hinge = side }).HingeObstacle;
    public static string? Latch(Enclosure e, LidLatchKind kind) => new EnclosureLayout(e with { IsLidScrewed = false, Latch = e.Latch with { Kind = kind } }).LatchObstacle;
    public static string? Fan(Enclosure e, double size) => new EnclosureLayout(e with { Fan = size }).FanObstacle;
    public static string? Hold(Enclosure e, BoardHold hold) => hold != BoardHold.Clips && e.Holes.Count == 0 ? "The board has no holes. Add them below, or use clips." : null;
    /// <summary>What takes the place of a text or a pattern in the lid. Openings have to go through it.</summary>
    public static string? LidTop(Enclosure e) => new EnclosureLayout(e).HasLidOpenings ? "The openings or the fan in the lid take its place." : null;
}
