using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Geometry;

/// <summary>How a part lies on the printer: on its back, on its left side, as it is used, or with its upper end down.</summary>
public enum Way { OnBack, OnSide, Standing, UpsideDown }

/// <summary>
/// Where everything of a bracket is. Its plate is in front of the wall, from y = 0 to the front at y = -<see cref="Plate"/>, and stands on z = 0 with its middle at x = 0.
/// All of it can be printed in one way that needs no supports. If the holder and the mounting have none in common, the bracket falls back to screws.
/// </summary>
public sealed class BracketLayout
{
    /// <summary>What sinks into the plate, so that solids hang together.</summary>
    public const double Bite = 1;
    const double Beside = 2.5;

    public Bracket Bracket { get; }
    /// <summary>What it is really mounted with.</summary>
    public Fixing Fixing { get; }
    public HookDesign Hooks { get; }
    /// <summary>Why the chosen mounting is not there, or null.</summary>
    public string? Obstacle { get; }
    public Way Way { get; }

    public BracketLayout(Bracket b)
    {
        Bracket = b = Settled(b);
        (Fixing, Hooks) = (b.HasPlate ? b.Fixing : Fixing.Screws, b.Hooks);
        var ways = HolderWays(b);
        Obstacle = Missing(b);
        if (Obstacle is not null) (Fixing, Hooks) = (Fixing.Screws, new());
        var mounting = MountingWays(Fixing, Hooks);
        Way = ways.First(mounting.Contains);
        ScrewsAt = ScrewObstacle(b, Way, b.ScrewsAt) is not null || b.ScrewsAt == ScrewPlace.Auto ? Way is Way.OnSide or Way.OnBack ? ScrewPlace.AboveAndBelow : ScrewPlace.Sides : b.ScrewsAt;
        if (Fixing == Fixing.SlotRail) ScrewsAt = b.IsProfileLevel ? ScrewPlace.Sides : Way is Way.OnSide or Way.OnBack ? ScrewPlace.AboveAndBelow : ScrewPlace.Above;
        if (Fixing == Fixing.Ties && ScrewsAt == ScrewPlace.Sides) ScrewsAt = ScrewPlace.Above;
        if (HasLeg) ScrewsAt = ScrewPlace.Above;
        Measure();
    }

    /// <summary>What is in the way of ribs, or null.</summary>
    public static string? RibObstacle(Bracket b, RibKind rib) => rib is RibKind.None or RibKind.OneSide || b.Kind != HolderKind.Angle ? null
        : b.Angle != 90 ? "Legs that are not at 90° are printed lying, where only a rib on the printer needs no supports."
        : rib != RibKind.Middle ? null
        : b.Leg != LegUse.Screws ? "What the second leg is for is in the middle."
        : b.Fixing is Fixing.Ties || b.Fixing == Fixing.SlotRail && !b.IsProfileLevel ? "The mounting is in the middle." : null;

    /// <summary>With ribs that can be there.</summary>
    static Bracket Settled(Bracket b) => RibObstacle(b, b.Rib) is null ? b : b with { Rib = b.Angle != 90 ? RibKind.OneSide : RibKind.BothSides };

    // ---- Ways to print it

