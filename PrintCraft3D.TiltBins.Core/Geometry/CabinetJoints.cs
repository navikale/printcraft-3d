using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Domain;

namespace PrintCraft3D.TiltBins.Geometry;

/// <summary>Where a cabinet stands on another one. The fronts are flush.</summary>
/// <param name="Left">Of what both have in common, as is the right end and the depth.</param>
public sealed record Contact(int Upper, int Lower, double Left, double Right, double Depth);

/// <summary>A joint at a side of a cabinet.</summary>
/// <param name="Z">Its middle, in the whole arrangement.</param>
/// <param name="Low">The stretch that is free for a flat wall, and the upper end of it.</param>
/// <param name="Depth">What both neighbors have in common.</param>
/// <param name="IsOnBed">False if one of them is deeper, so that the joint begins with a slope.</param>
public sealed record SidePlace(int Unit, bool IsRight, double Z, double Low, double High, double Depth, bool IsOnBed);

/// <summary>
/// The joints that all tools have, for cabinets: what holds them on each other, and to the left and the right. Everything runs from the back to the
/// front, because cabinets are printed on their backs. Neighbors may differ in size, so a joint belongs to a pair of them.
/// </summary>
public static class CabinetJoints
{
    public const double High = 1.8, Half = 3, Slope = 1.2, Corner = TiltLayout.Corner;
    internal const double ClickAt = 6, ClickHold = .3, Dent = .55, DentHalf = 1.7, FrontWall = 2, BackWall = 2;
    /// <summary>Spring arms at the back, and the catches they hook over.</summary>
    internal const double Catch = 2, Grip = 1.2, Tab = 5, Root = 5, ArmBelow = 13, ArmWidth = 24, CatchLow = .5;
    internal const double Hook = CatchLow + Catch + 1.2, ArmInner = Catch + .3, ArmOuter = ArmInner + (ArmBelow + Hook) / 9;
    const double Close = .5;

    static bool HasStack(TiltProject p) => p.Units.Any(u => u.IsOnTop);
    internal static double Deep(TiltProject p) => High + p.Joints.StackLink.Play;
    internal static double PocketRadius(SideLink link) => (link.MagnetDiameter + link.Play) / 2;

    /// <summary>What the joint needs below the floor and above the ceiling.</summary>
    public static (double Below, double Above) Thickness(TiltProject p) => !HasStack(p) ? (0, 0) : p.Joints.Stacked switch
    {
        StackJoint.Magnets => (p.Joints.StackLink.MagnetThickness + .2, p.Joints.StackLink.MagnetThickness + 1.2),
        StackJoint.Keys => (Deep(p), Deep(p) + 1.4),
        _ => (Deep(p), 0)
    };

    // ---- On each other

    public static IReadOnlyList<Contact> Contacts(TiltProject p) => Contacts(p, Arrangement.Of(p));
    static List<Contact> Contacts(TiltProject p, IReadOnlyList<Spot> spots) => (from a in spots
        from b in spots
        where a.Index != b.Index && a.Base > 0 && Math.Abs(a.Base - b.Base - p.Units[b.Index].Height) < .01
        let left = Math.Max(a.Left, b.Left)
        let right = Math.Min(a.Left + p.Units[a.Index].Width, b.Left + p.Units[b.Index].Width)
        where right - left > .01
        select new Contact(a.Index, b.Index, left, right, Math.Min(p.Units[a.Index].Depth, p.Units[b.Index].Depth))).ToList();

    /// <summary>Middles of the rails or grooves: two, or one where there is less room.</summary>
    internal static double[] Rails(Contact c)
    {
        double middle = (c.Left + c.Right) / 2, flat = (c.Right - c.Left) / 2 - Corner, wide = Half + Slope + .8;
        return flat * .4 >= wide ? new[] { middle - flat * .6, middle + flat * .6 } : flat >= wide ? new[] { middle } : Array.Empty<double>();
    }

