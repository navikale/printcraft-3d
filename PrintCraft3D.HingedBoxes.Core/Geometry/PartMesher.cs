using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Geometry;

/// <summary>Builds the parts of a box where they belong when it is closed. Every part is made of closed solids that may reach into each other.</summary>
public sealed class PartMesher
{
    const double Overlap = .8, TextHeight = .8;

    readonly BoxLayout c;
    readonly HingedBox b;
    readonly ITextOutlines text;

    public PartMesher(BoxLayout layout, ITextOutlines text) => (c, b, this.text) = (layout, layout.Box, text);

    /// <summary>The left and the right side of the base are for joints with neighbors.</summary>
    public bool HasJoinedSides { get; init; }

    // ---- Base and lid

    /// <summary>The base, or the lid above it.</summary>
    /// <param name="textStart">First vertex of the lettering.</param>
    public TriangleMesh Half(bool isLid, out int textStart)
    {
        double top = isLid ? c.LidTop : c.BaseTop;
        // Heights are measured from the outer face of each half.
        double Z(double height) => isLid ? c.Top - height : height;
        var mesh = new TriangleMesh();
        Shell(mesh, top, isLid);
        var shell = mesh;
        // What belongs to hinges and latches is built with the hinges at the back, and then turned to their side.
        mesh = new();
        if (isLid && b.Lid.Overhang > 0) AddGrips(mesh);
        Outline Side(IEnumerable<(double Y, double H)> points, int side) => points.Select(q => (side * q.Y, Z(q.H))).ToList();
        Outline Hole(double y, double height, double radius) => Outlines.Ellipse(new(y - radius, Z(height) - radius, 2 * radius, 2 * radius), 32);
        double free = b.Screw / 2 + .2, tight = b.Screw / 2 - .15;

        var knuckle = c.IsRaised ? isLid ? RaisedKnuckle().ToList() : Arm(c.HingeZ + c.KnuckleRadius, true) : Side(Knuckle(top), 1);
        foreach (var hinge in c.Hinges)
        {
            double third = hinge.Width / 3;
            for (int i = -1; i <= 1; i++)
            {
                if (i == 0 != isLid) continue;
                double middle = hinge.Middle + i * third, half = third / 2 - (i == 0 ? BoxLayout.Play / 2 : 0);
                // The screw bites into the knuckle that is farthest from its head.
                var hole = Hole(c.HingeY, isLid ? c.Top - c.HingeZ : c.HingeZ, i == -hinge.Side ? tight : free);
                Solids.LeftToRight(mesh, knuckle, new[] { hole }, middle - half, middle + half);
            }
            // A plate between the arms stiffens them, below the knuckle of the lid.
            double high = c.HingeZ - 1.1 * c.KnuckleRadius - .4;
            if (c.IsRaised && !isLid && high > top + 1) Solids.LeftToRight(mesh, Arm(high, false), null, hinge.Middle - third / 2 - .2, hinge.Middle + third / 2 + .2);
            if (b.HasBracketRibs && !c.IsRaised) foreach (int i in new[] { -1, 1 }) Rib(hinge.Middle + i * third, 1);
        }
        if (c.Latch is { } simple)
            foreach (var latch in c.Latches)
                if (isLid) simple.AddToLid(mesh, c.LatchPlace, latch.Middle);
                else simple.AddToWall(mesh, c.LatchPlace, latch.Middle);
        double drop = isLid ? c.PivotDrop : c.CatchDrop;
        var ear = Side(Ear(top, drop), -1);
        if (c.LatchKind == LidLatchKind.Lever) foreach (var latch in c.Latches)
            foreach (int i in new[] { -1, 1 })
            {
                double middle = latch.Middle + i * (latch.Width / 2 + BoxLayout.Play + BoxLayout.Bracket / 2);
                Solids.LeftToRight(mesh, ear, new[] { Hole(-c.LatchY, top - drop, i == -latch.Side ? tight : free) }, middle - BoxLayout.Bracket / 2, middle + BoxLayout.Bracket / 2);
                if (b.HasBracketRibs) Rib(middle, -1);
            }

        // Ribs on both sides beside the hinges. A label at the front takes their place there.
        double straight = c.Away - 2 * b.CornerRadius, width = Math.Min(b.RibWidth, straight / Math.Max(1, b.SideRibs) * .8);
        for (int i = 0; i < b.SideRibs; i++)
            foreach (int side in new[] { -1, 1 })
            {
                if (b.HasLabel && b.HingeSide == (side < 0 ? HingeSide.Left : HingeSide.Right)) continue;
                double middle = ((i + .5) / b.SideRibs - .5) * straight;
                if (Ridge(c.Along / 2, top, isLid) is { } ridge) Solids.FrontToBack(mesh, ridge.Select(q => (side * q.X, Z(q.Y))).ToList(), null, middle - width / 2, middle + width / 2);
            }
        void Rib(double middle, int side)
        {
            if (Ridge(c.Away / 2, top, isLid) is { } ridge) Solids.LeftToRight(mesh, ridge.Select(q => (side * q.X, Z(q.Y))).ToList(), null, middle - BoxLayout.Bracket / 2, middle + BoxLayout.Bracket / 2);
        }

        if (b.Pattern.IsRelief) AddPattern(mesh, isLid, top, width);
        var turned = HingedModelBuilder.Transformed(mesh, c.Turn);
        mesh = shell;
        mesh.Append(turned);
        if (!isLid && c.Hooks is { } hooks) foreach (double u in hooks.Places) hooks.Shape.AddToWall(mesh, hooks.Place, u);
        if (!isLid && b.Insert.Kind == InsertKind.Compartments) AddCompartments(mesh);
        textStart = mesh.Vertices.Count;
        if (!isLid && b.LabelStyle == LabelStyle.Insert && LabelSpot() is { } plate)
        {
            // The holder stands out as far as the rim, so the plate gets in from above.
            double wall = b.Depth / 2 + b.Wall, reach = HolderOut - wall;
            var around = LabelHolder.Around(plate);
            bool isBent = IsBent(plate);
            Solids.Sweep(mesh, new() { (around.Y - reach, -reach - .3), (around.Bottom, -reach - .3), (around.Bottom, 0), (around.Y, 0), (around.Y - reach, -reach) }, (z, h, u) => OnHolder(u, z, h), around.X, around.Right, isBent ? (int)Math.Ceiling(around.Width / LabelHolder.Piece) : 1);
            LabelHolder.AddTo(mesh, plate, OnHolder, isBent);
            textStart = mesh.Vertices.Count;
        }
        else if (!isLid && b is { LabelStyle: LabelStyle.Raised, HasLooseLetters: false } && LabelArea() is { } area)
            foreach (var (outline, holes) in Lettering.Grouped(Lettering.Fitted(text.Outline(b.Label), area)))
                Solids.FrontToBack(mesh, outline, holes, -b.Depth / 2 - b.Wall - TextHeight, -b.Depth / 2 - b.Wall + .3);
        return mesh;
    }

