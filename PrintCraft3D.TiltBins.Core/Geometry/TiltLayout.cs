using PrintCraft3D.Geometry;

namespace PrintCraft3D.TiltBins.Geometry;

/// <summary>
/// The measures of a cabinet and its bin. The middle of the front of the cabinet is at X = 0 and Y = 0, and it stands on Z = 0. Heights and
/// depths of the bin count from the axis it turns on.
/// </summary>
public sealed class TiltLayout
{
    /// <summary>What is left of a side wall behind its sunken panel. Slots of the axis are cut into it.</summary>
    public const double Inner = 1.6;
    public const double Corner = 3.75;
    /// <summary>Thickness of the lintel above the bin, and how far it hangs below the ceiling. The bin stops at it.</summary>
    public const double LintelDepth = 3, LintelDrop = 3;
    /// <summary>Distance of the axis from the front and the underside of the bin.</summary>
    public const double Round = 5;
    public const double SideGap = .5, FloorGap = .8, Stud = 2.2, SlotPlay = .25;
    const double Step = .5, Margin = .25;

    public TiltUnit Unit { get; }
    readonly List<(double Y, double Z)> top = new();

    public TiltLayout(TiltProject project, TiltUnit unit)
    {
        Unit = unit;
        var joint = CabinetJoints.Thickness(project);
        Width = unit.Width;
        Depth = unit.Depth;
        FloorTop = joint.Below + unit.Floor;
        Ceiling = unit.Height - Math.Max(2.4, joint.Above);
        Back = unit.Latch == TiltLatch.Magnets ? unit.MagnetThickness + 1.2 : 2;
        BinBack = unit.Latch == TiltLatch.Magnets ? unit.MagnetThickness + 1 : unit.BinWall;
        FrontAt = Math.Max(unit.Pivot == TiltPivot.Pins ? 1.2 : .6, Math.Max(unit.Front.IsRelief ? unit.Front.Depth + .2 : 0, unit.LabelStyle switch { LabelStyle.Insert => LabelHolder.Reach + .2, LabelStyle.Raised => 1, _ => 0 }));
        (AxisY, AxisZ) = (FrontAt + Round, FloorTop + FloorGap + Round);
        // Studs hook into the slots from above, for which the bin has to be lifted.
        Lift = unit.Pivot == TiltPivot.Slots ? 1.8 : 0;
        TopGap = Lift + (unit.Pivot == TiltPivot.Slots ? .4 : .8);
        (Lintel, Roof) = (Ceiling - LintelDrop - AxisZ, Ceiling - AxisZ);
        HalfBin = Width / 2 - unit.Wall - SideGap;

        double most = Math.Sqrt(Math.Pow(Depth - Back - AxisY - .8, 2) - Round * Round), least = Round + BinBack + 8;
        // A bin that cannot stop would fall out, so it opens less far. One that is much deeper than high would have no back, so it is less deep.
        for (Angle = Math.Round(unit.Angle / Step) * Step; ; Angle -= Step)
        {
            Trace();
            for (BinDepth = most; BinDepth > least && TopAt(BinDepth) < Lintel * .4; BinDepth -= .5) ;
            if (Stops() || Angle <= 8) break;
        }
        IsStopped = Stops();
        FrontTop = Math.Min(TopAt(-Round), TopAt(-Round + unit.BinWall));
        double free = FrontTop + Round;
        Scoop = Math.Clamp(unit.Scoop, 4, Math.Max(4, Math.Min(free * .4, BinDepth * .5)));
        // Loose and wide knobs get smaller on a low front.
        HandleHeight = unit.HasGrip ? Math.Min(15, free * .4) : unit.Knob == DrawerKnob.Screw ? 10 : 2 * Knobs.Half(unit.Knob, Knobs.IsWide(unit.Knob) ? unit.KnobSize : Math.Min(unit.KnobSize, free * .5), free * .5);
        if (HasFingerHole) HandleHeight = Math.Max(4, Math.Min(HandleHeight, Math.Min(HalfBin, AxisZ + FrontTop - ShellFront - 5)));
        HandleReach = HandleHeight - 4;
        double room = 2 * HalfBin - 4 - (HasLock ? 2 * LockRoom : 0);
        HandleHalf = !unit.HasGrip && !Knobs.IsWide(unit.Knob) ? HandleHeight / 2 : Math.Max(8, Math.Min(room, unit.HandleWidth > 0 ? unit.HandleWidth : 2 * HalfBin * .78) / 2);
        LabelPlace = PlaceLabel();
    }

