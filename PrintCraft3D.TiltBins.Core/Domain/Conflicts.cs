using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Geometry;

namespace PrintCraft3D.TiltBins.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    /// <summary>What is in the way of a kind of latch.</summary>
    public static string? Latch(TiltProject p, TiltUnit u, TiltLatch kind) => new TiltLayout(p, u with { Latch = kind }).LatchObstacle;

    /// <summary>What is in the way of a mounting at the back of a unit.</summary>
    public static string? Hooks(TiltProject p, int index, HookDesign? design = null)
    {
        var unit = p.Units[index];
        unit = unit with { Hooks = design ?? unit.Hooks };
        if (new TiltLayout(p, unit).HookObstacle is { } reason) return reason;
        if (unit.Hooks.Kind == HookKind.PlateAbove && CabinetJoints.Contacts(p).Any(c => c.Lower == index)) return "Another unit stands in front of the screws. Choose keyholes, magnets or plates at both sides.";
        if (unit.Hooks.Kind == HookKind.None) return null;
        // It is printed standing then.
        if (p.Joints.Stacked == StackJoint.SpringArm && p.Units.Any(u => u.IsOnTop)) return "Spring arms between units on each other would hang in the air, because it is printed standing. Choose another joint under Joint - stacked.";
        if (p.Joints.Sides != SideJoint.None && p.Joints.SideLink.Kind != SideJointKind.Magnets) return "Rails and slots at the sides would hang in the air, because it is printed standing. Choose magnets under Joint - sides.";
        return null;
    }

    /// <summary>What holds units on each other.</summary>
    public static string? Stacked(TiltProject p, StackJoint joint) => CabinetJoints.StackObstacle(p, joint);
    /// <summary>What holds neighbors together.</summary>
    public static string? Sides(TiltProject p, SideJointKind kind) => CabinetJoints.SideObstacle(p, kind);
    /// <summary>Magnets in a flat wall at the sides, instead of pads that stand out.</summary>
    public static string? FlatWall(TiltProject p) => CabinetJoints.FlatObstacle(p);
}

/// <summary>Where a unit stands.</summary>
/// <param name="Left">Its left side.</param>
public sealed record Spot(int Index, double Left, double Base);

/// <summary>Stacks from left to right, flush at the front.</summary>
public static class Arrangement
{
    /// <summary>How close a unit on a stack has to be to its neighbor there to be joined with it.</summary>
    const double Near = 5;

    public static IReadOnlyList<Spot> Of(TiltProject p)
    {
        var result = new List<Spot>();
        double left = 0, right = 0, distance = CabinetJoints.Distance(p);
        int first = 0;
        for (int i = 0; i < p.Units.Count; i++)
        {
            var unit = p.Units[i];
            if (!unit.IsOnTop) (left, first) = (i == 0 ? 0 : right + distance, i);
            double at = left + unit.Offset;
            for (int k = first + 1; k < i; k++)
            {
                double end = result[k].Left + p.Units[k].Width;
                if (at > end - Near && at < end + distance + Near)
                {
                    at = end + distance;
                    break;
                }
            }
            double low = 0;
            for (int k = first; k < i; k++) if (at < result[k].Left + p.Units[k].Width - .01 && result[k].Left < at + unit.Width - .01) low = Math.Max(low, result[k].Base + p.Units[k].Height);
            result.Add(new(i, at, low));
            right = i == 0 ? at + unit.Width : Math.Max(right, at + unit.Width);
        }
        return result;
    }

    /// <summary>The share of the underside of a raised unit that has another one below it.</summary>
    public static double Supported(TiltProject p, int index) => Of(p)[index].Base == 0 ? 1 : CabinetJoints.Contacts(p).Where(c => c.Upper == index).Sum(c => (c.Right - c.Left) * c.Depth) / (p.Units[index].Width * p.Units[index].Depth);
}