    /// <summary>The pattern of the walls, as if the hinges were at the back. It goes on across the seam.</summary>
    /// <param name="rib">Width of the ribs beside the hinges.</param>
    void AddPattern(TriangleMesh mesh, bool isLid, double top, double rib)
    {
        double low = (isLid ? b.Bevel : c.WallStart) + b.Pattern.Bottom, high = c.FlareStart(top) - b.Pattern.Top;
        if (high - low < 3) return;
        var loop = new WallLoop(c.Along + 2 * b.Wall, c.Away + 2 * b.Wall, b.CornerRadius + b.Wall);
        var taken = new List<Rect2>();
        foreach (var side in new[] { HingeSide.Back, HingeSide.Front, HingeSide.Left, HingeSide.Right })
        {
            // Where that side is on the finished box
            var faces = c.Turn(side switch { HingeSide.Back => new(0, 1, 0), HingeSide.Front => new(0, -1, 0), HingeSide.Left => new(-1, 0, 0), _ => new(1, 0, 0) });
            bool isFront = faces.Y < -.5, isAcross = Math.Abs(faces.X) > .5;
            // Joints need the whole height, and neighbors are close to the corners.
            if (isAcross && (b.Pattern.Faces == PatternFaces.FrontAndBack || HasJoinedSides && !isLid)) taken.Add(loop.Whole(side, true));
            double half = loop.Half(side), middle = loop.Middle(side);
            var spans = side switch
            {
                HingeSide.Back => c.Hinges.Select(h => (h.Middle, Half: h.Width / 2 + .5)),
                HingeSide.Front when c.LatchKind == LidLatchKind.Lever => c.Latches.Select(l => (l.Middle, Half: (l.Width + BoxLayout.Beside) / 2)),
                HingeSide.Front when c.Latch is { IsOutside: true } latch => c.Latches.Select(l => (l.Middle, Half: latch.Half + .5)),
                HingeSide.Front => Array.Empty<(double, double)>(),
                _ => Enumerable.Range(0, b.HasLabel && isFront ? 0 : b.SideRibs).Select(i => (Middle: ((i + .5) / b.SideRibs - .5) * 2 * half, Half: rib / 2))
            };
            // Seen from outside, the way to the right is that of X only at the front.
            int way = side == HingeSide.Back ? -1 : 1;
            taken.AddRange(spans.Select(s => new Rect2(middle + way * s.Item1 - s.Item2, 0, 2 * s.Item2, c.Top)));
            if (!isFront || isLid || !b.HasLabel) continue;
            if (b.LabelStyle == LabelStyle.Insert && LabelSpot() is { } plate)
            {
                // The holder grows out of the wall below the plate.
                var around = LabelHolder.Around(plate);
                double below = HolderOut - b.Depth / 2 - b.Wall + 1;
                taken.Add(new(middle + around.X, around.Y - below, around.Width, around.Height + below));
            }
            else if (b.LabelStyle == LabelStyle.Raised && LabelArea() is { } area) taken.Add(area with { X = middle + area.X });
        }
        if (!isLid && c.Hooks is { } hooks)
        {
            // The side that becomes the back when the box is turned. Seen from there, places run the other way.
            var back = new[] { HingeSide.Back, HingeSide.Front, HingeSide.Left, HingeSide.Right }.First(s => c.Turn(s switch { HingeSide.Back => new(0, 1, 0), HingeSide.Front => new(0, -1, 0), HingeSide.Left => new(-1, 0, 0), _ => new(1, 0, 0) }).Y > .5);
            taken.AddRange(hooks.Places.Select(u => new Rect2(loop.Middle(back) - u - hooks.Shape.Half - .5, 0, 2 * hooks.Shape.Half + 1, c.Top)));
        }
        if (b.Pattern.Faces == PatternFaces.Flat) taken.AddRange(loop.Corners);
        WallRelief.AddTo(mesh, b.Pattern, loop, isLid ? c.Top - high : low, _ => isLid ? c.Top - low : high, taken, (u, z, o) =>
        {
            var (x, y) = loop.At(u, o);
            return new(x, y, z);
        });
    }