    public double Width { get; }
    public double Depth { get; }
    public double FloorTop { get; }
    public double Ceiling { get; }
    /// <summary>Thickness of the back of the cabinet and of the bin.</summary>
    public double Back { get; }
    public double BinBack { get; }
    /// <summary>How far the front of the bin is behind that of the cabinet.</summary>
    public double FrontAt { get; }
    public double AxisY { get; }
    public double AxisZ { get; }
    public double Lift { get; }
    public double TopGap { get; }
    /// <summary>Heights of the lintel and the ceiling above the axis.</summary>
    public double Lintel { get; }
    public double Roof { get; }
    /// <summary>Half the outside width of the bin.</summary>
    public double HalfBin { get; }
    /// <summary>How far the bin opens, in degrees.</summary>
    public double Angle { get; private set; }
    public bool IsStopped { get; }
    /// <summary>From the axis to the outside of the back of the bin.</summary>
    public double BinDepth { get; private set; }
    public double FrontTop { get; }
    public double Scoop { get; }
    public double HandleHeight { get; }
    public double HandleReach { get; }
    public double HandleHalf { get; }
    public bool HasNotch => !Unit.HasGrip && Unit.Knob == DrawerKnob.Notch;
    /// <summary>A hole for a finger is in the middle of the front, but above the scoop.</summary>
    public bool HasFingerHole => !Unit.HasGrip && Unit.Knob == DrawerKnob.FingerHole;
    /// <summary>The height of the handle above the axis.</summary>
    public double HandleTop => HasFingerHole ? Math.Max((FrontTop - Round + HandleHeight) / 2, ShellFront - AxisZ + 2 + HandleHeight) : FrontTop - 1.5;
    /// <summary>Depth behind the bin that stays empty because the bin would not have a back.</summary>
    public double Unused => Math.Max(0, Depth - Back - AxisY - BinDepth - 3);
    public (double Low, double High) Slot => (AxisZ - Stud - SlotPlay, AxisZ + Lift + Stud + SlotPlay);
    public double Outer => Unit.Wall - Inner;

    static double Rad(double degrees) => degrees * Math.PI / 180;

    /// <summary>How far from the axis something can be in a direction, without the lintel or the ceiling in its way.</summary>
    /// <param name="angle">From straight up to the back, in degrees.</param>
    double Free(double angle, double gap)
    {
        double b = Rad(angle), cos = Math.Cos(b), behind = LintelDepth - AxisY;
        if (cos < .02) return 1e4;
        double at = Lintel * Math.Tan(b);
        if (at < -AxisY) return 1e4;
        // The edge of the bin is straight between two steps, so the lintel begins a little earlier.
        if (at <= behind + Lintel * .02) return Lintel / cos - gap;
        double roof = Roof / cos;
        return b < 0 ? Math.Min(roof, -behind / Math.Sin(-b)) : roof;
    }

    /// <summary>The upper edge of the sides: as high as it can be while the bin turns, and when it is slid in from the front.</summary>
    void Trace()
    {
        top.Clear();
        int turns = (int)Math.Round(Angle / Step);
        for (double a = -60; a <= 86; a += Step)
        {
            double r = (Lintel - TopGap) / Math.Cos(Rad(a));
            for (int k = 0; k <= turns; k++) r = Math.Min(r, Free(a - k * Step, k == 0 ? TopGap : .5) - Margin);
            top.Add((r * Math.Sin(Rad(a)), r * Math.Cos(Rad(a))));
        }
    }