    internal static List<(double X, double Y)> Magnets(Contact c, SideLink link)
    {
        double middle = (c.Left + c.Right) / 2, flat = (c.Right - c.Left) / 2 - Corner, r = PocketRadius(link), aside = flat - r - .5;
        var across = aside >= r + 1 ? new[] { middle - aside, middle + aside } : flat >= r + .5 ? new[] { middle } : Array.Empty<double>();
        var along = c.Depth - 12 - 2 * r >= 2 * r + 2 ? new[] { r + 6, c.Depth - r - 6 } : new[] { c.Depth / 2 };
        return across.SelectMany(x => along.Select(y => (x, y))).ToList();
    }

    /// <summary>Where the grooves of keys end. Longer keys would not stand safely while printing.</summary>
    internal static double KeyEnd(Contact c) => Math.Min(50, c.Depth - BackWall - 4);

    static bool IsAligned(TiltProject p, Contact c)
    {
        var (a, b) = (p.Units[c.Upper], p.Units[c.Lower]);
        return Math.Abs(a.Width - b.Width) < .01 && Math.Abs(a.Depth - b.Depth) < .01 && Math.Abs(c.Right - c.Left - a.Width) < .01;
    }

    static bool HasMounting(TiltProject p) => p.Units.Any(u => u.Hooks.Kind != HookKind.None);

    /// <summary>What does not go with a kind of joint between cabinets that stand on each other.</summary>
    public static string? StackObstacle(TiltProject p, StackJoint joint)
    {
        switch (joint)
        {
            case StackJoint.Snap: return "Cabinets have no rim that could snap. Rails that click do the same.";
            case StackJoint.SwingLever or StackJoint.Pin: return "Cabinets are printed on their backs, where its lugs would hang in the air. Choose spring arms.";
        }
        var contacts = Contacts(p);
        if (joint == StackJoint.SpringArm)
        {
            if (HasMounting(p)) return "Cabinets with a mounting are printed standing, where spring arms would hang in the air.";
            return contacts.All(c => IsAligned(p, c)) ? null : "Spring arms need units of the same width and depth, exactly on each other.";
        }
        var narrow = contacts.FirstOrDefault(c => joint == StackJoint.Magnets ? Magnets(c, p.Joints.StackLink).Count == 0 : Rails(c).Length == 0);
        return narrow is null ? null : $"{p.Units[narrow.Upper].Name} and {p.Units[narrow.Lower].Name} share too little width for it.";
    }

    static bool HasArms(TiltProject p) => p.Joints.Stacked == StackJoint.SpringArm && HasStack(p);

    // ---- Side by side

    static bool HasSides(TiltProject p) => p.Joints.Sides != SideJoint.None;
    internal static SideRail Rail(TiltProject p) => new(p.Joints.SideLink, HasArms(p) ? ArmOuter + 2 : 0, p.Units.Min(u => u.Wall));
    /// <summary>Between the sides of neighbors.</summary>
    public static double Distance(TiltProject p) => HasSides(p) ? Rail(p).Distance : Close + (HasArms(p) ? 2 * (ArmOuter + 2) : 0);

    /// <summary>What is free at a side of a unit, above what the bin turns on.</summary>
    static (double Low, double High) FreeSide(TiltProject p, TiltUnit u) =>
        (Thickness(p).Below + u.Floor + TiltLayout.FloorGap + TiltLayout.Round + (u.Pivot == TiltPivot.Pins ? 3.2 : 1.8 + TiltLayout.Stud + TiltLayout.SlotPlay) + .6, u.Height - (HasArms(p) ? ArmBelow + Root + .5 : 1));

    /// <summary>Magnets of a cabinet that is printed standing get a slope below their pads.</summary>
    internal static double SlopeBelow(TiltProject p, TiltUnit u) => u.Hooks.Kind != HookKind.None && p.Joints.SideLink is { Kind: SideJointKind.Magnets, HasFlatWall: false } ? Rail(p).Pad + u.Wall - TiltLayout.Inner + .5 : 0;

