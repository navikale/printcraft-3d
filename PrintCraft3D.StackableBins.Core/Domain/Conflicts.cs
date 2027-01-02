using PrintCraft3D.Geometry;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    // ---- The whole stack

    /// <summary>Bins can become drawers or a toolbox. These have parts of their own, so another kind needs a new start.</summary>
    public static string? Kind(StackProject p, StackKind kind) => kind == p.Kind || p.Kind == StackKind.Bins ? null
        : $"{(p.Kind == StackKind.FoldOut ? "This is a toolbox." : "These are drawers.")} Pick a ready-made stack above for another kind.";

    public static string? Add(StackProject p) => p.FoldOut.IsUsed && p.Bins.Count >= 3 ? "A toolbox has one base and two trays." : null;
    public static string? Delete(StackProject p) => p.Bins.Count == 1 ? "A stack needs at least one bin." : p.FoldOut.IsUsed && p.Bins.Count <= 3 ? "A toolbox needs its base and both trays." : null;

    static bool HasOpenFront(StackProject p) => p.Bins.Any(b => b.Front.IsUsed);

    public static string? Latches(StackProject p, LatchSides sides) => sides != LatchSides.FrontAndBack ? null : p.IsStepped ? "Latches at the front do not reach the next bin of a stepped stack." : HasOpenFront(p) ? "A bin with an open front has no wall for them." : null;

    /// <summary>What holds bins or drawers on each other.</summary>
    public static string? Stacked(StackProject p, StackJoint joint)
    {
        if (p.Kind == StackKind.FoldOut) return "The trays are held by their links.";
        if (p.Kind == StackKind.Drawers) return Sleeves(p, joint);
        return joint switch
        {
            StackJoint.Rail or StackJoint.RailClick or StackJoint.Keys => HasOpenFront(p) ? "Hopper bins stand in the rim of the bin below, and their front is open. Only latches can hold them." : "Bins stand in the rim of the bin below, so nothing can slide in. Choose a latch.",
            StackJoint.Magnets => "Bins are open at the top, so magnets have no place there. Choose a latch.",
            StackJoint.Loose => null,
            _ => (p.Frame.Latches == LatchSides.None ? Latches(p, LatchSides.LeftAndRight) : null) ?? Latches(p, joint switch { StackJoint.Snap => LatchKind.Snap, StackJoint.SwingLever => LatchKind.SwingLever, StackJoint.Pin => LatchKind.Pin, _ => LatchKind.SpringArm })
        };
    }

    /// <summary>How far the drawers open.</summary>
    public static string? Opening(StackProject p, DrawerOpening opening) =>
        opening == DrawerOpening.Free ? null : p.Bins.Select(b => DrawerUnit.NoCarriage(p.Frame, p.Drawers, b) is { } reason ? $"{b.Name}: {reason}" : null).FirstOrDefault(r => r is not null);

    /// <summary>What holds the sleeves of drawers on each other.</summary>
    internal static string? Sleeves(StackProject p, StackJoint joint)
    {
        switch (joint)
        {
            case StackJoint.Snap: return "Sleeves have no rim that could snap. Rails that click do the same.";
            case StackJoint.SwingLever or StackJoint.Pin: return "Sleeves are printed standing on their back, where its lugs would hang in the air. Choose spring arms.";
            case StackJoint.Magnets: return p.Bins.All(b => SleeveJoint.FitsMagnets(p.Frame, p.Drawers, b)) ? null : "The sleeves are too narrow for magnets of this size, or their corners too round.";
            case StackJoint.SpringArm:
                double least = SleeveJoint.LeastForLatches(SleeveJoint.SharedCorner(p), p.Frame.SideJoint != PrintCraft3D.Geometry.SideJoint.None);
                return p.Bins.Any(b => b.Height < least) ? $"All drawers need a height of {Math.Ceiling(least)} mm for it{(p.Frame.SideJoint != PrintCraft3D.Geometry.SideJoint.None ? ", because neighbors are joined at the sides" : "")}. Smaller corners need less." : null;
            default: return null;
        }
    }

    public static string? Latches(StackProject p, LatchKind kind) => kind == LatchKind.Snap && p.Bins.Any(b => HasFlatLid(b) && b.Lid.Finish.HasSeal) ? "A lid has a soft seal, which needs the same place." : null;
    public static string? Stepped(StackProject p) => p.Kind == StackKind.Bins && p.Frame.Latches == LatchSides.FrontAndBack ? "Latches at the front do not reach a bin that is set back. Put them at the left and right first." : null;

    /// <summary>Neighbors stand too close for a hinge between them.</summary>
    public static string? SideJoint(StackProject p, SideJointKind kind = SideJointKind.Rail) => p.Kind == StackKind.FoldOut ? "The links of the trays are at the sides." : p.Kind == StackKind.Bins && p.Bins.Count > 0 && HasFlatLid(p.Bins[^1]) && p.Bins[^1].Lid.Hinge is HingeSide.Left or HingeSide.Right ? "The hinge of the lid is at that side. Move it to the back first." : BinJoints.Obstacle(p, kind);

    // ---- Toolbox

    public static string? Handle(StackProject p, TrayHandle handle) => handle is TrayHandle.Twin or TrayHandle.Strap && !FoldOutBox.FitsPair(p.Frame) ? "The box is too narrow for two of them." : null;
    public static string? SideHandles(StackProject p) => FoldOutBox.FitsSideHandles(p) ? null : "There is no room for them below the links. Make the base higher or deeper.";
    static string? TrayHinge(StackProject p, BinDesign bin) => FoldOutBox.FitsHinges(p, bin) ? null : "There is no room for hinges beside the label. Make it narrower.";

    // ---- One bin

    static bool HasFlatLid(BinDesign bin) => bin.Lid.Style == LidStyle.Flat;
    static bool IsTop(StackProject p, int bin) => bin == p.Bins.Count - 1;

    const string DividersInWay = "Dividers are in its way. Set What is inside to Loose block first.";

    /// <summary>What can be inside instead of what is there now.</summary>
    public static string? Inside(StackProject p, BinDesign bin, InsideKind kind)
    {
        var cleared = bin with { Partitions = Array.Empty<Partition>(), Slots = bin.Slots with { Layout = SlotLayout.None } };
        return kind == InsideKind.Block ? Block(p, cleared) : kind == InsideKind.Adjustable ? p.Kind != StackKind.Bins ? "Only bins have slots for dividers." : Slots(cleared, SlotLayout.LeftToRight) : null;
    }

    /// <summary>A loose block needs the whole inside.</summary>
    public static string? Block(StackProject p, BinDesign bin) => bin.Partitions.Count > 0 ? DividersInWay
        : p.Kind != StackKind.Bins ? null : bin.Slots.Layout != SlotLayout.None ? DividersInWay : bin.ScoopRadius > 0 ? "The front ramp is in its way. Set it to 0 first." : null;

    public static string? Ramp(BinDesign bin) => bin.Insert.IsUsed ? "The loose insert is in its way." : bin.Slots.Has(Run.FrontToBack) ? "Dividers from front to back need its place." : null;

    public static string? Slots(BinDesign bin, SlotLayout layout)
    {
        bool Has(Run run) => new PartitionSlots { Layout = layout }.Has(run);
        if (Has(Run.LeftToRight) && bin.Partitions.Any(p => p.Run == Run.FrontToBack) || Has(Run.FrontToBack) && bin.Partitions.Any(p => p.Run == Run.LeftToRight)) return "A fixed divider that runs across is in their way.";
        return Has(Run.FrontToBack) && bin.ScoopRadius > 0 ? "The front ramp is in their way." : null;
    }

    /// <summary>Fixed dividers in one direction, or in both.</summary>
    public static string? Partitions(StackProject p, BinDesign bin, params Run[] runs) =>
        p.Kind == StackKind.Bins && runs.Any(r => bin.Slots.Has(r == Run.FrontToBack ? Run.LeftToRight : Run.FrontToBack)) ? "Slots for dividers that run across are in the way." : null;

    public static string? Front(StackProject p, int index, FrontKind kind)
    {
        var bin = p.Bins[index];
        if (kind != FrontKind.Closed && p.Kind == StackKind.Bins && p.Frame.Latches == LatchSides.FrontAndBack) return "Latches are at the front. Put them at the left and right first.";
        if (kind == FrontKind.Closed || !IsTop(p, index) || !HasFlatLid(bin)) return null;
        return bin.Lid.Finish.HasSeal ? "The lid has a soft seal, which needs a closed front." : bin.Lid.Hinge is not (HingeSide.None or HingeSide.Back) ? "The lid is hinged to a wall that this cuts away. Move its hinge to the back first." : null;
    }

    /// <summary>Magnets in a flat wall at the sides, instead of pads that stand out.</summary>
    public static string? FlatWall(StackProject p) => BinJoints.FlatObstacle(p);

    /// <summary>A knob on the front of a bin.</summary>
    public static string? Knob(StackProject p, int index, DrawerKnob kind)
    {
        if (kind == DrawerKnob.None) return null;
        if (kind == DrawerKnob.Notch) return "Add a finger notch under Openings instead.";
        var bin = p.Bins[index];
        if (bin.Front.IsUsed) return "The front is open, so its edge is the grip.";
        if (IsTop(p, index) && HasFlatLid(bin) && bin.Lid.Hinge == HingeSide.Front) return "The hinge of the lid is at the front.";
        if (IsTop(p, index) && HasFlatLid(bin) && bin.Lid is { Hinge: HingeSide.Back, Latch.Kind: not LidLatchKind.None }) return "The latch of the lid is at the front.";
        var tried = p with { Bins = p.Bins.Select((b, i) => i == index ? b with { Knob = b.Knob with { Kind = kind } } : b).ToArray() };
        return StackModelBuilder.Layouts(tried, SteppedStack.Frames(tried).Select(f => new FrameGeometry(f)).ToList(), out _, out _)[index].Knob is null ? "There is no room for it beside what else is on the front." : null;
    }

    public static string? Lid(StackProject p, int index, LidStyle style) => style == LidStyle.Flat && !IsTop(p, index) ? "Another bin stands on this lid, so it needs a rim." : style == LidStyle.Flip ? Flip(p, index) : null;

    /// <summary>What is in the way of a lid that flips.</summary>
    public static string? Flip(StackProject p, int index)
    {
        var bin = p.Bins[index];
        if (p.Kind != StackKind.Bins) return "Only bins can have it.";
        if (!IsTop(p, index)) return "Another bin stands on this one.";
        if (bin.Front.IsUsed) return "It needs a closed front.";
        if (p.Frame.SideJoint != PrintCraft3D.Geometry.SideJoint.None) return "Neighbors are joined at the sides, where its pins would be.";
        if (bin.Openings.Any(o => o.CutsRim || o.Wall is Walls.Left or Walls.Right)) return "It needs side walls without openings, and a whole rim.";
        if (bin.Label.Style != LabelStyle.None && bin.Label.Wall is Walls.Left or Walls.Right) return "The label is at a side, where its pins would be.";
        if (bin.Partitions.Count > 0 || bin.Slots.Layout != SlotLayout.None || bin.Insert.IsUsed || bin.ScoopRadius > 0) return "What is inside is in its way, because its front turns down into the bin.";
        return StackModelBuilder.FlipOf(new(SteppedStack.FrameOf(p, index)), bin).Obstacle;
    }

    /// <summary>What is in the way of hooks or of another mounting at the back.</summary>
    public static string? Hooks(StackProject p, int index)
    {
        if (p.Kind == StackKind.Drawers) return "Sleeves are printed standing on their back, so nothing can stand out there.";
        if (p.Kind == StackKind.FoldOut) return "A tray swings out to the back.";
        var (bin, g) = (p.Bins[index], new FrameGeometry(SteppedStack.FrameOf(p, index)));
        if (p.Frame.Latches == LatchSides.FrontAndBack) return "There are latches at the back.";
        if (IsTop(p, index) && HasFlatLid(bin) && Hinge(p, index, bin.Lid.Hinge) is null)
        {
            if (bin.Lid is { Hinge: HingeSide.Front, Latch.Kind: not (LidLatchKind.None or LidLatchKind.Snap) }) return "The latch of the lid is at the back.";
        }
        if (bin.Openings.Any(o => o.Wall == Walls.Back)) return "There is an opening in this wall.";
        if (bin.Label.Style != LabelStyle.None && bin.Label.Wall == Walls.Back) return "The label is on this wall.";
        if (bin.Hooks.Kind == HookKind.PlateAbove && (!IsTop(p, index) || bin.Lid.Style != LidStyle.None)) return IsTop(p, index) ? "The lid is where the plate would be. Plates at both sides leave room for it." : "The next bin is where the plate would be. Plates at both sides leave room for it.";
        if (bin.Hooks.Kind == HookKind.PlateSides && p.Frame.SideJoint != PrintCraft3D.Geometry.SideJoint.None) return "Neighbors are joined at the sides, where the plates would be.";
        if (bin.Hooks.Obstacle is { } own) return own;
        var hook = StackModelBuilder.HookOf(p, index, g);
        if (hook.Places(g.StraightLength(Walls.Back)).Length == 0) return $"The back is too narrow for {bin.Hooks.Name} of this size.";
        double top = StackModelBuilder.HookTop(p, index, g), least = bin.Height - top + hook.Below + g.WallStart + .9;
        return bin.Height < least ? $"The bin is too low for {bin.Hooks.Name}{(top < g.RimStart(bin.Height) - 1 ? " below the hinge of the lid" : "")}. It needs a height of {Math.Ceiling(least)} mm." : null;
    }

    public static string? Seal(StackProject p, int index)
    {
        var bin = p.Bins[index];
        return !IsTop(p, index) ? "Only the lid of the top bin can have a seal." : bin.Front.IsUsed ? "The front is open, so it cannot be sealed." : p.Frame is { LatchKind: LatchKind.Snap, Latches: not LatchSides.None } ? "Snap ridges take up the room for it." : null;
    }

    /// <summary>The label of a tray or a drawer is always on its front.</summary>
    public static string? LabelWall(StackProject p, int index, Walls wall) =>
        p.Kind != StackKind.Bins ? wall == Walls.Front ? null : "Here, labels are always on the front."
        : IsTop(p, index) && HasFlatLid(p.Bins[index]) && p.Bins[index].Lid.Hinge != HingeSide.None && StackModelBuilder.WallOf(p.Bins[index].Lid.Hinge) == wall ? "The hinge of the lid is at this wall." : null;

    /// <summary>What is in the way of a latch at the side opposite the hinge of the lid.</summary>
    public static string? Latch(StackProject p, int index, LidLatchKind kind)
    {
        if (kind == LidLatchKind.None) return null;
        var bin = p.Bins[index];
        if (bin.Lid.Hinge == HingeSide.None) return "Only lids with a hinge have latches.";
        if (Hinge(p, index, bin.Lid.Hinge) is { } reason) return reason;
        if (kind == LidLatchKind.Snap && bin.Lid.Finish.HasSeal) return "The soft seal needs the same place.";
        if (kind == LidLatchKind.Snap && p.Frame is { LatchKind: LatchKind.Snap, Latches: not LatchSides.None }) return "The lid already has snap ridges. They are set by Joint - stacked in the Stack panel.";
        var (g, side) = (new FrameGeometry(SteppedStack.FrameOf(p, index)), bin.Lid.Hinge.Opposite());
        if (bin.Front.IsUsed && side == HingeSide.Front) return "The front is open, so there is no wall for it.";
        if (kind == LidLatchKind.Snap) return bin.Openings.Any(o => o.CutsRim && o.Wall == StackModelBuilder.WallOf(side)) ? "There is an opening in this wall." : StackModelBuilder.SnapPlaces(g, bin, side).Length == 0 ? "The side opposite the hinge is too short for it." : null;
        if (InTheWay(p, bin, StackModelBuilder.WallOf(side)) is { } other) return other;
        var latch = StackModelBuilder.LatchOf(g, new(g, bin), bin, kind);
        if (latch.Places(g.StraightLength(StackModelBuilder.WallOf(side))).Length == 0) return "The side opposite the hinge is too short for it.";
        // Latches of the bin below reach up here.
        double from = index > 0 && p.Frame.Latches != LatchSides.None && (p.Frame.Latches == LatchSides.FrontAndBack) == (side is HingeSide.Front or HingeSide.Back) ? g.ArmAboveRim + 1 : 0;
        double least = latch.Below + Math.Max(g.WallStart, from) + .5 - g.RimLand;
        return bin.Height < least ? $"The bin is too low for it. It needs a height of {Math.Ceiling(least)} mm." : null;
    }

    static string? InTheWay(StackProject p, BinDesign bin, Walls wall) =>
        p.Frame.Latches != LatchSides.None && bin.HasLatchArms && (p.Frame.Latches == LatchSides.FrontAndBack) == (wall is Walls.Front or Walls.Back) ? "There are latches at this side."
        : wall is Walls.Left or Walls.Right && p.Frame.SideJoint != PrintCraft3D.Geometry.SideJoint.None ? "Neighbors are joined at this side."
        : wall == Walls.Front && bin.Knob.Kind != DrawerKnob.None ? "The knob is on this wall." : bin.Openings.Any(o => o.Wall == wall) ? "There is an opening in this wall." : bin.Label.Style != LabelStyle.None && bin.Label.Wall == wall ? "The label is on this wall." : null;

    /// <summary>What is in the way of a hinge of a lid.</summary>
    public static string? Hinge(StackProject p, int index, HingeSide side)
    {
        if (side == HingeSide.None) return null;
        var bin = p.Bins[index];
        if (p.FoldOut.IsUsed) return TrayHinge(p, bin);
        var (g, wall) = (new FrameGeometry(SteppedStack.FrameOf(p, index)), StackModelBuilder.WallOf(side));
        if (!HasFlatLid(bin)) return "Only a flat lid can turn on a hinge.";
        if (!IsTop(p, index)) return "Another bin stands on this lid.";
        if (bin.Front.IsUsed && side != HingeSide.Back) return "The open front cuts this wall away.";
        if (InTheWay(p, bin, wall) is { } reason) return reason;
        return LidHinge.Places(g.StraightLength(wall)).Length == 0 ? "This side is too short for a hinge." : null;
    }
}
