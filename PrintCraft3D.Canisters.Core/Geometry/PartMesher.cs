using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <param name="TextStart">Vertices from this one on belong to lettering, which views show in another color.</param>
public sealed record PartMesh(TriangleMesh Mesh, int TextStart)
{
    /// <summary>What can be moved in it.</summary>
    public IReadOnlyList<InsideItem> Inside { get; init; } = Array.Empty<InsideItem>();
    /// <summary>Holes through the wall.</summary>
    public int Holes { get; init; }
    /// <summary>False if a joint at the sides is wanted that has no room.</summary>
    public bool IsJoined { get; init; } = true;
    /// <summary>A loose key for the joint at the right side.</summary>
    public (PartMesh Placed, TriangleMesh Printed)? Key { get; init; }
    /// <summary>The plate for a holder on the part.</summary>
    public LabelPlate? Label { get; init; }
}

/// <summary>The measures of one canister. Heights count from its bottom.</summary>
/// <param name="HasSocket">True if it goes over the neck of another canister.</param>
public sealed class CanisterLayout
{
    const double LedgeWidth = 2.2, DiscPlay = .3, FloorBevel = 2;

    readonly CanisterFrame f;

    /// <param name="rim">The level rim of a canister with a hinged lid. Null for one with a neck.</param>
    public CanisterLayout(CanisterFrame frame, CanisterDesign design, bool hasSocket, double phase, OpenLayout? rim = null)
    {
        (f, Design, HasSocket, Rim) = (frame, design, hasSocket, rim);
        Body = new(frame, design, phase, hasSocket ? 0 : Body.RoundOf(frame, design));
        Joint = new(frame, Body.SmallestRadius(frame));
        // What goes in from above must fit through the narrowest place.
        PassRadius = Joint.Inner;
        if (design.Form == BodyForm.Waisted) PassRadius = Math.Min(PassRadius, Body.SmallestRadius(frame) - design.FormAmount - Skin);
        DiscRadius = PassRadius - DiscPlay;
        LedgeRadius = DiscRadius - LedgeWidth;
        LedgeStart = Joint.SocketDepth + (Joint.SocketCore - LedgeRadius);
        LedgeTop = LedgeStart + .8;
        FloorTop = !hasSocket ? f.Floor : f.HasSeparateFloor ? LedgeTop + f.Floor : Joint.SocketDepth + f.Floor;
    }

    public CanisterDesign Design { get; }
    public Body Body { get; }
    public Joint Joint { get; }
    public bool HasSocket { get; }
    public bool HasDisc => HasSocket && f.HasSeparateFloor;
    public double PassRadius { get; }
    public double DiscRadius { get; }
    public double LedgeRadius { get; }
    public double LedgeStart { get; }
    public double LedgeTop { get; }
    /// <summary>Height at which things lie in the canister.</summary>
    public double FloorTop { get; }
    public double RimTop => Design.Height + (Rim is null ? f.NeckHeight : 0);
    /// <summary>The level rim for a hinged lid. Null for a neck.</summary>
    public OpenLayout? Rim { get; }
    /// <summary>The highest place for what is inside.</summary>
    public double InsideTop => RimTop - (Rim is null ? .8 : OpenLayout.LidStep + .6);
    /// <summary>The free radius for what goes in from above.</summary>
    public double Room(double angle)
    {
        double room = Rim is null || HasDisc ? Joint.At(angle, PassRadius) : Inside(angle, FloorTop + FloorBevel);
        // What stands on the floor has a bevel of its own.
        return Body.Round <= 0 ? room : PartMesher.RoundSteps(Body.Round).Select(z => Inside(angle, FloorTop + z) + Math.Max(0, FloorBevel - z)).Append(room).Min();
    }
    /// <summary>True if something makes the inside narrower than the wall.</summary>
    internal bool IsNarrow(double angle, double z) => z < FloorTop || Inside(angle, z) < Body.Inset(angle, z, Skin) - .01;
    /// <summary>Width of the opening, at its narrowest.</summary>
    public double Opening => Rim is null ? 2 * Joint.Inner : 2 * Math.Min(Inside(0, Design.Height), Inside(Math.PI / 2, Design.Height));