    /// <summary>The joints at the sides, and the pairs of neighbors that have no room for one. A unit without a neighbor pairs with itself.</summary>
    public static (IReadOnlyList<SidePlace> Places, IReadOnlyList<(int Left, int Right)> Missing) Sides(TiltProject p)
    {
        var (places, missing) = (new List<SidePlace>(), new List<(int, int)>());
        if (!HasSides(p)) return (places, missing);
        var spots = Arrangement.Of(p);
        var rail = Rail(p);
        double distance = rail.Distance;
        void Join(int a, int b, bool atRight, bool atLeft)
        {
            var (left, right) = (p.Units[a], p.Units[b]);
            var (freeA, freeB) = (FreeSide(p, left), FreeSide(p, right));
            double low = Math.Max(spots[a].Base + freeA.Low, spots[b].Base + freeB.Low), high = Math.Min(spots[a].Base + freeA.High, spots[b].Base + freeB.High);
            double least = low + SideRail.Half + Math.Max(SlopeBelow(p, left), SlopeBelow(p, right)), most = high - SideRail.Half;
            double middle = (Math.Max(spots[a].Base, spots[b].Base) + Math.Min(spots[a].Base + left.Height, spots[b].Base + right.Height)) / 2, depth = Math.Min(left.Depth, right.Depth);
            bool isOnBed = Math.Abs(left.Depth - right.Depth) < .01;
            if (least > most || depth - Corner < rail.LeastLength(isOnBed, left.Wall))
            {
                missing.Add((a, b));
                return;
            }
            double z = Math.Clamp(middle, least, most);
            if (atRight) places.Add(new(a, true, z, low, high, depth, isOnBed));
            if (atLeft) places.Add(new(b, false, z, low, high, depth, isOnBed));
        }
        bool SameHeight(Spot a, Spot b) => a.Base < b.Base + p.Units[b.Index].Height - .01 && b.Base < a.Base + p.Units[a.Index].Height - .01;
        foreach (var a in spots)
        {
            double end = a.Left + p.Units[a.Index].Width;
            var beside = spots.Where(b => b.Index != a.Index && SameHeight(a, b)).ToList();
            foreach (var b in beside.Where(b => Math.Abs(b.Left - end - distance) < .01)) Join(a.Index, b.Index, true, true);
            if (p.Joints.HasPlainEnds) continue;
            // The ends of the row are for further cabinets.
            bool atRight = p.Joints.Sides.HasRight() && !beside.Any(b => b.Left > a.Left), atLeft = p.Joints.Sides.HasLeft() && !beside.Any(b => b.Left < a.Left);
            if (atRight || atLeft) Join(a.Index, a.Index, atRight, atLeft);
        }
        return (places, missing);
    }

    /// <summary>What does not go with a kind of joint between neighbors.</summary>
    public static string? SideObstacle(TiltProject p, SideJointKind kind)
    {
        if (kind != SideJointKind.Magnets && HasMounting(p)) return "Cabinets with a mounting are printed standing, where rails and slots at the sides would hang in the air. Choose magnets.";
        var tried = p with { Joints = p.Joints with { SideLink = p.Joints.SideLink with { Kind = kind }, Sides = p.Joints.Sides == SideJoint.None ? SideJoint.Both : p.Joints.Sides } };
        return Sides(tried).Missing is { Count: > 0 } none ? Lacking(tried, none[0]) : null;
    }

    internal static string Lacking(TiltProject p, (int Left, int Right) pair) => pair.Left == pair.Right ? $"{p.Units[pair.Left].Name} is too low or not deep enough for it."
        : $"{p.Units[pair.Left].Name} and {p.Units[pair.Right].Name} share too little height or depth for it.";

    public static string? FlatObstacle(TiltProject p) => HasArms(p) ? "The latches between units on each other stand out at the sides." : null;

    // ---- What to do with the parts

