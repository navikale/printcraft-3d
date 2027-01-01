using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <param name="Bounds">On the wall, as (u, z).</param>
/// <param name="Edge">The closed outline, or for a notch the edge from its upper right to its upper left end.</param>
public sealed record PlacedOpening(Opening Design, Walls Wall, Rect2 Bounds, Outline Edge);

/// <param name="Area">The label itself on the wall, as (u, z).</param>
/// <param name="Taken">With its holder.</param>
/// <param name="IsBent">It goes around the corners.</param>
public sealed record PlacedLabel(LabelStyle Style, Walls Wall, string Text, Rect2 Area, Rect2 Taken, bool IsBent = false);

/// <param name="Root">Height at which the arm leaves the wall.</param>
/// <param name="Start">Height from which the arm is free.</param>
public sealed record PlacedArm(Walls Wall, double Middle, double Thickness, double Root, double Start);
/// <param name="Area">All it takes up on the front wall, as (u, z).</param>
public sealed record PlacedKnob(DrawerKnob Kind, double Middle, double Half, double HalfWidth, Rect2 Area);
public sealed record PlacedCatch(Walls Wall, double Middle);
/// <param name="Bounds">On the wall, as (u, z).</param>
public sealed record PlacedRib(Walls Wall, Rect2 Bounds);
/// <param name="Offset">Distance of the middle from the middle of the bin.</param>
/// <param name="Index">In the list of the bin.</param>
public sealed record PlacedPartition(Run Run, double Offset, double Thickness, double Top, int Index);
/// <param name="Offset">Distance from the middle of the bin.</param>
/// <param name="Walls">The two walls with the guides, and how high these reach.</param>
public sealed record PlacedSlot(Run Run, double Offset, IReadOnlyList<(Walls Wall, double U, double Top)> Guides);

/// <summary>
/// Decides where each feature of a bin goes. Features that would collide give way in a fixed order: openings, label, latches,
/// ribs, holes. <see cref="Notes"/> tells the user what was changed or left out.
/// </summary>
public sealed class BinLayout
{
    public const double GuideWidth = 1.6, SlotPlay = .4, InsertThickness = 1.6, InsertPlay = .3, HolderWall = 1.6, HolderFront = 1.2;
    const double OpeningMargin = 3, HoleMargin = 2;

    readonly FrameGeometry g;
    readonly List<string> notes = new();

    readonly FrameGeometry above;
    readonly double catchBack;

    /// <param name="above">The frame of what stands on the bin. Its back is flush with the bin, but it can be less deep.</param>
    /// <param name="catchBack">The <see cref="ArmBack"/> of the bin below.</param>
    public BinLayout(FrameGeometry geometry, BinDesign bin, FrameGeometry? above = null, double catchBack = 0)
    {
        this.catchBack = catchBack;
        (g, Bin, this.above) = (geometry, bin, above ?? geometry);
        RimStart = g.RimStart(bin.Height);
        UsableTop = g.UsableTop(bin.Height);
        Front = PlaceFront();
        Openings = PlaceOpenings();
        Label = PlaceLabel();
        Catches = PlaceCatches();
        Arms = PlaceArms();
        Knob = PlaceKnob();
        Ribs = PlaceRibs();
        Partitions = PlacePartitions();
        Slots = PlaceSlots();
        ScoopRadius = PlaceScoop();
        // Slots under the ramp could not be used.
        if (ScoopRadius > 0) Slots = Slots.Where(s => s.Run != Run.LeftToRight || g.Frame.Depth / 2 + s.Offset - g.Frame.Wall > ScoopRadius + 2).ToList();
    }

    public BinDesign Bin { get; }
    /// <summary>The look of the floor if this is a stackable lid. Null for a bin.</summary>
    public LidFinish? LidFinish { get; init; }
    public double RimStart { get; }
    public double UsableTop { get; }
    /// <summary>Null for a front wall of full height.</summary>
    public FrontCut? Front { get; }
    public IReadOnlyList<PlacedOpening> Openings { get; }
    public PlacedLabel? Label { get; }
    public IReadOnlyList<PlacedCatch> Catches { get; }
    public IReadOnlyList<PlacedArm> Arms { get; private set; }
    /// <summary>How far the arms at the sides are moved back, to stay clear of an extended front. The catches above must be too.</summary>
    public double ArmBack { get; private set; }
    public IReadOnlyList<PlacedRib> Ribs { get; }
    /// <summary>Null without one, or if there is no room for it.</summary>
    public PlacedKnob? Knob { get; }
    public IReadOnlyList<PlacedPartition> Partitions { get; }
    public IReadOnlyList<PlacedSlot> Slots { get; }
    /// <summary>Zero if there is no ramp.</summary>
    public double ScoopRadius { get; }
    public IReadOnlyList<string> Notes => notes;