    /// <summary>Height of the upper edge at a distance behind the axis.</summary>
    public double TopAt(double y)
    {
        for (int i = 0; i + 1 < top.Count; i++)
            if (top[i].Y <= y && top[i + 1].Y >= y) return top[i + 1].Y - top[i].Y < 1e-9 ? top[i].Z : top[i].Z + (top[i + 1].Z - top[i].Z) * (y - top[i].Y) / (top[i + 1].Y - top[i].Y);
        return -Round;
    }

    /// <summary>True if the back of the bin is well behind and above the edge of the lintel when it is open, and cannot turn much further.</summary>
    bool Stops()
    {
        double a = Rad(Angle), height = TopAt(BinDepth);
        if (BinDepth * Math.Cos(a) - height * Math.Sin(a) < LintelDepth - AxisY + .5 || height * Math.Cos(a) + BinDepth * Math.Sin(a) < Lintel + 1) return false;
        return top.Append((BinDepth, height)).Where(q => q.Item1 <= BinDepth && q.Item1 > 0).Any(q => Math.Sqrt(q.Item1 * q.Item1 + q.Item2 * q.Item2) > Free(Math.Atan2(q.Item1, q.Item2) * 180 / Math.PI - Angle - 3, 0) + .6);
    }

    /// <summary>A side of the bin, as (depth, height) in the cabinet. The lower front corner is cut at 45° within a circle around the axis, so it turns above the sill and prints without support.</summary>
    public Outline Side()
    {
        double cut = Round * Math.Tan(Math.PI / 8);
        var result = new Outline { (-Round, FrontTop), (-Round, -cut), (-cut, -Round), (BinDepth - .6, -Round), (BinDepth, -Round + .6), (BinDepth, TopAt(BinDepth)) };
        result.AddRange(Enumerable.Reverse(top).Where(q => q.Y < BinDepth - .01 && q.Y > -Round + Unit.BinWall + .01));
        result.Add((-Round + Unit.BinWall, FrontTop));
        return Outlines.Clean(result.ConvertAll(q => (AxisY + q.Item1, AxisZ + q.Item2)), .002);
    }

    /// <summary>The front, floor and back of the bin in one piece, up to the scoop at the front.</summary>
    /// <param name="scoop">The radius in it.</param>
    public Outline Shell(double scoop)
    {
        double cut = Round * Math.Tan(Math.PI / 8), w = Unit.BinWall, low = -Round + w, inside = -Round + w, behind = BinDepth - BinBack, end = BinDepth - (Latch == TiltLatch.Magnets ? Unit.MagnetThickness + .1 : 0);
        var result = new Outline { (-Round, low + scoop), (-Round, -cut), (-cut, -Round), (end - .6, -Round), (end, -Round + .6), (end, TopAt(end)), (behind, TopAt(behind)), (behind, low) };
        for (int k = 0; k <= 10; k++) result.Add((inside + scoop - scoop * Math.Sin(k * Math.PI / 20), low + scoop - scoop * Math.Cos(k * Math.PI / 20)));
        return Outlines.Clean(result.ConvertAll(q => (AxisY + q.Item1, AxisZ + q.Item2)), .002);
    }
    public double ShellFront => AxisZ - Round + Unit.BinWall + Scoop;

    /// <summary>A place of the bin when it is open.</summary>
    public V3 Turned(V3 v, double angle)
    {
        double a = Rad(angle), y = v.Y - AxisY, z = v.Z - AxisZ;
        return new(v.X, AxisY + y * Math.Cos(a) - z * Math.Sin(a), AxisZ + z * Math.Cos(a) + y * Math.Sin(a));
    }

    // ---- Latches

