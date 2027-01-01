using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>The hinge between a bin and its lid. It stays within the outline of the bin, because the next one is close.</summary>
/// <param name="At">The middle of the outside of the wall, at the rim.</param>
/// <param name="Half">Half the length of the strip that fills the bin up to the lid.</param>
public sealed record BinHinge(LidHinge Shape, HingeSide Side, V3 At, double Half, double[] Places)
{
    public Func<double, double, double, V3> Place => LidHinge.Place(Side, At);

    /// <summary>The area from the hinge to beyond the wall, seen from above.</summary>
    /// <param name="more">How much further it reaches into the bin.</param>
    public Rect2 Area(double from, double to, double more = 0)
    {
        V3 a = Place(Shape.LidEnd - more, 0, from), b = Place(20, 0, to);
        return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }
    public Rect2 Whole(double more = 0) => Area(-Half - 20, Half + 20, more);

    /// <summary>The middle of the outside of the wall opposite the hinge.</summary>
    public required V3 Across { get; init; }
    /// <summary>How far that wall reaches into the bin with its lip.</summary>
    public required double AcrossInside { get; init; }
    public required double Wall { get; init; }
    public Func<double, double, double, V3> LatchPlace => LidHinge.Place(Side.Opposite(), Across);

    /// <summary>A latch opposite the hinge, no matter what is in its way.</summary>
    internal (LidLatch Shape, double[] Places) FindLatch(BinLid lid, LidLatchKind kind)
    {
        // Arms and levers are too large for the inside of a bin.
        var latch = kind is LidLatchKind.SpringArm or LidLatchKind.Lever ? LidLatch.Outside(lid.Latch with { Kind = kind }, lid.Thickness, Wall, 0, AcrossInside, BinLids.Play)
            : LidLatch.Inset(lid.Latch with { Kind = kind }, lid.Thickness, Wall, AcrossInside, BinLids.Play);
        return (latch, latch.Places(2 * Half - 8));
    }

    /// <summary>The latch that is set for the lid. Null for none, or if something is in its way.</summary>
    public static (LidLatch Shape, double[] Places, BinHinge Hinge)? LatchOf(Bin b, OrganizerProject p)
    {
        if (b.Lid is not { Latch.Kind: not LidLatchKind.None } lid || Of(b, p) is not { } hinge || Conflicts.Latch(b, p, lid.Latch.Kind) is not null) return null;
        var (shape, places) = hinge.FindLatch(lid, lid.Latch.Kind);
        return (shape, places, hinge);
    }