    /// <summary>Distance from the wall to the front of a label holder. The holder stands clear of the lip, so the insert goes in from above.</summary>
    public double HolderReach(Walls wall) => HolderBack(wall) + (InsertThickness + SlotPlay + HolderFront) * Slant(wall);
    public double HolderBack(Walls wall) => g.Frame.LipWidth > 0 && !(wall == Walls.Front && Front is not null) ? g.Frame.LipWidth + .2 : 0;
    /// <summary>What a distance square to a wall is worth when it is measured level. More than one if the wall leans.</summary>
    public double Slant(Walls wall) => wall == Walls.Front && Front is not null ? Math.Sqrt(1 + Front.Slope * Front.Slope) : 1;

    static string NameOf(Walls wall) => wall.ToString().ToLowerInvariant();
    static bool Overlaps(double a0, double a1, double b0, double b1) => a0 < b1 && b0 < a1;
    static bool Overlaps(Rect2 a, Rect2 b, double margin = 0) => Overlaps(a.X - margin, a.Right + margin, b.X, b.Right) && Overlaps(a.Y - margin, a.Bottom + margin, b.Y, b.Bottom);

    /// <summary>Height up to which there is wall in a part of a wall, apart from openings.</summary>
    double WallTop(Walls wall, double from, double to) => Math.Min(RimStart, Front?.Limit(wall, from, to) ?? double.MaxValue);
    bool IsCutAway(Walls wall, Rect2 area) => Front is not null && area.Bottom > Front.Limit(wall, area.X, area.Right);

    /// <summary>The lowest opening edge in a part of a wall, or the limit if nothing is that low.</summary>
    double FreeTop(Walls wall, double from, double to, double limit) =>
        Openings.Where(o => o.Wall == wall && Overlaps(o.Bounds.X, o.Bounds.Right, from, to)).Select(o => o.Bounds.Y).Append(limit).Append(Front?.Limit(wall, from, to) ?? limit).Min();

    FrontCut? PlaceFront()
    {
        var front = Bin.Front;
        if (!front.IsUsed)
        {
            if (Bin.Lid.IsHinged) notes.Add("The hinged lid was left out: it closes an extended front, which this bin does not have.");
            return null;
        }
        double lowest = g.WallStart + 4, highest = RimStart - 6, nearest = g.Frame.CornerRadius + 4, farthest = g.Frame.Depth - g.Frame.CornerRadius - 10;
        if (highest < lowest || farthest < nearest)
        {
            notes.Add("The extended front was left out: the bin is too small for it.");
            return null;
        }
        double height = Math.Clamp(front.Height, lowest, highest), reach = Math.Clamp(front.Reach, nearest, farthest), slope = Math.Min(front.Extension / (height - g.WallStart), FrontCut.SteepestSlope);
        var cut = new FrontCut(g, height, reach, slope, RimStart);
        if (Math.Abs(height - front.Height) > .5 || Math.Abs(reach - front.Reach) > .5) notes.Add("The extended front was made to fit the bin.");
        if (cut.Extension < front.Extension - .5) notes.Add($"The front stands out only {cut.Extension:0.#} mm, because it would lean too far to print without support. A higher front wall allows more.");
        return Bin.Lid.IsHinged ? cut with { Lid = PlaceHingedLid(cut) } : cut;
    }

    HingedLid? PlaceHingedLid(FrontCut cut)
    {
        // Below the foot of the bin above, and with enough wall around the pins.
        double pivot = Math.Min(RimStart - HingedLid.HoleRadius - 2.2, g.StackHeight(Bin.Height) - HingedLid.KnuckleRadius - .5);
        if (pivot - cut.Height < 10)
        {
            notes.Add($"The hinged lid was left out: the front wall must be at most {Math.Floor(pivot - 10)} mm high for it.");
            return null;
        }
        var lid = HingedLid.Create(cut.Reach + HingedLid.BehindReach, pivot, -cut.Extension, cut.Height);
        if (!HasLidStop(cut with { Lid = lid })) notes.Add("The hinged lid does not stay open by itself, because it is too level or too steep. Change how far the front reaches back or its height.");
        return lid;
    }

