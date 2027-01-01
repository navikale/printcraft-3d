using PrintCraft3D.Geometry;
using PrintCraft3D.HingedBoxes.Geometry;

namespace PrintCraft3D.HingedBoxes.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    static double Straight(HingedBox b) => new BoxLayout(b).Along - 2 * b.CornerRadius;
    public static bool FitsLatches(HingedBox b) => 2 * (b.LatchWidth + BoxLayout.Beside) + 6 <= Straight(b);
    public static bool FitsHinges(HingedBox b) => 2 * BoxLayout.LeastHinge + 6 <= Straight(b);

    /// <summary>What is in the way of a kind of latch.</summary>
    public static string? Latch(HingedBox b, LidLatchKind kind) => new BoxLayout(b).LatchObstacle(kind);
    /// <summary>What is in the way of hooks at the back.</summary>
    public static string? Hooks(HingedBox b) => new BoxLayout(b).HookObstacle;
    /// <summary>What is in the way of the hinges at a side.</summary>
    public static string? HingeSide(HingedProject p, HingedBox b, HingeSide side) => p.SideJoint != PrintCraft3D.Geometry.SideJoint.None && IsAcross(side) ? "The boxes are joined at their left and right side, where hinges or latches would be." : null;
    static bool IsAcross(HingeSide side) => side is PrintCraft3D.Geometry.HingeSide.Left or PrintCraft3D.Geometry.HingeSide.Right;

    public static string? Latches(HingedBox b, int count) => count > 1 && !FitsLatches(b) ? "The box is too narrow for two latches of this width." : null;
    public static string? Hinges(HingedBox b, int count) => count > 1 && !FitsHinges(b) ? "The box is too narrow for two hinges." : null;
    public static string? BaseRing(HingedBox b) => new BoxLayout(b with { HasBaseRing = true }).RingHeight == 0 ? "There is no room below the hinges and latches. Make the base higher." : null;

    public static string? SideJoint(HingedProject p, SideJointKind kind = SideJointKind.Rail)
    {
        if (p.Boxes.FirstOrDefault(b => IsAcross(b.HingeSide)) is { } turned) return $"The hinges and latches of {turned.Name} are at its left and right side.";
        p = p with { SideLink = p.SideLink with { Kind = kind } };
        var rail = HingedModelBuilder.RailOf(p);
        double from = p.Boxes.Max(b => new BoxLayout(b).WallStart) + .4;
        return p.Boxes.FirstOrDefault(b => !PartMesher.FitsJoints(new(b), rail, from)) is { } box ? $"The base of {box.Name} is too low or not deep enough." : null;
    }
}