    /// <summary>The ways in which a holder prints without supports, the best first.</summary>
    public static Way[] HolderWays(Bracket b)
    {
        var up = b.IsLegOnTop ? Way.UpsideDown : Way.Standing;
        bool isFlat = b.Rib is RibKind.None or RibKind.OneSide;
        return b.Kind switch
        {
            HolderKind.Angle => b.Angle != 90 ? new[] { Way.OnSide } : !isFlat ? new[] { up } : b.Rib == RibKind.None && b.Leg == LegUse.Screws ? new[] { Way.OnSide, up } : new[] { up, Way.OnSide },
            HolderKind.Offset => new[] { Way.OnSide },
            HolderKind.Channel => !b.IsUpright ? new[] { Way.OnSide } : b.HasFloor ? new[] { Way.Standing } : new[] { Way.Standing, Way.UpsideDown },
            HolderKind.Ring => !b.IsUpright ? new[] { Way.OnSide } : b.HasFloor ? new[] { Way.Standing } : new[] { Way.Standing, Way.UpsideDown },
            HolderKind.Clip or HolderKind.Clamp => b.IsUpright ? new[] { Way.Standing, Way.UpsideDown } : new[] { Way.OnSide },
            HolderKind.Hook => new[] { Way.OnSide, Way.Standing },
            HolderKind.Cradle or HolderKind.Corner or HolderKind.Saddle => new[] { Way.Standing },
            HolderKind.Socket => b.IsOpen ? new[] { Way.OnBack, Way.Standing } : b.Diameter <= 12 ? new[] { Way.OnBack, Way.Standing, Way.OnSide, Way.UpsideDown } : new[] { Way.OnBack },
            HolderKind.ShelfPin => new[] { Way.UpsideDown },
            HolderKind.Flat => new[] { Way.OnBack },
            HolderKind.CleatStrip => new[] { Way.OnSide },
            _ => new[] { Way.OnBack, Way.OnSide, Way.Standing, Way.UpsideDown }
        };
    }

    static Way[] MountingWays(Fixing fixing, HookDesign hooks) => fixing switch
    {
        Fixing.DinRail or Fixing.EdgeClamp => new[] { Way.OnSide },
        Fixing.SlotRail => new[] { Way.OnSide, Way.Standing, Way.UpsideDown },
        Fixing.Wall => hooks.Kind switch
        {
            HookKind.None => new[] { Way.OnBack, Way.OnSide, Way.Standing, Way.UpsideDown },
            // Over the whole width, a fixed hook has the same section as the rest.
            HookKind.Fixed => new[] { Way.OnSide, Way.Standing },
            // Pegs and cleats are in one piece with a plate that lies on its side.
            HookKind.Pegboard when hooks.Pegs != PegStyle.Bolts => new[] { Way.Standing, Way.OnSide },
            HookKind.Cleat => new[] { Way.Standing, Way.OnSide },
            _ => new[] { Way.Standing }
        },
        _ => new[] { Way.OnBack, Way.OnSide, Way.Standing, Way.UpsideDown }
    };

    static string NameOf(Way way) => way switch { Way.OnBack => "on its back", Way.OnSide => "lying on its side", Way.Standing => "standing", _ => "with its upper end down" };

    /// <summary>What is in the way of the chosen mounting, or null.</summary>
    public static string? Missing(Bracket b)
    {
        b = Settled(b);
        if (!b.HasPlate) return b.Fixing == Fixing.Screws ? null : b.Kind == HolderKind.ShelfPin ? "A shelf pin is held by the hole it is pushed into." : "It has screw holes of its own, and no plate that could be mounted in another way.";
        if (b.Fixing == Fixing.Wall && b.Hooks.Obstacle is { } own) return own;
        var (ways, mounting) = (HolderWays(b), MountingWays(b.Fixing, b.Hooks));
        if (!ways.Any(mounting.Contains))
        {
            bool lies = mounting[0] == Way.OnSide;
            string hint = b.Kind switch
            {
                HolderKind.Angle when b.Angle != 90 => "Legs that are not at 90° are printed lying.",
                HolderKind.Angle when lies => "Choose no rib, or one at a side.",
                HolderKind.Angle => "Put the second leg at the lower end.",
                HolderKind.Channel when lies => "Lay the board level.",
                HolderKind.Channel => "Let the board stand upright.",
                HolderKind.Ring or HolderKind.Clip or HolderKind.Clamp => lies ? "Choose the level direction." : "Choose the upright direction.",
                HolderKind.Socket => "Choose a socket that is open at the top.",
                HolderKind.Offset => "Screws, a DIN rail and an edge clamp go with it.",
                _ => "Screws go with it."
            };
            return $"This mounting is printed {NameOf(mounting[0])}, and the holder would hang in the air then. {hint}";
        }
        if (b.Fixing == Fixing.Wall && b.Hooks.Kind != HookKind.None && ways.First(mounting.Contains) == Way.Standing)
        {
            double width = WidthOf(b);
            if (Mount(b.Hooks, b, width, 1000).Places(width).Length == 0) return $"The plate is too narrow for {b.Hooks.Name} of this size.";
        }
        return null;
    }