    public static string? StackGuide(TiltProject p) => !HasStack(p) ? null : p.Joints.Stacked switch
    {
        StackJoint.Loose => "Put the cabinets on each other, so that the ridges stand in the grooves.",
        StackJoint.SpringArm => "Press each cabinet down onto the one below until the latches at the back click. Pull the tabs outwards to release it.",
        StackJoint.RailClick => "Slide each cabinet onto the rails of the one below from behind, until it clicks.",
        StackJoint.Keys => "Put the cabinets on each other and push the keys into the grooves between them from the front, until they click.",
        StackJoint.Magnets => $"Glue a magnet of {p.Joints.StackLink.MagnetDiameter:0.##} x {p.Joints.StackLink.MagnetThickness:0.##} mm into every pocket between the cabinets. All magnets in tops must show the same pole, and those in undersides the other one.",
        _ => "Slide each cabinet onto the rails of the one below from behind, until the fronts are flush."
    };
}

/// <summary>Adds the joints of one unit to its cabinet, whose middle of the front is at X = 0 and Y = 0.</summary>
sealed class JointMesher
{
    const double Overlap = .3;
    /// <param name="From">Distance from the front.</param>
    /// <param name="Profile">From left to right, as distances from the middle and depths.</param>
    sealed record Cut(double X, double From, double To, (double X, double Deep)[] Profile);

    readonly TiltProject p;
    readonly TiltUnit unit;
    readonly V3 at;
    readonly double play, deep;
    readonly StackJoint joint;
    readonly List<Contact> below, above;
    readonly List<SidePlace> sides;

    public JointMesher(TiltProject project, int index)
    {
        (p, unit, at) = (project, project.Units[index], TiltModelBuilder.PlaceOf(project, index));
        (joint, play, deep) = (p.Joints.Stacked, p.Joints.StackLink.Play, CabinetJoints.Deep(p));
        var contacts = CabinetJoints.StackObstacle(p, joint) is null || joint is not (StackJoint.SpringArm or StackJoint.Snap or StackJoint.SwingLever or StackJoint.Pin) ? CabinetJoints.Contacts(p) : Array.Empty<Contact>();
        Contact Here(Contact c) => c with { Left = c.Left - at.X, Right = c.Right - at.X };
        below = contacts.Where(c => c.Upper == index).Select(Here).ToList();
        above = contacts.Where(c => c.Lower == index).Select(Here).ToList();
        IsCovered = CabinetJoints.Contacts(p).Any(c => c.Lower == index);
        bool fits = p.Joints.SideLink.Kind == SideJointKind.Magnets || p.Units.All(u => u.Hooks.Kind == HookKind.None);
        sides = fits ? CabinetJoints.Sides(p).Places.Where(s => s.Unit == index).ToList() : new();
    }

    /// <summary>Something stands on it, so its top is plain.</summary>
    public bool IsCovered { get; }
    public int MagnetsInPlates => joint == StackJoint.Magnets ? below.Concat(above).Sum(c => CabinetJoints.Magnets(c, p.Joints.StackLink).Count) : 0;
    double Width => unit.Width / 2;

    // ---- Underside and top

    IEnumerable<Cut> Cuts(Contact c)
    {
        double half = CabinetJoints.Half + play, wide = half + CabinetJoints.Slope, back = c.Depth - CabinetJoints.BackWall, click = CabinetJoints.ClickAt, dent = CabinetJoints.DentHalf, deeper = deep + CabinetJoints.Dent;
        var ridge = new[] { (-wide, 0.0), (-half, deep), (half, deep), (wide, 0) };
        var plain = new[] { (-half, 0.0), (-wide, deep), (wide, deep), (half, 0) };
        var clicked = new[] { (-half, 0.0), (-wide, deep), (-wide, deeper), (wide, deeper), (wide, deep), (half, 0) };
        foreach (double x in CabinetJoints.Rails(c))
        {
            if (joint is StackJoint.Loose or StackJoint.SpringArm) yield return new(x, CabinetJoints.FrontWall, back, ridge);
            else if (joint == StackJoint.Rail) yield return new(x, 0, back, plain);
            else
            {
                yield return new(x, 0, click - dent, plain);
                yield return new(x, click - dent, click + dent, clicked);
                yield return new(x, click + dent, joint == StackJoint.Keys ? CabinetJoints.KeyEnd(c) : back, plain);
            }
        }
    }