    public double HingedThickness => Math.Clamp(Bin.Lid.HingedThickness ?? Bin.Lid.Thickness, 1.2, 3);
    /// <summary>True if there is wall for the bumps that hold the lid open.</summary>
    public bool HasLidStop(FrontCut cut) => cut.Lid is { } lid && lid.ClearsStop(HingedThickness) && lid.Stop.X > g.Frame.CornerRadius && cut.EdgeHeight(lid.Stop.X) > lid.Stop.Bottom + .5;

    /// <summary>The part of a side wall that a hinge needs, as (u, z).</summary>
    internal Rect2? HingeArea(Walls wall)
    {
        if (Front?.Lid is not { } lid || wall is not (Walls.Left or Walls.Right)) return null;
        const double around = HingedLid.HoleRadius + 1;
        double u = lid.PivotY - g.Frame.Depth / 2;
        return new((wall == Walls.Right ? u : -u) - around, lid.PivotZ - around, 2 * around, 2 * around);
    }
    bool IsAtHinge(Walls wall, Rect2 area) => HingeArea(wall) is { } hinge && Overlaps(hinge, area);

    List<PlacedOpening> PlaceOpenings()
    {
        var placed = new List<PlacedOpening>();
        for (int i = 0; i < Bin.Openings.Count; i++)
        {
            var o = Bin.Openings[i];
            string name = $"Opening {i + 1}";
            if (o.Wall == Walls.Front && o.CutsRim && Front is not null)
            {
                notes.Add($"{name} was left out: the extended front is in its place.");
                continue;
            }
            double available = g.StraightLength(o.Wall) - 2 * OpeningMargin, low = g.WallStart + 1.5, high = o.CutsRim ? RimStart - 3 : (o.Wall == Walls.Front ? WallTop(o.Wall, 0, 0) : RimStart) - 2;
            double width = Math.Min(o.Width, available), height = o.CutsRim ? 0 : Math.Min(o.Shape == OpeningShape.Circle ? o.Width : o.Height, high - low);
            if (o.Shape == OpeningShape.Circle) width = height = Math.Min(width, height);
            if (width < 4 || high - low < (o.CutsRim ? 0 : 4))
            {
                notes.Add($"{name} was left out: there is no room for it.");
                continue;
            }
            double slack = Math.Max(0, (available - width) / 2), bottom = Math.Clamp(o.Bottom, low, Math.Max(low, high - height)), middle = Math.Clamp(o.Offset, -slack, slack);
            var bounds = new Rect2(middle - width / 2, bottom, width, o.CutsRim ? Bin.Height - bottom : height);
            if (IsCutAway(o.Wall, bounds.Inflate(2) with { Height = bounds.Height + 2 }))
            {
                notes.Add($"{name} was left out: the extended front cuts away the {NameOf(o.Wall)} wall there.");
                continue;
            }
            if (IsAtHinge(o.Wall, bounds))
            {
                notes.Add($"{name} was left out: the hinge of the lid is in its place.");
                continue;
            }
            if (placed.Any(p => p.Wall == o.Wall && Overlaps(p.Bounds, bounds, 2)))
            {
                notes.Add($"{name} was left out: it overlaps another opening in the {NameOf(o.Wall)} wall.");
                continue;
            }
            if (width < o.Width - .5 || !o.CutsRim && o.Shape != OpeningShape.Circle && height < o.Height - .5 || Math.Abs(bottom - o.Bottom) > .5 || Math.Abs(middle - o.Offset) > .5)
                notes.Add($"{name} was made to fit the {NameOf(o.Wall)} wall.");
            placed.Add(new(o, o.Wall, bounds, o.CutsRim
                ? OpeningOutlines.Notch(o.Shape, bounds.X, bounds.Right, bottom, RimStart, RimStart + FrameGeometry.Overlap)
                : OpeningOutlines.RoundedRectangle(bounds, o.Shape == OpeningShape.Window ? 3 : height)));
        }
        return placed;
    }