    /// <summary>What is in the way of screws at a place, or null.</summary>
    public static string? ScrewObstacle(Bracket b, Way way, ScrewPlace place) => place switch
    {
        ScrewPlace.Auto => null,
        _ when b.Kind is HolderKind.Angle or HolderKind.Offset => place == ScrewPlace.Above ? null : "The second leg takes the whole width at one end. The screws are in the rest of the plate.",
        ScrewPlace.AboveAndBelow when way is Way.Standing or Way.UpsideDown && b.Kind is not (HolderKind.TieBase or HolderKind.Board or HolderKind.MagnetBar or HolderKind.Socket) => "It is printed standing, so the holder begins at the end of the plate. Screws go to one end or to the sides.",
        ScrewPlace.Sides when way == Way.OnSide && b.Kind is not (HolderKind.Board or HolderKind.MagnetBar or HolderKind.Socket) => "It is printed lying on its side, so the holder is as wide as the plate. Screws go above and below it.",
        _ => null
    };

    // ---- The plate

    public bool HasLeg => Bracket.Kind is HolderKind.Angle or HolderKind.Offset;
    public double Width { get; private set; }
    public double Height { get; private set; }
    /// <summary>Thickness of the plate.</summary>
    public double Plate { get; private set; }
    /// <summary>What the holder takes up on the plate.</summary>
    public Rect2 Foot { get; private set; }
    /// <summary>Middles of the holes in the plate, for screws or pairs of cable ties.</summary>
    public IReadOnlyList<(double X, double Z)> Holes { get; private set; } = Array.Empty<(double, double)>();
    public ScrewPlace ScrewsAt { get; }
    /// <summary>The leg is in the way of a rib at its ends.</summary>
    public double RibWidth => Math.Max(3, Bracket.Thickness * .8);
    /// <summary>The whole second leg is this thick.</summary>
    public double LegThickness => Math.Max(Sunk(Bracket, Bracket.Thickness), Bracket.Kind != HolderKind.Angle ? 0 : Bracket.Leg switch { LegUse.Bearing => Parts.Of(Bracket.Bearing).Width + 1.2, LegUse.Magnet => Bracket.MagnetThickness + 1.4, _ => 0 });

    public static double HeadOf(Bracket b) => WallHook.HeadOf(b.Screw);
    static double Sunk(Bracket b, double thick) => b.Head == ScrewHead.Countersunk ? Math.Max(thick, WallHook.SinkOf(b.Screw) + .8) : thick;
    public double Sink => Bracket.Head == ScrewHead.Countersunk ? WallHook.SinkOf(Bracket.Screw) : 0;