    /// <summary>A plate with grooves in its underside or its top.</summary>
    /// <param name="from">The height of the side with the grooves.</param>
    /// <param name="to">The height of the other side.</param>
    void AddGrooved(TriangleMesh mesh, Outline body, List<Cut> cuts, double from, double to)
    {
        double flat = Width - TiltLayout.Corner, depth = unit.Depth;
        foreach (int side in new[] { -1, 1 }) Solids.Upright(mesh, Outlines.Clip(body, new(side < 0 ? -Width : flat - Overlap, 0, TiltLayout.Corner + Overlap, depth))[0], null, Math.Min(from, to), Math.Max(from, to));
        void Piece(IEnumerable<Cut> open, double start, double end)
        {
            var edge = open.OrderBy(c => c.X).SelectMany(c => c.Profile.Select(q => (c.X + q.X, from + Math.Sign(to - from) * q.Deep))).Prepend((-flat, from)).Append((flat, from)).Append((flat, to)).Append((-flat, to)).ToList();
            if (to < from) edge.Reverse();
            Solids.FrontToBack(mesh, edge, null, start, end);
        }
        var ends = cuts.SelectMany(c => new[] { c.From, c.To }).Append(0).Append(depth).OrderBy(y => y).ToList();
        ends = ends.Where((y, i) => i == 0 || y - ends[i - 1] > 1e-6).ToList();
        for (int i = 0; i + 1 < ends.Count; i++)
        {
            double middle = (ends[i] + ends[i + 1]) / 2;
            Piece(cuts.Where(c => c.From < middle && c.To > middle), ends[i], ends[i + 1]);
            // Pieces only touch, so another one reaches into both, with all that is cut out of either.
            if (i > 0) Piece(cuts.Where(c => c.From < ends[i] + Overlap && c.To > ends[i] - Overlap).GroupBy(c => c.X).Select(g => g.MaxBy(c => c.Profile.Max(q => q.Deep))!), ends[i] - Overlap, ends[i] + Overlap);
        }
    }

    IEnumerable<(Outline, double)[]> Pockets(List<Contact> contacts, int way) => contacts.SelectMany(c => CabinetJoints.Magnets(c, p.Joints.StackLink))
        .Select(m => new[] { (Shapes.Circle(m.X, way * m.Y, CabinetJoints.PocketRadius(p.Joints.StackLink)), p.Joints.StackLink.MagnetThickness + .1) });

    /// <summary>The floor of the cabinet, with what holds it on the one below.</summary>
    public void AddFloor(TriangleMesh mesh, Outline body, double top)
    {
        if (joint == StackJoint.Magnets && below.Count > 0) Shapes.Levels(mesh, new (double, IReadOnlyList<Outline>)[] { (0, new[] { body }), (top, new[] { body }) }, Pockets(below, 1), (x, y, z) => new(x, y, z));
        else if (joint != StackJoint.Magnets && below.SelectMany(Cuts).ToList() is { Count: > 0 } cuts) AddGrooved(mesh, body, cuts, 0, top);
        else Solids.Upright(mesh, body, null, 0, top);
        if (joint == StackJoint.SpringArm && below.Count > 0) AddToSides(mesh, new() { (-Bite, CabinetJoints.CatchLow), (0, CabinetJoints.CatchLow), (CabinetJoints.Catch, CabinetJoints.CatchLow + CabinetJoints.Catch), (CabinetJoints.Catch, CabinetJoints.CatchLow + CabinetJoints.Catch + 1), (-Bite, CabinetJoints.CatchLow + CabinetJoints.Catch + 1) }, ArmFrom + .5);
    }