    PlacedLabel? PlaceLabel()
    {
        var label = Bin.Label;
        if (label.Style == LabelStyle.None) return null;
        bool isInsert = label.Style == LabelStyle.Insert;
        double side = isInsert ? InsertPlay + HolderWall : 0, below = isInsert ? HolderReach(label.Wall) + 1 : 0;
        double straight = g.StraightLength(label.Wall) - 2 - 2 * side;
        // Around the corners, up to where the next walls begin. A front that is cut down has no corners for it.
        double around = !label.IsStraight && Front is null && g.Frame.CornerRadius >= 4 ? straight + 2 + Math.PI * .85 * LabelRadius(label) : straight;
        double width = Math.Min(label.Width, around), taken = width / 2 + side;
        double low = g.OutsideStart + .5 + below, high = FreeTop(label.Wall, -taken, taken, RimStart + 1) - 1, height = Math.Min(label.Height, high - low);
        if (height < 5 || width < 10)
        {
            notes.Add($"The label was left out: the {NameOf(label.Wall)} wall has no room for it.");
            return null;
        }
        if (height < label.Height - .5 || width < label.Width - .5) notes.Add($"The label was made smaller to fit the {NameOf(label.Wall)} wall.");
        var area = new Rect2(-width / 2, low + (high - low - height) / 2, width, height);
        return new(label.Style, label.Wall, string.IsNullOrWhiteSpace(label.Text) ? Bin.Name : label.Text.Trim(), area, new(-taken, area.Y - below, 2 * taken, height + below), width > straight + 1e-6);
    }

    /// <summary>Radius of the back of a label at the corners.</summary>
    double LabelRadius(Label label) => g.Frame.CornerRadius + (label.Style == LabelStyle.Insert ? HolderBack(label.Wall) : 0);

    /// <summary>A place on a label that goes around the corners: along the wall, up, and out from the back of the label.</summary>
    public V3 AroundCorners(PlacedLabel label, double u, double z, double h)
    {
        double half = g.StraightLength(label.Wall) / 2, over = Math.Abs(u) - half, back = label.Style == LabelStyle.Insert ? HolderBack(label.Wall) : 0;
        if (over > 0)
        {
            double corner = g.Frame.CornerRadius, angle = over / (corner + back), radius = corner + back + h;
            var (sin, cos) = Math.SinCos(angle);
            return Lift(g.At(label.Wall, Math.Sign(u) * (half + radius * sin), corner - radius * cos));
        }
        return Lift(g.At(label.Wall, u, -back - h));
        V3 Lift((double X, double Y) q) => new(q.X, q.Y, z);
    }

    List<PlacedCatch> PlaceCatches()
    {
        double half = g.Frame.LatchWidth / 2 + 1, bottom = g.OutsideStart, top = bottom + g.CatchHeight;
        var result = new List<PlacedCatch>();
        foreach (var wall in FrameGeometry.EachWall)
            foreach (double u in g.LatchPositions(wall, catchBack))
            {
                // The hook of the bin below also needs the space above the catch.
                var needed = new Rect2(u - half, bottom, 2 * half, g.CatchHeight + 6);
                if (g.Frame.LatchKind == LatchKind.Snap || !(wall == Walls.Front && Front is { Extension: > 0 }) && FreeTop(wall, u - half, u + half, top + 1) > top && !IsUnderLabel(wall, needed)) result.Add(new(wall, u));
                else notes.Add($"A latch catch in the {NameOf(wall)} wall was left out: an opening or the label is in its place.");
            }
        if (g.Frame.Latches != LatchSides.None && result.Count == 0 && !FrameGeometry.EachWall.Any(w => g.LatchPositions(w).Any())) notes.Add("The latches are too wide for the walls.");
        return result;
    }

    bool IsUnderLabel(Walls wall, Rect2 area) => Label is not null && Label.Wall == wall && Overlaps(Label.Taken, area);