    /// <summary>Width and height of what the holder needs on the plate.</summary>
    public static (double Width, double Height) FootOf(Bracket b, Way way)
    {
        double row = b.Kind switch
        {
            HolderKind.Clip => b.Count * (b.Diameter + 2 * b.Wall + ClipGap) - ClipGap, HolderKind.Ring => b.Count * (b.Diameter + 2 * b.Play + b.Wall) + b.Wall, HolderKind.Channel => b.Gap + 2 * b.Play + 2 * b.Wall,
            HolderKind.Clamp => 2 * ClampHalf(b), _ => 0
        };
        double ribs = Math.Max(3, b.Thickness * .8) * (b.Rib switch { RibKind.BothSides => 2, RibKind.None => 0, _ => 1 });
        switch (b.Kind)
        {
            case HolderKind.Angle:
                double leg = b.Leg switch { LegUse.Motor => Parts.Of(b.Motor).Face, LegUse.Bearing => Parts.Of(b.Bearing).Outside + 6, LegUse.RoundOpening => b.Diameter + 8, LegUse.Opening => b.OpeningWidth + 8, LegUse.Magnet => b.MagnetDiameter + 5, _ => HeadOf(b) + 4 };
                return (b.Rib == RibKind.Middle ? ribs + 2 * (HeadOf(b) + 2 * Beside + .5) : leg + ribs, 0);
            case HolderKind.Offset: return (HeadOf(b) + 4, 0);
            case HolderKind.Hook: return (6, HookShape.HeightOf(b, way == Way.Standing));
            case HolderKind.Cradle: return (b.Gap + 2 * b.Play + 2 * b.Wall, b.Length + (b.HasFloor ? b.Wall : 0));
            case HolderKind.Socket: return Dropped(b.Diameter + 2 * b.Play + 2 * b.Wall, b.Diameter + 2 * b.Play + 2 * b.Wall);
            case HolderKind.TieBase: return (b.TieWidth + 4, b.Count * TieBridge(b) + (b.Count - 1) * 4);
            case HolderKind.Board: return Dropped(b.BoardWidth + 2 * PostOf(b), b.BoardHeight + 2 * PostOf(b));
            case HolderKind.MagnetBar: return (b.Count * (b.MagnetDiameter + 3) + 3 + 2 * MagnetBlock(b), b.MagnetDiameter + 5 + 2 * MagnetBlock(b));
            case HolderKind.Clip or HolderKind.Ring or HolderKind.Channel or HolderKind.Clamp: return b.IsUpright ? (row, Long(b)) : (6, row);
            default: return (0, 0);
        }
        // The slopes below what stands out need the plate behind them.
        (double, double) Dropped(double wide, double high) => (wide + (way == Way.OnSide ? 2 * DropOf(b) : 0), high + (way is Way.Standing or Way.UpsideDown ? DropOf(b) : 0));
    }

    static double DropOf(Bracket b) => b.Kind switch { HolderKind.Socket => b.Reach, HolderKind.Board => b.Standoff, _ => 0 };
    /// <summary>Height of the middle of what the holder holds, without the slope below it.</summary>
    public double CenterZ => Foot.Y + Foot.Height / 2 + (Way switch { Way.Standing => .5, Way.UpsideDown => -.5, _ => 0 }) * DropOf(Bracket);

    public const double ClipGap = 2;
    /// <summary>Half a clamp from ear to ear.</summary>
    public static double ClampHalf(Bracket b) => b.Diameter / 2 + b.Wall + EarOf(b);
    public static double EarOf(Bracket b) => b.Bolt * 2 + 3;
    /// <summary>Length along a pipe or a board.</summary>
    public static double Long(Bracket b) => Math.Max(b.Length, b.Kind == HolderKind.Clamp ? EarOf(b) + 1 : 5);
    public static double TieBridge(Bracket b) => b.TieWidth + 1 + 2 * (TieRise + 2);
    public const double TieRise = 4.4;
    public static double PostOf(Bracket b) => HoleOf(b) / 2 + 1.8;
    public static double MagnetBlock(Bracket b) => b.MagnetThickness + .5;
    /// <summary>Hole for a screw that cuts its own thread, or for a threaded insert.</summary>
    public static double HoleOf(Bracket b) => b.HasInserts ? b.Bolt * 1.35 : b.Bolt * .85;

    /// <summary>The width before screws at the sides.</summary>
    static double WidthOf(Bracket b) => Math.Max(b.Width, FootOf(b, Way.Standing).Width);

