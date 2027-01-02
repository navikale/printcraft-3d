using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>
/// The measures of a container without neck and lid. Its rim can rise from the front to the back, and its walls can lean
/// forward. Everything is measured upright: leaning is applied to the finished mesh.
/// </summary>
public sealed class OpenLayout
{
    public const double Bevel = 2, Play = .4, OuterEdge = .6;
    const double Softness = .1;

    readonly CanisterFrame f;
    readonly Func<double, double> rim;
    readonly double skin;
    readonly OpenLayout? outer;
    InnerHinge? turning;

    public OpenLayout(CanisterFrame frame, CanisterDesign design)
    {
        (f, Design, Edge) = (frame, design, OuterEdge);
        // The ring is set into the edge of the floor, so nothing gets into the way inside.
        double lowest = design.FrontHeight > 0 ? design.FrontHeight : design.Height;
        RingHeight = f.HasBaseRing && design is { Lean: 0, Feet.Count: 0 } && lowest * .4 >= 4 ? Math.Min(f.BaseRingHeight, lowest * .4 - 2) : 0;
        Floor = Math.Max(Math.Max(f.Floor, Feet.LeastFloor(design.Feet)), RingHeight > 0 ? RingHeight + Joint.RingDepth - .4 : 0);
        double round = Body.RoundOf(frame, design);
        if (RingHeight > 0 || round > 0) Edge = 0;
        Body = new(frame, design, 0, round);
        skin = Skin(f, design);
        double back = Body.Radius(-Body.Front, design.Height), front = Body.Radius(Body.Front, design.Height);
        rim = y => RimAt(design, y, -front, back);
        HasLid = f.IsOpen && design.RimLid is { IsUsed: true, Flip.IsUsed: false } && Conflicts.RimLid(design) is null;
        if (!HasLid || design.RimLid.Hinge is HingeSide.None || Conflicts.Hinge(f, design, design.RimLid.Hinge) is not null) return;
        if (design.RimLid.Latch.Kind != LidLatchKind.None && Conflicts.Latch(f, design, design.RimLid.Latch.Kind) is null) Latch = LatchOf(f, design, design.RimLid.Latch.Kind);
        // The knuckles hold on to the part of the wall that no pattern is cut into.
        Hinge = HingeOf(f, design);
    }

    OpenLayout(OpenLayout outer, CanisterFrame frame, Func<double, double> rim, double middle)
    {
        this.outer = outer;
        (f, this.rim, Middle, Base, Edge, skin) = (frame, rim, middle, outer.FloorTop + .1, Bevel + .2, frame.Wall);
        Design = new() { Name = $"{outer.Design.Name} inner bin", Height = outer.Design.Height, Pattern = new() { Kind = PatternKind.None }, Dividers = outer.Design.Inner.Dividers };
        Body = new(frame);
        Floor = f.Floor;
    }

    // ---- Hooks at the back

    const double UnderRim = .6;
    /// <summary>How far hooks begin below the rim, whose edge is broken, or below the hinge of the lid.</summary>
    internal static double HookDown(CanisterFrame f, CanisterDesign c) => HasBackHinge(f, c) ? HingeOf(f, c).Below + UnderRim : UnderRim;
    static bool HasBackHinge(CanisterFrame f, CanisterDesign c) => f.IsOpen && c.RimLid is { IsUsed: true, Flip.IsUsed: false, Hinge: HingeSide.Back } && Conflicts.RimLid(c) is null && Conflicts.Hinge(f, c, HingeSide.Back) is null;
    /// <summary>A deep lid before a wall, which can only open at its upper edge.</summary>
    internal static bool NeedsRaise(CanisterDesign c) => c is { RimLid: { IsUsed: true, Flip.IsUsed: false, Hinge: HingeSide.Back, Depth: > 0 }, Hooks: { IsAgainstWall: true, Kind: not HookKind.PlateAbove } };
    internal static double DepthOf(CanisterFrame f) => At(f, HingeSide.Back, 0).Y - At(f, HingeSide.Front, 0).Y;
    internal static WallHook HookOf(CanisterFrame f, CanisterDesign c, double lid)
    {
        double raised = Raised(c, HingeSide.Back), side = Math.Max(lid, Raised(c, HingeSide.Left));
        if (c.RimLid is { IsUsed: true, Hinge: HingeSide.Left or HingeSide.Right }) side += Math.Max(HingeOf(f, c).Reach, LatchOf(f, c, c.RimLid.Latch.Kind).Reach);
        var (length, recede) = Flat(f, HingeSide.Back);
        double down = HookDown(f, c), clear = HasBackHinge(f, c) ? HingeOf(f, c).Reach - raised + BackRoom.ToLean : 0;
        return new(c.Hooks, 2 * (Skin(f, c) - f.Wall / 2 + raised)) { Recede = recede, Room = new(length, At(f, HingeSide.Right, 0).X + side, down, Math.Max(0, lid - raised), c.Height - down - LowestHook(f, c)) { Clear = clear } };
    }
    /// <summary>How far down the back is upright and free.</summary>
    internal static double LowestHook(CanisterFrame f, CanisterDesign c) => f.HasBaseRing ? f.BaseRingHeight + 3 : Body.RoundOf(f, c) + 2;
    /// <summary>The hooks of a canister, no matter what is in their way.</summary>
    /// <param name="lid">How far a lid can stand out.</param>
    internal static (WallHook Shape, double[] Places, Func<double, double, double, V3> Place) FindHooks(CanisterFrame f, CanisterDesign c, double lid)
    {
        var (shape, raised) = (HookOf(f, c, lid), Raised(c, HingeSide.Back));
        var place = LidHinge.Place(HingeSide.Back, At(f, HingeSide.Back, c.Height - HookDown(f, c)));
        return (shape, shape.Places(Flat(f, HingeSide.Back).Length), (d, z, u) => place(d + raised, z, u));
    }

    // ---- A lid between the walls