    /// <summary>Room to open a latch that stands out from the bin.</summary>
    internal const double ToOpen = 1.5;
    /// <summary>What a latch takes up beside the bin, seen from above.</summary>
    internal Rect2 Outside(LidLatch latch, double u)
    {
        V3 a = LatchPlace(.05, 0, u - latch.Half), b = LatchPlace(latch.Reach + ToOpen, 0, u + latch.Half);
        return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    /// <summary>What is too close for a latch that stands out from the bin. Null if nothing is.</summary>
    internal string? Beside(Bin b, OrganizerProject p, LidLatch latch, double[] places)
    {
        var areas = places.Select(u => Outside(latch, u)).ToList();
        string needed = $"It stands out from the bin and needs {Math.Ceiling(10 * (latch.Reach + ToOpen)) / 10:0.#} mm beside it.";
        if (areas.Any(a => !Outlines.IsInside(Outlines.Rectangle(a), DrawerArea.Of(p).Outline, .01))) return $"The wall of the drawer is too close. {needed}";
        if (p.BlockedAreas.Any(q => areas.Any(a => Meets(a, q.Outline)))) return $"A blocked area is too close. {needed}";
        foreach (var other in p.Bins.Where(o => o != b))
        {
            if (areas.Any(a => Meets(a, BinOutlines.Rings(other, p).OuterTop))) return $"{other.Name} is too close. {needed}";
            // Two latches that face each other need the room of both. What the other one wants counts, whether it has room or not.
            if (other.Lid is { Hinge: not HingeSide.None, Latch.Kind: LidLatchKind.SpringArm or LidLatchKind.Lever } lid && Find(other, p, lid.Hinge) is { } facing)
            {
                var (shape, taken) = facing.FindLatch(lid, lid.Latch.Kind);
                if (taken.Any(u => areas.Any(a => Meets(a, Outlines.Rectangle(facing.Outside(shape, u)))))) return $"The latch of {other.Name} is too close.";
            }
        }
        return null;
    }
    static bool Meets(Rect2 area, Outline other) => other.Count >= 3 && Outlines.Clip(other, area).Any(o => Polygons.Area(o) > 1e-3);

    /// <summary>The area of a latch, seen from above.</summary>
    internal Rect2 LatchArea(LidLatch latch, double u, double more = 0)
    {
        V3 a = LatchPlace(-Math.Max(latch.Into, AcrossInside + 2) - more, 0, u - latch.Half - more), b = LatchPlace(20, 0, u + latch.Half + more);
        return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }

    /// <summary>The hinge that is set for the lid of a bin. Null for none, or if something is in its way.</summary>
    public static BinHinge? Of(Bin b, OrganizerProject p) => b.Lid is { Hinge: not HingeSide.None } lid && Conflicts.Hinge(b, p, lid.Hinge) is null ? Find(b, p, lid.Hinge) : null;

    /// <summary>The hinge at a side of a rectangular bin, no matter what is in its way. Null if there is no room.</summary>
    internal static BinHinge? Find(Bin b, OrganizerProject p, HingeSide side)
    {
        var rings = BinOutlines.Rings(b, p);
        if (b.HasOutline || rings.InnerTop.Count < 3 || rings.OuterTop.Count < 3) return null;
        Rect2 outer = Polygons.Bounds(rings.Outer), top = Polygons.Bounds(rings.OuterTop), inner = Polygons.Bounds(rings.InnerTop);
        double Edge(Rect2 r) => side switch { HingeSide.Back => r.Bottom, HingeSide.Front => -r.Y, HingeSide.Left => -r.X, _ => r.Right };
        bool isAcross = side is HingeSide.Back or HingeSide.Front;
        double wall = b.WallThickness(p), lip = Edge(top) - Edge(outer), radius = Math.Max(wall, BinOutlines.CornerRadius(b, p));
        // In a rounded corner, the strip ends in the middle of the wall.
        double corner = Math.Max(wall / 2, radius - Math.Sqrt(Math.Max(0, radius * radius - (radius - wall / 2) * (radius - wall / 2)))) + .1, half = (isAcross ? outer.Width : outer.Height) / 2 - corner;
        var shape = LidHinge.Inset(b.Lid?.Thickness ?? 2, 2 * lip + wall, Edge(top) - Edge(inner));
        // A lip can be at one end only.
        double middle = isAcross ? outer.X + outer.Width / 2 : outer.Y + outer.Height / 2;
        // Axles end before the rounded corners of the wall and its lip.
        double far = Edge(top) + shape.AxleEdge;
        var line = Outlines.Clip(rings.InnerTop, side switch { HingeSide.Back => new(inner.X, far - .05, inner.Width, .05), HingeSide.Front => new(inner.X, -far, inner.Width, .05), HingeSide.Left => new(-far, inner.Y, .05, inner.Height), _ => new(far - .05, inner.Y, .05, inner.Height) })
            .Select(Polygons.Bounds).Select(q => 2 * (isAcross ? Math.Min(middle - q.X, q.Right - middle) : Math.Min(middle - q.Y, q.Bottom - middle))).DefaultIfEmpty(0).Max();
        var places = LidHinge.Places(Math.Min(2 * half, line + .8));
        if (places.Length == 0 || (isAcross ? outer.Height : outer.Width) + shape.LidEnd < 20) return null;
        V3 At(HingeSide s) => s switch { HingeSide.Back => new(middle, top.Bottom, b.Height), HingeSide.Front => new(middle, top.Y, b.Height), HingeSide.Left => new(top.X, middle, b.Height), _ => new(top.Right, middle, b.Height) };
        double EdgeOf(Rect2 r, HingeSide s) => s switch { HingeSide.Back => r.Bottom, HingeSide.Front => -r.Y, HingeSide.Left => -r.X, _ => r.Right };
        var across = side.Opposite();
        return new(shape, side, At(side), half, places) { Across = At(across), AcrossInside = EdgeOf(top, across) - EdgeOf(inner, across), Wall = 2 * (EdgeOf(top, across) - EdgeOf(outer, across)) + wall };
    }
}