    double Carved => Design.Pattern.Kind == PatternKind.None || Patterns.IsHoles(Design.Pattern.Kind) || Design.Pattern.IsRaised ? 0 : Design.Pattern.Depth;
    double Skin => f.Wall + Carved + PartMesher.Engraved(Design);

    /// <summary>How far the wall is set back for the base ring. It ends in a slope, so nothing hangs in the air.</summary>
    public double Recess(double z) => f.HasBaseRing ? Math.Clamp(f.BaseRingHeight + Joint.RingDepth - z, 0, Joint.RingDepth) : 0;

    public double Inside(double angle, double z)
    {
        double narrow = Joint.At(angle, Joint.Inner), neck = Rim is null ? narrow + Math.Max(0, Design.Height - 1 - z) : double.MaxValue, wall = Math.Min(neck, Body.Inset(angle, z, Skin + Recess(z)));
        if (f.IsStraightInside && Rim is null) wall = Math.Min(wall, narrow);
        // Above a disc, the inside widens from where it lies.
        if (Body.Round > 0) return z >= FloorTop + Body.Round ? wall : Math.Min(wall, Body.Inset(angle, z, Skin + Body.InsideRounding(z - FloorTop) - Body.Rounding(Body.Round, z)) - Math.Max(0, .6 - (z - FloorTop)));
        return HasDisc ? Math.Min(wall, Joint.At(angle, PassRadius) + Math.Max(0, z - FloorTop)) : wall - Math.Max(0, FloorBevel - (z - FloorTop));
    }

    /// <summary>The volume up to the shoulder, in cubic millimeters.</summary>
    public double Capacity()
    {
        const int slices = 120, angles = 90;
        double step = (Design.Height - FloorTop) / slices, sum = 0;
        for (int i = 0; i < slices; i++)
            for (int k = 0; k < angles; k++)
            {
                double r = Inside(2 * Math.PI * k / angles, FloorTop + (i + .5) * step);
                sum += r * r * Math.PI / angles * step;
            }
        return sum + (Rim?.LidCapacity() ?? 0);
    }
}

/// <summary>Builds the printable parts. Meshes stand on Z = 0 around the axis, and lids as they lie on a shoulder.</summary>
public sealed partial class PartMesher
{
    internal const double Edge = .6, TextDepth = .8;

    readonly CanisterFrame f;
    readonly ITextOutlines text;
    public PartMesher(CanisterFrame frame, ITextOutlines text) => (f, this.text) = (frame, text);
    /// <summary>How far lids or patterns stand out from the sides, for the joints there.</summary>
    public double Overhang { get; init; }
    /// <summary>The height from which bumps of joints are measured. Null for each canister's own.</summary>
    public double? ClickFrom { get; init; }

    /// <summary>The least number of points around. They are spread evenly along the body, so a long one needs more of them.</summary>
    double LeastPoints(Body body) => (f.Joint == JointKind.TwistLock ? 360 : 240) * Math.Clamp(body.Length / (Math.PI * Body.Narrowest(f)), 1, 3.5);

    static double[] Angles(Body body, int points) => Enumerable.Range(0, points).Select(i => body.AngleAt(body.Length * i / points)).ToArray();

    /// <summary>How deep letters are cut into the wall.</summary>
    internal static double Engraved(CanisterDesign design) => design.Label.Length > 0 && design.LabelStyle == LabelStyle.Engraved ? design.LabelDepth : 0;

    int Points(double cells, Body body, PatternKind kind = PatternKind.None)
    {
        double least = LeastPoints(body);
        if (Patterns.IsLarge(kind) && cells > 0) least = Math.Max(least, body.Length / Patterns.Step(kind, body.Length / cells));
        // Whole steps for each cell of the pattern keep its edges sharp.
        return cells <= 0 ? (int)least : (int)(cells * Math.Clamp(Math.Ceiling(Math.Max(least, 8 * cells) / cells), 4, 200));
    }

    /// <summary>Heights through a rounded edge, from its face on.</summary>
    internal static IEnumerable<double> RoundSteps(double round) => round <= 0 ? Array.Empty<double>() : Enumerable.Range(0, 13).Select(k => round * k / 12);