    public const double LockRoom = 17;
    bool HasLock => Unit.Latch == TiltLatch.TurnLock && 2 * HalfBin >= 2 * LockRoom + 20;
    public TiltLatch Latch => LatchObstacle is null ? Unit.Latch : TiltLatch.None;
    /// <summary>The middle of the lock on the front.</summary>
    public (double X, double Z) LockAt => (HalfBin - 9.5, AxisZ + FrontTop - 7.5);
    /// <summary>How far the cam reaches from the middle of the lock, up behind the lintel.</summary>
    public double CamReach => AxisZ + Lintel + 2.2 - LockAt.Z;
    /// <summary>The cam is behind both the front of the bin and the lintel.</summary>
    public double CamFrom => Math.Max(FrontAt + Unit.BinWall + .3, LintelDepth + .4);
    /// <summary>The ridge at the sides, which clicks into the cabinet.</summary>
    public (double Y, double Z) SnapAt { get { double y = Math.Min(14, BinDepth * .4); return (AxisY + y, AxisZ + TopAt(y) - 5); } }
    public double MagnetZ => AxisZ + TopAt(BinDepth) - Unit.MagnetDiameter / 2 - 2;
    public double[] MagnetsAt { get { double at = HalfBin - Unit.BinWall - Unit.MagnetDiameter / 2 - 3; return at > Unit.MagnetDiameter ? new[] { -at, at } : new[] { 0.0 }; } }

    public string? LatchObstacle => Unit.Latch switch
    {
        TiltLatch.TurnLock when !HasLock => "The front is too narrow for a lock beside the handle. Make it wider.",
        TiltLatch.TurnLock when HasNotch && 2 * HalfBin < 2 * LockRoom + 30 => "The notch leaves no room for a lock.",
        TiltLatch.Magnets when Unused > 0 => "The bin ends far before the back, where the magnets would be. Make it higher or less deep.",
        _ => null
    };

    // ---- Label

    /// <summary>Half the width of the notch, which is as deep as this.</summary>
    public double NotchRadius => Math.Min(11, Math.Min(HalfBin * .5, (FrontTop + Round) * .35));
    /// <summary>The place of the text, or of the plate with it, on the front. Null for none.</summary>
    public Rect2? LabelPlace { get; }
    Rect2? PlaceLabel()
    {
        if (Unit.LabelStyle == LabelStyle.None) return null;
        bool isPlate = Unit.LabelStyle == LabelStyle.Insert;
        double from = AxisZ + 1 + (isPlate ? LabelHolder.Below : 0), to = AxisZ + FrontTop - 2 - (HandleHeight > 0 ? HandleHeight + 2 : HasNotch ? NotchRadius + 1 : HasLock ? 14 : 0);
        if (HasFingerHole)
        {
            // Above or below the hole, where there is more room
            double high = AxisZ + FrontTop - 2 - (HasLock ? 14 : 0), over = AxisZ + HandleTop + 2 + (isPlate ? LabelHolder.Below : 0), under = AxisZ + HandleTop - HandleHeight - 2;
            (from, to) = high - over >= under - from ? (over, high) : (from, under);
        }
        double width = Math.Min(Unit.LabelWidth, 2 * HalfBin - 4 - (isPlate ? 2 * LabelHolder.Beside : 0)), height = Math.Min(Unit.LabelHeight, to - from);
        return width < LabelHolder.LeastWidth || height < (isPlate ? LabelHolder.LeastHeight : 4) ? null : new(-width / 2, to - height, width, height);
    }

    // ---- At the back

    double HookTop => Unit.Height - .5;
    WallHook Hook => new(Unit.Hooks, Back) { Room = new(Width - 2 * Corner, Width / 2, Unit.Height - HookTop, 0, HookTop - .5) };
    public string? HookObstacle => Unit.Hooks.Kind == HookKind.None ? null : Unit.Hooks.Obstacle is { } own ? own : Hook.Places(Width - 2 * Corner).Length == 0 ? $"The back is too narrow for {Unit.Hooks.Name} of this size."
        : HookTop - Hook.Below < .5 ? $"The unit is too low for {Unit.Hooks.Name}. It needs a height of {Math.Ceiling(Hook.Below + 1)} mm." : null;
    /// <summary>The mounting at the back. Null for none, or if something is in its way.</summary>
    public (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? Hooks => Unit.Hooks.Kind == HookKind.None || HookObstacle is not null ? null : (Hook, Hook.Places(Width - 2 * Corner), LidHinge.Place(HingeSide.Back, new(0, Depth, HookTop)));
}