    /// <summary>The lid that flips, no matter what is in its way.</summary>
    /// <param name="floor">Height of the floor, if it is not that of this container.</param>
    internal FlipLid FindFlip(double floor = 0)
    {
        double top = Design.Height - .8, r = Body.Radius(0, top);
        var inside = Enumerable.Range(0, 240).Select(i => Body.AngleAt(Body.Length * i / 240)).Select(a => (R: Wall(a, top), A: a)).Select(q => (q.R * Math.Cos(q.A), q.R * Math.Sin(q.A))).ToList();
        // Round walls fall back beside the pins.
        double y = 0;
        double At(double sign) => sign * Enumerable.Range(0, 720).Select(i => i * Math.PI / 360).Select(a => (R: Body.Radius(a, top), A: a)).Where(q => Math.Sign(Math.Cos(q.A)) == Math.Sign(sign) && Math.Abs(q.R * Math.Sin(q.A) - y) < Math.Max(1, r * .02)).Select(q => q.R * Math.Abs(Math.Cos(q.A))).DefaultIfEmpty(r).Max();
        var bounds = Polygons.Bounds(inside);
        y = bounds.Bottom - bounds.Height * Design.RimLid.Flip.Axis / 100;
        return new(Design.RimLid.Flip, inside, At(-1), At(1), top, Design.RimLid.Thickness, Math.Max(floor, FloorTop) + Math.Max(Bevel, Body.Round));
    }

    /// <summary>How deep the lid reaches into the container.</summary>
    public const double LidStep = 3;
    /// <summary>True if a lid lies on the rim.</summary>
    public bool HasLid { get; }
    /// <summary>The hinge of that lid. Null for a loose one.</summary>
    public LidHinge? Hinge { get; }
    /// <summary>What keeps the hinged lid closed. Null for nothing.</summary>
    public LidLatch? Latch { get; }
    public double[] LatchPlaces => Latch?.Places(Flat(f, Design.RimLid.Hinge.Opposite()).Length) ?? Array.Empty<double>();
    public Func<double, double, double, V3> LatchPlace => LidHinge.Place(Design.RimLid.Hinge.Opposite(), At(Design.RimLid.Hinge.Opposite()));
    internal static LidLatch LatchOf(CanisterFrame f, CanisterDesign c, LidLatchKind kind)
    {
        var side = c.RimLid.Hinge.Opposite();
        var (length, recede) = Flat(f, side);
        var design = c.RimLid.Latch with { Kind = kind };
        // On a curved wall, a latch is as wide as there is room.
        if (recede is not null) design = design with { Width = Math.Min(design.Width, Math.Max(16, length - 1.1)) };
        return LidLatch.Outside(design, c.RimLid.Depth > 0 ? DeepEdge : c.RimLid.Thickness, 2 * Skin(f, c) - f.Wall, Raised(c, side), Skin(f, c), Play)
            with { Recede = recede, Bent = recede is null ? null : Bent(f, side, c.Height), IsBetweenHalves = c.RimLid.Depth > 0 };
    }
    /// <summary>Height of the edge of a deep lid that latches hold on to.</summary>
    const double DeepEdge = 3;
    internal static LidHinge HingeOf(CanisterFrame f, CanisterDesign c) =>
        LidHinge.Outside(c.RimLid.Depth > 0 ? LidHinge.DeepLid : c.RimLid.Thickness, 2 * Skin(f, c) - f.Wall, Raised(c, c.RimLid.Hinge)) with { Recede = Flat(f, c.RimLid.Hinge).Recede, IsDeep = c.RimLid.Depth > 0, Raise = NeedsRaise(c) && Conflicts.Raised(f, c) is null ? LidHinge.RaiseOf(c.RimLid.Height) : 0, Round = RoundOfLid(f, c) };
    static double Raised(CanisterDesign c, HingeSide side) => c.Pattern is { IsRaised: true, IsRelief: true } p && (p.Faces != PatternFaces.FrontAndBack || side is HingeSide.Back or HingeSide.Front) ? p.Depth : 0;

    // ---- A deep lid, whose walls go on from those of the container

    public bool HasDeepLid => HasLid && Design.RimLid.Depth > 0;
    /// <summary>The upper end of the closed lid.</summary>
    public double LidTop => Design.Height + Design.RimLid.Height;
    /// <summary>The rounded edge around the top of a deep lid. 0 for a small bevel.</summary>
    public double LidRound => RoundOfLid(f, Design);
    internal static double RoundOfLid(CanisterFrame f, CanisterDesign c) => c.RimLid.Depth <= 0 || f.EdgeRadius <= 0 ? 0 : Math.Min(f.EdgeRadius, c.RimLid.Depth - 4);

    /// <summary>How far what is inside stays below the rim.</summary>
    public double Drop(double wanted) => HasLid || outer?.Design.Inner is { HasLid: true, IsLevel: true } ? Math.Max(wanted, Math.Max(LidStep + .6, Turning is { } hinge ? hinge.Shape.Below + Play : 0)) : wanted;
    /// <summary>The hinge of the lid of an inner bin. Null for a loose lid.</summary>
    public InnerHinge? Turning => outer is null ? null : turning ??= InnerHinge.Of(outer.Frame, outer.Design, this);
    public double[] HingePlaces => LidHinge.Places(Flat(f, Design.RimLid.Hinge).Length);
    /// <summary>The middle of the wall with the hinge, at the rim.</summary>
    public V3 HingeAt => At(Design.RimLid.Hinge);
    V3 At(HingeSide side) => At(f, side, Design.Height);
    static V3 At(CanisterFrame f, HingeSide side, double z)
    {
        double angle = AngleOf(side), r = Body.Outline(f, angle, 0, f.CornerRadius);
        return side switch { HingeSide.Back => new(0, r, z), HingeSide.Front => new(0, -r, z), HingeSide.Left => new(-r, 0, z), _ => new(r, 0, z) };
    }
    static double AngleOf(HingeSide side) => side switch { HingeSide.Back => Math.PI / 2, HingeSide.Front => -Math.PI / 2, HingeSide.Left => Math.PI, _ => 0 };
    static double Long(CanisterFrame f) => f.Shape == BodyShape.Rectangle ? f.Length : f.Size;
    /// <summary>Length of the flat part of a wall. 0 for shapes without one that is sure to be there.</summary>
    static double Straight(CanisterFrame f, HingeSide side) => f.Shape == BodyShape.Rectangle || f is { Shape: BodyShape.Polygon, Sides: 4 } ? (side is HingeSide.Back or HingeSide.Front ? Long(f) : f.Size) - 2 * f.CornerRadius : 0;

