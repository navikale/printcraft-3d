using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>Canisters whose lid turns on a hinge. They have a level rim instead of a neck, and the flat lid of an open container.</summary>
public static class HingedLids
{
    /// <summary>The canister as an open container with a lid on its rim, whose measures and conflicts are the same.</summary>
    internal static (CanisterFrame Frame, CanisterDesign Design) AsOpen(CanisterFrame f, CanisterDesign c, LidDesign lid) => (f with { IsOpen = true }, c with
    {
        FrontHeight = 0, RimLevel = 0, Lean = 0, Dividers = new(), Inner = new(), TabLength = 0, ScrewHoles = 0, Feet = new(),
        RimLid = new()
        {
            IsUsed = true, Thickness = Math.Max(lid.Thickness, LidHinge.LeastLid), Depth = lid.Depth, Hinge = lid.Hinge, Latch = lid.Latch, Flip = lid.Flip,
            Finish = new() { Top = lid.Top, Text = lid.Text, HasHoles = lid.HasHoles, HoleSize = lid.HoleSize, OpeningLength = lid.OpeningLength, OpeningWidth = lid.OpeningWidth }
        }
    });

    /// <summary>True for the canisters that a lid closes: all separate ones, and the top one of a stack.</summary>
    public static bool HasOwnLid(CanisterProject p, int index) => !p.Frame.IsOpen && p.LidOf(index).IsUsed && (!p.Frame.Stacks || index == p.Canisters.Count - 1);

    /// <summary>The rim with its hinge. Null for a canister with a neck.</summary>
    public static OpenLayout? Of(CanisterProject p, int index) => HasOwnLid(p, index) && p.LidOf(index).Flip.IsUsed ? Conflicts.Flip(p, index) is null ? Layout(p, index, HingeSide.None) : null :
        HasOwnLid(p, index) && p.LidOf(index).Hinge != HingeSide.None && Conflicts.Hinge(p, index, p.LidOf(index).Hinge) is null ? Layout(p, index, p.LidOf(index).Hinge) : null;

    internal static OpenLayout Layout(CanisterProject p, int index, HingeSide side)
    {
        var (frame, design) = AsOpen(p.Frame, p.Canisters[index], p.LidOf(index) with { Hinge = side });
        return new(frame, design);
    }

    /// <summary>Height of the neck above a canister, which is 0 with a hinged lid.</summary>
    public static double Neck(CanisterProject p, int index) => p.Frame.IsOpen || Of(p, index) is not null ? 0 : p.Frame.NeckHeight;

    /// <summary>How far a canister in a stack is turned by those below it.</summary>
    public static double PhaseOf(CanisterProject p, int index)
    {
        double phase = 0;
        for (int i = 0; p.Frame.Stacks && i < index; i++) phase = new Body(p.Frame, p.Canisters[i], phase).EndPhase;
        return phase;
    }
}

/// <summary>The hinge between an inner bin and its lid. It stays within the bin, because the container is around it.</summary>
/// <param name="At">The middle of the outside of the wall, at the rim.</param>
/// <param name="Half">Half the length of the strip that fills the bin up to the lid.</param>
public sealed record InnerHinge(LidHinge Shape, HingeSide Side, V3 At, V3 Across, double Half, double[] Places)
{
    /// <summary>Room to open a latch that stands out from the bin.</summary>
    internal const double ToOpen = 1.5;

    public Func<double, double, double, V3> Place => LidHinge.Place(Side, At);
    public Func<double, double, double, V3> LatchPlace => LidHinge.Place(Side.Opposite(), Across);
    /// <summary>What keeps the lid closed. Null for nothing.</summary>
    public LidLatch? Latch { get; init; }
    public double[] LatchPlaces => Latch?.Places(2 * Half - 8) ?? Array.Empty<double>();