    /// <summary>How far a pattern stands out from the wall, or is cut into it if that is negative.</summary>
    static double Shown(WallPattern pattern, Body body, int cells, double cell, double angle, double z)
    {
        double share = pattern.Faces == PatternFaces.Around ? 1 : Patterns.Share(pattern.Faces, body.Facing(angle, z));
        if (share <= 0) return 0;
        double shown = Patterns.Wall(pattern.Kind, (cells > 0 ? cells : 1) * body.Along(angle - body.PhaseAt(z)) / body.Length, z / cell);
        return share * pattern.Depth * (pattern.IsRaised ? shown : shown - 1);
    }

    /// <summary>True if a hole is where the pattern should be.</summary>
    static bool IsOnFace(WallPattern pattern, Body body, double x, double z, double radius) =>
        pattern.Faces == PatternFaces.Around || new[] { x - radius, x + radius }.All(at => Patterns.Share(pattern.Faces, body.Facing(body.AngleAt(at) + body.PhaseAt(z), z)) > .5);

    /// <summary>Heights through a joint. Necks and sockets share them, so their surfaces match.</summary>
    IEnumerable<double> JointSteps(double to)
    {
        double step = f.Joint switch { JointKind.Thread => Math.Min(.4, f.Pitch / 12), JointKind.TwistLock => .3, JointKind.Snap => .3, _ => 1 };
        for (int i = 0; i * step < to - .01; i++) yield return i * step;
        yield return to;
    }

    // ---- Canisters

