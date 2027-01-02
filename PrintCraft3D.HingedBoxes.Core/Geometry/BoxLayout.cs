using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Geometry;

/// <summary>A row of three knuckles, or a latch between two brackets.</summary>
/// <param name="Middle">Place from left to right.</param>
/// <param name="Width">Without the brackets of a latch.</param>
public readonly record struct Place(double Middle, double Width)
{
    /// <summary>The side from which the screw goes in, away from the middle of the box.</summary>
    public int Side => Middle < 0 ? -1 : 1;
}

/// <summary>
/// The measures that make the parts of a box fit each other. The middle of the box is at X = Y = 0 and its front at negative Y.
/// Hinges and latches are measured as if the hinges were at the back; <see cref="Turn"/> brings them to their side.
/// Base and lid are alike: heights in a half are measured from its outer face, on which it is printed, up to the seam.
/// </summary>
public sealed class BoxLayout
{
    /// <summary>Space between the rims of the base and the closed lid.</summary>
    public const double Gap = .2;
    public const double Bracket = 4, Play = .3;
    /// <summary>What a latch needs at its sides, together.</summary>
    public const double Beside = 2 * (Bracket + Play) + .4;
    public const double LeastFront = 24, LeastHinge = 18;
    public const double RimHeight = 5, Lip = 1.6, GrooveDepth = 2.4, RidgeHeight = 1, GasketHeight = 1.9;

    public BoxLayout(HingedBox box)
    {
        Box = box;
        Rim = RimOf(box);
        Groove = box.GasketWidth + .4;
        (BaseTop, LidTop) = (box.Floor + box.BaseHeight, box.TopThickness + box.LidHeight);
        KnuckleRadius = box.Screw / 2 + 2.2;
        BarrelRadius = box.Screw / 2 + 2;
        RimFront = Away / 2 + Rim;
        HingeY = RimFront + KnuckleRadius + .4;
        LatchY = RimFront + BarrelRadius + .6;
        CatchDrop = Math.Min(9, BaseTop - BarrelRadius - 1);
        PivotDrop = Math.Min(9, LidTop - BarrelRadius - 1);

        double straight = Along - 2 * box.CornerRadius;
        var places = box.Latches == 1 ? new Place[] { new(0, box.LatchWidth) } : Pair(Math.Min(straight / 2 - (box.LatchWidth + Beside) / 2, Math.Max(Along * .27, (box.LatchWidth + Beside) / 2 + 3)), box.LatchWidth);
        double hinge = box.Hinges == 1 ? Math.Clamp(straight * .6, LeastHinge, 45) : Math.Clamp(straight * .28, LeastHinge, 32);
        Hinges = box.Hinges == 1 ? new Place[] { new(0, hinge) } : Pair(straight / 2 - hinge / 2, hinge);
        // Before a wall, the lid can only open at its upper edge.
        IsRaised = box.HingeSide == HingeSide.Back && box.Hooks is { IsAgainstWall: true, Kind: not HookKind.PlateAbove };
        SetLatches();
        if (IsRaised && (RaiseObstacle ?? HookObstacle) is { } reason)
        {
            (IsRaised, unraised) = (false, reason);
            SetLatches();
        }
        void SetLatches()
        {
            LatchKind = LatchObstacle(box.LatchKind) is null ? box.LatchKind : LidLatchKind.None;
            Latches = LatchKind == LidLatchKind.None ? Array.Empty<Place>() : places;
            Latch = LatchKind is LidLatchKind.None or LidLatchKind.Lever ? null : LatchOf(LatchKind);
        }
        static Place[] Pair(double middle, double width) => new Place[] { new(-middle, width), new(middle, width) };
    }

    // ---- The side of the hinges

    bool IsTurned => Box.HingeSide is HingeSide.Left or HingeSide.Right;
    /// <summary>Length of the inside along the hinges, and from them to the latches.</summary>
    public double Along => IsTurned ? Box.Depth : Box.Width;
    public double Away => IsTurned ? Box.Width : Box.Depth;
    /// <summary>Brings a place from where it is with hinges at the back to where it belongs.</summary>
    public V3 Turn(V3 v) => Box.HingeSide switch { HingeSide.Left => new(-v.Y, v.X, v.Z), HingeSide.Front => new(-v.X, -v.Y, v.Z), HingeSide.Right => new(v.Y, -v.X, v.Z), _ => v };
    V3 TurnBack(V3 v) => Box.HingeSide switch { HingeSide.Left => new(v.Y, -v.X, v.Z), HingeSide.Front => new(-v.X, -v.Y, v.Z), HingeSide.Right => new(-v.Y, v.X, v.Z), _ => v };

