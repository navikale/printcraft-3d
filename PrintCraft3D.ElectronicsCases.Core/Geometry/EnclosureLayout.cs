using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Geometry;

/// <summary>An opening in a flat wall, as it is cut. Places are to the right as seen from outside, from the middle of the wall, and heights from the outside of the floor.</summary>
public readonly record struct Opening(double Left, double Right, double Low, double High, bool IsRound)
{
    public Rect2 Area => new(Left, Low, Right - Left, High - Low);
    public Outline Outline
    {
        get
        {
            double x = (Left + Right) / 2, y = (Low + High) / 2, half = (Right - Left) / 2, tall = (High - Low) / 2;
            return IsRound ? Shapes.Circle(x, y, half) : Shapes.Rounded(x, y, half, tall, Math.Min(1, Math.Min(half, tall) * .6));
        }
    }
}

/// <summary>The measures of a case. Its middle is at X = Y = 0, its front at negative Y, and the outside of its floor at Z = 0.</summary>
public sealed class EnclosureLayout
{
    /// <summary>How far the lid reaches down into the case, and the thickness of that ring.</summary>
    public const double Step = 3, StepWall = 1.6;
    /// <summary>Gap between a connector and the wall, in which the ridges of a snap-on lid are.</summary>
    const double Near = .6;
    /// <summary>What clips need beside the board.</summary>
    public const double ClipRoom = 2.9, ClipWidth = 8;
    /// <summary>Depth of the holes for the screws of the lid.</summary>
    public const double BossDepth = 12;
    const double Beside = .2;

    public static readonly PortSide[] Walls = { PortSide.Front, PortSide.Back, PortSide.Left, PortSide.Right };