    public PartMesh Canister(CanisterLayout c)
    {
        var (design, body, joint, pattern) = (c.Design, c.Body, c.Joint, c.Design.Pattern);
        double height = design.Height, around = body.Length;
        bool hasHoles = Patterns.IsHoles(pattern.Kind);
        int cells = hasHoles || pattern.Kind is PatternKind.None or PatternKind.Rings ? 0 : Relief.Cells(around / (2 * Math.PI), pattern.Size);
        double cell = cells > 0 ? around / cells : pattern.Size;
        double bottom = Math.Max(pattern.Bottom, Math.Max(body.Round, f.HasBaseRing ? f.BaseRingHeight + Joint.RingDepth : Edge) + .4), top = height - Math.Max(pattern.Top, Edge + .4);
        bool hasPattern = !hasHoles && pattern.Kind != PatternKind.None && top - bottom > 2 * pattern.Depth + 1;
        var label = PlaceLabel(design, body, Math.Max(body.Round, f.HasBaseRing ? f.BaseRingHeight + Joint.RingDepth : 0) + 3, height - 3, height);
        var engraving = design.LabelStyle == LabelStyle.Engraved && label is { Spot: null } ? new Engraving(label.Outlines, design.LabelDepth) : null;
        // Holes stay clear of the floor and the shoulder.
        var perforation = hasHoles ? new Perforation(pattern, around, LeastPoints(body), Math.Max(bottom, c.FloorTop + 2.2), Math.Min(top, height - (c.Rim?.Hinge is { } hinge ? Math.Max(hinge.Below, c.Rim.Latch?.Below ?? 0) + 1 : 1.2))) : null;
        if (perforation is { IsPossible: false }) perforation = null;

        double Outside(double angle, double z)
        {
            double r = body.Radius(angle, z) - c.Recess(z);
            return engraving is null ? Patterned(angle, z, r) : engraving.Cut(body.FromFront(angle), z, Patterned(angle, z, r), hasPattern && !pattern.IsRaised ? r - pattern.Depth : r);
        }
        double Patterned(double angle, double z, double r)
        {
            if (!hasPattern || z <= bottom || z >= top) return r;
            if (engraving is null && label is not null && label.IsNear(body.FromFront(angle), z, 2.5)) return r;
            double depth = Shown(pattern, body, cells, cell, angle, z);
            // The pattern runs out in a slope at both ends.
            double limit = Math.Min(z - bottom, top - z);
            return r + Math.Clamp(depth, -limit, limit);
        }

        int points = Points(hasPattern ? cells : 0, body, pattern.Kind);
        var solid = new GridSolid(engraving is null ? Angles(body, perforation?.Columns ?? points) : Finer(body, points, engraving.Bounds));
        // The grid turns with the body.
        void Ring(Func<double, double> radius, double z) => solid.Ring(a => (radius(a), z), body.PhaseAt(z));
        // Underside
        if (c.HasSocket)
        {
            if (f.HasSeparateFloor)
            {
                Ring(a => joint.At(a, c.LedgeRadius), c.LedgeTop);
                Ring(a => joint.At(a, c.LedgeRadius), c.LedgeStart);
            }
            foreach (double z in JointSteps(joint.SocketDepth).Reverse()) Ring(a => joint.Socket(a, z), z);
        }
        double edge = f.HasBaseRing || body.Round > 0 ? 0 : Edge;
        if (edge > 0) Ring(a => body.Radius(a, 0) - edge, 0);

        // Outside
        var heights = new SortedSet<double> { edge, height - Edge };
        if (f.HasBaseRing) heights.UnionWith(new[] { f.BaseRingHeight, f.BaseRingHeight + Joint.RingDepth });
        heights.UnionWith(RoundSteps(body.Round));
        bool isCurved = design.Form != BodyForm.Straight || body.Twist != 0;
        if (isCurved) for (double z = edge + 1.5; z < height - Edge - .5; z += 1.5) heights.Add(z);
        if (hasPattern)
        {
            heights.UnionWith(new[] { bottom, top });
            if (!Patterns.IsUpright(pattern.Kind) || label is not null && engraving is null)
            {
                double step = Patterns.Step(pattern.Kind, cell);
                for (double z = Math.Ceiling(bottom / step) * step; z < top; z += step) heights.Add(z);
            }
            foreach (double share in new[] { .25, .5, 1 }) heights.UnionWith(new[] { bottom + share * pattern.Depth, top - share * pattern.Depth });
        }
        if (engraving is not null) AddFiner(heights, engraving.Bounds, edge, height - Edge);
        if (perforation is not null)
        {
            heights.RemoveWhere(z => z > perforation.From - .01 && z < perforation.To + .01);
            heights.UnionWith(new[] { perforation.From, perforation.To });
        }
        double last = double.MinValue;
        int outside = 0;
        Func<double, double, double> wall = Outside;
        foreach (double z in heights)
        {
            if (z - last < 1e-3) continue;
            if (z == perforation?.From) outside = solid.Count;
            solid.Ring(wall, z, body.PhaseAt(z));
            last = z;
        }

        // Shoulder and neck
        Ring(a => body.Radius(a, height) - Edge, height);
        if (c.Rim is null)
        {
            foreach (double z in JointSteps(f.NeckHeight - .4)) Ring(a => joint.Neck(a, z), height + z);
            Ring(a => joint.At(a, joint.Core - .4), c.RimTop);
            Ring(a => joint.At(a, joint.Inner + .4), c.RimTop);
        }
        else Ring(a => c.Inside(a, height) + .4, height);

        // Inside
        var inner = new SortedSet<double> { c.RimTop - .4, height - 1, c.FloorTop, c.FloorTop + 2 };
        for (double z = c.FloorTop + 1; z < height - 1; z += 1.5) inner.Add(z);
        inner.UnionWith(RoundSteps(body.Round).Select(z => c.FloorTop + z));
        int inside = 0;
        if (perforation is not null)
        {
            inner.RemoveWhere(z => z > perforation.From - .01 && z < perforation.To + .01);
            inner.UnionWith(new[] { perforation.From, perforation.To });
        }
        foreach (double z in inner.Reverse())
        {
            if (z < c.FloorTop) continue;
            if (z == perforation?.To) inside = solid.Count;
            Ring(a => c.Inside(a, z), z);
        }
        if (c.HasDisc) Ring(a => joint.At(a, c.PassRadius), c.LedgeTop);
        if (perforation is not null)
            solid.Replace(outside, inside, (into, first) =>
            {
                int columns = perforation.Columns;
                perforation.AddTo(into, first + outside * columns, first + (outside + 1) * columns, first + inside * columns, first + (inside + 1) * columns, (x, z) =>
                {
                    double angle = body.AngleAt(x) + body.PhaseAt(z), cos = Math.Cos(angle), sin = Math.Sin(angle), r = body.Radius(angle, z) - c.Recess(z), s = c.Inside(angle, z);
                    return (new(r * cos, r * sin, z), new(s * cos, s * sin, z));
                }, (x, z, radius) =>
                {
                    // No holes through the label, nor where the inside narrows and the wall is thick.
                    double angle = body.AngleAt(x) + body.PhaseAt(z);
                    if (!IsOnFace(pattern, body, x, z, radius) || IsAtHook(body, body.AngleAt(x), z, radius) || label?.IsNear(body.FromFront(angle), z, 1.5 + radius) == true) return false;
                    return new[] { z - radius, z + radius }.All(at => c.Inside(angle, at) > body.Inset(angle, at, f.Wall) - 4);
                });
            });

        var mesh = new TriangleMesh();
        solid.AddTo(mesh, isTube: c.HasDisc);
        bool isJoined = AddJoints(ref mesh, design, body, Math.Max(body.Round, f.HasBaseRing ? f.BaseRingHeight + Joint.RingDepth : Edge) + .4, Sides.JointEnd(height), out var key, isClosed: !c.HasSocket);
        if (c.Rim is { } turning) AddHinge(mesh, turning);
        if (Flip is { } flip) mesh = flip.Prepared(mesh);
        AddHooks(mesh);
        var (textStart, plate) = AddLabel(mesh, body, design, label);
        return new(mesh, textStart) { IsJoined = isJoined, Key = key, Holes = perforation?.Holes ?? 0, Label = plate };
    }