    /// <summary>Distance from the middle to where anything ends at a side.</summary>
    public double Extent(HingeSide side) => side == Box.HingeSide ? HingeY + KnuckleRadius : side != Box.HingeSide.Opposite() ? Along / 2 + Rim + Box.Lid.Overhang
        : LatchKind == LidLatchKind.Lever ? LatchY + BarrelRadius : Math.Max(RimFront, Away / 2 + Box.Wall + (Latch?.Reach ?? 0));

    // ---- Hinges before a wall

    /// <summary>The hinges are at the upper edge of the lid, on arms of the base, so that the lid can open before a wall.</summary>
    public bool IsRaised { get; private set; }
    /// <summary>Why they are not, although there is a wall.</summary>
    readonly string? unraised;
    string? RaiseObstacle => Gap + LidTop > LidHinge.MostRaised * Away ? $"Before a wall, the lid turns at its upper edge, and it is too high for that. Its height can be up to {Math.Floor(LidHinge.MostRaised * Away - Gap - Box.TopThickness)} mm." : null;
    /// <summary>Where the outside of the arms begins to stand on its slope.</summary>
    public double ArmCorner => BaseTop - 1;
    /// <summary>How far down hinges need the wall.</summary>
    double HingeEnd => (IsRaised ? ArmCorner - KnuckleRadius : HingeZ - Math.Sqrt(2) * KnuckleRadius) - (HingeY - Away / 2 - Box.Wall);
    /// <summary>How far the lid is shown open, in degrees.</summary>
    public double OpenAngle => IsRaised ? 90 : HingedModelBuilder.OpenAngle;

    // ---- Hooks at the back of the base

    /// <summary>What is on the back of the base already, as places from left to right.</summary>
    IEnumerable<(double From, double To)> OnBack
    {
        get
        {
            if (IsRaised) return Array.Empty<(double, double)>();
            if (Box.HingeSide == HingeSide.Back) return Hinges.Select(h => (h.Middle - h.Width / 2 - 1, h.Middle + h.Width / 2 + 1));
            if (!IsTurned) return LatchKind == LidLatchKind.Lever ? Latches.Select(l => (l.Middle - (l.Width + Beside) / 2 - 1, l.Middle + (l.Width + Beside) / 2 + 1)) : Latch is { IsOutside: true } latch ? Latches.Select(l => (l.Middle - latch.Half - 1, l.Middle + latch.Half + 1)) : Array.Empty<(double, double)>();
            // Ribs at the sides beside the hinges
            double straight = Box.Width - 2 * Box.CornerRadius, half = Math.Min(Box.RibWidth, straight / Math.Max(1, Box.SideRibs) * .8) / 2 + .5;
            return Enumerable.Range(0, Box.SideRibs).Select(i => ((i + .5) / Box.SideRibs - .5) * straight).Select(m => (m - half, m + half));
        }
    }
    WallHook Hook => new(Box.Hooks, Box.Wall) { Room = new(Box.Width - 2 * Box.CornerRadius, Math.Max(Extent(HingeSide.Left), Extent(HingeSide.Right)), BaseTop - HookAt.Z, Rim - Box.Wall + Box.Lid.Overhang, HookAt.Z - WallStart - .5) { Clear = IsRaised ? HingeY + KnuckleRadius - Away / 2 - Box.Wall + BackRoom.ToLean : 0 } };
    /// <summary>Hooks begin below the rim that stands out.</summary>
    V3 HookAt => new(0, Box.Depth / 2 + Box.Wall, Math.Min(FlareStart(BaseTop) - .1, IsRaised ? HingeEnd - .5 : double.MaxValue));

    /// <summary>The middles of the hooks, in the widest free place or on both sides of what is in the middle.</summary>
    double[] HookPlaces
    {
        get
        {
            // Ribs end in a plate.
            if (Box.Hooks.IsPlate) return Hook.Places(Box.Width - 2 * Box.CornerRadius);
            var taken = OnBack.OrderBy(t => t.From).ToList();
            double straight = Box.Width - 2 * Box.CornerRadius, end = straight / 2;
            var free = new List<(double From, double To)>();
            double at = -end;
            foreach (var (from, to) in taken.Append((end, end)))
            {
                if (from - at >= 2 * Hook.Half) free.Add((at, Math.Min(from, end)));
                at = Math.Max(at, to);
            }
            if (free.Count == 0) return Array.Empty<double>();
            // Ribs leave equal places at both sides.
            var pair = free.Where(q => q.To <= .01 || q.From >= -.01).ToList();
            if (Box.Hooks.Count > 1 && pair.Count >= 2) return new[] { pair[0], pair[^1] }.Select(q => (q.From + q.To) / 2).ToArray();
            var widest = free.OrderByDescending(q => q.To - q.From).ThenBy(q => Math.Abs(q.From + q.To)).First();
            return Hook.Places(widest.To - widest.From).Select(u => u + (widest.From + widest.To) / 2).ToArray();
        }
    }