    List<PlacedArm> PlaceArms()
    {
        const double freeLength = 18, shortest = 10;
        var result = new List<PlacedArm>();
        if (!Bin.HasLatchArms || g.Frame.Latches == LatchSides.None) return result;
        // Below the arm there must be room for the one of the bin underneath.
        double hook = Bin.Height + g.HookAboveRim, lowest = g.OutsideStart + g.ArmAboveRim - g.RimLand + .5;
        double length = g.Frame.LatchKind == LatchKind.SpringArm ? Math.Min(freeLength, hook - lowest - g.ArmGap - 3) : shortest + Math.Min(0, FixedRoot() - lowest);
        if (length < shortest)
        {
            notes.Add($"The latch arms were left out: they need a bin height of {Math.Ceiling(Bin.Height + shortest - length)} mm.");
            return result;
        }
        bool isSnap = g.Frame.LatchKind == LatchKind.Snap;
        // Short arms are thinner, so they bend as easily.
        double thickness = Math.Clamp(length / 9, 1.2, 2), start = hook - length, root = start - g.ArmGap - thickness - 1, half = g.Frame.LatchWidth / 2 + 1;
        if (g.Frame.LatchKind != LatchKind.SpringArm)
            (root, start) = (FixedRoot(), g.Frame.LatchKind switch { LatchKind.SwingLever => g.AxleHeight(Bin.Height) + 9, LatchKind.Pin => Bin.Height, _ => g.SnapRim(Bin.Height) + 1 });
        double step = g.Frame.Depth - above.Frame.Depth;
        if (Front is not null)
        {
            // Both sides are alike, so the right one tells how far back the arms must go.
            var middles = above.LatchPositions(Walls.Right).ToList();
            double most = middles.Count == 0 ? 0 : above.StraightLength(Walls.Right) / 2 - middles.Max() - half;
            bool IsFree(double back) => middles.All(m => Needed(m + back + step / 2) is var area && !IsCutAway(Walls.Right, area) && !IsAtHinge(Walls.Right, area with { Height = start - root + 1 }));
            for (double back = 0; back <= most; back += .5)
                if (IsFree(back))
                {
                    ArmBack = back;
                    break;
                }
        }
        foreach (var wall in FrameGeometry.EachWall)
            foreach (double position in above.LatchPositions(wall, ArmBack))
            {
                if (wall == Walls.Front && step > 0)
                {
                    notes.Add("A latch arm on the front wall was left out: the bin above is set back. Latches on the left and right hold it.");
                    continue;
                }
                // The middle of a shorter side is further back.
                double u = position + (wall == Walls.Right ? step / 2 : wall == Walls.Left ? -step / 2 : 0);
                var needed = Needed(u);
                if (Openings.Any(o => o.Wall == wall && Overlaps(o.Bounds, needed)) || !isSnap && IsUnderLabel(wall, needed) || IsCutAway(wall, needed) || IsAtHinge(wall, needed with { Height = start - root + 1 }))
                    notes.Add($"A latch arm on the {NameOf(wall)} wall was left out: an opening, the label or a hinge is in its place.");
                else result.Add(new(wall, u, thickness, root, start));
            }
        return result;

        Rect2 Needed(double u) => new(u - half, root - 1, 2 * half, Bin.Height - root + 1);

        // Where the other kinds leave the wall. Ridges are on the inside, where nothing is in their way.
        double FixedRoot() => g.Frame.LatchKind switch
        {
            LatchKind.SwingLever => g.AxleHeight(Bin.Height) - 3 - g.LugReach,
            LatchKind.Pin => Bin.Height - 6 - FrameGeometry.EarReach,
            _ => Math.Max(lowest, g.SnapRim(Bin.Height) - 1)
        };
    }

    /// <summary>
    /// Leaves out the arms that have no catch in the bin above. They would hold nothing, and run into the label or the leaning front that took its place.
    /// </summary>
    internal void DropIdleArms(BinLayout upper)
    {
        double shift = (g.Frame.Depth - upper.g.Frame.Depth) / 2;
        foreach (var arm in Arms.Where(a => !upper.Catches.Any(c => c.Wall == a.Wall && Math.Abs(c.Middle + (a.Wall == Walls.Right ? shift : a.Wall == Walls.Left ? -shift : 0) - a.Middle) < .01)).ToList())
        {
            Arms = Arms.Where(a => a != arm).ToList();
            notes.Add($"A latch arm on the {NameOf(arm.Wall)} wall was left out: the {(arm.Wall == Walls.Front && upper.Front is not null ? "open front" : "label or an opening")} of the bin above is in its place.");
        }
    }