    /// <summary>The hinge of the lid. Null for none, or if something is in its way.</summary>
    /// <param name="bin">The inner bin of the container.</param>
    internal static InnerHinge? Of(CanisterFrame f, CanisterDesign c, OpenLayout bin)
    {
        var inner = c.Inner;
        if (inner is not { HasLid: true, IsLevel: true, Hinge: not HingeSide.None } || Conflicts.InnerHinge(f, c, inner.Hinge) is not null || Find(bin, inner, inner.Hinge) is not { } hinge) return null;
        return inner.Latch.Kind != LidLatchKind.None && Conflicts.InnerLatch(f, c, inner.Latch.Kind) is null ? hinge with { Latch = LatchOf(bin, inner, inner.Latch.Kind) } : hinge;
    }

    internal static LidLatch LatchOf(OpenLayout bin, InnerBin inner, LidLatchKind kind)
    {
        double wall = bin.Frame.Wall, lid = Math.Max(inner.LidThickness, LidHinge.LeastLid);
        var design = inner.Latch with { Kind = kind };
        return kind is LidLatchKind.SpringArm or LidLatchKind.Lever ? LidLatch.Outside(design, lid, wall, 0, wall, OpenLayout.Play) : LidLatch.Inset(design, lid, wall, wall, OpenLayout.Play);
    }

    /// <summary>The hinge at a side, no matter what is in its way. Null if there is no room.</summary>
    internal static InnerHinge? Find(OpenLayout bin, InnerBin inner, HingeSide side)
    {
        var f = bin.Frame;
        bool isAcross = side is HingeSide.Back or HingeSide.Front;
        double radius = Math.Max(f.Wall, f.CornerRadius), middle = radius - f.Wall / 2;
        // In a rounded corner, the strip ends in the middle of the wall.
        double corner = Math.Max(f.Wall / 2, radius - Math.Sqrt(Math.Max(0, radius * radius - middle * middle))) + .1, half = (isAcross ? f.Length : f.Size) / 2 - corner;
        var shape = LidHinge.Inset(Math.Max(inner.LidThickness, LidHinge.LeastLid), f.Wall, f.Wall);
        var places = LidHinge.Places(2 * half);
        if (places.Length == 0 || (isAcross ? f.Size : f.Length) + shape.LidEnd < 20) return null;
        double top = bin.Rim(0);
        V3 At(HingeSide s) => s switch { HingeSide.Back => new(0, f.Size / 2, top), HingeSide.Front => new(0, -f.Size / 2, top), HingeSide.Left => new(-f.Length / 2, 0, top), _ => new(f.Length / 2, 0, top) };
        return new(shape, side, At(side), At(side.Opposite()), half, places);
    }

    internal void AddTo(TriangleMesh mesh)
    {
        foreach (double u in Places) Shape.AddToWall(mesh, Place, u);
        Shape.AddStrip(mesh, Place, Places, -Half, Half);
        foreach (double u in LatchPlaces) Latch!.AddToWall(mesh, LatchPlace, u);
    }

    internal void AddToLid(TriangleMesh mesh)
    {
        foreach (double u in Places) Shape.AddToLid(mesh, Place, u);
        foreach (double u in LatchPlaces) Latch!.AddToLid(mesh, LatchPlace, u);
    }

    /// <summary>What the hinge leaves of an outline of the lid.</summary>
    /// <param name="play">Distance from the hinge, and from magnets.</param>
    internal Outline Cut(Outline outline, double play, bool hasMagnets)
    {
        const double far = 1000;
        V3 a = Place(Shape.LidEnd - play, 0, -far), b = hasMagnets && Latch is { Into: > 0 } latch ? LatchPlace(-latch.Into - play, 0, -far) : LatchPlace(far, 0, -far);
        var window = Side is HingeSide.Back or HingeSide.Front ? Rect2.Between((-far, Math.Min(a.Y, b.Y)), (far, Math.Max(a.Y, b.Y))) : Rect2.Between((Math.Min(a.X, b.X), -far), (Math.Max(a.X, b.X), far));
        var cut = Outlines.Clip(outline, window).FirstOrDefault() ?? outline;
        return Polygons.SignedArea(cut) < 0 ? Enumerable.Reverse(cut).ToList() : cut;
    }
}