    /// <summary>The part of a side on which hinges and latches can be: a flat one, or one that falls back only a little.</summary>
    /// <returns>Its length, and how far a curved one falls back at a distance from its middle. That is null for a flat one.</returns>
    public static (double Length, Func<double, double>? Recede) Flat(CanisterFrame f, HingeSide side)
    {
        const double deepest = 4, step = .25;
        double straight = Straight(f, side);
        if (straight >= 2 * LidHinge.Half || f.Shape == BodyShape.Fluted) return (Math.Max(0, straight), null);
        double angle = AngleOf(side), middle = Body.Outline(f, angle, 0, f.CornerRadius);
        double Back(double u)
        {
            // The place of the outline straight behind a point beside the middle
            double low = 0, high = Math.PI / 2;
            for (int i = 0; i < 40; i++)
            {
                double a = (low + high) / 2;
                if (Body.Outline(f, angle + Math.Sign(u) * a, 0, f.CornerRadius) * Math.Sin(a) < Math.Abs(u)) low = a; else high = a;
            }
            return low > Math.PI / 2 - .01 ? double.MaxValue : middle - Body.Outline(f, angle + Math.Sign(u) * low, 0, f.CornerRadius) * Math.Cos(low);
        }
        double half = 0;
        while (Back(half + step) <= deepest && Back(-half - step) <= deepest) half += step;
        // Both ends of a side are alike, but for corners of polygons.
        return (2 * half, u => u == 0 ? 0 : Math.Max(0, Math.Max(Back(u), Back(-u))));
    }

    /// <summary>The place that follows a curved wall: distance out from it, height, and way along it.</summary>
    static Func<double, double, double, V3> Bent(CanisterFrame f, HingeSide side, double top)
    {
        var body = new Body(f);
        double start = body.Along(AngleOf(side));
        (double X, double Y) On(double way)
        {
            double a = body.AngleAt(start - way), r = Body.Outline(f, a, 0, f.CornerRadius);
            return (r * Math.Cos(a), r * Math.Sin(a));
        }
        return (d, z, u) =>
        {
            const double near = .2;
            var (at, a, b) = (On(u), On(u - near), On(u + near));
            double x = b.X - a.X, y = b.Y - a.Y, length = Math.Sqrt(x * x + y * y);
            // The way goes around to the right, so its left is outside.
            return new(at.X - d * y / length, at.Y + d * x / length, top + z);
        };
    }

    /// <summary>Thickness of the wall with what is cut into it.</summary>
    public static double Skin(CanisterFrame f, CanisterDesign design) =>
        f.Wall + PartMesher.Engraved(design) + (design.Pattern.Kind == PatternKind.None || Patterns.IsHoles(design.Pattern.Kind) || design.Pattern.IsRaised ? 0 : design.Pattern.Depth);

    public CanisterFrame Frame => f;
    public CanisterDesign Design { get; }
    public Body Body { get; }
    /// <summary>Height of the underside.</summary>
    public double Base { get; }
    /// <summary>Place of the middle from left to right.</summary>
    public double Middle { get; }
    /// <summary>Size of the bevel around the underside.</summary>
    public double Edge { get; }
    /// <summary>Height of the base ring. 0 for none.</summary>
    public double RingHeight { get; }
    /// <summary>How far the wall is set back for the base ring.</summary>
    public double Recess(double z) => RingHeight > 0 ? Math.Clamp(RingHeight + Joint.RingDepth - z, 0, Joint.RingDepth) : 0;
    /// <summary>Height at which the base ring ends, with the slope above it.</summary>
    public double RingEnd => RingHeight > 0 ? RingHeight + Joint.RingDepth : 0;
    /// <summary>Thickness of the floor, which is more than set if feet need it.</summary>
    public double Floor { get; }
    public double FloorTop => Base + Floor;
    public double Rim(double y) => rim(y);
    public double RimAtAngle(double angle, double radius) => rim(radius * Math.Sin(angle));
    /// <summary>The lowest place of the rim, which is at the front.</summary>
    public double LowestRim => rim(double.MinValue);

    /// <summary>The inside of the wall.</summary>
    public double Wall(double angle, double z) => Body.Inset(angle, z, skin + (z < FloorTop + Body.Round ? Body.InsideRounding(z - FloorTop) - Body.Rounding(Body.Round, z) : 0));
    public double Inside(double angle, double z) => Wall(angle, z) - (Body.Round > 0 ? 0 : Math.Max(0, Bevel - (z - FloorTop)));

    static double RimAt(CanisterDesign d, double y, double front, double back)
    {
        double low = d.FrontHeight > 0 ? d.FrontHeight : d.Height, rise = d.Height - low;
        y = Math.Clamp(y, front, back);
        if (rise < 1e-9) return d.Height;
        if (d.Lean <= 0)
        {
            double level = Math.Min(d.RimLevel, (back - front) * .4), t = Math.Clamp((y - front - level) / (back - front - 2 * level), 0, 1);
            if (level <= 0) return low + rise * t;
            // The rim bends softly into its slope.
            double steep = 1 / (1 - Softness), part = t < Softness ? steep * t * t / (2 * Softness) : t > 1 - Softness ? 1 - steep * (1 - t) * (1 - t) / (2 * Softness) : steep * (t - Softness / 2);
            return low + rise * part;
        }
        // Where the leaning wall passes through the plane between the front and the back of the rim
        double At(double local, double z) => local - LeanAt(d, z);
        double y0 = At(front, low), y1 = At(back, d.Height), from = low, to = d.Height;
        for (int i = 0; i < 40; i++)
        {
            double z = (from + to) / 2;
            if ((z - low) * (y1 - y0) < (At(y, z) - y0) * rise) from = z; else to = z;
        }
        return (from + to) / 2;
    }