    PlacedKnob? PlaceKnob()
    {
        var knob = Bin.Knob;
        if (knob.Kind is DrawerKnob.None or DrawerKnob.Notch) return null;
        if (Front is not null)
        {
            notes.Add("The knob was left out: the front is open.");
            return null;
        }
        double low = g.WallStart + 1, high = RimStart - 1, latch = g.Frame.LatchWidth / 2 + 1, most = g.StraightLength(Walls.Front) / 2 - 2;
        bool isWide = Knobs.IsWide(knob.Kind);
        double half = Knobs.Half(knob.Kind, knob.Size, high - low), halfWidth = isWide ? Math.Min(knob.Width / 2, most) : half;
        var taken = Openings.Where(o => o.Wall == Walls.Front).Select(o => o.Bounds).Concat(Catches.Where(c => c.Wall == Walls.Front).Select(c => new Rect2(c.Middle - latch, g.OutsideStart, 2 * latch, g.CatchHeight + 6)))
            .Concat(Arms.Where(a => a.Wall == Walls.Front && g.Frame.LatchKind != LatchKind.Snap).Select(a => new Rect2(a.Middle - latch, a.Root, 2 * latch, Bin.Height - a.Root))).ToList();
        if (Label is { Wall: Walls.Front } label) taken.Add(label.Taken);
        Rect2 At(double z) => new(-halfWidth, z - half, 2 * halfWidth, 2 * half);
        double from = low + half, to = high - half, wanted = knob.Middle > 0 ? Math.Clamp(knob.Middle, from, Math.Max(from, to)) : (low + high) / 2;
        // The free place that is closest to the wanted one
        var places = Enumerable.Range(0, 400).Select(k => wanted + (k + 1) / 2 * (k % 2 == 0 ? .5 : -.5)).Where(z => z >= from - 1e-6 && z <= to + 1e-6 && !taken.Any(t => Overlaps(t, At(z), 1)));
        if (halfWidth <= most && half >= 5 - 1e-6 && places.Any()) return new(knob.Kind, places.First(), half, halfWidth, At(places.First()));
        notes.Add("The knob was left out: there is no room for it beside what else is on the front.");
        return null;
    }

    List<PlacedRib> PlaceRibs()
    {
        var result = new List<PlacedRib>();
        double half = Bin.Ribs.Width / 2, bottom = g.OutsideStart + .3;
        foreach (var wall in FrameGeometry.EachWall)
        {
            double length = g.StraightLength(wall);
            if (Bin.Ribs.PerWall * (Bin.Ribs.Width + 1) > length) continue;
            for (int i = 0; i < Bin.Ribs.PerWall; i++)
            {
                double u = length * ((i + .5) / Bin.Ribs.PerWall - .5);
                double top = WallTop(wall, u - half, u + half);
                if (HingeArea(wall) is { } hinge && Overlaps(hinge.X, hinge.Right, u - half, u + half)) top = Math.Min(top, hinge.Y);
                var area = new Rect2(u - half, bottom, 2 * half, (top < RimStart ? top - 1 : RimStart + .5) - bottom);
                bool isTaken = area.Height < 2 * Bin.Ribs.Depth + 2 || Openings.Any(o => o.Wall == wall && Overlaps(o.Bounds, area, 1)) || IsUnderLabel(wall, area.Inflate(.5)) || wall == Walls.Front && Knob is not null && Overlaps(Knob.Area, area, 1) ||
                    g.LatchPositions(wall, catchBack).Any(l => Math.Abs(l - u) < half + g.Frame.LatchWidth / 2 + 1.5) || Arms.Any(a => a.Wall == wall && Math.Abs(a.Middle - u) < half + g.Frame.LatchWidth / 2 + 1.5);
                if (!isTaken) result.Add(new(wall, area));
            }
        }
        if (Bin.Ribs.PerWall > 0 && result.Count == 0) notes.Add("The ribs were left out: there is no free wall for them.");
        return result;
    }

    double InsideTop(double height) => height > 0 ? Math.Min(g.Frame.Floor + height, UsableTop) : UsableTop;

    List<PlacedPartition> PlacePartitions()
    {
        var result = new List<PlacedPartition>();
        foreach (var (p, index) in Bin.Partitions.Select((p, i) => (p, i)))
        {
            double offset = p.Position + g.Frame.Wall - (p.Run == Run.FrontToBack ? g.Frame.Width : g.Frame.Depth) / 2, top = InsideTop(p.Height);
            // Partitions from side to side end where the side walls do.
            if (p.Run == Run.LeftToRight && Front is not null) top = Math.Min(top, Front.EdgeHeight(g.Frame.Depth / 2 + offset - p.Thickness / 2));
            if (p.Run == Run.LeftToRight && Front?.Lid is { } lid) top = Math.Min(top, new[] { -.5, 0, .5 }.Min(q => lid.Limit(g.Frame.Depth / 2 + offset + q * p.Thickness)));
            if (top > g.WallStart + 1) result.Add(new(p.Run, offset, p.Thickness, top, index));
        }
        return result;
    }