    /// <summary>The disc that lies on the ledge of a canister, as its floor.</summary>
    public PartMesh Disc(CanisterLayout c)
    {
        var solid = new GridSolid(Angles(c.Body, (int)LeastPoints(c.Body)));
        double r = c.DiscRadius, from = c.LedgeTop, to = c.FloorTop;
        foreach (var (radius, z) in new[] { (r - .3, from), (r, from + .3), (r, to - .3), (r - .3, to) }) solid.Ring(a => (c.Joint.At(a, radius), z));
        return Finish(solid);
    }

    public PartMesh BaseRing(Body body, double height)
    {
        const double play = .1;
        var solid = new GridSolid(Angles(body, (int)LeastPoints(body)));
        double end = height + Joint.RingDepth - play - .4;
        solid.Ring(a => (body.Radius(a, 0) - Joint.RingDepth + play, 0));
        solid.Ring(a => (body.Radius(a, 0) - .4, 0));
        solid.Ring(a => (body.Radius(a, .4), .4));
        // Small steps follow a curved body on both sides.
        for (double z = 1.5; z < end - .3; z += 1.5) Outer(z);
        Outer(end);
        // The slope of the wall goes over it.
        solid.Ring(a => (body.Radius(a, end) - .4, end));
        solid.Ring(a => (body.Radius(a, height - play) - Joint.RingDepth + play, height - play));
        for (double z = height - play - 1; z > .3; z--) Inner(z);
        void Outer(double z) => solid.Ring(a => (body.Radius(a, z), z));
        void Inner(double z) => solid.Ring(a => (body.Radius(a, z) - Joint.RingDepth + play, z));
        return Finish(solid, isTube: true);
    }

    /// <summary>Plates that divide a canister like a cake. They go in as one part.</summary>
    public PartMesh Insert(CanisterLayout c) => Insert(c.Design, Plates(c), c.FloorTop + .1, _ => c.InsideTop);
    static List<RoundPlate> Plates(CanisterLayout c) => Plates(c.Design, c.FloorTop + .1, _ => c.InsideTop, c.Room);
    /// <summary>The plates of that insert, which can be moved.</summary>
    public static IEnumerable<InsideItem> MovablePlates(CanisterLayout c) => Movable(Plates(c), c.FloorTop + .1);

    const double PlateThickness = 1.6;
    /// <summary>A plate of a round insert, from one radius to another.</summary>
    sealed record RoundPlate(double Angle, double Start, double End, double Top);

    static IEnumerable<InsideItem> Movable(List<RoundPlate> plates, double from) => plates.Select((p, i) =>
    {
        // The next plate can be on the other side of the front.
        double Way(int k) => (plates[(i + k + plates.Count) % plates.Count].Angle - p.Angle) * k is var way && way > 0 ? way : way + 2 * Math.PI;
        return InsideItem.Spoke(new(0, InsidePart.Divider, CanisterDesign.PlateGroup, false, i), p.Angle, p.Start, p.End, PlateThickness, from, p.Top, Way(-1), Way(1), Body.Front);
    });

