using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>Tells which settings do not go with the rest of a design, and why. Everything returns null if there is no conflict.</summary>
public static class Conflicts
{
    /// <summary>A loose block needs the whole inside.</summary>
    public static string? Insert(Bin b, OrganizerProject p) => b.Partitions.Count > 0 ? "Dividers are in its way. Set What is inside to Loose block first." : InsertInstead(b, p);
    /// <summary>The same for a block that replaces the dividers.</summary>
    public static string? InsertInstead(Bin b, OrganizerProject p) => LabelShelves.Find(b, p) is not null ? "The shelf of the label is in its way. Set the label to none first."
        : BinHinge.LatchOf(b, p) is { Shape.Kind: LidLatchKind.Magnets } ? "The magnets of the lid are in its way." : null;
    public static string? Partitions(Bin b) => b.Insert is { IsUsed: true } ? "The loose insert is in their way." : null;
    public static string? Label(Bin b, LabelStyle style) => style != LabelStyle.None && b.Insert is { IsUsed: true } ? "The loose insert is in its way." : null;

    /// <summary>What is in the way of a lid that flips.</summary>
    public static string? Flip(Bin b, OrganizerProject p)
    {
        if (b.HasOutline) return "Only rectangular bins can have it.";
        if (b.Partitions.Count > 0 || b.Insert is { IsUsed: true }) return "What is inside is in its way, because its front turns down into the bin.";
        if (LabelShelves.Find(b, p) is not null) return "The shelf of the label is in its way.";
        if (BinJoints.Of(b, p).Count > 0) return "A joint with a neighbor is in its way.";
        return BinLids.FindFlip(b, p) is { } flip ? flip.Obstacle : "The bin is too small for it.";
    }

    /// <summary>What is in the way of hooks at the back.</summary>
    /// <param name="original">The bin in the project, if this is a changed copy of it.</param>
    public static string? Hooks(Bin b, OrganizerProject p, Bin? original = null)
    {
        if (b.HasOutline) return "Only rectangular bins can be mounted at the back.";
        if (b.Hooks?.Obstacle is { } own) return own;
        var (hooks, name) = (BinHooks.Find(b, p), (b.Hooks ?? new()).Name);
        if (b.Hooks is { Kind: HookKind.PlateAbove } && b.Lid is not null) return "The lid is where the plate would be. Plates at both sides leave room for it.";
        if (b.Hooks is { Kind: HookKind.PlateSides } && BinJoints.Of(b, p).Any(j => j.Side.IsAcross)) return "A joint with a neighbor is at a side, where the plates would be.";
        if (hooks.Places.Length == 0) return $"The back is too narrow for {name} of this size.";
        if (BinJoints.Of(b, p).Any(j => !j.Side.IsAcross && j.Side.Outwards > 0)) return "A joint with a neighbor is at the back.";
        if (b.Lid is { Hinge: HingeSide.Front } && BinHinge.LatchOf(b, p) is { Shape.IsOutside: true }) return "The latch of the lid is at the back.";
        double low = p.BaseRing is { } ring ? ring.Height + BinRing.DepthIn(b.WallThickness(p)) + 1 : 1, lack = low - (hooks.At.Z - hooks.Shape.Below);
        if (lack > 0) return $"The bin is too low for {name}. It needs a height of {Math.Ceiling(b.Height + lack)} mm.";
        return p.Bins.FirstOrDefault(o => o != (original ?? b) && BinOutlines.Rings(o, p).OuterTop is { Count: >= 3 } other && hooks.Behind.Any(a => Outlines.Clip(other, a).Any(q => Polygons.Area(q) > 1e-3))) is { } next
            ? $"{next.Name} is behind it. {(b.Hooks is { IsHook: false } ? "Only a bin with nothing behind it can be mounted on a wall." : "Hooks go over the wall of the drawer, or over an edge outside of it.")}" : null;
    }

    public static string? Joint(OrganizerProject p, BinJointKind kind) => kind == BinJointKind.Clips && p.Bins.Count > 0 && p.Bins.All(b => b.Lid is not null) ? "All bins have lids, which are where clips would be." : null;

    /// <summary>What is in the way of a latch at the side opposite the hinge of the lid.</summary>
    public static string? Latch(Bin b, OrganizerProject p, LidLatchKind kind)
    {
        if (kind == LidLatchKind.None) return null;
        if (b.Lid is not { Hinge: not HingeSide.None } lid) return "Only lids with a hinge have latches.";
        if (Hinge(b, p, lid.Hinge) is { } reason) return reason;
        if (kind == LidLatchKind.Magnets && b.Insert is { IsUsed: true }) return "The loose insert is in their way.";
        var hinge = BinHinge.Find(b, p, lid.Hinge)!;
        var (latch, places) = hinge.FindLatch(lid, kind);
        var areas = places.Select(u => hinge.LatchArea(latch, u, 1)).ToList();
        if (areas.Count == 0 || kind == LidLatchKind.Magnets && areas.Any(a => Meets(a, hinge.Whole(8)))) return "The bin is too small for it.";
        if (b.Height - latch.Below < p.Floor + 2) return $"The bin is too low for it. It needs a height of {Math.Ceiling(latch.Below + p.Floor + 2)} mm.";
        if (latch.IsOutside) return BinJoints.Blocks(b, p).Any(q => places.Any(u => Meets(q, hinge.Outside(latch, u).Inflate(1)))) ? "A joint with a neighbor is at this side." : hinge.Beside(b, p, latch, places);
        if (LabelShelves.Find(b, p) is { } shelf && areas.Any(a => Meets(Polygons.Bounds(shelf.Outline(shelf.Plate.X, shelf.Plate.Right, 0, shelf.Depth)), a))) return "The label is at this side.";
        if (BinJoints.Blocks(b, p).Any(q => areas.Any(a => Meets(q, a)))) return "A joint with a neighbor is at this side.";
        return PartitionSolids.Strips(b, p, b.WallThickness(p)).Any(s => s.Top > b.Height - 6 && areas.Any(a => Meets(s.Area, a))) ? "A divider is where the latch would be." : null;
    }

    /// <summary>What is in the way of a hinge of a lid.</summary>
    public static string? Hinge(Bin b, OrganizerProject p, HingeSide side)
    {
        if (side == HingeSide.None) return null;
        if (b.HasOutline) return "Only rectangular bins can have a hinged lid.";
        if (BinHinge.Find(b, p, side) is not { } hinge) return "The bin is too small for a hinge at this side.";
        var area = hinge.Whole();
        if (LabelShelves.Find(b, p) is { } shelf && Meets(Polygons.Bounds(shelf.Outline(shelf.Plate.X, shelf.Plate.Right, 0, shelf.Depth)), area)) return "The label is at this side.";
        if (BinJoints.Blocks(b, p).Any(q => Meets(q, area))) return "A joint with a neighbor is at this side.";
        double low = b.Height - hinge.Shape.Below - .5;
        return PartitionSolids.Strips(b, p, b.WallThickness(p)).Any(s => s.Top > low && hinge.Places.Any(u => Meets(s.Area, hinge.Area(u - LidHinge.LidRoom, u + LidHinge.LidRoom)))) ? "A divider is where the hinge would be." : null;
    }

    static bool Meets(Rect2 a, Rect2 b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
}