    public EnclosureLayout(Enclosure e)
    {
        Case = e;
        var (left, right, front, back) = (Gap(PortSide.Left, e.ExtraLeft), Gap(PortSide.Right, e.ExtraRight), Gap(PortSide.Front, e.ExtraFront), Gap(PortSide.Back, e.ExtraBack));
        (InnerWidth, InnerDepth) = (left + e.BoardWidth + right, front + e.BoardDepth + back);
        (Width, Depth) = (InnerWidth + 2 * e.Wall, InnerDepth + 2 * e.Wall);
        Radius = Math.Clamp(e.CornerRadius, .5, Math.Min(Width, Depth) / 2 - 2);
        (BoardX, BoardY) = (left - InnerWidth / 2, front - InnerDepth / 2);
        BoardBottom = e.Floor + e.Standoff;
        BoardTop = BoardBottom + e.BoardThickness;
        Top = BoardTop + e.Above + Step + .5;
        Loop = new(Width, Depth, Radius);
        foreach (var side in Walls) openings[side] = Cut(side);
        LidOpenings = CutLid();

        HingeObstacle = ObstacleOfHinge();
        if (e.Hinge != HingeSide.None && HingeObstacle is null) (Hinge, HingePlaces) = (HingeShape, LidHinge.Places(2 * Half(e.Hinge)));
        if (e.IsLidScrewed) Bosses = new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) }.Where(s => Hinge is null || (e.Hinge switch { HingeSide.Back => s.Item2 < 0, HingeSide.Front => s.Item2 > 0, HingeSide.Left => s.Item1 > 0, _ => s.Item1 < 0 })).ToArray();
        else if (e.Latch.Kind != LidLatchKind.None) (LatchSides, LatchObstacle) = FindLatches();
        if (LatchSides.Count > 0) Latch = LatchShape;
        FanObstacle = e.Fan > 0 && Math.Min(InnerWidth, InnerDepth) < e.Fan + 2 * (StepWall + 1) ? $"The lid is too small for a fan of {e.Fan:0} mm." : null;
        (Hooks, MountObstacle) = FindMount();
    }

    public Enclosure Case { get; }
    public double InnerWidth { get; }
    public double InnerDepth { get; }
    /// <summary>Of the walls, without anything that stands out.</summary>
    public double Width { get; }
    public double Depth { get; }
    public double Radius { get; }
    /// <summary>The left front corner of the board.</summary>
    public double BoardX { get; }
    public double BoardY { get; }
    public double BoardBottom { get; }
    public double BoardTop { get; }
    /// <summary>The upper edge of the walls, on which the lid lies.</summary>
    public double Top { get; }
    public WallLoop Loop { get; }

    double Gap(PortSide side, double extra)
    {
        bool isClipped = Case.Hold == BoardHold.Clips && (side is PortSide.Front or PortSide.Back) == IsClippedAcross;
        return Case.Ports.Where(q => q.Side == side && q.Overhang > 0).Select(q => q.Overhang + Near).Append(isClipped ? ClipRoom : 0).Append(Case.Room).Max() + extra;
    }
    /// <summary>Clips are at the longer sides, which are the front and the back.</summary>
    public bool IsClippedAcross => Case.BoardWidth >= Case.BoardDepth;

    /// <summary>A rounded rectangle around the case. All have equally many points.</summary>
    /// <param name="inwards">Distance from the outside of the walls.</param>
    public Outline Around(double inwards) => Shapes.Rounded(0, 0, Width / 2 - inwards, Depth / 2 - inwards, Math.Max(.3, Radius - inwards));

    // ---- Walls

    /// <summary>Half the length of the flat part of a wall.</summary>
    public double Half(HingeSide side) => Loop.Half(side);
    public static HingeSide SideOf(PortSide side) => side switch { PortSide.Back => HingeSide.Back, PortSide.Left => HingeSide.Left, PortSide.Right => HingeSide.Right, _ => HingeSide.Front };
    static PortSide SideOf(HingeSide side) => side switch { HingeSide.Back => PortSide.Back, HingeSide.Left => PortSide.Left, HingeSide.Right => PortSide.Right, _ => PortSide.Front };
    /// <summary>The middle of the outside of a wall, at a height.</summary>
    public V3 Middle(HingeSide side, double z) => side switch { HingeSide.Back => new(0, Depth / 2, z), HingeSide.Front => new(0, -Depth / 2, z), HingeSide.Left => new(-Width / 2, 0, z), _ => new(Width / 2, 0, z) };
    /// <summary>Gets the distance out from a wall, a height, and the way to the left as seen from outside.</summary>
    public Func<double, double, double, V3> At(HingeSide side, double z) => LidHinge.Place(side, Middle(side, z));

    /// <summary>Where the middle of a port is on its wall, to the right as seen from outside.</summary>
    public double RightOf(Port q) => q.Side switch { PortSide.Front => BoardX + q.Along, PortSide.Right => BoardY + q.Along, PortSide.Back => -BoardX - q.Along, _ => -BoardY - q.Along };

    readonly Dictionary<PortSide, List<Opening>> openings = new();
    public IReadOnlyList<Opening> Openings(PortSide side) => openings[side];
    public IReadOnlyList<Opening> LidOpenings { get; }
    /// <summary>Ports that are not as large as they should be, or not there at all.</summary>
    public List<string> Smaller { get; } = new();
    public List<string> Missing { get; } = new();
    /// <summary>Openings that are so close that they are one.</summary>
    public int Joined { get; private set; }

    List<Opening> Cut(PortSide side)
    {
        double half = Half(SideOf(side)) - Beside;
        return Merged(Case.Ports.Where(q => q.Side == side).Select(q => Within(q, RightOf(q), BoardTop + q.Up, -half, half, Case.Floor, Top - Step - .2)));
    }
    List<Opening> CutLid()
    {
        double across = InnerWidth / 2 - StepWall - .8, along = InnerDepth / 2 - StepWall - .8;
        return Merged(Case.Ports.Where(q => q.Side == PortSide.Lid).Select(q => Within(q, BoardX + q.Along, BoardY + q.Up, -across, across, -along, along)));
    }

    Opening? Within(Port q, double x, double z, double left, double right, double low, double high)
    {
        double half = q.Width / 2, tall = q.IsRound ? half : q.Height / 2;
        var cut = new Opening(Math.Max(left, x - half), Math.Min(right, x + half), Math.Max(low, z - tall), Math.Min(high, z + tall), q.IsRound);
        if (cut.Right - cut.Left < 1 || cut.High - cut.Low < 1) { Missing.Add(q.Name); return null; }
        bool isCut = cut.Right - cut.Left < 2 * half - .05 || cut.High - cut.Low < 2 * tall - .05;
        if (isCut) Smaller.Add(q.Name);
        return cut with { IsRound = q.IsRound && !isCut };
    }

    /// <summary>Thin strips between openings would break, so what is that close becomes one.</summary>
    List<Opening> Merged(IEnumerable<Opening?> found)
    {
        var all = found.OfType<Opening>().ToList();
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < all.Count && !changed; i++)
                for (int k = i + 1; k < all.Count && !changed; k++)
                {
                    var (a, b) = (all[i], all[k]);
                    if (!a.Area.Inflate(.4).IntersectsWith(b.Area.Inflate(.4))) continue;
                    all[i] = new(Math.Min(a.Left, b.Left), Math.Max(a.Right, b.Right), Math.Min(a.Low, b.Low), Math.Max(a.High, b.High), false);
                    all.RemoveAt(k);
                    Joined++;
                    changed = true;
                }
        }
        return all;
    }

    /// <summary>An opening within a part of a wall, or null.</summary>
    /// <param name="u">The middle of the part, to the left as seen from outside.</param>
    bool IsFree(HingeSide side, double u, double half, double low, double high) => !openings[SideOf(side)].Any(o => o.Left < -u + half + .5 && o.Right > -u - half - .5 && o.Low < high + .5 && o.High > low - .5);

    // ---- The lid

    public LidHinge? Hinge { get; }
    public double[] HingePlaces { get; } = Array.Empty<double>();
    public string? HingeObstacle { get; }
    LidHinge HingeShape => LidHinge.Outside(Case.LidThickness, Case.Wall, 0);

    string? ObstacleOfHinge()
    {
        var side = Case.Hinge;
        if (side == HingeSide.None) return null;
        var (shape, places) = (HingeShape, LidHinge.Places(2 * Half(side)));
        return places.Length == 0 ? $"This side is too short. Its flat part needs {2 * LidHinge.Half:0} mm." : shape.Below > Top - .5 ? "The case is too low for it."
            : places.Any(u => !IsFree(side, u, LidHinge.Half, Top - shape.Below, Top)) ? "An opening is where the knuckles would be." : null;
    }

    /// <summary>Gap between the walls and the ring of the lid.</summary>
    public double StepPlay => Case.Latch.Kind == LidLatchKind.Snap && !Case.IsLidScrewed ? .4 : .3;
    LidLatch LatchShape => LidLatch.Outside(Case.Latch, Case.LidThickness, Case.Wall, 0, Case.Wall, StepPlay);
    public LidLatch? Latch { get; }
    /// <summary>The sides with latches. Without a hinge, there are some at two sides.</summary>
    public IReadOnlyList<(HingeSide Side, double[] Places)> LatchSides { get; } = Array.Empty<(HingeSide, double[])>();
    public string? LatchObstacle { get; }

    (IReadOnlyList<(HingeSide, double[])>, string?) FindLatches()
    {
        var shape = LatchShape;
        var none = Array.Empty<(HingeSide, double[])>();
        if (shape.Below > Top - .5) return (none, $"The case is too low for it. It needs {Math.Ceiling(shape.Below + .5 - Top)} mm more height.");
        var pairs = Hinge is not null ? new[] { new[] { Case.Hinge.Opposite() } } : new[] { new[] { HingeSide.Front, HingeSide.Back }, new[] { HingeSide.Left, HingeSide.Right } };
        string? reason = null;
        foreach (var sides in pairs)
        {
            var all = sides.Select(s => (s, shape.Places(2 * Half(s) - 1))).ToList();
            string? own = all.Any(q => q.Item2.Length == 0) ? "The sides are too short for latches of this width."
                : shape.IsOutside && all.Any(q => q.Item2.Any(u => !IsFree(q.s, u, shape.Half, Top - shape.Below, Top))) ? "An opening is where the latch would be." : null;
            if (own is null) return (all, null);
            reason ??= own;
        }
        return (none, reason);
    }

    // ---- Screws at the corners

    /// <summary>The corners with screws for the lid, as signs of X and Y.</summary>
    public IReadOnlyList<(int X, int Y)> Bosses { get; } = Array.Empty<(int, int)>();
    public double HoleFor(double bolt) => Case.HasInserts ? bolt * 1.35 : bolt * .85;
    public double BossRadius => HoleFor(Case.LidBolt) / 2 + 1.8;
    double BossOut => (Radius + Case.LidBolt / 2 + .5) * Math.Sqrt(.5);
    public (double X, double Y) BossAt((int X, int Y) corner) => (corner.X * (Width / 2 - Radius + BossOut), corner.Y * (Depth / 2 - Radius + BossOut));
    /// <summary>How far anything of the lid stands out from a wall.</summary>
    double Out(HingeSide side) => Math.Max(Bosses.Count > 0 ? BossOut + BossRadius - Radius : 0, Hinge is not null && Case.Hinge == side ? Hinge.Reach : LatchSides.Any(s => s.Side == side) ? LatchShape.Reach : 0);

    // ---- Openings in the lid

    public string? FanObstacle { get; }
    public bool HasFan => Case.Fan > 0 && FanObstacle is null;
    public bool HasLidOpenings => HasFan || LidOpenings.Count > 0;
    /// <summary>Distance between the screws of a fan.</summary>
    public static double FanPitch(double size) => size switch { 25 => 20, 30 => 24, 40 => 32, 50 => 40, 60 => 50, _ => 71.5 };
    public static double FanScrew(double size) => size < 40 ? 3 : size < 80 ? 3.4 : 4.3;

    // ---- The mounting at the back

    /// <summary>The holders at the back. Null for none, or if something is in their way.</summary>
    public (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? Hooks { get; }
    public string? MountObstacle { get; }
    /// <summary>Height of the top of a mounting at the back.</summary>
    double HookTop => Top - (Hinge is not null && Case.Hinge == HingeSide.Back ? Hinge.Below + .5 : Latch is { IsOutside: true } latch && LatchSides.Any(s => s.Side == HingeSide.Back) ? latch.Below + .5 : .25);

    /// <summary>The section of the clip for a DIN rail, which slides into a holder as loose hooks do. It goes down far enough that its leaf can be reached below the case.</summary>
    IReadOnlyList<Outline> RailClip()
    {
        const double plate = 4, bite = 1;
        double from = WallHook.LooseFrom, low = -HookTop - DinClip.TabUp - .6;
        Outline Moved(Outline o) => o.ConvertAll(q => (q.X + from + plate, q.Y + low));
        return DinClip.Sections(plate, bite).Select(Moved).Append(Outlines.Rectangle(new(from, low, plate, Math.Max(-low, DinClip.High)))).ToList();
    }

    ((WallHook, double[], Func<double, double, double, V3>)?, string?) FindMount()
    {
        var e = Case;
        if (e.Fixing == Fixing.Ears) return (null, EarPlaces.Length == 0 ? "The case is not deep enough for ears with screws." : null);
        if (e.Fixing == Fixing.FloorKeyholes) return (null, e.Standoff < 4 ? "The heads of the screws need posts of 4 mm or more below the board." : Keyholes.Length == 0 ? "The posts for the board leave no room for keyholes in the floor." : null);
        bool isRail = e.Fixing == Fixing.DinRail;
        var design = isRail ? new HookDesign { Kind = HookKind.Loose, Count = 1, Width = 20 } : e.Hooks;
        if (design.Kind == HookKind.None) return (null, null);
        if (design.Obstacle is { } own) return (null, own);
        bool isBehind = Hinge is not null && e.Hinge == HingeSide.Back;
        if (isBehind && design.Kind == HookKind.PlateAbove) return (null, "The lid is where the plate would be. Plates at both sides leave room for it.");
        if (isBehind && design.Kind == HookKind.Fixed) return (null, "The hinges at the back stand out further than fixed hooks begin. Choose loose hooks.");
        double out_ = Out(HingeSide.Back), length = 2 * Half(HingeSide.Back);
        var shape = new WallHook(design, e.Wall)
        {
            Sections = isRail ? RailClip() : null,
            Room = new(length, Width / 2 + Math.Max(Out(HingeSide.Left), Out(HingeSide.Right)), Top + e.LidThickness - HookTop, Math.Max(out_, .1), HookTop - .5) { Clear = isBehind && design.IsAgainstWall ? HingeShape.Reach + BackRoom.ToLean : 0 }
        };
        string name = isRail ? "the clip" : design.Name;
        if (shape.Below > HookTop - .5) return (null, $"The case is too low for {name}. It needs {Math.Ceiling(shape.Below + .5 - HookTop)} mm more height.");
        bool Fits(double u) => shape.Blocks(u).All(b => IsFree(HingeSide.Back, b.U, b.Half, HookTop + b.From, HookTop + b.To));
        var wanted = shape.Places(length);
        if (wanted.Length == 0) return (null, $"The back is too short for {name}.");
        var places = wanted.Where(Fits).ToArray();
        // If one is enough, it goes beside an opening.
        if (places.Length == 0 && !design.IsPlate)
            places = Enumerable.Range(1, 400).SelectMany(k => new[] { k * .5, -k * .5 }).Where(u => Math.Abs(u) <= length / 2 - shape.Half && Fits(u)).Take(1).ToArray();
        if (places.Length == 0) return (null, $"The openings at the back leave no room for {name}.");
        return ((shape, places, At(HingeSide.Back, HookTop)), null);
    }

    /// <summary>Ears at the left and the right of the floor, with one or two screws each.</summary>
    public double[] EarPlaces
    {
        get
        {
            double half = Depth / 2 - Radius - EarHalf;
            return half < 0 ? Array.Empty<double>() : half < 1.5 * EarHalf ? new[] { 0.0 } : new[] { -half, half };
        }
    }
    public double EarHalf => WallHook.HeadOf(Case.Screw) / 2 + 2.5;
    public double EarThickness => Math.Max(Case.Floor, WallHook.SinkOf(Case.Screw) + 1.2);

    /// <summary>The middles of the heads of two keyholes in the floor.</summary>
    public (double X, double Y)[] Keyholes
    {
        get
        {
            double head = KeyholeShape.Head(Case.Screw), up = KeyholeShape.Up(Case.Screw), side = InnerWidth / 2 - head - 2, low = -InnerDepth / 2 + head + 2, high = InnerDepth / 2 - head - up - 2;
            if (side < head + 2 || high < low) return Array.Empty<(double, double)>();
            var posts = PostPlaces.ToList();
            double clear = PostRadius + head + .5;
            bool Fits(double x, double y) => posts.All(q => Outlines.DistanceToSegment(q, (x, y), (x, y + up)) > clear);
            // As far apart and as high as the posts allow
            var all = from x in Enumerable.Range(0, 200).Select(k => side - k).TakeWhile(x => x > head + 2) from y in Enumerable.Range(0, 200).Select(k => high - k * 2).TakeWhile(y => y >= low) where Fits(x, y) && Fits(-x, y) select (x, y);
            return all.Take(1).SelectMany(q => new[] { (-q.x, q.y), (q.x, q.y) }).ToArray();
        }
    }

    // ---- What holds the board

    /// <summary>Radius of the posts, wide enough to carry the edge of the hole in the board.</summary>
    public double PostRadius => Case.Hold == BoardHold.Screws ? HoleFor(Case.Bolt) / 2 + 1.6 : Case.Hold == BoardHold.Pins ? Case.HoleDiameter / 2 + 1.2 : 2.5;
    /// <summary>The middles of the posts below the board.</summary>
    public IEnumerable<(double X, double Y)> PostPlaces
    {
        get
        {
            var e = Case;
            if (e.Hold != BoardHold.Clips) return e.Holes.Select(h => (BoardX + h.X, BoardY + h.Y));
            // Away from the edges, where pins are
            double x = Math.Max(3, IsClippedAcross ? e.BoardWidth * .2 : Math.Min(6, e.BoardWidth / 2 - 2.5)), y = Math.Max(3, IsClippedAcross ? Math.Min(6, e.BoardDepth / 2 - 2.5) : e.BoardDepth * .2);
            return new[] { (x, y), (e.BoardWidth - x, y), (e.BoardWidth - x, e.BoardDepth - y), (x, e.BoardDepth - y) }.Select(q => (BoardX + q.Item1, BoardY + q.Item2));
        }
    }

    /// <summary>What is on the walls, as (way around, height), where patterns and vents leave room.</summary>
    public IEnumerable<Rect2> Taken
    {
        get
        {
            Rect2 On(HingeSide side, double u, double half, double low, double high) => new(Loop.Middle(side) - u - half, low, 2 * half, high - low);
            foreach (var side in Walls) foreach (var o in openings[side]) yield return new Rect2(Loop.Middle(SideOf(side)) + o.Left, o.Low, o.Right - o.Left, o.High - o.Low).Inflate(.6);
            if (Hinge is { } hinge) foreach (double u in HingePlaces) yield return On(Case.Hinge, u, LidHinge.Half, Top - hinge.Below, Top);
            if (Latch is { IsOutside: true } latch) foreach (var (side, places) in LatchSides) foreach (double u in places) yield return On(side, u, latch.Half, Top - latch.Below, Top);
            if (Hooks is { } hooks) foreach (var b in hooks.Places.SelectMany(hooks.Shape.Blocks)) yield return On(HingeSide.Back, b.U, b.Half, HookTop + b.From, HookTop + b.To);
            if (Bosses.Count > 0) foreach (var corner in Loop.Corners) yield return corner.Inflate(1);
            if (Case.Fixing == Fixing.Ears) foreach (var side in new[] { HingeSide.Left, HingeSide.Right }) yield return On(side, 0, Depth / 2 - Radius, -1, EarThickness);
        }
    }
}