    /// <summary>The top of a cabinet that carries another one.</summary>
    public void AddTop(TriangleMesh mesh, Outline body, double ceiling)
    {
        double top = unit.Height;
        if (joint == StackJoint.Magnets && above.Count > 0) Shapes.Levels(mesh, new (double, IReadOnlyList<Outline>)[] { (0, new[] { Shapes.Mirrored(body) }), (top - ceiling, new[] { Shapes.Mirrored(body) }) }, Pockets(above, -1), (x, y, h) => new(x, -y, top - h));
        else if (joint == StackJoint.Keys && above.SelectMany(Cuts).ToList() is { Count: > 0 } cuts) AddGrooved(mesh, body, cuts, top, ceiling);
        else Solids.Upright(mesh, body, null, ceiling, top);
        if (joint is StackJoint.Magnets or StackJoint.Keys) return;
        foreach (var contact in above) foreach (double x in CabinetJoints.Rails(contact)) AddRail(mesh, contact, x);
        if (joint != StackJoint.SpringArm || above.Count == 0) return;
        double start = top - CabinetJoints.ArmBelow, hook = top + CabinetJoints.Hook, tip = CabinetJoints.Catch - CabinetJoints.Grip, inner = CabinetJoints.ArmInner, outer = CabinetJoints.ArmOuter;
        AddToSides(mesh, new()
        {
            (-Bite, start - CabinetJoints.Root), (outer, start - CabinetJoints.Root), (outer, hook + 2), (outer + 2, hook + 4), (outer + 2, hook + CabinetJoints.Tab), (outer + .5, hook + CabinetJoints.Tab),
            (inner, hook + 2.4), (tip, hook + .8), (tip, hook), (inner, hook), (inner, start), (-Bite, start)
        }, ArmFrom);
    }

    /// <summary>How far things at the sides reach into the wall, behind the sunken pattern.</summary>
    double Bite => unit.Wall - TiltLayout.Inner + .5;
    double ArmFrom => unit.Depth - Math.Min(CabinetJoints.ArmWidth, unit.Depth * .6);

    /// <param name="section">Seen from the front, with the distance from the right side.</param>
    void AddToSides(TriangleMesh mesh, Outline section, double from)
    {
        Solids.FrontToBack(mesh, section.ConvertAll(q => (Width + q.X, q.Y)), null, from, unit.Depth);
        Solids.FrontToBack(mesh, section.ConvertAll(q => (-Width - q.X, q.Y)), null, from, unit.Depth);
    }

    void AddRail(TriangleMesh mesh, Contact c, double x)
    {
        double top = unit.Height, end = c.Depth - CabinetJoints.BackWall - play;
        bool isRidge = joint is StackJoint.Loose or StackJoint.SpringArm;
        List<V3> Ring(double share, double y)
        {
            double foot = isRidge ? CabinetJoints.Half + CabinetJoints.Slope : CabinetJoints.Half, tip = CabinetJoints.Half + (isRidge ? CabinetJoints.Slope * (1 - share) : CabinetJoints.Slope * share), up = top + CabinetJoints.High * share;
            return new() { new(x - foot, y, top - Overlap), new(x + foot, y, top - Overlap), new(x + foot, y, top), new(x + tip, y, up), new(x - tip, y, up), new(x - foot, y, top) };
        }
        double front = isRidge ? CabinetJoints.FrontWall + play : 0;
        // On a deeper cabinet, a rail begins above the print bed, so it grows by 45°.
        var rings = new List<List<V3>>();
        if (c.Depth < unit.Depth - .01) rings.Add(Ring(.03, end));
        rings.Add(Ring(1, end - (rings.Count > 0 ? CabinetJoints.High : 0)));
        rings.Add(Ring(1, front));
        Solids.Loft(mesh, rings);
        if (joint == StackJoint.RailClick) AddBump(mesh, x, top + CabinetJoints.High, 1);
    }