    /// <param name="to">The upper end at an angle.</param>
    /// <param name="room">The free radius at an angle.</param>
    static List<RoundPlate> Plates(CanisterDesign design, double from, Func<double, double> to, Func<double, double> room)
    {
        const double play = .5;
        double core = design.CoreWidth > 0 ? design.CoreWidth / 2 : 0;
        return Enumerable.Range(0, design.Compartments).Select(i =>
        {
            double angle = Body.Front + 2 * Math.PI * design.PlateAt(i);
            // As long as both faces of the plate allow.
            double middle = room(angle) - play, aside = 1.1 * PlateThickness / 2 / middle, r = Math.Min(middle, Math.Min(room(angle - aside), room(angle + aside)) - play);
            return new RoundPlate(angle, core > 0 ? core - PlateThickness / 2 : .5, r, Math.Max(from + 5, to(angle)));
        }).ToList();
    }

    /// <param name="to">The upper end at an angle.</param>
    static PartMesh Insert(CanisterDesign design, List<RoundPlate> plates, double from, Func<double, double> to)
    {
        const double thickness = PlateThickness;
        var mesh = new TriangleMesh();
        double lowest = Math.Max(from + 5, Enumerable.Range(0, 72).Min(i => to(i * Math.PI / 36))), core = design.CoreWidth > 0 ? design.CoreWidth / 2 : 0;
        Solids.Prism(mesh, Circle(0, 0, core > 0 ? core : 2.4, 72), core > 0 ? new[] { Circle(0, 0, core - thickness, 72) } : null, (x, y, z) => new(x, y, z), from, lowest);
        foreach (var (angle, start, r, top) in plates)
        {
            double cos = Math.Cos(angle), sin = Math.Sin(angle), beside = thickness / 2;
            // The bevel in the corner of the floor stays free, and the upper corner is round.
            double round = Math.Min(core > 0 ? 6 : 1.5, Math.Min((r - start) / 3, (top - from) / 3));
            var plate = new Outline { (start, from), (r - 2.2, from), (r, from + 2.2) };
            plate.AddRange(Enumerable.Range(0, 9).Select(k => k * Math.PI / 16).Select(a => (r - round + round * Math.Cos(a), top - round + round * Math.Sin(a))));
            plate.Add((start, top));
            Solids.Prism(mesh, plate, null, (along, z, h) => new(along * cos + h * sin, along * sin - h * cos, z), -beside, beside);
        }
        return new(mesh, mesh.Vertices.Count);
    }

    // ---- Lids

    public double SocketDepth(LidDesign lid, Joint joint) => joint.SocketDepth + (lid.HasSeal ? Joint.SealThickness - Joint.RimGap : 0);
    public double LidHeight(LidDesign lid, Joint joint) => SocketDepth(lid, joint) + lid.Thickness;

    /// <summary>The frame whose outline a lid has.</summary>
    public static CanisterFrame LidFrame(CanisterFrame f, LidDesign lid)
    {
        double size = 2 * Body.LargestRadius(f);
        return lid.Shape switch
        {
            LidShape.Round => f.Shape == BodyShape.Round ? f : f with { Shape = BodyShape.Round, Size = size },
            LidShape.Polygon => f.Shape == BodyShape.Polygon && f.Sides == lid.Sides ? f : f with { Shape = BodyShape.Polygon, Sides = lid.Sides, Size = size },
            LidShape.Fluted => f.Shape == BodyShape.Fluted ? f : f with { Shape = BodyShape.Fluted, Size = size + 2 * f.FluteDepth },
            _ => f
        };
    }