    /// <summary>How far the walls have moved to the front at a height.</summary>
    public static double LeanAt(CanisterDesign d, double z) => d.Lean * Math.Pow(Math.Clamp(z / d.Height, 0, 1), 2);

    /// <summary>The bin that stands inside. Null without one, or if the corners of the container leave no room for its own.</summary>
    public OpenLayout? Inner()
    {
        if (Design.Inner.Side == InnerSide.None) return null;
        double corner = Math.Max(2, f.CornerRadius - skin - Play), free = f.Length / 2 - skin - Play, width = Math.Min(Math.Max(Design.Inner.Width, 2 * corner), 2 * free - 10);
        if (corner > width / 2) return null;
        var frame = f with { Length = width, Size = f.Size - 2 * skin - 2 * Play, CornerRadius = corner };
        double height = Design.Height;
        return new(this, frame, Design.Inner.IsLevel ? _ => height : rim, (Design.Inner.Side == InnerSide.Right ? 1 : -1) * (free - width / 2));
    }

    /// <summary>The way from the middle to the wall, along a line from left to right or from front to back.</summary>
    /// <param name="aside">Distance of the line from the middle.</param>
    /// <param name="hasBevel">False to go on into the bevel of the floor.</param>
    public double Reach(bool isAcross, int direction, double aside, double z, bool hasBevel)
    {
        double low = 0, high = Math.Max(f.Size, f.Length) + 10;
        for (int i = 0; i < 40; i++)
        {
            double at = (low + high) / 2, angle = isAcross ? Math.Atan2(aside, direction * at) : Math.Atan2(direction * at, aside);
            if (Math.Sqrt(at * at + aside * aside) < (hasBevel ? Inside(angle, z) : Wall(angle, z))) low = at; else high = at;
        }
        return low;
    }

    /// <summary>The volume below the rim, in cubic millimeters.</summary>
    public double Capacity()
    {
        const int angles = 120, steps = 24;
        double sum = 0;
        for (int k = 0; k < angles; k++)
            for (int i = 0; i < steps; i++)
            {
                double angle = 2 * Math.PI * k / angles, wall = Wall(angle, (FloorTop + LowestRim) / 2), r = wall * (i + .5) / steps;
                sum += Math.Max(0, RimAtAngle(angle, r) - FloorTop) * r * wall / steps * 2 * Math.PI / angles;
            }
        return sum + LidCapacity();
    }

    /// <summary>The space in a deep lid.</summary>
    public double LidCapacity()
    {
        if (!HasDeepLid) return 0;
        const int angles = 120;
        return Design.RimLid.Depth * Enumerable.Range(0, angles).Sum(k => Math.Pow(Wall(2 * Math.PI * k / angles, Design.Height), 2) * Math.PI / angles);
    }
}