    void Shell(TriangleMesh mesh, double top, bool isLid)
    {
        double wall = b.Wall, rim = c.Rim, flare = c.FlareStart(top), outer = BoxLayout.Lip + c.Groove;
        var profile = new List<(double Out, double H)> { (wall - b.Bevel, 0), (wall, b.Bevel), (wall, flare), (rim, top - BoxLayout.RimHeight), (rim, top - .5), (rim - .5, top) };
        if (b.HasGasket && !isLid) profile.AddRange(new[] { (outer, top), (outer, top - BoxLayout.GrooveDepth), (BoxLayout.Lip, top - BoxLayout.GrooveDepth), (BoxLayout.Lip, top) });
        // A ridge at the back could not leave the groove when the lid turns at its upper edge. The gasket is higher then.
        if (b.HasGasket && isLid && !c.IsRaised) profile.AddRange(new[] { (outer - .4, top), (outer - .6, top + BoxLayout.RidgeHeight), (BoxLayout.Lip + .6, top + BoxLayout.RidgeHeight), (BoxLayout.Lip + .4, top) });
        double soft = Math.Min(1.5, b.CornerRadius - .4);
        double floor = isLid ? b.TopThickness : b.Floor;
        profile.AddRange(new[] { (0, top), (0, floor + soft), (-soft, floor) });
        // The top of the lid is a plate of its own, which can have holes and patterns.
        double edge = Math.Min(wall - b.Bevel, -soft) - 1;
        if (isLid) profile = profile.Prepend((edge, 0)).Append((edge, floor)).ToList();
        var rings = profile.Select(p => c.Around(p.Out).ConvertAll(q => isLid ? new V3(q.X, -q.Y, c.Top - p.H) : new V3(q.X, q.Y, p.H))).ToList();
        if (!isLid)
        {
            Solids.Loft(mesh, rings);
            return;
        }
        Solids.Tube(mesh, rings);
        new LidPlate(b.Lid, c.Around(edge), text).AddTo(mesh, c.Around(edge + .6), (x, y, z) => new(x, y, z), c.Top - floor, c.Top);
    }

    /// <summary>The ring around the bottom of the base. The box stands in it with its bevel. Null for none.</summary>
    public TriangleMesh? BaseRing()
    {
        const double play = .15, soft = .5;
        if (c.RingHeight <= 0) return null;
        double wall = b.Wall, high = c.RingHeight - .2, bevel = b.Bevel;
        var mesh = new TriangleMesh();
        // Beside a slope, play is measured across it.
        double beside = play * (Math.Sqrt(2) - 1);
        Solids.Tube(mesh, new[] { (wall - bevel + play * Math.Sqrt(2), 0), (wall + BoxLayout.RingWidth - soft, 0), (wall + BoxLayout.RingWidth, soft), (wall + BoxLayout.RingWidth, high), (wall + play, high), (wall + play, bevel - beside) }
            .Select(q => c.Around(q.Item1).ConvertAll(o => new V3(o.X, o.Y, q.Item2))).ToList());
        return mesh;
    }

    /// <summary>The upper end of a joint at the sides.</summary>
    internal static double JointEnd(BoxLayout c) => c.FlareStart(c.BaseTop) - .3;

    /// <summary>True if the base has room for a joint at its sides.</summary>
    internal static bool FitsJoints(BoxLayout c, SideRail rail, double from) => JointEnd(c) - from >= rail.LeastLength() && c.Box.Depth - 2 * c.Box.CornerRadius >= 2 * SideRail.Half;

    /// <summary>Adds what joins the base with its neighbors.</summary>
    /// <param name="from">Lower end of the joints, which all boxes share.</param>
    /// <returns>False if there is no room for it.</returns>
    public bool AddJoints(TriangleMesh mesh, SideJoint sides, SideRail rail, double from, out (TriangleMesh Placed, TriangleMesh Printed)? key)
    {
        key = null;
        double to = JointEnd(c);
        if (!FitsJoints(c, rail, from)) return false;
        if (rail.IsFlat) return true;
        foreach (int side in new[] { 1, -1 })
        {
            if (!(side > 0 ? sides.HasRight() : sides.HasLeft())) continue;
            V3 Place(double u, double d, double s) => new(side * (b.Width / 2 + b.Wall + d), -side * u, s);
            double start = rail.AddTo(mesh, side > 0, from, to, false, Place, _ => -Overlap);
            if (side > 0 && rail.HasKeys) key = (rail.Key(start, to, Place), rail.PrintedKey(start, to));
        }
        return true;
    }

    /// <summary>The base with magnets in its sides, which are flat up to the rim.</summary>
    public TriangleMesh WithFlatSides(TriangleMesh mesh, ref int textStart, SideJoint sides, SideRail rail, double from)
    {
        double flat = b.Depth / 2 - b.CornerRadius;
        foreach (int side in new[] { 1, -1 })
            if (side > 0 ? sides.HasRight() : sides.HasLeft())
                mesh = rail.WithFlatSide(mesh, ref textStart, from, JointEnd(c), c.BaseTop - .5, false, (-flat, flat), (u, d, s) => new(side * (b.Width / 2 + b.Wall + d), -side * u, s), -Math.Min(Overlap, b.Wall / 2));
        return mesh;
    }