    List<PlacedSlot> PlaceSlots()
    {
        var result = new List<PlacedSlot>();
        double slot = Bin.Slots.DividerThickness + SlotPlay, reach = slot / 2 + GuideWidth;
        foreach (var run in new[] { Run.LeftToRight, Run.FrontToBack })
        {
            if (!Bin.Slots.Has(run)) continue;
            if (Partitions.Any(p => p.Run != run))
            {
                notes.Add($"Slots for dividers from {(run == Run.LeftToRight ? "left to right" : "front to back")} were left out: a fixed partition is in their way.");
                continue;
            }
            // Offsets run to the right along one wall, and to the left along the one facing it.
            var (wall, facing) = run == Run.LeftToRight ? (Walls.Right, Walls.Left) : (Walls.Front, Walls.Back);
            double half = g.StraightLength(wall) / 2 - reach;
            // Dividers that cross must leave each other room.
            double pitch = Math.Max(Bin.Slots.Pitch, 2 * reach);
            int count = half < 0 ? 0 : (int)(2 * half / pitch + 1e-6) + 1, before = result.Count;
            for (int i = 0; i < count; i++)
            {
                double offset = (i - (count - 1) / 2.0) * pitch;
                // Dividers from side to side need side walls of full height.
                if (run == Run.LeftToRight && Front is not null && g.Frame.Depth / 2 + offset - reach < Math.Max(Front.Reach, Front.Lid?.TurnTo ?? 0)) continue;
                if (Partitions.Any(p => Math.Abs(p.Offset - offset) < reach + p.Thickness / 2)) continue;
                var guides = new[] { (Wall: wall, U: offset), (Wall: facing, U: -offset) }.Select(q => (q.Wall, q.U, Top: Math.Min(UsableTop, FreeTop(q.Wall, q.U - reach, q.U + reach, double.MaxValue) - .5))).ToList();
                if (guides.All(q => q.Top > g.WallStart + 6)) result.Add(new(run, offset, guides));
            }
            if (result.Count == before) notes.Add("There is no room for divider slots.");
        }
        return result;
    }

    double PlaceScoop()
    {
        if (Bin.ScoopRadius <= 0) return 0;
        double floor = g.Frame.Floor, smallest = g.WallStart - floor + 1;
        double largest = Math.Min(g.Frame.Depth / 2, FreeTop(Walls.Front, double.MinValue, double.MaxValue, UsableTop) - floor - 1);
        if (Slots.Any(s => s.Run == Run.FrontToBack)) notes.Add("The front ramp was left out: dividers from front to back need its place.");
        else if (largest < smallest) notes.Add("The front ramp was left out: the front wall is too low.");
        else return Math.Clamp(Bin.ScoopRadius, smallest, largest);
        return 0;
    }

    /// <summary>What else is on the walls, such as the hinge of a lid. Holes keep clear of it.</summary>
    public List<(Walls Wall, Rect2 Bounds)> Reserved { get; } = new();

    /// <summary>The holes of a wall, as (u, z).</summary>
    public List<Outline> WallHoles(Walls wall)
    {
        if (!Bin.Perforation.Walls.HasFlag(wall)) return new();
        double half = g.StraightLength(wall) / 2 - HoleMargin, low = g.WallStart + HoleMargin, high = (wall == Walls.Front ? WallTop(wall, 0, 0) : RimStart) - HoleMargin;
        if (wall == Walls.Front && ScoopRadius > 0) low = Math.Max(low, g.Frame.Floor + ScoopRadius + 1);
        var taken = Taken(wall);
        return HolePatterns.Fill(new(-half, low, 2 * half, high - low), Bin.Perforation, hole => !taken.Any(t => Overlaps(t, hole, 1.5)) && !IsCutAway(wall, hole.Inflate(HoleMargin)));
    }

    /// <summary>What is on a wall, as (u, z).</summary>
    List<Rect2> Taken(Walls wall)
    {
        double latch = g.Frame.LatchWidth / 2;
        var taken = Openings.Where(o => o.Wall == wall).Select(o => o.Bounds).Concat(Ribs.Where(r => r.Wall == wall).Select(r => r.Bounds)).ToList();
        if (Label?.Wall == wall) taken.Add(Label.Taken);
        if (wall == Walls.Front && Knob is not null) taken.Add(Knob.Area);
        taken.AddRange(Reserved.Where(r => r.Wall == wall).Select(r => r.Bounds));
        if (HingeArea(wall) is { } hinge) taken.Add(hinge);
        taken.AddRange(Catches.Where(c => c.Wall == wall).Select(c => new Rect2(c.Middle - latch, g.OutsideStart, 2 * latch, g.CatchHeight)));
        taken.AddRange(Arms.Where(a => a.Wall == wall).Select(a => new Rect2(a.Middle - latch, a.Root, 2 * latch, a.Start - a.Root)));
        return taken;
    }