public sealed partial class PartMesher
{
    /// <summary>A container with a free rim, together with its fixed dividers, tab and letters.</summary>
    public PartMesh Open(OpenLayout c)
    {
        var (design, body, pattern) = (c.Design, c.Body, c.Design.Pattern);
        double around = body.Length, lowest = c.LowestRim, edge = c.Base + c.Edge;
        bool hasHoles = Patterns.IsHoles(pattern.Kind), isUpright = Patterns.IsUpright(pattern.Kind);
        int cells = hasHoles || pattern.Kind is PatternKind.None or PatternKind.Rings ? 0 : Relief.Cells(around / (2 * Math.PI), pattern.Size);
        double cell = cells > 0 ? around / cells : pattern.Size, bottom = Math.Max(pattern.Bottom, Math.Max(Math.Max(edge, body.Round), c.RingEnd) + .2);
        // Without a plain part, the pattern goes on to the rim.
        double PatternTop(double rim) => pattern.Top > 0 ? rim - Math.Max(pattern.Top, 1) : double.MaxValue;
        bool hasPattern = !hasHoles && pattern.Kind != PatternKind.None && Math.Min(lowest, PatternTop(lowest)) - bottom > 2 * pattern.Depth + 1;
        var label = PlaceLabel(design, body, c.Base + Math.Max(c.RingEnd, body.Round) + 3, lowest - 3, lowest);
        var engraving = design.LabelStyle == LabelStyle.Engraved && label is { Spot: null } ? new Engraving(label.Outlines, design.LabelDepth) : null;
        var perforation = hasHoles ? new Perforation(pattern, around, LeastPoints(body), Math.Max(bottom, c.FloorTop + 2.2), lowest - Math.Max(pattern.Top, c.Hinge is { } hinge ? Math.Max(hinge.Below, c.Latch?.Below ?? 0) + 1 : 2)) : null;
        if (perforation is { IsPossible: false }) perforation = null;

        double Outside(double angle, double z)
        {
            double r = body.Radius(angle, z) - c.Recess(z);
            return engraving is null ? Patterned(angle, z, r) : engraving.Cut(body.FromFront(angle), z, Patterned(angle, z, r), hasPattern && !pattern.IsRaised ? r - pattern.Depth : r);
        }
        double Patterned(double angle, double z, double r)
        {
            if (!hasPattern || z <= bottom || engraving is null && label is not null && label.IsNear(body.FromFront(angle), z, 2.5)) return r;
            double depth = Shown(pattern, body, cells, cell, angle, z), limit = Math.Min(z - bottom, pattern.Top > 0 ? PatternTop(c.RimAtAngle(angle, r)) - z : double.MaxValue);
            return limit <= 0 ? r : r + Math.Clamp(depth, -limit, limit);
        }

        // Rings are level up to here, and take on the slope of the rim above.
        double level = Math.Max(perforation?.To ?? 0, edge + (lowest - edge) * .5);
        double Place(double angle, double radius, double nominal) => nominal <= level ? nominal : level + (nominal - level) / (lowest - level) * (c.RimAtAngle(angle, radius) - level);
        (double, double) Out(double angle, double nominal)
        {
            double z = Place(angle, body.Radius(angle, design.Height), nominal);
            return (Outside(angle, z), z);
        }
        (double, double) In(double angle, double nominal)
        {
            double z = Place(angle, c.Wall(angle, design.Height), nominal);
            return (c.Inside(angle, z), z);
        }

        int points = Points(hasPattern ? cells : 0, body, pattern.Kind);
        var solid = new GridSolid(engraving is null ? Angles(body, perforation?.Columns ?? points) : Finer(body, points, engraving.Bounds));
        void Ring(Func<double, (double, double)> at, double nominal) => solid.Ring(at, body.PhaseAt(nominal));
        bool isCurved = design.Form != BodyForm.Straight || body.Twist != 0 || design.Lean > 0;
        double stretch = Math.Max(1, (design.Height - level) / Math.Max(1, lowest - level)), last = lowest - Edge;
        IEnumerable<double> Steps(double step)
        {
            for (double z = edge + step; z < last - .2; z += z < level ? step : step / stretch) yield return z;
        }

        if (c.Edge > 0) Ring(a => (body.Radius(a, 0) - c.Edge, c.Base), 0);
        var heights = new SortedSet<double> { edge, level, last };
        if (c.RingHeight > 0) heights.UnionWith(new[] { c.RingHeight, c.RingEnd });
        if (isCurved) heights.UnionWith(Steps(2));
        heights.UnionWith(RoundSteps(body.Round));
        if (hasPattern)
        {
            foreach (double share in new[] { 0, .25, .5, 1 }) heights.Add(bottom + share * pattern.Depth);
            if (pattern.Top > 0) heights.UnionWith(Steps(1));
            if (!isUpright || label is not null && engraving is null)
                heights.UnionWith(Steps(Patterns.Step(pattern.Kind, cell)));
        }
        if (engraving is not null) AddFiner(heights, engraving.Bounds, edge, last);
        int outside = 0, inside = 0;
        if (perforation is not null)
        {
            heights.RemoveWhere(z => z > perforation.From - .01 && z < perforation.To + .01);
            heights.UnionWith(new[] { perforation.From, perforation.To });
        }
        double before = double.MinValue;
        foreach (double z in heights)
        {
            if (z - before < 1e-3 || z > last) continue;
            if (z == perforation?.From) outside = solid.Count;
            Ring(a => Out(a, z), z);
            before = z;
        }

        // The rim, with its edges broken on both sides
        Ring(a =>
        {
            double r = Outside(a, c.RimAtAngle(a, body.Radius(a, design.Height)) - Edge) - Edge * .6;
            return (r, c.RimAtAngle(a, r));
        }, lowest);
        Ring(a =>
        {
            double r = c.Wall(a, design.Height) + Edge * .6;
            return (r, c.RimAtAngle(a, r));
        }, lowest);

        var inner = new SortedSet<double> { last, level, c.FloorTop, c.FloorTop + OpenLayout.Bevel };
        if (isCurved) inner.UnionWith(Steps(2).Where(z => z > c.FloorTop));
        inner.UnionWith(RoundSteps(body.Round).Select(z => c.FloorTop + z));
        if (perforation is not null)
        {
            inner.RemoveWhere(z => z > perforation.From - .01 && z < perforation.To + .01);
            inner.UnionWith(new[] { perforation.From, perforation.To });
        }
        foreach (double z in inner.Reverse())
        {
            if (z < c.FloorTop || z > last) continue;
            if (z == perforation?.To) inside = solid.Count;
            Ring(a => In(a, z), z);
        }
        if (perforation is not null)
            solid.Replace(outside, inside, (into, first) =>
            {
                int columns = perforation.Columns;
                perforation.AddTo(into, first + outside * columns, first + (outside + 1) * columns, first + inside * columns, first + (inside + 1) * columns, (x, z) =>
                {
                    double angle = body.AngleAt(x) + body.PhaseAt(z), cos = Math.Cos(angle), sin = Math.Sin(angle), r = body.Radius(angle, z), s = c.Inside(angle, z);
                    return (new(r * cos, r * sin, z), new(s * cos, s * sin, z));
                }, (x, z, radius) => IsOnFace(pattern, body, x, z, radius) && !(c.Base == 0 && IsAtHook(body, body.AngleAt(x), z, radius)) && label?.IsNear(body.FromFront(body.AngleAt(x) + body.PhaseAt(z)), z, 1.5 + radius) != true);
            });

        foreach (var (x, y) in Feet.Places(f, design)) solid.Open(x, y, Feet.Opening(design.Feet, c.Base, c.FloorTop), isThrough: design.Feet.Mount != FootMount.Peg);
        var mesh = new TriangleMesh();
        solid.AddTo(mesh, isTube: false);
        // An inner bin stands within another one.
        (PartMesh Placed, TriangleMesh Printed)? key = null;
        bool isJoined = c.Base > 0 || AddJoints(ref mesh, design, body, Math.Max(Math.Max(c.Edge, body.Round), c.RingEnd) + .4, Sides.JointEnd(c), out key, highest: flat => Math.Min(c.Rim(-flat), c.Rim(flat)) - 1.2);
        if (design.Dividers is { IsUsed: true, IsSeparate: false }) AddDividers(mesh, c);
        if (design.TabLength > 0)
        {
            double half = f.Length / 2 - f.CornerRadius, from = f.Size / 2 - f.Wall, to = f.Size / 2 + design.TabLength, round = Math.Min(8, Math.Min(half, design.TabLength) / 3);
            var plate = new Outline { (-half, from), (half, from) };
            foreach (var (x, start) in new[] { (half - round, 0.0), (round - half, Math.PI / 2) })
                plate.AddRange(Enumerable.Range(0, 9).Select(k => start + k * Math.PI / 16).Select(a => (x + round * Math.Cos(a), to - round + round * Math.Sin(a))));
            double top = design.Height - .05;
            Solids.Prism(mesh, plate, null, (x, y, z) => new(x, y, z), top - Math.Min(design.TabThickness, design.Height / 2), top);
        }
        if (design.ScrewHoles > 0) MountPlate.AddTo(mesh, c);
        AddHinge(mesh, c);
        c.Turning?.AddTo(mesh);
        if (Flip is { } flip && c.Base == 0) mesh = flip.Prepared(mesh);
        if (c.Base == 0) AddHooks(mesh);
        var (textStart, plated) = AddLabel(mesh, body, design, label, () => Leaned(mesh, design));
        return new(mesh, textStart) { IsJoined = isJoined, Key = key, Holes = perforation?.Holes ?? 0, Label = plated };
    }