    /// <summary>Strips at the two sides of the lid beside the hinges, to hold it by. Their slope needs no support when the lid lies on its top.</summary>
    void AddGrips(TriangleMesh mesh)
    {
        double rim = c.Along / 2 + c.Rim, seam = c.BaseTop + BoxLayout.Gap, half = c.Away / 2 - b.CornerRadius, high = Math.Min(BoxLayout.RimHeight, c.LidTop - b.Lid.Overhang - Overlap - .5);
        foreach (int side in new[] { -1, 1 }) LidEdge.AddStrip(mesh, b.Lid, Overlap, .5, high, half, 2 * (b.Width + b.Depth), (o, z, way) => new(side * (rim + o), -side * way, seam + z));
    }

    /// <summary>A bracket carries its load on a slope of 45°, which prints without support. It ends at the wall, or on the print bed.</summary>
    /// <param name="from">Where the slope begins.</param>
    IEnumerable<(double Y, double H)> Slope((double Y, double H) from, double top)
    {
        double wall = c.Away / 2 + b.Wall - Overlap, end = from.H - (from.Y - wall);
        if (end >= b.Bevel) yield return (wall, end);
        else
        {
            yield return (from.Y - from.H, 0);
            if (from.Y - from.H > wall) yield return (wall, 0);
        }
        // Stays below the groove of the gasket.
        yield return (wall, top - 4);
        yield return (c.RimFront - Overlap, top - 4);
        yield return (c.RimFront - Overlap, top - .15);
    }

    static (double Y, double H) On(double y, double h, double radius, double degrees) => (y + radius * Math.Cos(degrees * Math.PI / 180), h + radius * Math.Sin(degrees * Math.PI / 180));

    IEnumerable<(double, double)> Knuckle(double top)
    {
        double axis = top + BoxLayout.Gap / 2, r = c.KnuckleRadius;
        for (int a = 190; a >= -40; a -= 10) yield return On(c.HingeY, axis, r, a);
        var last = On(c.HingeY, axis, r, -45);
        yield return last;
        foreach (var q in Slope(last, top)) yield return q;
    }

    /// <summary>The knuckle at the upper edge of the lid, level with the top, on which it is printed.</summary>
    Outline RaisedKnuckle()
    {
        double r = c.KnuckleRadius, flat = r * .41421, z = c.HingeZ, root = c.Away / 2 + Math.Min(0, b.Wall - b.Bevel) - 1;
        return new() { (root, z - r), (c.HingeY + flat, z - r), (c.HingeY + r, z - flat), (c.HingeY + r, z + flat), (c.HingeY + flat, z + r), (root, z + r) };
    }

    /// <summary>An arm of the base, which goes up behind the lid.</summary>
    /// <param name="hasKnuckle">With an end that has room for the lid to turn.</param>
    Outline Arm(double high, bool hasKnuckle)
    {
        double r = c.KnuckleRadius, near = c.HingeY - r, far = c.HingeY + r, cut = hasKnuckle ? r * (1 - .41421) : 0;
        var result = new Outline { (c.RimFront - Overlap, c.BaseTop - .15), (near, c.BaseTop - .15), (near, high - cut) };
        if (hasKnuckle) result.AddRange(new[] { (near + cut, high), (far - cut, high) });
        result.AddRange(new[] { (far, high - cut), (far, c.ArmCorner) });
        result.AddRange(Slope((far, c.ArmCorner), c.BaseTop).SkipLast(1));
        return result;
    }

    IEnumerable<(double, double)> Ear(double top, double drop)
    {
        double r = c.BarrelRadius;
        yield return (c.LatchY + r - 1.5, top - .15);
        yield return (c.LatchY + r, top - 1.65);
        for (int a = 0; a >= -40; a -= 10) yield return On(c.LatchY, top - drop, r, a);
        var last = On(c.LatchY, top - drop, r, -45);
        yield return last;
        foreach (var q in Slope(last, top)) yield return q;
    }

    /// <summary>The side view of a rib from the bevel up to the rim. Null if there is no room.</summary>
    /// <param name="inside">Distance of the inside of the wall from the middle.</param>
    Outline? Ridge(double inside, double top, bool isLid)
    {
        double wall = inside + b.Wall, high = c.FlareStart(top) + b.RibDepth + .4, low = isLid ? b.Bevel : c.WallStart;
        return high < low + b.RibDepth + 3 ? null : new() { (wall - Overlap, low), (wall, low), (wall + b.RibDepth, low + b.RibDepth), (wall + b.RibDepth, high), (wall - Overlap, high) };
    }

    /// <summary>The widest free place on the front, as (x, z). Null without a label or room for it.</summary>
    Rect2? LabelArea()
    {
        double low = c.WallStart + 1, high = c.FlareStart(c.BaseTop) - 1;
        if (b.Label.Length == 0 || high - low < 3) return null;
        var (from, to) = FreeFront();
        double height = Math.Min(b.LabelHeight, high - low);
        return to - from < 5 ? null : new(from, (low + high - height) / 2, to - from, height);
    }

    double HolderOut => b.Depth / 2 + c.Rim + .4;
    /// <summary>Half the width of the straight part of the front.</summary>
    double HalfFront => b.Width / 2 - b.CornerRadius;
    /// <summary>Radius of the back of the holder at the corners.</summary>
    double HolderRadius => b.CornerRadius + HolderOut - b.Depth / 2;
    bool IsBent(Rect2 plate) => Math.Max(-plate.X, plate.Right) + LabelHolder.Beside > HalfFront + 1e-6;