    public PartMesh Lid(LidDesign lid, double phase)
    {
        var frame = LidFrame(f, lid);
        var body = new Body(frame, null, frame == f ? phase : 0);
        var joint = new Joint(f, Body.SmallestRadius(f));
        double depth = SocketDepth(lid, joint), top = depth + lid.Thickness, edge = 1;
        // Enough wall must stay between the grip and the socket.
        double grip = Math.Min(lid.GripDepth, lid.Overhang + Body.SmallestRadius(frame) - joint.Outer - f.Clearance - 1);
        double turn = body.PhaseAt(0), reference = body.Length / (2 * Math.PI);
        double Outside(double angle, double z)
        {
            double r = body.Radius(angle, 0) + lid.Overhang, limit = Math.Min(z - edge, top - edge - z);
            return lid.Grip == LidGrip.Smooth || limit <= 0 ? r : r - Math.Min(limit, grip * Relief.Grip(lid.Grip, lid.GripCount, body.Along(angle - turn) / reference, z, reference));
        }

        bool hasOpening = lid.OpeningLength > 0 && Fitted(lid.Text, new(0, 0, 10, 10)).Count == 0, hasPlate = !hasOpening && (lid.Text.Length > 0 || lid.HasHoles);
        double plate = joint.SocketCore - .6;
        int knurls = lid.Grip is LidGrip.Diamonds or LidGrip.Panels ? Relief.Cells(reference, 3) : lid.Grip == LidGrip.Smooth ? 0 : lid.GripCount;
        var solid = new GridSolid(Angles(body, Points(knurls, body)).Select(a => a + turn).ToArray());
        // The top pattern goes on up to the edge of an opening.
        Func<double, double> opening = hasOpening ? Opening(lid, joint, plate + .4) : _ => 0;
        if (hasOpening) solid.Ring(a => (opening(a), depth));
        if (hasPlate) solid.Ring(a => (joint.At(a, plate), depth));
        if (depth > joint.SocketDepth) solid.Ring(a => (joint.At(a, joint.SocketCore), depth));
        foreach (double z in JointSteps(joint.SocketDepth).Reverse()) solid.Ring(a => (joint.Socket(a, z), z));
        solid.Ring(a => (body.Radius(a, 0) + lid.Overhang - .4, 0));
        solid.Ring(a => (body.Radius(a, 0) + lid.Overhang, .4));
        Func<double, double, double> side = Outside;
        if (lid.Grip != LidGrip.Smooth) for (double z = edge; z < top - edge; z += .5) solid.Ring(side, z);
        solid.Ring(a => (body.Radius(a, 0) + lid.Overhang, top - edge));
        double Border(double angle) => body.Radius(angle, 0) + lid.Overhang - edge;
        solid.Ring(a => (Border(a), top));
        if (hasPlate) solid.Ring(a => (joint.At(a, plate), top));
        else if (lid.Top != LidTop.Plain)
        {
            double carve = Math.Min(.8, lid.Thickness - 1);
            int steps = (int)(Body.LargestRadius(frame) / .7);
            for (int i = steps - 1; i > 0; i--)
                solid.Ring(a =>
                {
                    double from = opening(a), r = from + (Border(a) - from) * i / steps, fade = Math.Clamp((Math.Min(Border(a) - r, hasOpening ? r - from : double.MaxValue) - 1.2) / .8, 0, 1);
                    return (r, top - carve * fade * Patterns.Top(lid.Top, r * Math.Cos(a), r * Math.Sin(a)));
                });
        }
        if (hasOpening) solid.Ring(a => (opening(a), top));
        var mesh = new TriangleMesh();
        solid.AddTo(mesh, isTube: hasPlate || hasOpening);
        if (hasPlate) AddPlate(mesh, lid, joint, plate + .4, depth, top);
        return new(mesh, mesh.Vertices.Count);
    }

    /// <summary>Distances from the middle and along the middle of a lid, within which it can have letters or an opening.</summary>
    (double Across, double Along, bool IsLong) Room(Joint joint, double radius)
    {
        bool isLong = f.HasShapedNeck && f.Shape is BodyShape.Oval or BodyShape.Rectangle;
        return (isLong ? joint.At(0, radius) : radius, isLong ? joint.At(Math.PI / 2, radius) : radius, isLong);
    }

    /// <summary>The edge of the rounded opening in a lid, as a distance from the middle at every angle.</summary>
    Func<double, double> Opening(LidDesign lid, Joint joint, double radius)
    {
        var (across, along, isLong) = Room(joint, radius);
        // Around the opening, a frame of the lid is left.
        double width = Math.Min(lid.OpeningWidth, 1.7 * along - 8), length = Math.Min(lid.OpeningLength, (isLong ? 2 : 1.7) * across - 8), round = Math.Min(length, width) / 2, x = length / 2 - round, y = width / 2 - round;
        return angle =>
        {
            double cos = Math.Abs(Math.Cos(angle)), sin = Math.Abs(Math.Sin(angle)), from = 0, to = x + y + 2 * round;
            for (int i = 0; i < 40; i++)
            {
                double at = (from + to) / 2, u = Math.Max(0, at * cos - x), v = Math.Max(0, at * sin - y);
                if (u * u + v * v < round * round) from = at; else to = at;
            }
            return from;
        };
    }