    /// <summary>The hooks of the canister that is built. Null for none.</summary>
    internal (WallHook Shape, double[] Places, Func<double, double, double, V3> Place)? Hooks { get; init; }
    /// <summary>Its lid between the walls. Null for another one.</summary>
    internal FlipLid? Flip { get; init; }

    void AddHooks(TriangleMesh mesh)
    {
        if (Hooks is { } hooks) foreach (double u in hooks.Places) hooks.Shape.AddToWall(mesh, hooks.Place, u);
    }

    /// <summary>True if a hole would be behind a hook.</summary>
    bool IsAtHook(Body body, double angle, double z, double radius)
    {
        if (Hooks is not { } hooks || Math.Sin(angle) <= 0) return false;
        double x = body.Radius(angle, z) * Math.Cos(angle), top = hooks.Place(0, 0, 0).Z;
        return hooks.Places.SelectMany(hooks.Shape.Blocks).Any(b => z + radius > top + b.From - 1 && z - radius < top + b.To + 1 && Math.Abs(x - b.U) < b.Half + radius + .5);
    }

    /// <summary>What a wall has for a lid that turns.</summary>
    static void AddHinge(TriangleMesh mesh, OpenLayout c)
    {
        if (c.Hinge is { } hinge) foreach (double u in c.HingePlaces) hinge.AddToWall(mesh, LidHinge.Place(c.Design.RimLid.Hinge, c.HingeAt), u);
        foreach (double u in c.LatchPlaces) c.Latch!.AddToWall(mesh, c.LatchPlace, u);
    }

    /// <summary>Loose dividers, as one part that is put in from above.</summary>
    public PartMesh Dividers(OpenLayout c)
    {
        var mesh = new TriangleMesh();
        AddDividers(mesh, c);
        return new(Leaned(mesh, c.Design), mesh.Vertices.Count);
    }

    /// <summary>An insert with plates around the middle.</summary>
    public PartMesh Insert(OpenLayout c)
    {
        var (plates, top) = RoundPlates(c);
        return Insert(c.Design, plates, c.FloorTop + .1, top);
    }

    /// <summary>The plates of that insert, which can be moved.</summary>
    public static IEnumerable<InsideItem> MovablePlates(OpenLayout c) => Movable(RoundPlates(c).Plates, c.FloorTop + .1);

    static (List<RoundPlate> Plates, Func<double, double> Top) RoundPlates(OpenLayout c)
    {
        double middle = (c.FloorTop + c.LowestRim) / 2;
        double Room(double angle) => new[] { c.FloorTop + OpenLayout.Bevel, middle, c.LowestRim }.Concat(RoundSteps(c.Body.Round).Select(z => c.FloorTop + z)).Min(z => c.Wall(angle, z) + Math.Max(0, OpenLayout.Bevel - (z - c.FloorTop)));
        double Top(double angle) => c.RimAtAngle(angle, Room(angle) * .8) - c.Drop(Math.Max(1, c.Design.Dividers.Drop));
        return (Plates(c.Design, c.FloorTop + .1, Top, Room), Top);
    }

    /// <summary>The lid of an inner bin. It rests on the rim, and a step keeps it in place.</summary>
    public PartMesh InnerLid(OpenLayout c, InnerBin inner)
    {
        const double step = 3;
        double top = c.Rim(0);
        Outline Around(double inset) => Angles(c.Body, 160).Select(a => (R: Body.Outline(c.Frame, a, inset, Math.Max(.5, c.Frame.CornerRadius - inset)), A: a)).Select(q => (q.R * Math.Cos(q.A), q.R * Math.Sin(q.A))).ToList();
        var mesh = new TriangleMesh();
        var below = Around(c.Frame.Wall + OpenLayout.Play);
        var outline = Around(0);
        if (c.Turning is { } hinge)
        {
            hinge.AddToLid(mesh);
            (outline, below) = (hinge.Cut(outline, 0, false), hinge.Cut(below, OpenLayout.Play, true));
        }
        var plate = new LidPlate(inner.LidFinish, below, text);
        plate.AddTo(mesh, outline, (x, y, z) => new(x, y, z), top, top + inner.LidThickness);
        Solids.Upright(mesh, below, plate.Through, top - step, top + .4);
        return new(mesh, mesh.Vertices.Count);
    }

    /// <summary>The panel of a lid that flips.</summary>
    public TriangleMesh FlipLid(FlipLid flip, RimLid lid) => flip.Panel(lid.Finish, text);

    /// <summary>The lid of an open container. A step keeps it in place.</summary>
    public PartMesh RimLid(OpenLayout c)
    {
        if (c.HasDeepLid) return DeepLid(c);
        var (lid, top) = (c.Design.RimLid, c.Design.Height);
        Outline Around(Func<double, double> radius) => Enumerable.Range(0, 400).Select(i => c.Body.AngleAt(c.Body.Length * i / 400) + c.Body.PhaseAt(top)).Select(a => (radius(a) * Math.Cos(a), radius(a) * Math.Sin(a))).ToList();
        var mesh = new TriangleMesh();
        // The wall can change its place over the height of the step.
        Outline Below(double play) => Around(a => Enumerable.Range(0, 4).Min(k => c.Wall(a, top - k * OpenLayout.LidStep / 3)) - play);
        // Ridges need the same gap all along a wall.
        var below = c.Latch is { Kind: LidLatchKind.Snap } && Outlines.Offset(Below(0), OpenLayout.Play) is { Count: >= 3 } even ? even : Below(OpenLayout.Play);
        var plate = new LidPlate(lid.Finish, below, text);
        if (c.Hinge is { } hinge) foreach (double u in c.HingePlaces) hinge.AddToLid(mesh, LidHinge.Place(lid.Hinge, c.HingeAt), u);
        foreach (double u in c.LatchPlaces) c.Latch!.AddToLid(mesh, c.LatchPlace, u);
        plate.AddTo(mesh, Around(a => c.Body.Radius(a, top)), (x, y, z) => new(x, y, z), top, top + lid.Thickness);
        Solids.Upright(mesh, below, plate.Through, top - OpenLayout.LidStep, top + .4);
        return new(mesh, mesh.Vertices.Count);
    }