    void Measure()
    {
        var b = Bracket;
        Plate = Fixing switch { Fixing.EdgeClamp => Math.Max(b.Thickness, 6), Fixing.Screws or Fixing.SlotRail => Sunk(b, b.Thickness), _ => b.Thickness };
        var (wide, high) = FootOf(b, Way);
        double low = Fixing == Fixing.DinRail ? DinClip.Low : 0, pitch = HeadOf(b) + 4, margin = Beside * 2 + HeadOf(b) + b.SlotLength, side = 2 * Beside + HeadOf(b);
        bool isTied = Fixing == Fixing.Ties, isScrewed = Fixing is Fixing.Screws or Fixing.SlotRail || isTied;
        if (isTied) (margin, pitch) = (b.TieWidth + 5, b.TieWidth + 5);
        if (HasLeg) high = LegThickness + 1;
        int wanted = b.Screws;
        double least = Fixing switch { Fixing.DinRail => DinClip.High, Fixing.EdgeClamp => b.Edge + EdgeJaws.Extra(b), Fixing.Wall when Hooks.Kind != HookKind.None && Way == Way.Standing => Mount(Hooks, b, 1000, 1000).Below + .5, _ => 0 };

        Width = Math.Max(b.Width, wide);
        if (isTied) Width = Math.Max(Width, 24);
        if (Fixing == Fixing.EdgeClamp) Width = Math.Max(Width, EdgeJaws.Least(b));
        if (isScrewed && ScrewsAt != ScrewPlace.Sides) Width = Math.Max(Width, side + 2 * (b.Kind == HolderKind.Angle && b.Rib is RibKind.BothSides or RibKind.OneSide ? RibWidth : 0));
        if (isScrewed && ScrewsAt == ScrewPlace.Sides && !HasLeg)
        {
            int left = Fixing == Fixing.SlotRail ? 1 : (wanted + 1) / 2;
            Width = Math.Max(b.Width, wide + 2 * side);
            Height = Math.Max(Math.Max(b.Height, high + low), left * (pitch + b.SlotLength) + 2);
        }
        else if (isScrewed && !HasLeg)
        {
            // As many rows as the screws need, side by side.
            bool isLine = isTied || Fixing == Fixing.SlotRail;
            int row = isLine ? 1 : Math.Max(1, (int)((Width - 2 * Beside - HeadOf(b)) / pitch) + 1);
            int above = ScrewsAt == ScrewPlace.Above ? wanted : (wanted + 1) / 2, rows = (above + row - 1) / row;
            double room = margin + (rows - 1) * (pitch + b.SlotLength);
            Height = Math.Max(b.Height, high + low + room * (ScrewsAt == ScrewPlace.Above ? 1 : 2));
        }
        else if (HasLeg) Height = Math.Max(b.Height, low + high + (isScrewed ? margin : 4));
        else Height = Math.Max(b.Height, low + high);
        Height = Math.Max(Height, least);

        // As high as a leg needs for all of its screws
        for (int i = 0; HasLeg && isScrewed && i < 100; i++)
        {
            Foot = new(-Width / 2, b.IsLegOnTop ? 0 : low, Width, high);
            if (FindHoles(isTied).Count() >= wanted) break;
            Height += 2;
        }

        // What stands on the printer with its lower end begins there. What is in the middle leaves the same room above and below.
        double at = HasLeg || Way == Way.Standing || ScrewsAt == ScrewPlace.Above && isScrewed ? low : Way == Way.UpsideDown && !IsCentered ? Height - high : low + (Height - low - high) / 2;
        if (Way == Way.Standing && IsCentered && !(isScrewed && ScrewsAt == ScrewPlace.Above)) at = (Height - high) / 2;
        if (HasLeg && b.IsLegOnTop) at = 0;
        Foot = new(-wide / 2, at, wide, high);
        if (Way == Way.OnSide && (!IsCentered || b.Kind == HolderKind.TieBase) || HasLeg) Foot = new(-Width / 2, at, Width, high);
        Holes = isScrewed ? FindHoles(isTied).ToList() : Array.Empty<(double, double)>();
        if (isTied) Holes = Holes.Select(h => (0.0, h.Z)).Distinct().ToList();
    }

