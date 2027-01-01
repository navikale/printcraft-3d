using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>A loose lid lies on the rim. One with a press fit has small ribs that hold on to the walls.</summary>
public enum LidHold { Loose, PressFit }

/// <summary>A loose lid that lies on the rim of a bin. It ends with the bin, since the next one is close.</summary>
public sealed record BinLid
{
    /// <summary>What keeps the lid on the bin.</summary>
    public LidHold Hold { get; init; }
    public double Thickness { get; init; } = 2;
    /// <summary>Where the lid turns, or None for a loose one. The hinge stays within the bin, and takes a strip of its opening.</summary>
    public HingeSide Hinge { get; init; }
    /// <summary>What keeps a hinged lid closed, at the other side. Snap ridges and magnets stay within the bin; spring arms and levers need room beside it.</summary>
    public LidLatchDesign Latch { get; init; } = new();
    /// <summary>A lid between the walls that turns on two pins, instead of one on the rim.</summary>
    public FlipDesign Flip { get; init; } = new();
    /// <summary>Begins with an opening for a finger. Its edge and seal are not used.</summary>
    public LidFinish Finish { get; init; } = new() { OpeningLength = 24, OpeningWidth = 18 };

    public static BinLid? Limited(BinLid? lid) => lid is null ? null : lid with { Hold = Enum.IsDefined(lid.Hold) ? lid.Hold : default, Thickness = double.IsFinite(lid.Thickness) ? Math.Clamp(lid.Thickness, lid.Hinge == HingeSide.None ? 1 : LidHinge.LeastLid, 10) : 2, Hinge = Enum.IsDefined(lid.Hinge) && lid.Flip is not { IsUsed: true } ? lid.Hinge : default, Flip = FlipDesign.Limited(lid.Flip), Latch = LidLatchDesign.Limited(lid.Latch), Finish = LidFinish.Limited(lid.Finish) };
}