    /// <summary>A deep lid. Its walls and their pattern go on from those of the container, and a step inside keeps it in place.</summary>
    PartMesh DeepLid(OpenLayout c)
    {
        const double step = 1.2, frame = 3;
        var (lid, body, pattern, low, high) = (c.Design.RimLid, c.Body, c.Design.Pattern, c.Design.Height, c.LidTop);
        double ceiling = high - lid.Thickness, around = body.Length, turn = body.PhaseAt(low), round = c.LidRound;
        int cells = !pattern.IsRelief || pattern.Kind == PatternKind.Rings ? 0 : Relief.Cells(around / (2 * Math.PI), pattern.Size);
        double cell = cells > 0 ? around / cells : pattern.Size, from = low + (pattern.Top > 0 ? Math.Max(pattern.Top, 1) : 0), to = high - Math.Max(Math.Max(pattern.Bottom, round), Edge) - .2;
        bool hasPattern = pattern.IsRelief && to - from > 2 * pattern.Depth + 1;
        double Rounded(double z) => round > 0 ? Body.Rounding(round, high - z) : Math.Max(0, Edge - (high - z));
        double Outside(double angle, double z)
        {
            double r = body.Inset(angle, low, Rounded(z));
            if (!hasPattern || z < from || z >= to) return r;
            double limit = Math.Min(pattern.Top > 0 ? z - from : double.MaxValue, to - z);
            return r + Math.Clamp(Shown(pattern, body, cells, cell, angle, z), -limit, limit);
        }
        // Around the ceiling, the inside is rounded as well.
        double skin = OpenLayout.Skin(f, c.Design), soft = Math.Max(1, round);
        double Inside(double angle, double z) => body.Inset(angle, low, skin + (round > 0 ? Body.Rounding(round, ceiling - z) : Math.Max(0, soft - (ceiling - z))));

        var solid = new GridSolid(Angles(body, Points(hasPattern ? cells : 0, body, pattern.Kind)).Select(a => a + turn).ToArray());
        double play = OpenLayout.Play, slant = c.Hinge?.Slant(OpenLayout.LidStep, OpenLayout.DepthOf(f)) ?? 0;
        solid.Ring(a => (body.Inset(a, low, skin + play + step + slant), low - OpenLayout.LidStep));
        solid.Ring(a => (body.Inset(a, low, skin + play + slant), low - OpenLayout.LidStep));
        solid.Ring(a => (body.Inset(a, low, skin + play), low));
        solid.Ring(a => (Outside(a, low + Edge) - Edge * .6, low));
        var heights = new SortedSet<double> { low + Edge, high };
        if (hasPattern)
        {
            foreach (double share in new[] { 0, .25, .5, 1 }) heights.UnionWith(new[] { from + share * pattern.Depth, to - share * pattern.Depth });
            if (!Patterns.IsUpright(pattern.Kind))
            {
                double rise = Patterns.Step(pattern.Kind, cell);
                for (double z = Math.Ceiling(from / rise) * rise; z < to; z += rise) heights.Add(z);
            }
        }
        heights.UnionWith((round > 0 ? RoundSteps(round) : new[] { Edge }).Select(z => high - z));
        double last = double.MinValue;
        Func<double, double, double> wall = Outside;
        foreach (double z in heights)
        {
            if (z < low + Edge - 1e-6 || z - last < 1e-3) continue;
            solid.Ring(wall, z);
            last = z;
        }
        // The middle of the top is a plate of its own.
        Outline Around(double inset) => Enumerable.Range(0, 400).Select(i => body.AngleAt(around * i / 400) + turn).Select(a => (R: body.Inset(a, low, Rounded(high) + inset), A: a)).Select(q => (q.R * Math.Cos(q.A), q.R * Math.Sin(q.A))).ToList();
        solid.Ring(a => (body.Inset(a, low, Rounded(high) + frame), high));
        solid.Ring(a => (body.Inset(a, low, Rounded(high) + frame), ceiling));
        foreach (double z in (round > 0 ? RoundSteps(round) : new[] { 0, soft })) solid.Ring(a => (Inside(a, ceiling - z), ceiling - z));
        solid.Ring(a => (body.Inset(a, low, skin), low + play + step + .3));
        solid.Ring(a => (body.Inset(a, low, skin + play + step), low + .3));

        var mesh = new TriangleMesh();
        solid.AddTo(mesh, isTube: true);
        new LidPlate(lid.Finish, Around(frame), text).AddTo(mesh, Around(frame - .6), (x, y, z) => new(x, y, z), ceiling, high);
        if (c.Hinge is { } hinge) foreach (double u in c.HingePlaces) hinge.AddToLid(mesh, LidHinge.Place(lid.Hinge, c.HingeAt), u);
        foreach (double u in c.LatchPlaces) c.Latch!.AddToLid(mesh, c.LatchPlace, u);
        return new(mesh, mesh.Vertices.Count);
    }

    /// <summary>True if a fixed divider stands over a screw for a foot.</summary>
    public static bool CoversScrews(OpenLayout c)
    {
        if (c.Design is not { Feet: { Count: > 0, Mount: not FootMount.Peg }, Dividers: { IsUsed: true, IsSeparate: false } }) return false;
        double reach = (Feet.ScrewHead + c.Design.Dividers.Thickness) / 2;
        return Plates(c).Plates.Any(p => Feet.Places(c.Frame, c.Design).Any(q => Math.Abs((p.IsAcross ? q.Y : q.X) - p.At) < reach));
    }

