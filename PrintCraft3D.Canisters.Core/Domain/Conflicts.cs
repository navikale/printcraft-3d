using PrintCraft3D.Canisters.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    // ---- What all canisters share

    public static string? JointOf(CanisterFrame f, JointKind kind) => f.HasShapedNeck && Joint.Turns(kind) ? "It has to turn, so it needs a round neck." : null;

    /// <summary>Joints at the sides need upright walls.</summary>
    public static string? SideJoint(CanisterProject p) => p.Canisters.FirstOrDefault(c => !Sides.AreUpright(p.Frame, c)) is { } c ? $"The walls of {c.Name} are not straight and upright."
        : p.Frame.IsOpen && p.Canisters.FirstOrDefault(c => c.RimLid is { IsUsed: true, Hinge: HingeSide.Left or HingeSide.Right }) is { } hinged ? $"The lid of {hinged.Name} has its hinge at a side."
        : !p.Frame.IsOpen && p.Frame.Shape != BodyShape.Fluted && Enumerable.Range(0, p.Canisters.Count).Any(i => HingedLids.HasOwnLid(p, i) && p.LidOf(i).Hinge is HingeSide.Left or HingeSide.Right) ? "The lid has its hinge at a side." : null;

    /// <summary>Magnets in a flat wall at the sides, instead of pads that stand out.</summary>
    public static string? FlatWall(CanisterProject p) => Sides.FlatObstacle(p);

    public static string? BaseRing(CanisterProject p) => !p.Frame.IsOpen || p.Canisters.Count == 0 || p.Canisters.Any(c => c.Lean == 0 && c.Feet.Count == 0) ? null
        : p.Canisters.Any(c => c.Feet.Count > 0) ? "Feet are in its place." : "It needs walls that do not lean.";

    // ---- One canister

    static bool IsMounted(CanisterDesign c) => c.TabLength > 0 || c.ScrewHoles > 0;
    static bool HasHinge(CanisterFrame f, CanisterDesign c) => f.IsOpen && c.RimLid is { IsUsed: true, Hinge: not HingeSide.None };

    /// <summary>What is in the way of a rounded edge around the bottom.</summary>
    public static string? EdgeRadius(CanisterFrame f, CanisterDesign c) => f.HasBaseRing ? "The base ring is around the bottom." : !f.IsOpen ? null : c.Feet.Count > 0 ? "Feet need a level underside." : c.Inner.Side != InnerSide.None ? "The inner bin reaches down to the edge of the floor." : c.Lean > 0 ? "It needs walls that do not lean." : null;
    public static string? EdgeRadius(CanisterProject p) => p.Canisters.Count == 0 || p.Canisters.Any(c => EdgeRadius(p.Frame, c) is null) ? null : EdgeRadius(p.Frame, p.Canisters[0]);

    /// <summary>What needs walls that are straight and upright.</summary>
    static string? NeedsStraight(CanisterFrame f, CanisterDesign c) => f.SideJoint != PrintCraft3D.Geometry.SideJoint.None ? "The joint with neighbors needs straight, upright walls." : !f.IsOpen ? null
        : c.Inner.Side != InnerSide.None ? "The inner bin needs straight, upright walls." : HasHinge(f, c) ? "The hinge of the lid needs straight, upright walls." : null;

    public static string? Form(CanisterFrame f, CanisterDesign c, BodyForm form) => form == BodyForm.Straight ? null : NeedsStraight(f, c) ?? (f.IsOpen && IsMounted(c) ? "The mounting needs a flat back." : null);
    public static string? Twist(CanisterFrame f, CanisterDesign c) => c.HasLabel && c.LabelStyle is LabelStyle.Engraved or LabelStyle.Block ? "The label is a part of the wall, which must stand still." : Form(f, c, BodyForm.Barrel);
    public static string? Lean(CanisterFrame f, CanisterDesign c) => NeedsStraight(f, c) ?? (c.RimLid.IsUsed ? "The lid needs upright walls." : c.ScrewHoles > 0 ? "The plate with the screws needs an upright back."
        : c.Insert.IsUsed || c.Compartments >= 2 ? "The insert cannot be put into leaning walls." : f.HasBaseRing ? "The base ring needs upright walls." : null);
    public static string? Slope(CanisterDesign c) => c.RimLid.IsUsed ? "The lid needs a level rim." : null;
    public static string? Feet(CanisterFrame f) => f.HasBaseRing ? "The base ring is in their place." : null;

    /// <param name="hasScrews">False for a tab.</param>
    public static string? Mounting(CanisterFrame f, CanisterDesign c, bool hasScrews)
    {
        if (!c.CanHoldBin(f) && (hasScrews || c.Lean == 0) || c.Form != BodyForm.Straight || c.Twist != 0) return "Needs walls that are straight and upright.";
        if (f.Length - 2 * f.CornerRadius < 5) return "Needs a straight piece of the back.";
        return !c.RimLid.IsUsed ? null : hasScrews ? "The lid is where the plate with the screws would be." : c.RimLid.Hinge == HingeSide.Back ? "The hinge of the lid is at the back." : null;
    }

    /// <summary>What is in the way of hooks or of another mounting at the back. A plate above the back of an open container is set with its screws instead.</summary>
    public static string? Hooks(CanisterProject p, int index)
    {
        var (f, c) = (p.Frame, p.Canisters[index]);
        if (!f.IsOpen && HingedLids.Of(p, index) is { } rim) (f, c) = (rim.Frame, rim.Design with { Hooks = c.Hooks });
        if (f.Shape == BodyShape.Fluted || c.Form != BodyForm.Straight || c.Twist != 0 || f.IsOpen && c.Lean > 0) return "It needs a smooth, upright back.";
        if (c.Hooks.Kind == HookKind.PlateAbove) return f.IsOpen ? Mounting(f, c, true) ?? "The back is too narrow for it." : "The lid is where the plate would be. Plates at both sides leave room for it.";
        if (c.Hooks.Kind == HookKind.PlateSides && f.SideJoint != PrintCraft3D.Geometry.SideJoint.None) return "Neighbors are joined at the sides, where the plates would be.";
        if (HingedLids.PhaseOf(p, index) is var phase && Math.Abs(phase) > 1e-6) return "A canister below is twisted, which turns this one.";
        if (f.IsOpen && IsMounted(c)) return "The other mounting is at the back.";
        if (HasHinge(f, c) && c.RimLid is { Hinge: HingeSide.Front, Latch.Kind: not (LidLatchKind.None or LidLatchKind.Snap) }) return "The latch of the lid is at the back.";
        if (f.IsOpen && OpenLayout.NeedsRaise(c) && Raised(f, c) is { } high) return high;
        if (c.Hooks.Obstacle is { } own) return own;
        var hook = OpenLayout.HookOf(f, c, CanisterModelBuilder.LidOut(p, index));
        if (hook.Places(OpenLayout.Flat(f, HingeSide.Back).Length).Length == 0) return $"The back is too narrow or too round for {c.Hooks.Name} of this size.";
        double low = OpenLayout.LowestHook(f, c), down = OpenLayout.HookDown(f, c);
        return c.Height - down - hook.Below < low ? $"It is too low for {c.Hooks.Name}{(down > 1 ? " below the hinge of the lid" : "")}. It needs a height of {Math.Ceiling(hook.Below + down + low)} mm." : null;
    }

    /// <summary>Why a deep lid cannot turn at its upper edge, as it has to before a wall. Null if it can.</summary>
    internal static string? Raised(CanisterFrame f, CanisterDesign c)
    {
        double least = Math.Max(OpenLayout.RoundOfLid(f, c), 1) + LidHinge.LeastRaised + .5, most = LidHinge.MostRaised * OpenLayout.DepthOf(f);
        return c.RimLid.Height > most ? $"Before a wall, the lid turns at its upper edge, and it is too high for that. Its space can be up to {Math.Floor(most - c.RimLid.Thickness)} mm high."
            : c.RimLid.Height < least ? $"Before a wall, the lid turns at its upper edge, and it is too low for that. It needs a space of {Math.Ceiling(f.EdgeRadius + LidHinge.LeastRaised + 1.5)} mm in the lid." : null;
    }

    public static string? Pattern(CanisterDesign c, PatternKind kind) => Patterns.IsHoles(kind) && c.HasLabel && c.LabelStyle is LabelStyle.Engraved or LabelStyle.Block ? "The label is a part of the wall, so there cannot be holes." : null;

    public static string? Label(CanisterFrame f, CanisterDesign c, LabelStyle style)
    {
        if (style < 0) return null;
        if (f.IsOpen && c.RimLid is { IsUsed: true, Hinge: HingeSide.Front }) return "The hinge of the lid is at the front.";
        if (style is not (LabelStyle.Engraved or LabelStyle.Block)) return null;
        if (c.Twist != 0) return "It needs walls that are not twisted.";
        if (Patterns.IsHoles(c.Pattern.Kind)) return "It needs a wall without holes.";
        return style == LabelStyle.Block && !(f.Shape == BodyShape.Polygon || f.Shape == BodyShape.Rectangle && f.Length - 2 * f.CornerRadius >= 5) ? "It needs a flat front, as rectangles and polygons have." : null;
    }

    // ---- What is inside

    public static string? Block(CanisterFrame f, CanisterDesign c) => !f.IsOpen ? null : c.Lean > 0 ? "It cannot be put into leaning walls." : c.Dividers.IsUsed ? "Dividers are in its way. Set What is inside to Empty first." : c.Inner.Side != InnerSide.None ? "The inner bin is in its way." : null;
    /// <summary>What can be inside instead of what is there now.</summary>
    public static string? Inside(CanisterFrame f, CanisterDesign c, InsideKind kind) => kind == InsideKind.Block ? Block(f, c with { Dividers = new() })
        : kind is InsideKind.Fixed or InsideKind.Loose ? f.IsOpen ? Dividers(c) : "Only open containers have dividers. Set Use to them under Body." : null;
    public static string? RoundInsert(CanisterFrame f, CanisterDesign c) => Block(f, c);
    public static string? Dividers(CanisterDesign c) => c.Compartments >= 2 ? "The round insert is in their way. Set its compartments to 0 first." : null;
    public static string? Inner(CanisterDesign c) => c.Compartments >= 2 ? "The round insert is in its way. Set its compartments to 0 first." : c.RimLid.IsUsed ? "The lid needs the whole opening." : null;

    // ---- A hinged lid of a canister that has a neck without it

    /// <summary>What is in the way of a hinge for the lid of a jar, or of the top canister of a stack.</summary>
    public static string? Hinge(CanisterProject p, int index, HingeSide side)
    {
        if (side == HingeSide.None) return null;
        var (frame, design) = HingedLids.AsOpen(p.Frame, p.Canisters[index], p.LidOf(index) with { Hinge = side });
        if (Hinge(frame, design, side) is { } reason) return reason;
        double phase = HingedLids.PhaseOf(p, index);
        if (Math.Abs(phase) > 1e-6) return "A canister below is twisted, which turns this one.";
        // The step of the lid needs the whole width.
        var layout = new CanisterLayout(p.Frame, p.Canisters[index], p.Frame.Stacks && index > 0, phase, new(frame, design));
        return Enumerable.Range(0, 72).Any(k => layout.IsNarrow(k * Math.PI / 36, design.Height - OpenLayout.LidStep - .5)) ? "The canister is too low for it." : null;
    }

    public static string? Latch(CanisterProject p, int index, LidLatchKind kind)
    {
        if (kind == LidLatchKind.None) return null;
        var (frame, design) = HingedLids.AsOpen(p.Frame, p.Canisters[index], p.LidOf(index));
        return Hinge(p, index, p.LidOf(index).Hinge) ?? Latch(frame, design, kind);
    }

    /// <summary>What is in the way of a lid that flips, for a jar or the top canister of a stack.</summary>
    public static string? Flip(CanisterProject p, int index)
    {
        if (p.Frame.IsOpen) return Flip(p.Frame, p.Canisters[index]);
        var c = p.Canisters[index];
        if (c.Insert.IsUsed || c.Compartments >= 2) return FlipBlocked;
        var (frame, design) = HingedLids.AsOpen(p.Frame, c, p.LidOf(index) with { Hinge = HingeSide.None, Depth = 0 });
        return Math.Abs(HingedLids.PhaseOf(p, index)) > 1e-6 ? "A canister below is twisted, which turns this one." : Flip(frame, design, new CanisterLayout(p.Frame, c, p.Frame.Stacks && index > 0, 0, new(frame, design)).FloorTop);
    }

    const string FlipBlocked = "What is inside is in its way, because its front turns down into the container.";
    /// <summary>What is in the way of a lid that flips on an open container.</summary>
    public static string? Flip(CanisterFrame f, CanisterDesign c, double floor = 0)
    {
        if (f.Shape == BodyShape.Fluted || c.Form != BodyForm.Straight || c.Twist != 0) return "It needs smooth, upright walls.";
        if (f.SideJoint != PrintCraft3D.Geometry.SideJoint.None) return "Neighbors are joined at the sides, where its pins would be.";
        return RimLid(c) ?? (c.Insert.IsUsed || c.Compartments >= 2 || c.Dividers.IsUsed ? FlipBlocked : new OpenLayout(f, c).FindFlip(floor).Obstacle);
    }

    // ---- The lid of an inner bin

    public static string? InnerHinge(CanisterFrame f, CanisterDesign c, HingeSide side)
    {
        if (side == HingeSide.None) return null;
        if (new OpenLayout(f, c).Inner() is not { } bin || Geometry.InnerHinge.Find(bin, c.Inner, side) is not { } hinge) return "The bin is too small for a hinge at this side.";
        return c.Height - hinge.Shape.Below < bin.FloorTop + 3 ? "The bin is too low for a hinge." : null;
    }

    public static string? InnerLatch(CanisterFrame f, CanisterDesign c, LidLatchKind kind)
    {
        if (kind == LidLatchKind.None) return null;
        var inner = c.Inner;
        if (inner.Hinge == HingeSide.None) return "Only lids with a hinge have latches.";
        if (InnerHinge(f, c, inner.Hinge) is { } reason) return reason;
        var bin = new OpenLayout(f, c).Inner()!;
        var (hinge, latch, side) = (Geometry.InnerHinge.Find(bin, inner, inner.Hinge)!, Geometry.InnerHinge.LatchOf(bin, inner, kind), inner.Hinge.Opposite());
        if (latch.IsOutside)
        {
            if (side != (inner.Side == InnerSide.Left ? HingeSide.Right : HingeSide.Left)) return "The container is around the bin there. Put the hinge at the side where the container is close, so that the latch is at the free one.";
            if (c.Dividers.IsUsed) return "Dividers of the container are beside it.";
            if (f.Length / 2 + Math.Abs(bin.Middle) - bin.Frame.Length / 2 - OpenLayout.Skin(f, c) < latch.Reach + Geometry.InnerHinge.ToOpen) return "The wall of the container is too close.";
        }
        else if (kind == LidLatchKind.Magnets && (side is HingeSide.Left or HingeSide.Right ? inner.Dividers.Rows : inner.Dividers.Columns) > 1) return "A divider is where the magnets would be.";
        if (latch.Places(2 * hinge.Half - 8).Length == 0 || kind == LidLatchKind.Magnets && (side is HingeSide.Left or HingeSide.Right ? bin.Frame.Length : bin.Frame.Size) < latch.Into - hinge.Shape.LidEnd + 15) return "The bin is too small for it.";
        return c.Height - latch.Below < bin.FloorTop + 3 ? $"The bin is too low for it. It needs a height of {Math.Ceiling(latch.Below + bin.FloorTop + 3)} mm." : null;
    }

    // ---- The lid of an open container

    public static string? RimLid(CanisterDesign c) => c.Lean > 0 ? "The walls lean. A lid needs upright ones." : c.FrontHeight > 0 && c.FrontHeight < c.Height ? "The rim slopes. A lid needs a level one."
        : c.Inner.Side != InnerSide.None ? "The inner bin reaches up to the rim. It can have a lid of its own." : c.ScrewHoles > 0 ? "The plate with the screws stands above the rim." : null;

    /// <summary>What is in the way of a latch at the side opposite the hinge.</summary>
    public static string? Latch(CanisterFrame f, CanisterDesign c, LidLatchKind kind)
    {
        if (kind == LidLatchKind.None) return null;
        if (c.RimLid.Hinge == HingeSide.None) return "Only lids with a hinge have latches.";
        if (Hinge(f, c, c.RimLid.Hinge) is { } reason) return reason;
        var side = c.RimLid.Hinge.Opposite();
        if (kind == LidLatchKind.Snap && OpenLayout.NeedsRaise(c) && Raised(f, c) is null) return SnapRaised;
        if (kind != LidLatchKind.Snap)
        {
            if (side == HingeSide.Back && c.TabLength > 0) return "The tab is at the back.";
            if (side == HingeSide.Front && c.HasLabel) return "The label is at the front. Snap ridges are inside and leave room for it.";
            if (side == HingeSide.Left && f.SideJoint.HasLeft() || side == HingeSide.Right && f.SideJoint.HasRight()) return "Neighbors are joined at this side.";
        }
        var latch = OpenLayout.LatchOf(f, c, kind);
        if (latch.Places(OpenLayout.Flat(f, side).Length).Length == 0) return "The side opposite the hinge is too short for it.";
        if (c.RimLid.Depth > 0 && DeepLack(f, c, latch.Above) is { } most) return $"The lid is too low for it. It needs a space of {most} mm in the lid.";
        double low = f.HasBaseRing ? f.BaseRingHeight + 3 : Body.RoundOf(f, c) + 3;
        return c.Height - latch.Below < low ? $"The container is too low for it. It needs a height of {Math.Ceiling(latch.Below + low)} mm." : null;
    }

    const string SnapRaised = "Before a wall, the lid turns at its upper edge, and moves to the front as it opens. Ridges would jam.";

    /// <summary>What is in the way of a hinge.</summary>
    public static string? Hinge(CanisterFrame f, CanisterDesign c, HingeSide side)
    {
        if (side == HingeSide.None) return null;
        if (f.Shape == BodyShape.Fluted || c.Form != BodyForm.Straight || c.Twist != 0) return "A hinge needs a smooth, upright wall. Choose another outline than fluted, without a twist.";
        if (side == HingeSide.Back && c.TabLength > 0) return "The tab is at the back.";
        if (side == HingeSide.Front && c.HasLabel) return "The label is at the front.";
        if (side == HingeSide.Left && f.SideJoint.HasLeft() || side == HingeSide.Right && f.SideJoint.HasRight()) return "Neighbors are joined at this side.";
        if (LidHinge.Places(OpenLayout.Flat(f, side).Length).Length == 0) return "This side is too short or too round for a hinge.";
        var hinge = OpenLayout.HingeOf(f, c with { RimLid = c.RimLid with { Hinge = side } });
        if (c.RimLid.Depth > 0 && DeepLack(f, c, hinge.Above) is { } most) return $"The lid is too low for a hinge. It needs a space of {most} mm in the lid.";
        double round = Body.RoundOf(f, c);
        return round > 0 && c.Height - hinge.Below < round ? "The rounded edge at the bottom leaves no room for a hinge." : null;
    }

    /// <summary>The space that a deep lid needs for something at its side. Null if it is deep enough.</summary>
    static double? DeepLack(CanisterFrame f, CanisterDesign c, double above)
    {
        double needed = Math.Max(OpenLayout.RoundOfLid(f, c), 1) + above + .5;
        return c.RimLid.Height >= needed ? null : Math.Ceiling(f.EdgeRadius + above + 1.5);
    }
}