    /// <summary>Its underside slopes, so it can be anywhere on the plate.</summary>
    bool IsCentered => Bracket.Kind is HolderKind.TieBase or HolderKind.Board or HolderKind.MagnetBar or HolderKind.Socket;

    IEnumerable<(double X, double Z)> FindHoles(bool isTied)
    {
        var b = Bracket;
        double head = isTied ? b.TieWidth : HeadOf(b), tall = head + (isTied ? 0 : b.SlotLength);
        bool isLine = isTied || Fixing == Fixing.SlotRail;
        if (HasLeg)
        {
            var area = new Rect2(-Width / 2, Foot.Bottom, Width, Height - Foot.Bottom);
            var found = Fixing == Fixing.SlotRail && b.IsProfileLevel ? InLeg(new(area.X, area.Y + (area.Height - head) / 2 - Beside, area.Width, head + 2 * Beside), b.Screws, head, tall)
                : isLine ? Spread(new(-head / 2 - Beside, area.Y, head + 2 * Beside, area.Height), b.Screws, head, tall) : InLeg(area, b.Screws, head, tall);
            // The leg is drawn at the lower end, and turned over with everything in the plate.
            return found.Select(q => (q.X, b.IsLegOnTop ? Height - q.Z : q.Z));
        }
        double half = Width / 2;
        if (ScrewsAt == ScrewPlace.Sides)
        {
            int right = b.Screws / 2, count = (b.Screws + 1) / 2;
            double edge = (Width - Foot.Width) / 2;
            if (Fixing == Fixing.SlotRail) return new[] { (-half + edge / 2, Height / 2), (half - edge / 2, Height / 2) };
            return Spread(new(-half, 0, edge, Height), count, head, tall).Concat(Spread(new(half - edge, 0, edge, Height), right, head, tall));
        }
        double wide = isLine ? head + 2 * Beside : Width, below = ScrewsAt == ScrewPlace.Above ? 0 : Foot.Y;
        int up = ScrewsAt == ScrewPlace.Above ? b.Screws : (b.Screws + 1) / 2;
        return Spread(new(-wide / 2, Foot.Bottom, wide, Height - Foot.Bottom), up, head, tall).Concat(below > 0 ? Spread(new(-wide / 2, 0, wide, below), b.Screws - up, head, tall) : Array.Empty<(double, double)>());
    }

    /// <summary>Holes in a leg, beside its ribs.</summary>
    public IReadOnlyList<(double X, double Z)> InLeg(Rect2 leg, int count, double width, double height)
    {
        var b = Bracket;
        if (b.Kind != HolderKind.Angle) return Spread(leg, count, width, height);
        double rib = RibWidth, half = (leg.Width - rib) / 2;
        return b.Rib switch
        {
            RibKind.OneSide => Spread(leg with { X = leg.X + rib, Width = leg.Width - rib }, count, width, height),
            RibKind.BothSides => Spread(leg with { X = leg.X + rib, Width = leg.Width - 2 * rib }, count, width, height),
            RibKind.Middle => Spread(leg with { Width = half }, (count + 1) / 2, width, height).Concat(Spread(leg with { X = leg.Right - half, Width = half }, count / 2, width, height)).ToList(),
            _ => Spread(leg, count, width, height)
        };
    }