    V3 OnHolder(double u, double z, double h)
    {
        double over = Math.Abs(u) - HalfFront;
        if (over <= 0) return new(u, -HolderOut - h, z);
        var (sin, cos) = Math.SinCos(over / HolderRadius);
        return new(Math.Sign(u) * (HalfFront + (HolderRadius + h) * sin), b.CornerRadius - b.Depth / 2 - (HolderRadius + h) * cos, z);
    }

    /// <summary>The plate of a label in its holder, as (x, z). Null if there is no room for it.</summary>
    Rect2? LabelSpot()
    {
        var (from, to) = FreeFront();
        double lack = b.LabelWidth + 2 * LabelHolder.Beside - (to - from);
        if (!b.IsLabelStraight && b.CornerRadius >= 4 && lack > 0)
        {
            bool isLeft = from < -HalfFront + 1e-6, isRight = to > HalfFront - 1e-6;
            double more = Math.Min(lack / (isLeft && isRight ? 2 : 1), HolderRadius * Math.PI / 2 * .85);
            (from, to) = (isLeft ? from - more : from, isRight ? to + more : to);
        }
        double low = c.WallStart + LabelHolder.Below + HolderOut - b.Depth / 2 - b.Wall, high = c.BaseTop - .8;
        double width = Math.Min(b.LabelWidth, to - from - 2 * LabelHolder.Beside), height = Math.Min(b.LabelHeight, high - low);
        return width < LabelHolder.LeastWidth || height < LabelHolder.LeastHeight ? null : new((from + to - width) / 2, (low + high - height) / 2, width, height);
    }

    /// <summary>The plate that slides into the holder on the front, in its place and as it is printed.</summary>
    public (PartMesh Inserted, TriangleMesh Printed)? LabelPlate()
    {
        if (b.LabelStyle != LabelStyle.Insert || LabelSpot() is not { } spot) return null;
        bool isBent = IsBent(spot);
        var plate = LabelHolder.Plate(spot, text.Outline(b.LabelText), false, out int textStart, isBent);
        var inserted = LabelHolder.Inserted(plate, OnHolder);
        return (new(inserted, textStart), isBent ? LabelHolder.Standing(inserted) : plate);
    }

    /// <summary>Raised letters as a part of their own, in their place and as they are printed.</summary>
    public (TriangleMesh Placed, TriangleMesh Printed)? LooseLetters()
    {
        if (b is not { LabelStyle: LabelStyle.Raised, HasLooseLetters: true } || LabelArea() is not { } area) return null;
        double front = b.Depth / 2 + b.Wall;
        var (printed, placed) = Lettering.Loose(Lettering.Fitted(text.Outline(b.Label), area), TextHeight, (x, z, h) => new(x, -front - h, z));
        return printed.Faces.Count == 0 ? null : (placed, printed);
    }

    /// <summary>The widest free piece of the front, beside latches or hinges.</summary>
    (double From, double To) FreeFront()
    {
        double half = b.Width / 2 - b.CornerRadius;
        var edges = new List<double> { -half - 1 };
        foreach (var (from, to) in c.OnFront.OrderBy(q => q.From)) edges.AddRange(new[] { from, to });
        edges.Add(half + 1);
        return Enumerable.Range(0, edges.Count / 2).Select(i => (edges[2 * i] + 1, edges[2 * i + 1] - 1)).MaxBy(s => Math.Round(s.Item2 - s.Item1, 6));
    }

    public bool IsLabelShown => b.LabelStyle == LabelStyle.Insert ? LabelSpot() is not null : b.Label.Length == 0 || LabelArea() is not null && text.Outline(b.Label).Any(o => o.Count >= 3);

    // ---- Latch, gasket and screws

    /// <summary>A latch that turns on the screw of the lid and snaps over the screw of the base.</summary>
    public TriangleMesh Latch(Place place)
    {
        double r = c.BarrelRadius, l = c.LatchLength, inner = b.Screw / 2 + .15, throat = b.Screw * .43;
        double tip = Math.Asin(throat / r) * 180 / Math.PI, mouth = Math.Asin(throat / inner) * 180 / Math.PI;
        // Seen from the right with the pivot at the origin: around the pivot, down the front to the tail, and around the lower screw with its mouth.
        var outline = new List<(double Y, double H)>();
        for (int a = -60; a <= 180; a += 10) outline.Add(On(0, 0, r, a));
        outline.Add((-r, -l + 1));
        outline.Add((-r - 4, -l - r - 3));
        outline.Add((-r - 4, -l - r - 7));
        outline.Add((-r - 1.5, -l - r - 7));
        for (int a = 240; a < 360 - tip - 4; a += 10) outline.Add(On(0, -l, r, a));
        outline.Add(On(0, -l, r, 360 - tip));
        for (double a = 360 - mouth, step = (360 - 2 * mouth) / 20; a > mouth + step / 2; a -= step) outline.Add(On(0, -l, inner, a));
        outline.Add(On(0, -l, inner, mouth));
        for (double a = tip; a < 56; a += 10) outline.Add(On(0, -l, r, a));
        outline.Add(On(0, -l, r, 60));
        double pivot = c.BaseTop + BoxLayout.Gap + c.PivotDrop, hole = b.Screw / 2 + .2;
        var mesh = new TriangleMesh();
        Solids.LeftToRight(mesh, outline.Select(q => (q.Y - c.LatchY, q.H + pivot)).ToList(), new[] { Outlines.Ellipse(new(-c.LatchY - hole, pivot - hole, 2 * hole, 2 * hole), 32) }, place.Middle - place.Width / 2, place.Middle + place.Width / 2);
        return mesh;
    }