    /// <summary>Adds the pattern of the walls. It goes around the corners and follows an extended front.</summary>
    public void AddPattern(TriangleMesh mesh)
    {
        const double beside = 2, arm = 8;
        var pattern = Bin.Pattern;
        if (!pattern.IsRelief) return;
        double width = g.Frame.Width, depth = g.Frame.Depth, corner = g.Frame.CornerRadius, latch = g.Frame.LatchWidth / 2 + beside, extension = Front?.Extension ?? 0;
        var loop = new WallLoop(width, depth, corner);
        var plain = loop.Plain(pattern.Faces).ToList();
        // The side walls get longer as the front leans, up to the first thing on them.
        double still = depth / 2;
        foreach (var (wall, side) in new[] { (Walls.Front, HingeSide.Front), (Walls.Right, HingeSide.Right), (Walls.Back, HingeSide.Back), (Walls.Left, HingeSide.Left) })
        {
            // Joints need the whole height of the sides, and neighbors are close to the corners.
            if (side is HingeSide.Left or HingeSide.Right && g.Frame.SideJoint != SideJoint.None) plain.Add(loop.Whole(side, true));
            if (Bin.Perforation.Walls.HasFlag(wall)) plain.Add(loop.Whole(side));
            var taken = Taken(wall);
            // Latches move in front of the wall, above and below where they are fixed.
            // Those of the bin below also do so where a catch gave way to something else.
            taken.AddRange(g.LatchPositions(wall, catchBack).Select(u => new Rect2(u - latch, 0, 2 * latch, g.OutsideStart + g.CatchHeight + arm)));
            taken.AddRange(Arms.Where(a => a.Wall == wall).Select(a => new Rect2(a.Middle - latch, a.Root - arm, 2 * latch, Bin.Height)));
            if (extension > 0 && side is HingeSide.Left or HingeSide.Right)
                foreach (var t in taken.ToList())
                {
                    double first = depth / 2 + (side == HingeSide.Right ? t.X : -t.Right) - 1;
                    if (first - corner >= 1.5 * extension) still = Math.Min(still, first);
                    // Too close to the front to stretch the pattern before it
                    else taken.Add(side == HingeSide.Right ? new(-depth / 2 + corner, -1e4, t.Right + depth / 2 - corner, 2e4) : new(t.X, -1e4, depth / 2 - corner - t.X, 2e4));
                }
            plain.AddRange(taken.Select(t => t with { X = loop.Middle(side) + t.X }));
        }
        double Leans(double y) => still - corner < 1 ? 0 : Math.Clamp((still - y) / (still - corner), 0, 1);
        double Top(double u)
        {
            if (Front is null) return RimStart - .2 - pattern.Top;
            double y = loop.At(u, 0).Y + depth / 2;
            return Math.Min(RimStart, y <= corner ? Front.Height : Front.EdgeHeight(y - extension * Leans(y))) - .2 - pattern.Top;
        }
        WallRelief.AddTo(mesh, pattern, loop, Math.Max(g.WallStart, g.OutsideStart) + pattern.Bottom, Top, plain, (u, z, distance) =>
        {
            var (x, y) = loop.At(u, distance);
            y += depth / 2;
            return new(x + width / 2, Front is null ? y : y - Front.Lean(z) * Leans(loop.At(u, 0).Y + depth / 2), z);
        });
    }

    /// <summary>The holes of the floor, as (x, y).</summary>
    public List<Outline> FloorHoles()
    {
        if (!Bin.Perforation.Floor) return new();
        var (width, depth) = (g.Frame.Width, g.Frame.Depth);
        double inset = g.FootInset + g.Frame.Wall + HoleMargin, front = ScoopRadius > 0 ? g.Frame.Wall + ScoopRadius + 1 : 0;
        return HolePatterns.Fill(new(inset, inset, width - 2 * inset, depth - 2 * inset), Bin.Perforation, hole =>
            hole.Y > front && g.IsWithin(hole.X, hole.Y, inset) && g.IsWithin(hole.Right, hole.Y, inset) && g.IsWithin(hole.X, hole.Bottom, inset) && g.IsWithin(hole.Right, hole.Bottom, inset) &&
            Partitions.All(p => p.Run == Run.FrontToBack
                ? !Overlaps(hole.X, hole.Right, width / 2 + p.Offset - p.Thickness / 2 - .8, width / 2 + p.Offset + p.Thickness / 2 + .8)
                : !Overlaps(hole.Y, hole.Bottom, depth / 2 + p.Offset - p.Thickness / 2 - .8, depth / 2 + p.Offset + p.Thickness / 2 + .8)));
    }
}