    /// <summary>Where the dividers are, from left to right or from front to back.</summary>
    static (List<(bool IsAcross, double At, int Index)> Plates, Rect2 Space) Plates(OpenLayout c)
    {
        var grid = c.Design.Dividers;
        double middle = (c.FloorTop + c.LowestRim) / 2, left = -c.Reach(true, -1, 0, middle, false), right = c.Reach(true, 1, 0, middle, false), front = -c.Reach(false, -1, 0, middle, false), back = c.Reach(false, 1, 0, middle, false);
        // An inner bin takes up one side.
        if (c.Inner() is { } inner)
        {
            if (inner.Middle > 0) right = inner.Middle - inner.Frame.Length / 2 - 2 * OpenLayout.Play;
            else left = inner.Middle + inner.Frame.Length / 2 + 2 * OpenLayout.Play;
        }
        var rows = Enumerable.Range(1, grid.Rows - 1).Select(k => (true, front + (back - front) * Shares.At(grid.RowsAt, grid.Rows, k), k));
        return (rows.Concat(Enumerable.Range(1, grid.Columns - 1).Select(k => (false, left + (right - left) * Shares.At(grid.ColumnsAt, grid.Columns, k), k))).ToList(), Rect2.Between((left, front), (right, back)));
    }

    /// <summary>The dividers, which can be moved.</summary>
    /// <param name="group">1 for those of an inner bin.</param>
    public static IEnumerable<InsideItem> Movable(OpenLayout c, int group)
    {
        var grid = c.Design.Dividers;
        if (!grid.IsUsed) yield break;
        var (plates, space) = Plates(c);
        double middle = (c.FloorTop + c.LowestRim) / 2, half = grid.Thickness / 2;
        foreach (bool isAcross in new[] { true, false })
        {
            var own = plates.Where(p => p.IsAcross == isAcross).ToList();
            var (from, length) = isAcross ? (space.Y, space.Height) : (space.X, space.Width);
            var rooms = InsideItem.Rooms(own.ConvertAll(p => (p.At, grid.Thickness)), from, from + length);
            foreach (var ((_, at, index), room) in own.Zip(rooms))
            {
                double first = -c.Reach(isAcross, -1, at, middle, false), last = c.Reach(isAcross, 1, at, middle, false);
                if (isAcross) (first, last) = (Math.Max(first, space.X), Math.Min(last, space.Right));
                if (last - first < 3) continue;
                double top = Math.Max(c.Rim(isAcross ? at : first), c.Rim(isAcross ? at : last)) - c.Drop(grid.Drop);
                yield return InsideItem.Divider(new(0, InsidePart.Divider, group, isAcross, index), isAcross ? new(first, at - half, last - first, 2 * half) : new(at - half, first, 2 * half, last - first), c.FloorTop, top, (at - from) / length, length, room.Before, room.After)
                    with { Lean = z => OpenLayout.LeanAt(c.Design, z) };
            }
        }
    }

    void AddDividers(TriangleMesh mesh, OpenLayout c)
    {
        const double corner = 4;
        var grid = c.Design.Dividers;
        bool isLoose = grid.IsSeparate;
        double beside = grid.Thickness / 2, low = c.FloorTop + (isLoose ? .1 : -Math.Min(.4, c.Floor / 2)), middle = (c.FloorTop + c.LowestRim) / 2, bite = isLoose ? -OpenLayout.Play : Math.Min(.6, c.Frame.Wall / 2);
        double from = double.MinValue, to = double.MaxValue;
        if (c.Inner() is { } inner)
        {
            if (inner.Middle > 0) to = inner.Middle - inner.Frame.Length / 2 - 2 * OpenLayout.Play;
            else from = inner.Middle + inner.Frame.Length / 2 + 2 * OpenLayout.Play;
        }
        foreach (var (isAcross, at, _) in Plates(c).Plates) Plate(isAcross, at);

        void Plate(bool isAcross, double at)
        {
            if (new[] { -1, 1 }.Any(d => c.Reach(isAcross, d, at, middle, false) < 1)) return;
            double End(int direction, double z)
            {
                double Free(double aside) => c.Reach(isAcross, direction, aside, z, isLoose);
                double end = direction * (Math.Min(Free(at - beside), Free(at + beside)) + bite);
                return isAcross ? Math.Clamp(end, from, to) : end;
            }
            double first = End(-1, middle), length = End(1, middle) - first;
            if (length < 3) return;
            // Along the plate, with more points in the corners that are rounded
            double round = isLoose ? Math.Min(corner, length / 4) : 0;
            var shares = new SortedSet<double>(Enumerable.Range(0, 25).Select(i => i / 24.0));
            if (round > 0) foreach (double s in new[] { .08, .3, .6, 1 }) shares.UnionWith(new[] { s * round / length, 1 - s * round / length });
            var stations = shares.ToList();
            double Top(double share)
            {
                double y = isAcross ? at - beside : first + share * length, d = Math.Min(share, 1 - share) * length;
                double top = c.Rim(y) - c.Drop(grid.Drop) - (d < round ? round - Math.Sqrt(Math.Max(0, round * round - (round - d) * (round - d))) : 0);
                return Math.Max(top, low + 4);
            }
            double[] near = c.Body.Round > 0 ? RoundSteps(c.Body.Round).ToArray() : new[] { 0, 1, 2.2 };
            int rows = near.Length + (c.Design.Lean > 0 || c.Design.Form != BodyForm.Straight ? 30 : 4);
            // The ends of the plate follow the walls.
            var ends = new Dictionary<double, (double First, double Last)>();
            V3 At(int side, int i, int j)
            {
                double top = Top(stations[i]), z = j < near.Length ? low + near[j] : low + near[^1] + (top - low - near[^1]) * (j - near.Length + 1) / (rows - near.Length);
                if (!ends.TryGetValue(z, out var end)) ends[z] = end = (End(-1, Math.Max(z, c.FloorTop)), End(1, Math.Max(z, c.FloorTop)));
                double along = end.First + (end.Last - end.First) * stations[i], aside = at + side * beside;
                return isAcross ? new(along, aside, z) : new(aside, along, z);
            }
            GridSolid.Slab(mesh, stations.Count, rows, At);
        }
    }

    static TriangleMesh Leaned(TriangleMesh mesh, CanisterDesign design)
    {
        if (design.Lean <= 0) return mesh;
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            mesh.Vertices[i] = v with { Y = v.Y - OpenLayout.LeanAt(design, v.Z) };
        }
        return mesh;
    }
}