    /// <summary>A soft ring in the groove of the base. The ridge of the closed lid, or the lid itself, presses it together a little.</summary>
    public TriangleMesh Gasket()
    {
        var mesh = new TriangleMesh();
        double low = c.BaseTop - BoxLayout.GrooveDepth;
        Solids.Upright(mesh, c.Around(BoxLayout.Lip + c.Groove - .2), new[] { c.Around(BoxLayout.Lip + .2) }, low, low + BoxLayout.GasketHeight + (c.IsRaised ? BoxLayout.RidgeHeight : 0));
        return mesh;
    }

    /// <summary>The ends of the way of a screw, from left to right.</summary>
    static readonly double[] Lengths = { 8, 10, 12, 14, 16, 18, 20, 22, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 90, 100, 110, 120, 130, 140, 150, 160, 180, 200 };
    public double ScrewLength(Place place, bool isHinge)
    {
        double way = isHinge ? place.Width : place.Width + 2 * (BoxLayout.Bracket + BoxLayout.Play);
        return Lengths.Where(l => l <= way + 1).DefaultIfEmpty(Math.Round(way)).Max();
    }

    /// <summary>A printed pin in place of a screw. It is lying on its flat side if it has no place.</summary>
    public TriangleMesh Pin(Place place, bool isHinge, (double Y, double Z)? at)
    {
        double way = isHinge ? place.Width : place.Width + 2 * (BoxLayout.Bracket + BoxLayout.Play), side = place.Side, last = isHinge ? place.Width / 3 : BoxLayout.Bracket;
        return AxlePin.Screwless(at is { } q ? (d, z, u) => new(place.Middle + side * u, q.Y + side * d, q.Z + z) : null, b.Screw, .3 - way / 2, way / 2, last + .3);
    }

    /// <summary>A bought screw, only to look at.</summary>
    public TriangleMesh Screw(Place place, bool isHinge, double y, double z)
    {
        double way = isHinge ? place.Width : place.Width + 2 * (BoxLayout.Bracket + BoxLayout.Play), r = b.Screw / 2 - .16, head = b.Screw * .9;
        var profile = new List<(double, double)> { (r, way / 2 - ScrewLength(place, isHinge)), (r, way / 2), (head, way / 2), (head, way / 2 + b.Screw) };
        if (place.Side < 0) profile = Enumerable.Reverse(profile).Select(q => (q.Item1, -q.Item2)).ToList();
        var mesh = new TriangleMesh();
        Solids.Lathe(mesh, profile, (p, q, h) => new(place.Middle + h, y + p, z + q), 24);
        return mesh;
    }

    // ---- Inserts

    double InsertHeight => Math.Min(b.Insert.Height > 0 ? b.Insert.Height : double.MaxValue, b.BaseHeight - c.Headroom);

    (int Rows, Shares? Places, int Group) RowsOf(int column) =>
        column == b.Insert.Columns - 1 && b.Insert.LastRows > 0 ? (b.Insert.LastRows, b.Insert.LastRowsAt, 1) : (b.Insert.Rows, b.Insert.RowsAt, 0);

    /// <summary>The fixed dividers, which can be moved. Rows of several columns move together.</summary>
    public IEnumerable<InsideItem> Dividers()
    {
        var grid = b.Insert;
        if (grid.Kind != InsertKind.Compartments) yield break;
        double low = b.Floor, top = b.Floor + InsertHeight, half = grid.Thickness / 2;
        var across = Enumerable.Range(0, grid.Columns + 1).Select(k => k == 0 ? -b.Width / 2 : k == grid.Columns ? b.Width / 2 : (-.5 + Shares.At(grid.ColumnsAt, grid.Columns, k)) * b.Width).ToList();
        var between = InsideItem.Rooms(across.Skip(1).SkipLast(1).Select(x => (x, grid.Thickness)).ToList(), -b.Width / 2, b.Width / 2);
        for (int k = 1; k < grid.Columns; k++)
            yield return InsideItem.Divider(new(0, InsidePart.Divider, 0, false, k), new(across[k] - half, -b.Depth / 2, 2 * half, b.Depth), low, top, across[k] / b.Width + .5, b.Width, between[k - 1].Before, between[k - 1].After);
        for (int column = 0; column < grid.Columns; column++)
        {
            var (rows, places, group) = RowsOf(column);
            var along = Enumerable.Range(1, rows - 1).Select(k => (-.5 + Shares.At(places, rows, k)) * b.Depth).ToList();
            var rooms = InsideItem.Rooms(along.ConvertAll(y => (y, grid.Thickness)), -b.Depth / 2, b.Depth / 2);
            for (int k = 1; k < rows; k++)
                yield return InsideItem.Divider(new(0, InsidePart.Divider, group, true, k), new(across[column], along[k - 1] - half, across[column + 1] - across[column], 2 * half), low, top, along[k - 1] / b.Depth + .5, b.Depth, rooms[k - 1].Before, rooms[k - 1].After);
        }
    }