    /// <param name="way">1 if it points up, -1 for down.</param>
    void AddBump(TriangleMesh mesh, double x, double z, int way)
    {
        double at = CabinetJoints.ClickAt, high = way * (play + CabinetJoints.ClickHold);
        Solids.LeftToRight(mesh, new() { (at - 1.9, z - way * .5), (at - 1.9, z), (at - .4, z + high), (at + .4, z + high), (at + 1.9, z), (at + 1.9, z - way * .5) }, null, x - CabinetJoints.Half, x + CabinetJoints.Half);
    }

    /// <summary>The keys that are pushed in from the front, between this cabinet and those on it.</summary>
    public IEnumerable<TriangleMesh> StackKeys()
    {
        if (joint != StackJoint.Keys) yield break;
        foreach (var c in above)
            foreach (double x in CabinetJoints.Rails(c))
            {
                var mesh = new TriangleMesh();
                double z = unit.Height, half = CabinetJoints.Half, wide = half + CabinetJoints.Slope, high = CabinetJoints.High;
                Solids.FrontToBack(mesh, new() { (x - wide, z - high), (x + wide, z - high), (x + half, z), (x + wide, z + high), (x - wide, z + high), (x - half, z) }, null, .2, CabinetJoints.KeyEnd(c) - play);
                AddBump(mesh, x, z + high, 1);
                AddBump(mesh, x, z - high, -1);
                yield return mesh;
            }
    }

    // ---- Sides

    /// <summary>Adds the joints at the sides.</summary>
    /// <returns>The loose keys at the right side, in their places and as they are printed.</returns>
    public (TriangleMesh Cabinet, List<(TriangleMesh Placed, TriangleMesh Printed)> Keys) WithSides(TriangleMesh mesh)
    {
        var keys = new List<(TriangleMesh, TriangleMesh)>();
        if (sides.Count == 0) return (mesh, keys);
        var rail = CabinetJoints.Rail(p);
        double slope = CabinetJoints.SlopeBelow(p, unit);
        foreach (var s in sides)
        {
            double z = s.Z - at.Z, to = s.Depth - TiltLayout.Corner;
            V3 Place(double u, double d, double along) => s.IsRight ? new(Width + d, s.Depth - along, z - u) : new(-Width - d, s.Depth - along, z + u);
            if (rail.IsFlat)
            {
                double low = s.Low - s.Z, high = s.High - s.Z;
                int end = mesh.Vertices.Count;
                mesh = rail.WithFlatSide(mesh, ref end, 0, to, to, s.IsOnBed, s.IsRight ? (-high, -low) : (low, high), Place, -Bite);
                continue;
            }
            double start = rail.AddTo(mesh, s.IsRight, 0, to, s.IsOnBed, Place, _ => -Bite);
            if (slope > 0)
            {
                double under = z - SideRail.Half, back = s.Depth - (s.IsOnBed ? 0 : rail.Pad + Bite);
                var wedge = new Outline { (Width - Bite, under - slope), (Width + rail.Pad, under), (Width + rail.Pad, under + Overlap), (Width - Bite, under + Overlap) };
                Solids.FrontToBack(mesh, s.IsRight ? wedge : wedge.ConvertAll(q => (-q.X, q.Y)), null, TiltLayout.Corner, back);
            }
            if (s.IsRight && rail.HasKeys) keys.Add((rail.Key(start, to, Place), rail.PrintedKey(start, to)));
        }
        return (mesh, keys);
    }

    /// <summary>How many magnets go into the sides.</summary>
    public int MagnetsInSides => p.Joints.SideLink.Kind == SideJointKind.Magnets ? sides.Sum(s => CabinetJoints.Rail(p).MagnetCount(0, s.Depth - TiltLayout.Corner, s.IsOnBed, -Bite)) : 0;
}