    /// <summary>Spreads holes evenly over an area, as far from each other as they can be. Fewer if there is no room for all.</summary>
    public static IReadOnlyList<(double X, double Z)> Spread(Rect2 area, int count, double width, double height)
    {
        for (; count > 0; count--)
        {
            (double Score, int Columns) best = (0, 0);
            double freeX = area.Width - width - 2 * Beside + 1e-6, freeZ = area.Height - height - 2 * Beside + 1e-6;
            if (freeX < 0 || freeZ < 0) return Array.Empty<(double, double)>();
            for (int columns = 1; columns <= count; columns++)
            {
                int rows = (count + columns - 1) / columns;
                double x = columns == 1 ? double.MaxValue : freeX / (columns - 1), z = rows == 1 ? double.MaxValue : freeZ / (rows - 1);
                if (x < width + 1.5 || z < height + 1.5) continue;
                // A full grid looks better than one with a gap.
                double score = Math.Min(Math.Min(x, z), 1e6) * (rows * columns == count ? 1 : .7);
                if (score > best.Score) best = (score, columns);
            }
            if (best.Columns == 0) continue;
            int across = best.Columns, down = (count + across - 1) / across;
            return Enumerable.Range(0, count).Select(i =>
            {
                int row = i / across, inRow = row == down - 1 ? count - row * across : across;
                double At(int k, int of, double from, double length, double size) => of == 1 ? from + length / 2 : from + Beside + size / 2 + k * (length - size - 2 * Beside) / (of - 1);
                return (At(i % across, inRow, area.X, area.Width, width), At(row, down, area.Y, area.Height, height));
            }).ToList();
        }
        return Array.Empty<(double, double)>();
    }

    // ---- The common mountings

    static WallHook Mount(HookDesign design, Bracket b, double width, double height) => new(design, b.Thickness) { Room = new(width, width / 2, 0, 0, height) };

    /// <summary>The common mounting at the back, or null.</summary>
    public (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? Wall
    {
        get
        {
            if (Fixing != Fixing.Wall || Hooks.Kind == HookKind.None) return null;
            var place = LidHinge.Place(HingeSide.Back, new(0, 0, Height));
            if (Way != Way.OnSide) { var shape = new WallHook(Hooks, Plate) { Room = new(Width, Width / 2, 0, 0, Height) }; return (shape, shape.Places(Width), place); }
            return (new WallHook(Hooks with { Count = 1, Width = Width }, Plate) { IsInOne = Hooks.IsLoose, Room = new(Width, Width / 2, 0, 0, Height) }, new[] { 0.0 }, place);
        }
    }
}

/// <summary>Measures of bought parts.</summary>
public static class Parts
{
    /// <summary>Width of the face, distance between the screws, diameter of the round collar, and of the screws.</summary>
    public static (string Name, double Face, double Apart, double Collar, double Screw) Of(MotorSize size) => size switch
    {
        MotorSize.Nema14 => ("NEMA 14", 35.2, 26, 22, 3), MotorSize.Nema23 => ("NEMA 23", 57, 47.14, 38.1, 5), _ => ("NEMA 17", 42.3, 31, 22, 3)
    };

    public static (string Name, double Shaft, double Outside, double Width) Of(BearingSize size) => size switch
    {
        BearingSize.B623 => ("623", 3, 10, 4), BearingSize.B625 => ("625", 5, 16, 5), BearingSize.B6000 => ("6000", 10, 26, 8), BearingSize.B6001 => ("6001", 12, 28, 8), BearingSize.B6200 => ("6200", 10, 30, 9), BearingSize.B6201 => ("6201", 12, 32, 10), _ => ("608", 8, 22, 7)
    };

    /// <summary>Width of a slot at its mouth.</summary>
    public static double Of(SlotSize size) => size switch { SlotSize.Slot8 => 8, SlotSize.Slot10 => 10, _ => 6 };
    /// <summary>Across the flats and height of a hexagon nut.</summary>
    public static (double Flats, double Height) Nut(double screw) => screw switch { <= 4 => (7, 3.2), <= 5 => (8, 4.7), <= 6 => (10, 5.2), <= 8 => (13, 6.8), _ => (17, 8.4) };
}