    void AddCompartments(TriangleMesh mesh)
    {
        var grid = b.Insert;
        double low = b.Floor - .4, top = b.Floor + InsertHeight, half = grid.Thickness / 2;
        // Plates reach a little into the wall, also where it is rounded.
        double Reach(double inside, double other, double at)
        {
            double beyond = Math.Max(0, Math.Abs(at) - (other - b.CornerRadius));
            return inside - (b.CornerRadius - Math.Sqrt(Math.Max(0, b.CornerRadius * b.CornerRadius - beyond * beyond))) + .5;
        }
        double X(int column) => (-.5 + Shares.At(grid.ColumnsAt, grid.Columns, column)) * b.Width;
        for (int k = 1; k < grid.Columns; k++)
        {
            double x = X(k), end = Reach(b.Depth / 2, b.Width / 2, x);
            Solids.Upright(mesh, Outlines.Rectangle(new(x - half, -end, 2 * half, 2 * end)), null, low, top);
        }
        for (int column = 0; column < grid.Columns; column++)
        {
            var (rows, places, _) = RowsOf(column);
            for (int k = 1; k < rows; k++)
            {
                double y = (-.5 + Shares.At(places, rows, k)) * b.Depth, end = Reach(b.Width / 2, b.Depth / 2, y);
                double from = column == 0 ? -end : X(column), to = column == grid.Columns - 1 ? end : X(column + 1);
                Solids.Upright(mesh, Outlines.Rectangle(new(from, y - half, to - from, 2 * half)), null, low, top);
            }
        }
    }

    const double Around = .4, Plate = 2, Edge = 1;

    /// <summary>The outline of a loose block in the base.</summary>
    public static Outline BlockOutline(HingedBox box) => new BoxLayout(box).Around(-Around);

    /// <summary>A loose block with holes or slots for the base. Null if there is none, or no room for a single hole.</summary>
    public PartMesh? Insert(List<string> notes)
    {
        var insert = b.Insert;
        if (!insert.IsPart) return null;
        double low = b.Floor + .1, top = b.Floor + InsertHeight;
        if (insert.Kind == InsertKind.Mixed)
            return InsertBlock.Build(insert.Layout, c.Around(-Around), low, top, text, notes, Math.Max(.1, Math.Min(1.7, b.CornerRadius - Around - .3)), into => c.Around(-Around - into)) is { } block ? new(block.Mesh, block.TextStart) { Inside = block.Inside } : null;
        var mesh = new TriangleMesh();
        void Block(IReadOnlyList<Outline> holes)
        {
            double soft = Math.Min(1.7, b.CornerRadius - Around - .3);
            Solids.Loft(mesh, new[] { (-Around - Math.Max(.1, soft), low), (-Around, low + Math.Max(.1, soft)), (-Around, low + Plate) }.Select(p => c.Around(p.Item1).ConvertAll(q => new V3(q.X, q.Y, p.Item2))).ToList());
            Solids.Upright(mesh, c.Around(-Around), holes, low + Plate - .2, top);
        }
        if (insert.Kind == InsertKind.Holes)
        {
            var circles = Holes();
            if (circles.Count == 0)
            {
                notes.Add("There is no room for holes of this size.");
                return null;
            }
            foreach (var (section, i) in insert.Sections.Select((q, i) => (q, i)))
            {
                int count = circles.Count(q => q.Section == i);
                if (count < Math.Max(1, section.Count)) notes.Add(section.Count == 0 ? $"There is no room for holes of {section.Diameter:0.#} mm in section {i + 1}." : $"There is only room for {count} of {section.Count} holes of {section.Diameter:0.#} mm in section {i + 1}.");
            }
            Block(circles.Select(q => Outlines.Ellipse(new(q.X - q.Size / 2, q.Y - q.Size / 2, q.Size, q.Size), 48)).ToList());
            return new(mesh, mesh.Vertices.Count);
        }
        var (slots, captions) = Slots(notes);
        if (slots.Count == 0) return null;
        Block(slots.Select(s => Outlines.Rectangle(s.Area)).ToList());
        // Small coins stand higher, so they can be taken out.
        foreach (var (area, depth) in slots)
            if (top - depth > low + Plate + .4) Solids.Upright(mesh, Outlines.Rectangle(new(area.X - .3, area.Y - .3, area.Width + .6, area.Height + .6)), null, low + Plate - .4, top - depth);
        int textStart = mesh.Vertices.Count;
        foreach (var (caption, area) in captions)
            foreach (var (outline, holes) in Lettering.Grouped(Lettering.Fitted(text.Outline(caption), area))) Solids.Upright(mesh, outline, holes, top - .3, top + .4);
        return new(mesh, textStart);
    }