    /// <summary>The middle of a lid, with holes through it or letters cut into it.</summary>
    void AddPlate(TriangleMesh mesh, LidDesign lid, Joint joint, double radius, double from, double to)
    {
        static V3 Level(double x, double y, double z) => new(x, y, z);
        var plain = new Body(f);
        var disc = f.HasShapedNeck ? Angles(plain, (int)(plain.Length / 2)).Select(a => (joint.At(a, radius) * Math.Cos(a), joint.At(a, radius) * Math.Sin(a))).ToList() : Circle(0, 0, radius, 120);
        var (across, along, _) = Room(joint, radius);
        var letters = Letters(lid.Text, new(-across * .8, -along * .4, across * 1.6, along * .8));
        if (letters.Count > 0)
        {
            double depth = Math.Min(TextDepth, lid.Thickness / 2);
            Solids.Prism(mesh, disc, null, Level, from, to - depth);
            Solids.Prism(mesh, disc, letters.Select(l => l.Outline), Level, to - depth - .3, to);
            // What is within a letter, as in an "o", stays.
            foreach (var island in letters.SelectMany(l => l.Holes)) Solids.Prism(mesh, island, null, Level, to - depth - .3, to);
            return;
        }
        var holes = new List<Outline>();
        if (lid.HasHoles)
        {
            double step = lid.HoleSize * 1.7, row = step * Math.Sqrt(3) / 2, limit = radius - lid.HoleSize / 2 - 3;
            int most = (int)(Math.Max(limit, Body.LargestRadius(f)) / row) + 1;
            for (int j = -most; j <= most; j++)
                for (int i = -2 * most; i <= 2 * most; i++)
                {
                    double x = (i + (j % 2 == 0 ? 0 : .5)) * step, y = j * row;
                    if (Math.Sqrt(x * x + y * y) <= joint.At(Math.Atan2(y, x), limit)) holes.Add(Circle(x, y, lid.HoleSize / 2, 20));
                }
        }
        Solids.Prism(mesh, disc, holes, Level, from, to);
    }

    /// <summary>A soft ring between the rim of a neck and the lid.</summary>
    public PartMesh Seal()
    {
        var joint = new Joint(f, Body.SmallestRadius(f));
        var body = new Body(f);
        var solid = new GridSolid(Angles(body, (int)LeastPoints(body)));
        double low = f.NeckHeight, high = low + Joint.SealThickness;
        foreach (var (radius, z) in new[] { (joint.Inner, low), (joint.Core, low), (joint.Core, high), (joint.Inner, high) }) solid.Ring(a => (joint.At(a, radius), z));
        return Finish(solid, isTube: true);
    }

    // ---- Helpers

    static PartMesh Finish(GridSolid solid, bool isTube = false)
    {
        var mesh = new TriangleMesh();
        solid.AddTo(mesh, isTube);
        return new(mesh, mesh.Vertices.Count);
    }

    static Outline Circle(double x, double y, double radius, int points = 40) =>
        Enumerable.Range(0, points).Select(i => 2 * Math.PI * i / points).Select(a => (x + radius * Math.Cos(a), y + radius * Math.Sin(a))).ToList();

    /// <summary>A rounded opening around the middle.</summary>
    static Outline Slot(double length, double width)
    {
        double r = Math.Min(length, width) / 2, x = length / 2 - r, y = width / 2 - r;
        return Enumerable.Range(0, 64).Select(i => 2 * Math.PI * (i + .5) / 64).Select(a => (Math.Sign(Math.Cos(a)) * x + r * Math.Cos(a), Math.Sign(Math.Sin(a)) * y + r * Math.Sin(a))).ToList();
    }

    /// <summary>The outlines of a text, as large as an area allows and in its middle.</summary>
    List<Outline> Fitted(string content, Rect2 area) => Lettering.Fitted(content.Length == 0 ? Array.Empty<Outline>() : text.Outline(content), area);

    List<(Outline Outline, List<Outline> Holes)> Letters(string content, Rect2 area) => Lettering.Grouped(Fitted(content, area));
}