    public string? HookObstacle => Box.Hooks.Obstacle is { } own ? own : Box.Hooks.Kind == HookKind.PlateAbove ? "The lid is where the plate would be. Plates at both sides leave room for it."
        : !Box.Hooks.IsHook && unraised is not null ? unraised
        : !Box.Hooks.IsHook && Box.HingeSide == HingeSide.Front && (LatchKind == LidLatchKind.Lever || Latch is { IsOutside: true }) ? "The latches are at the back, where the wall is. Put the hinges at the left or right."
        : HookPlaces.Length == 0 ? $"There is no room for {Box.Hooks.Name} of this width between what is on the back. Put the hinges at another side, or make them narrower."
        : Box.HingeSide == HingeSide.Back && Box.Hooks.Kind == HookKind.Fixed ? "The hinges at the back stand out further than fixed hooks begin. Choose loose hooks."
        : HookAt.Z - Hook.Below < WallStart + .5 ? $"The base is too low for {Box.Hooks.Name}. It needs a base height of {Math.Ceiling(Box.BaseHeight + WallStart + .5 - HookAt.Z + Hook.Below)} mm." : null;

    /// <summary>The hooks of the box. Null for none, or if something is in their way.</summary>
    public (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? Hooks => Box.Hooks.Kind == HookKind.None || HookObstacle is not null ? null : (Hook, HookPlaces, LidHinge.Place(HingeSide.Back, HookAt));

    // ---- Latches without screws

    /// <summary>What keeps the lid closed, which is nothing if there is no room for what is wanted.</summary>
    public LidLatchKind LatchKind { get; private set; }
    /// <summary>The shape of latches that need no screws. Null for others.</summary>
    public LidLatch? Latch { get; private set; }
    LidLatch LatchOf(LidLatchKind kind) => LidLatch.Outside(new() { Kind = kind, Count = Box.Latches, Width = Box.LatchWidth, MagnetDiameter = Box.MagnetDiameter, MagnetThickness = Box.MagnetThickness }, RimHeight, Box.Wall, Rim - Box.Wall, Box.Wall, kind == LidLatchKind.Snap ? .4 : Play) with { IsBetweenHalves = true };
    /// <summary>The place of those latches. The underside of the lid is at the seam.</summary>
    public Func<double, double, double, V3> LatchPlace => LidHinge.Place(HingeSide.Front, new(0, -Away / 2 - Box.Wall, BaseTop + Gap));

    public string? LatchObstacle(LidLatchKind kind)
    {
        if (kind is LidLatchKind.None or LidLatchKind.Lever) return null;
        if (kind == LidLatchKind.Snap && IsRaised) return "Before a wall, the lid turns at its upper edge, and moves to the front as it opens. Ridges would jam.";
        var latch = LatchOf(kind);
        double low = latch.Below + Box.Bevel + .5 - Gap, high = latch.Above + Box.Bevel;
        return BaseTop < low ? $"The base is too low for it. It needs a base height of {Math.Ceiling(low - Box.Floor)} mm."
            : LidTop < high ? $"The lid is too low for it. It needs a lid height of {Math.Ceiling(high - Box.TopThickness)} mm." : null;
    }

    /// <summary>What is free at the front of the base, along with the width that hinges or latches take up there.</summary>
    public IEnumerable<(double From, double To)> OnFront => Box.HingeSide switch
    {
        HingeSide.Front => Hinges.Select(h => (-h.Middle - h.Width / 2, h.Width / 2 - h.Middle)),
        HingeSide.Back when LatchKind == LidLatchKind.Lever => Latches.Select(l => (l.Middle - (l.Width + Beside) / 2, l.Middle + (l.Width + Beside) / 2)),
        HingeSide.Back when Latch is { IsOutside: true } latch => Latches.Select(l => (l.Middle - latch.Half - .5, l.Middle + latch.Half + .5)),
        _ => Array.Empty<(double, double)>()
    };
    /// <summary>How much lower things in the base must be than the seam.</summary>
    public double Headroom => LatchKind == LidLatchKind.Snap ? 4 : .5;

    /// <summary>How far a base ring stands out from the wall.</summary>
    public const double RingWidth = 1.4;
    /// <summary>Height of the base ring. It ends below the brackets of hinges and latches. 0 for none, or if there is no room for it.</summary>
    public double RingHeight
    {
        get
        {
            if (!Box.HasBaseRing) return 0;
            // Brackets go down to the wall in a slope of 45°.
            double wall = Away / 2 + Box.Wall, lean = Math.Sqrt(2), latch = LatchKind == LidLatchKind.Lever ? BaseTop - CatchDrop - lean * BarrelRadius - (LatchY - wall) : Latch is { IsOutside: true } other ? BaseTop + Gap - other.Below : BaseTop;
            double most = Math.Min(FlareStart(BaseTop), Math.Min(HingeEnd, latch)) - .5;
            double height = Math.Min(Box.BaseRingHeight, most);
            return height < Math.Max(3, Box.Bevel + 1) ? 0 : height;
        }
    }
    /// <summary>Height from which on the outside of the wall is free.</summary>
    public double WallStart => Math.Max(Box.Bevel, RingHeight);
    /// <summary>How far anything stands out from the left and the right wall.</summary>
    public double SideOverhang => Rim + Box.Lid.Overhang - Box.Wall;

    public HingedBox Box { get; }
    /// <summary>How far the rim stands out from the inside.</summary>
    public double Rim { get; }
    /// <summary>Width of the groove for the gasket.</summary>
    public double Groove { get; }
    /// <summary>Outer height of the base and of the lid, up to the seam.</summary>
    public double BaseTop { get; }
    public double LidTop { get; }
    /// <summary>Height of the closed box.</summary>
    public double Top => BaseTop + Gap + LidTop;
    /// <summary>Distance of the rim from the middle, at the hinges and the latches.</summary>
    public double RimFront { get; }
    public double KnuckleRadius { get; }
    public double BarrelRadius { get; }
    public double HingeY { get; }
    public double HingeZ => IsRaised ? Top - KnuckleRadius : BaseTop + Gap / 2;
    /// <summary>Distance of the screws of a latch from the middle of the box.</summary>
    public double LatchY { get; }
    /// <summary>Distance of the screws of a latch from the seam, in the base and in the lid.</summary>
    public double CatchDrop { get; }
    public double PivotDrop { get; }
    /// <summary>Distance between the two screws of a closed latch.</summary>
    public double LatchLength => CatchDrop + Gap + PivotDrop;
    public IReadOnlyList<Place> Latches { get; private set; } = Array.Empty<Place>();
    public IReadOnlyList<Place> Hinges { get; }

    public double OuterWidth => Extent(HingeSide.Left) + Extent(HingeSide.Right);
    /// <summary>With latches and hinges.</summary>
    public double OuterDepth => Extent(HingeSide.Front) + Extent(HingeSide.Back);
    /// <summary>Where the rim begins to stand out from the wall.</summary>
    public double FlareStart(double top) => top - RimHeight - (Rim - Box.Wall);

    public static double RimOf(HingedBox b) => b.HasGasket ? Math.Max(b.Wall + 1.2, 2 * Lip + b.GasketWidth + .4) : b.Wall + 1.6;
    /// <summary>The least outer height of the base or the lid, with room for the rim and for the screws of the latches.</summary>
    public static double LeastHeight(HingedBox b) => Math.Max(RimHeight + RimOf(b) - b.Wall + b.Bevel + 1.5, b.Screw + 6);

    /// <summary>A rounded rectangle around the inside. All have equally many points.</summary>
    /// <param name="outwards">Distance from the inside of the wall.</param>
    public Outline Around(double outwards)
    {
        const int steps = 10;
        double radius = Math.Max(.3, Box.CornerRadius + outwards), x = Box.Width / 2 + outwards - radius, y = Box.Depth / 2 + outwards - radius;
        var result = new Outline();
        foreach (var (cx, cy, start) in new[] { (x, y, 0), (-x, y, 1), (-x, -y, 2), (x, -y, 3) })
            for (int k = 0; k <= steps; k++)
            {
                double a = (start + (double)k / steps) * Math.PI / 2;
                result.Add((cx + radius * Math.Cos(a), cy + radius * Math.Sin(a)));
            }
        return result;
    }

    /// <summary>Distance from the inside of the wall, positive within the box.</summary>
    public double Within(double x, double y)
    {
        double r = Box.CornerRadius, dx = Math.Abs(x) - (Box.Width / 2 - r), dy = Math.Abs(y) - (Box.Depth / 2 - r);
        return dx > 0 && dy > 0 ? r - Math.Sqrt(dx * dx + dy * dy) : r - Math.Max(dx, dy);
    }

    /// <summary>Turns a place on the closed lid to where it is on the open one.</summary>
    public V3 Opened(V3 v, double degrees) => Turn(Turned(TurnBack(v), HingeY, HingeZ, degrees));
    /// <summary>Swings a place on a closed latch away from the box.</summary>
    public V3 Swung(V3 v, double degrees) => Turn(Turned(TurnBack(v), -LatchY, BaseTop + Gap + PivotDrop, degrees));

    static V3 Turned(V3 v, double aroundY, double aroundZ, double degrees)
    {
        double a = degrees * Math.PI / 180, y = v.Y - aroundY, z = v.Z - aroundZ;
        return new(v.X, aroundY + y * Math.Cos(a) + z * Math.Sin(a), aroundZ - y * Math.Sin(a) + z * Math.Cos(a));
    }
}