    /// <summary>
    /// The round holes. Every section takes up a column of the block, from the left to the right. Sections with a number of
    /// holes are as wide as those need, and the others share what is left.
    /// </summary>
    public List<(double X, double Y, double Size, int Section)> Holes()
    {
        const double step = .5;
        var sections = b.Insert.Sections;
        double half = b.Width / 2 - Around - Edge, web = b.Insert.Web, left = -half;
        // In the middle of the box, where round corners take nothing away
        double Wanted(HoleSection s)
        {
            double width = s.Diameter;
            while (width < 2 * half && Packed(-width / 2, width / 2, s.Diameter).Count < s.Count) width += step;
            return width;
        }
        var widths = sections.Select(Wanted).ToArray();
        double free = 2 * half - widths.Sum() - web * (sections.Count - 1);
        // One more column at a time for the narrowest section, and an equal part of the rest for each
        var open = Enumerable.Range(0, sections.Count).Where(i => sections[i].Count == 0).ToList();
        while (open.Where(i => sections[i].Diameter + web <= free).OrderBy(i => widths[i]).Select(i => (int?)i).FirstOrDefault() is { } next)
        {
            widths[next] += sections[next].Diameter + web;
            free -= sections[next].Diameter + web;
        }
        foreach (int i in open) widths[i] += Math.Max(0, free) / open.Count;

        var result = new List<(double X, double Y, double Size, int Section)>();
        for (int i = 0; i < sections.Count; i++)
        {
            var (size, count) = (sections[i].Diameter, sections[i].Count);
            double width = widths[i], most = half - left - (open.Count > 0 ? widths.Skip(i + 1).Sum() + web * (sections.Count - 1 - i) : 0);
            var holes = Packed(left, Math.Min(half, left + width), size);
            // Beside round corners it takes a little more.
            while (holes.Count < count && width + step <= most) holes = Packed(left, left + (width += step), size);
            if (count > 0) holes = holes.OrderBy(q => Math.Round(q.X, 3)).ThenByDescending(q => q.Y).Take(count).ToList();
            result.AddRange(holes.Select(q => (q.X, q.Y, q.Size, i)));
            if (holes.Count > 0) left += width + web;
        }
        // What is left over goes to both sides.
        double shift = open.Count > 0 || result.Count == 0 ? 0 : -(result.Min(q => q.X - q.Size / 2) + result.Max(q => q.X + q.Size / 2)) / 2;
        var moved = result.ConvertAll(q => (q.X + shift, q.Y, q.Size, q.Section));
        return moved.All(q => c.Within(q.Item1, q.Y) >= q.Size / 2 + Around + Edge - 1e-9) ? moved : result;
    }

    List<(double X, double Y, double Size)> Packed(double left, double right, double size)
    {
        double deep = b.Depth / 2 - Around - Edge, pitch = size + b.Insert.Web;
        var best = new List<(double, double, double)>();
        foreach (bool isAcross in new[] { true, false })
            foreach (bool isStaggered in new[] { true, false })
            {
                // Rows run along the first direction.
                double along = (isAcross ? right - left : 2 * deep) - size, across = (isAcross ? 2 * deep : right - left) - size, step = pitch * (isStaggered ? Math.Sqrt(3) / 2 : 1);
                if (along < 0 || across < 0) continue;
                int rows = (int)(across / step + 1e-9) + 1, count = (int)(along / pitch + 1e-9) + 1;
                bool isWide = isStaggered && rows > 1 && (count - 1) * pitch + pitch / 2 <= along + 1e-9;
                double used = (count - 1) * pitch + (isWide ? pitch / 2 : 0);
                var found = new List<(double, double, double)>();
                for (int j = 0; j < rows; j++)
                {
                    bool isOdd = isStaggered && j % 2 == 1;
                    for (int i = 0; i < count - (isOdd && !isWide ? 1 : 0); i++)
                    {
                        double u = -used / 2 + i * pitch + (isOdd ? pitch / 2 : 0), v = ((rows - 1) / 2.0 - j) * step;
                        var (x, y) = isAcross ? ((left + right) / 2 + u, v) : ((left + right) / 2 + v, u);
                        if (c.Within(x, y) >= size / 2 + Around + Edge - 1e-9) found.Add((x, y, size));
                    }
                }
                if (found.Count > best.Count) best = found;
            }
        return best;
    }

    /// <summary>Puts groups of slots below each other, in as many columns as needed.</summary>
    (List<(Rect2 Area, double Depth)> Slots, List<(string, Rect2)> Captions) Slots(List<string> notes)
    {
        const double web = 1.2, caption = 5, between = 1.6;
        double margin = Around + Edge + b.CornerRadius * .3, left = -b.Width / 2 + margin, right = b.Width / 2 - margin, back = b.Depth / 2 - margin, front = -back;
        double deepest = InsertHeight - Plate - .2;
        var slots = new List<(Rect2, double)>();
        var captions = new List<(string, Rect2)>();
        double x = left, y = back, width = 0;
        foreach (var group in b.Insert.Groups)
        {
            double w = group.Diameter + .6, h = group.Thickness + .5, head = group.Text.Length > 0 ? caption + .8 : 0;
            bool isPlaced = false;
            for (int attempt = 0; attempt < 2 && !isPlaced; attempt++)
            {
                double column = Math.Max(width, w);
                int across = Math.Max(1, (int)((column + web + 1e-9) / (w + web))), rows = (group.Count + across - 1) / across;
                double height = head + rows * h + (rows - 1) * web;
                if (y - height >= front - 1e-9 && x + column <= right + 1e-9)
                {
                    if (head > 0) captions.Add((group.Text, new(x, y - caption + .4, column, caption - .8)));
                    double used = Math.Min(across, group.Count) * (w + web) - web;
                    for (int i = 0; i < group.Count; i++)
                        slots.Add((new(x + (column - used) / 2 + i % across * (w + web), y - head - i / across * (h + web) - h, w, h), Math.Min(deepest, group.Diameter * .7)));
                    y -= height + between;
                    width = column;
                    isPlaced = true;
                }
                else if (width > 0) (x, y, width) = (x + width + between, back, 0);
                else break;
            }
            if (!isPlaced) notes.Add($"There is no room for {group.Count} slots of {(group.Text.Length > 0 ? group.Text : $"{group.Diameter:0.#} mm")}.");
        }
        return (slots, captions);
    }
}
