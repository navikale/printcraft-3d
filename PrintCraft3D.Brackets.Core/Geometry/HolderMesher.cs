using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Geometry;

/// <summary>Builds the plate, the holder and the mounting of one bracket.</summary>
sealed class HolderMesher
{
    const double Bite = BracketLayout.Bite;
    readonly BracketLayout layout;
    readonly Bracket b;

    public HolderMesher(BracketLayout layout) => (this.layout, b) = (layout, layout.Bracket);

    double Front => -layout.Plate;
    double Half => layout.Width / 2;

    /// <summary>All that is one piece with the plate.</summary>
    public TriangleMesh Body()
    {
        var mesh = new TriangleMesh();
        switch (b.Kind)
        {
            case HolderKind.Flat: AddFlat(mesh); return mesh;
            case HolderKind.Corner: AddCorner(mesh); return mesh;
            case HolderKind.Saddle: AddSaddle(mesh); return mesh;
            case HolderKind.ShelfPin: AddShelfPin(mesh); return mesh;
            case HolderKind.CleatStrip: AddCleat(mesh); return mesh;
        }
        AddPlate(mesh);
        switch (b.Kind)
        {
            case HolderKind.Angle: AddTurned(mesh, AddAngle); break;
            case HolderKind.Offset: AddTurned(mesh, AddOffset); break;
            case HolderKind.Channel: AddChannel(mesh); break;
            case HolderKind.Hook:
                double low = layout.Foot.Y;
                Solids.LeftToRight(mesh, HookShape.Outline(b, layout.Way == Way.Standing).ConvertAll(q => (Front - q.X, low + q.Y)), null, -Half, Half);
                break;
            case HolderKind.Cradle: AddCradle(mesh); break;
            case HolderKind.Ring: AddRing(mesh); break;
            case HolderKind.Clip: AddClips(mesh); break;
            case HolderKind.Clamp: AddClamp(mesh); break;
            case HolderKind.Socket: AddSocket(mesh); break;
            case HolderKind.TieBase: AddTieBridges(mesh); break;
            case HolderKind.Board: AddPosts(mesh); break;
            case HolderKind.MagnetBar: AddMagnetBar(mesh); break;
        }
        switch (layout.Fixing)
        {
            case Fixing.DinRail: DinClip.AddTo(mesh, layout.Width / 2, layout.Plate, Bite); break;
            case Fixing.EdgeClamp: EdgeJaws.AddTo(mesh, layout); break;
            case Fixing.SlotRail: AddGuides(mesh); break;
        }
        if (layout.Wall is { } wall) foreach (double u in wall.Places) wall.Shape.AddToWall(mesh, wall.Place, u);
        return mesh;
    }

    // ---- Plates with holes

    /// <summary>A hole, or a slot along the second axis.</summary>
    static Outline Hole(double x, double y, double radius, double slot) => Shapes.Rounded(x, y, radius, radius + slot / 2, radius);

    /// <summary>A plate with holes for screws, whose heads are at its upper side.</summary>
    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    void AddScrewed(TriangleMesh mesh, Outline outline, IEnumerable<(double X, double Y)> screws, IEnumerable<Outline>? openings, double thick, Func<double, double, double, V3> place)
    {
        double hole = WallHook.HoleOf(b.Screw) / 2, sink = b.Head == ScrewHead.Countersunk ? WallHook.SinkOf(b.Screw) : 0;
        var plate = new TriangleMesh();
        Solids.Bevelled(plate, outline, openings ?? Array.Empty<Outline>(), screws.Select(s => (Hole(s.X, s.Y, hole, b.SlotLength), Hole(s.X, s.Y, hole + sink, b.SlotLength))), 0, thick, sink);
        for (int i = 0; i < plate.Vertices.Count; i++) plate.Vertices[i] = place(plate.Vertices[i].X, plate.Vertices[i].Y, plate.Vertices[i].Z);
        mesh.Append(plate);
    }

    Func<double, double, double, V3> OnWall => (x, z, out_) => new(x, -out_, z);

    void AddPlate(TriangleMesh mesh)
    {
        double w = layout.Width, h = layout.Height;
        var outline = Outlines.Rectangle(new(-Half, 0, w, h));
        if (layout.Fixing != Fixing.Ties) { AddScrewed(mesh, outline, layout.Holes, null, layout.Plate, OnWall); return; }
        // Every tie goes through two slots, and around the pole behind.
        double tall = b.TieWidth + .8;
        var slots = layout.Holes.SelectMany(q => new[] { -1, 1 }.Select(side => Outlines.Rectangle(new(side * (Half - 5) - 1.25, q.Z - tall / 2, 2.5, tall))));
        AddScrewed(mesh, outline, Array.Empty<(double, double)>(), slots, layout.Plate, OnWall);
    }

    /// <summary>Ridges at the back that keep it straight in the slot of an aluminum profile.</summary>
    void AddGuides(TriangleMesh mesh)
    {
        double half = Parts.Of(b.Profile) / 2 - .2, clear = WallHook.HoleOf(b.Screw) / 2 + 1 + b.SlotLength / 2;
        double end = b.IsProfileLevel ? Half : layout.Height, at = b.IsProfileLevel ? -Half : 0;
        var line = layout.Holes.Select(q => b.IsProfileLevel ? q.X : q.Z).OrderBy(q => q).ToList();
        double middle = layout.Holes.Count > 0 ? layout.Holes[0].Z : layout.Height / 2;
        foreach (double stop in line.Append(end + clear))
        {
            double to = Math.Min(stop - clear, end);
            // Bevelled at the sides and at the ends, so it needs no supports and finds its way into the slot.
            if (to - at > 5)
            {
                var (from, until) = (at, to);
                List<V3> Ring(double y, double less) => (b.IsProfileLevel
                    ? new List<V3> { new(from + less, y, middle - half + less), new(from + less, y, middle + half - less), new(until - less, y, middle + half - less), new(until - less, y, middle - half + less) }
                    : new List<V3> { new(-half + less, y, from + less), new(-half + less, y, until - less), new(half - less, y, until - less), new(half - less, y, from + less) }).ToList();
                Solids.Loft(mesh, new[] { Ring(-Bite, 0), Ring(0, 0), Ring(1.5, 1.5) });
            }
            at = stop + clear;
        }
    }

    // ---- Angles

    /// <summary>Adds what is drawn with the leg at the lower end, turned over if it belongs to the upper one.</summary>
    void AddTurned(TriangleMesh mesh, Action<TriangleMesh> add)
    {
        if (!b.IsLegOnTop) { add(mesh); return; }
        var own = new TriangleMesh();
        add(own);
        var turned = new TriangleMesh();
        turned.Vertices.AddRange(own.Vertices.Select(v => new V3(v.X, v.Y, layout.Height - v.Z)));
        turned.Faces.AddRange(own.Faces.Select(f => (f.A, f.C, f.B)));
        turned.SolidStarts.AddRange(own.SolidStarts);
        mesh.Append(turned);
    }

    void AddAngle(TriangleMesh mesh)
    {
        double a = b.Angle * Math.PI / 180, thick = layout.LegThickness, low = layout.Foot.Y, corner = low + thick, reach = Reach;
        // Out from the corner along the leg, and up from its inner face, both as distance out and height
        var (along, up) = ((X: Math.Sin(a), Y: Math.Cos(a)), (X: -Math.Cos(a), Y: Math.Sin(a)));
        (double, double) At(double s, double t) => (Front - (s * along.X + t * up.X), corner + s * along.Y + t * up.Y);
        V3 Place(double s, double x, double t) { var (y, z) = At(s, t - thick); return new(x, y, z); }
        double start = b.Angle == 90 ? -Bite : 0;
        AddLeg(mesh, reach, thick, start, Place);
        // What fills the outside of the corner
        if (b.Angle != 90)
        {
            var hull = Hull(new Outline { At(0, 0), At(0, -thick), At(Bite, -thick), At(Bite, 0), (Front + Bite, low), (Front, low), (Front + Bite, corner) });
            Solids.LeftToRight(mesh, hull, null, -Half, Half);
        }
        if (b.Rib == RibKind.None) return;
        double rib = layout.RibWidth, high = Math.Min(layout.Height - corner, Math.Max(reach, 12)), far = Math.Min(reach, high * 1.3);
        if (high < 4) return;
        var triangle = new Outline { (Front + Bite, corner - Bite), At(far, -Bite), At(far, 1.5), (Front, low + thick + high), (Front + Bite, low + thick + high) };
        var window = new List<Outline>();
        if (Math.Min(far, high) > 45 && b.Angle == 90)
        {
            // A wide rib is open in the middle, with a strut that carries.
            double edge = Math.Max(8, rib * 2), left = edge, floor = edge, size = 1 - edge * 2.6 / Math.Min(far, high);
            var (w, h) = ((far - edge) * size, (high - edge) * size);
            window.Add(Polygons.RoundPolygon(new Outline { (Front - left, corner + floor), (Front - left - w, corner + floor), (Front - left, corner + floor + h) }, 2));
        }
        foreach (double x in b.Rib switch { RibKind.OneSide => new[] { -Half }, RibKind.BothSides => new[] { -Half, Half - rib }, _ => new[] { -rib / 2 } })
            Solids.LeftToRight(mesh, Outlines.Clean(triangle), window, x, x + rib);
    }

    /// <summary>Length of the second leg.</summary>
    public double Reach => LegReach(layout);
    public static double LegReach(BracketLayout layout)
    {
        var b = layout.Bracket;
        return Math.Max(b.Reach, b.Leg switch
        {
            LegUse.Motor => Parts.Of(b.Motor).Face + 2, LegUse.Bearing => Parts.Of(b.Bearing).Outside + 6, LegUse.RoundOpening => b.Diameter + 6, LegUse.Opening => b.OpeningLength + 6, LegUse.Magnet => b.MagnetDiameter + 5, _ => b.LegScrews > 0 ? BracketLayout.HeadOf(b) + 6 + b.SlotLength : 5
        });
    }

    /// <summary>Holes for screws in the second leg.</summary>
    public IReadOnlyList<(double X, double Y)> LegHoles => layout.InLeg(new(-Half, 0, layout.Width, Reach), b.LegScrews, BracketLayout.HeadOf(b), BracketLayout.HeadOf(b) + b.SlotLength).Select(q => (q.Z, q.X)).ToList();

    void AddLeg(TriangleMesh mesh, double reach, double thick, double start, Func<double, double, double, V3> place)
    {
        // Corners are cut where no rib stands on them.
        double left = b.Rib is RibKind.None or RibKind.Middle ? 2 : 0, right = b.Rib == RibKind.BothSides ? 0 : 2;
        var edge = Outlines.Clean(new Outline { (start, -Half), (reach - left, -Half), (reach, -Half + left), (reach, Half - right), (reach - right, Half), (start, Half) });
        // Ribs take their part of the width, and the end of the leg is further from the plate than its beginning.
        double x = b.Rib == RibKind.OneSide ? layout.RibWidth / 2 : 0, middle = reach / 2;
        void Layer(Outline hole, double from, double to, params Outline[] more) => Solids.Prism(mesh, edge, more.Prepend(hole), place, from, to);
        switch (b.Leg)
        {
            case LegUse.Screws:
                // Slots run along the leg.
                double r = WallHook.HoleOf(b.Screw) / 2, sink = b.Head == ScrewHead.Countersunk ? WallHook.SinkOf(b.Screw) : 0;
                Outline Slot((double X, double Y) q, double radius) => Shapes.Rounded(q.X, q.Y, radius + b.SlotLength / 2, radius, radius);
                var plate = new TriangleMesh();
                Solids.Bevelled(plate, edge, Array.Empty<Outline>(), LegHoles.Select(q => (Slot(q, r), Slot(q, r + sink))), 0, thick, sink);
                for (int i = 0; i < plate.Vertices.Count; i++) plate.Vertices[i] = place(plate.Vertices[i].X, plate.Vertices[i].Y, plate.Vertices[i].Z);
                mesh.Append(plate);
                break;
            case LegUse.Motor:
                var (_, _, apart, collar, screw) = Parts.Of(b.Motor);
                Layer(Shapes.Circle(middle, x, collar / 2 + .3), 0, thick, new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) }.Select(s => Shapes.Circle(middle + s.Item1 * apart / 2, x + s.Item2 * apart / 2, screw / 2 + .25)).ToArray());
                break;
            case LegUse.Bearing:
                // It is pressed in from above, and lies on a rim that only its outer ring touches.
                var (_, _, outside, wide) = Parts.Of(b.Bearing);
                Layer(Shapes.Circle(middle, x, outside / 2 - 2), 0, thick - wide);
                Layer(Shapes.Circle(middle, x, outside / 2 + b.Play / 4), thick - wide - .1, thick);
                break;
            case LegUse.RoundOpening: Layer(Shapes.Circle(middle, x, b.Diameter / 2), 0, thick); break;
            case LegUse.Opening: Layer(Outlines.Rectangle(new(middle - b.OpeningLength / 2, x - b.OpeningWidth / 2, b.OpeningLength, b.OpeningWidth)), 0, thick); break;
            default:
                Solids.Prism(mesh, edge, null, place, 0, thick - b.MagnetThickness - .2);
                Layer(Shapes.Circle(middle, x, b.MagnetDiameter / 2 + .1), thick - b.MagnetThickness - .3, thick);
                break;
        }
    }

    /// <summary>A second plate in front of the first, which goes on in the other direction.</summary>
    void AddOffset(TriangleMesh mesh)
    {
        double thick = layout.LegThickness, low = layout.Foot.Y, reach = Math.Max(b.Reach, BracketLayout.HeadOf(b) + 6 + b.SlotLength), far = Math.Max(b.Offset, thick + .5);
        Solids.LeftToRight(mesh, new() { (Front + Bite, low), (Front - far + .1, low), (Front - far + .1, low + thick), (Front + Bite, low + thick) }, null, -Half, Half);
        AddScrewed(mesh, Outlines.Rectangle(new(-Half, low + thick - reach, layout.Width, reach)), OffsetHoles, null, thick, (x, z, d) => new(x, Front - far + thick - d, z));
    }

    public IReadOnlyList<(double X, double Y)> OffsetHoles
    {
        get
        {
            double thick = layout.LegThickness, reach = Math.Max(b.Reach, BracketLayout.HeadOf(b) + 6 + b.SlotLength);
            return BracketLayout.Spread(new(-Half, layout.Foot.Y + thick - reach, layout.Width, reach - (b.Offset > thick + .5 ? thick : 0)), b.LegScrews, BracketLayout.HeadOf(b), BracketLayout.HeadOf(b) + b.SlotLength);
        }
    }

    // ---- Profiles along a pipe or a board

    double Lower => layout.Foot.Y;
    double Middle => b.IsUpright ? 0 : layout.Foot.Y + layout.Foot.Height / 2;

    /// <summary>Extrudes a section, given as way across and distance out from the plate.</summary>
    void Along(TriangleMesh mesh, Outline section, IEnumerable<Outline>? holes = null, double? from = null, double? to = null)
    {
        if (b.IsUpright) Solids.Upright(mesh, OnPlan(section), holes?.Select(OnPlan), from ?? Lower, to ?? Lower + layout.Foot.Height);
        else Solids.LeftToRight(mesh, OnPlan(section), holes?.Select(OnPlan), from ?? -Half, to ?? Half);
        Outline OnPlan(Outline o) => b.IsUpright ? o.ConvertAll(q => (q.X, Front - q.Y)) : o.ConvertAll(q => (Front - q.Y, Middle + q.X));
    }

    static Outline Arc(double x, double y, double radius, double from, double to, int pieces = 40) => Enumerable.Range(0, pieces + 1).Select(k => from + (to - from) * k / pieces).Select(a => (x + radius * Math.Sin(a), y + radius * Math.Cos(a))).ToList();

    /// <summary>Middles of things in a row across.</summary>
    double[] Row(double pitch) => Enumerable.Range(0, b.Count).Select(k => (k - (b.Count - 1) / 2.0) * pitch).ToArray();

    /// <summary>Half the angle of the mouth of a clip.</summary>
    public static double MouthOf(Bracket b) => Math.Asin(Math.Clamp((b.Mouth > 0 ? b.Mouth : b.Diameter * .8) / b.Diameter, .1, .98));

    void AddClips(TriangleMesh mesh)
    {
        double r = b.Diameter / 2, wall = b.Wall, outer = r + wall, at = wall + r, mouth = MouthOf(b), foot = outer * .62;
        foreach (double s in Row(2 * outer + BracketLayout.ClipGap))
        {
            Along(mesh, Outlines.Clean(Arc(s, at, outer, mouth, 2 * Math.PI - mouth, 72).Concat(Arc(s, at, r, 2 * Math.PI - mouth, mouth, 72)).ToList()));
            // Round ends lead the pipe in.
            foreach (int side in new[] { -1, 1 }) Along(mesh, Shapes.Circle(s + side * (r + wall / 2) * Math.Sin(mouth), at + (r + wall / 2) * Math.Cos(mouth), wall * .5));
            double wide = Math.Asin(foot / (r + wall / 2));
            Along(mesh, Outlines.Clean(new Outline { (s - foot, -Bite), (s + foot, -Bite) }.Concat(Arc(s, at, r + wall / 2, Math.PI - wide, Math.PI + wide, 24)).ToList()));
        }
    }

    void AddRing(TriangleMesh mesh)
    {
        double r = b.Diameter / 2 + b.Play, wall = b.Wall, half = (b.Count * (2 * r + wall) + wall) / 2, deep = 2 * (r + wall), soft = Math.Min(r + wall, half) * .7;
        var outline = Outlines.Clean(new Outline { (-half, -Bite), (half, -Bite) }.Concat(Arc(half - soft, deep - soft, soft, Math.PI / 2, 0, 16)).Concat(Arc(soft - half, deep - soft, soft, 0, -Math.PI / 2, 16)).ToList());
        var holes = Row(2 * r + wall).Select(s => Shapes.Circle(s, wall + r, r)).ToList();
        if (!(b.IsUpright && b.HasFloor)) { Along(mesh, outline, holes); return; }
        Along(mesh, outline, holes, Lower + 1.9);
        // A tool stands on the floor. Dust and water leave through the holes.
        Along(mesh, outline, b.IsOpen ? Row(2 * r + wall).Select(s => Shapes.Circle(s, wall + r, r * .5)).ToList() : null, Lower, Lower + 2);
    }

    void AddChannel(TriangleMesh mesh)
    {
        double half = b.Gap / 2 + b.Play, wall = b.Wall, reach = b.Reach, length = b.IsUpright ? layout.Foot.Height : layout.Width, floor = b.IsUpright && b.HasFloor ? wall : 0;
        // Screws from the sides hold the board.
        var holes = SideHoles(length, floor);
        foreach (int side in new[] { -1, 1 })
        {
            double near = side < 0 ? -half - wall : half;
            var outline = Outlines.Rectangle(new(-Bite, 0, reach + Bite, length));
            var round = holes.Select(q => Shapes.Circle(q.X, q.Y, WallHook.HoleOf(b.Screw) / 2)).ToList();
            if (b.IsUpright) Solids.LeftToRight(mesh, outline.ConvertAll(q => (Front - q.X, Lower + q.Y)), round.Select(o => o.ConvertAll(q => (Front - q.X, Lower + q.Y))), near, near + wall);
            else Solids.Upright(mesh, outline.ConvertAll(q => (q.Y - Half, Front - q.X)), round.Select(o => o.ConvertAll(q => (q.Y - Half, Front - q.X))), Middle + near, Middle + near + wall);
        }
        if (floor > 0) Along(mesh, Outlines.Rectangle(new(-half - .5, -Bite, 2 * half + 1, reach + Bite)), null, Lower, Lower + floor);
    }

    IReadOnlyList<(double X, double Y)> SideHoles(double length, double floor)
    {
        double hole = WallHook.HoleOf(b.Screw);
        return b.LegScrews == 0 ? Array.Empty<(double, double)>() : BracketLayout.Spread(new(0, floor, b.Reach, length - floor), b.LegScrews, hole, hole);
    }
    /// <summary>Screws that go through each side of a channel.</summary>
    public int SideScrews => b.Kind == HolderKind.Channel ? SideHoles(b.IsUpright ? layout.Foot.Height : layout.Width, b.IsUpright && b.HasFloor ? b.Wall : 0).Count : 0;

    void AddCradle(TriangleMesh mesh)
    {
        double half = b.Gap / 2 + b.Play, deep = b.Reach + 2 * b.Play, wall = b.Wall, lip = Math.Min(b.Lip, half), floor = b.HasFloor ? wall : 0, top = Lower + layout.Foot.Height;
        // Walls at the sides, and lips that keep it in
        foreach (int side in new[] { -1, 1 })
        {
            var outline = lip < 1 ? new Outline { (half, -Bite), (half + wall, -Bite), (half + wall, deep), (half, deep) }
                : half - lip < 1 ? new Outline { (0, deep), (half, deep), (half, -Bite), (half + wall, -Bite), (half + wall, deep + wall), (0, deep + wall) }
                : new Outline { (half, -Bite), (half + wall, -Bite), (half + wall, deep + wall), (half - lip, deep + wall), (half - lip, deep), (half, deep) };
            if (half - lip < 1) outline = outline.ConvertAll(q => (q.X == 0 ? -.2 : q.X, q.Y));
            Solids.Upright(mesh, outline.ConvertAll(q => (side * q.X, Front - q.Y)), null, Lower, top);
        }
        if (floor == 0) return;
        double x0 = half - 10, y0 = deep - 10;
        var hole = b.IsOpen && x0 > 3 && y0 > 6 ? new[] { Shapes.Rounded(0, Front - deep / 2, x0, y0 / 2, Math.Min(4, Math.Min(x0, y0 / 2) * .9)) } : null;
        Solids.Upright(mesh, Outlines.Rectangle(Rect2.Between((-half - .5, Front + Bite), (half + .5, Front - deep - (lip < 1 ? 0 : wall * .9)))), hole, Lower, Lower + floor);
    }

    // ---- Clamps

    double ClampAt => b.Wall + b.Diameter / 2;
    const double Split = .5;

    IEnumerable<(double S, double W)> BoltsOf(double half)
    {
        double ear = BracketLayout.EarOf(b), length = b.IsUpright ? layout.Foot.Height : layout.Width, start = b.IsUpright ? Lower : -Half;
        int count = length > 4 * ear ? 2 : 1;
        for (int i = 0; i < count; i++)
            foreach (int side in new[] { -1, 1 }) yield return (side * (half - ear / 2), start + (count == 1 ? length / 2 : i == 0 ? ear / 2 : length - ear / 2));
    }
    public int Bolts => BoltsOf(BracketLayout.ClampHalf(b)).Count();
    /// <summary>Length of a screw that closes the clamp.</summary>
    public double BoltLength => Math.Floor(CapEar + ClampAt - 1);
    double CapEar => b.Wall + 1;

    /// <summary>A flat block with holes across, at both sides of a clamp.</summary>
    void AddEars(TriangleMesh mesh, double from, double to, double hole)
    {
        double half = BracketLayout.ClampHalf(b), inner = b.Diameter / 2 + b.Wall - Bite, start = b.IsUpright ? Lower : -Half, length = b.IsUpright ? layout.Foot.Height : layout.Width;
        foreach (int side in new[] { -1, 1 })
        {
            var outline = Outlines.Rectangle(Rect2.Between((side * inner, start), (side * half, start + length)));
            var holes = hole > 0 ? BoltsOf(half).Where(q => Math.Sign(q.S) == side).Select(q => Shapes.Circle(q.S, q.W, hole / 2)).ToList() : null;
            if (b.IsUpright) Solids.Prism(mesh, outline, holes, (s, w, o) => new(s, Front - o, w), from, to);
            else Solids.Prism(mesh, outline.ConvertAll(q => (q.Y, q.X)), holes?.Select(h => h.ConvertAll(q => (q.Y, q.X))), (w, s, o) => new(w, Front - o, Middle + s), from, to);
        }
    }

    void AddClamp(TriangleMesh mesh)
    {
        double r = b.Diameter / 2, block = r + b.Wall, top = ClampAt - Split, turn = Math.Acos(Split / r);
        Along(mesh, Outlines.Clean(new Outline { (-block, -Bite), (block, -Bite), (block, top) }.Concat(Arc(0, ClampAt, r, Math.PI - turn, Math.PI + turn)).Append((-block, top)).ToList()));
        AddEars(mesh, -Bite, 1, 0);
        AddEars(mesh, .9, top, BracketLayout.HoleOf(b));
    }

    /// <summary>The loose half of a clamp, or null.</summary>
    public TriangleMesh? Cap()
    {
        if (b.Kind != HolderKind.Clamp) return null;
        var mesh = new TriangleMesh();
        double r = b.Diameter / 2, outer = r + b.Wall, start = ClampAt + Split, turn = Math.Acos(Split / r), wide = Math.Acos(Split / outer);
        Along(mesh, Outlines.Clean(Arc(0, ClampAt, outer, wide, -wide, 48).Concat(Arc(0, ClampAt, r, -turn, turn)).ToList()));
        AddEars(mesh, start, start + CapEar, b.Bolt + .4);
        return mesh;
    }

    /// <summary>A strap over a pipe, with ears that are screwed to the wall.</summary>
    void AddSaddle(TriangleMesh mesh)
    {
        double r = b.Diameter / 2, outer = r + b.Wall, thick = SaddleThickness, long_ = Math.Max(b.Length, BracketLayout.HeadOf(b) + 3 + b.SlotLength), ear = SaddleEar;
        Outline arch = new Outline { (outer, 0) }.Concat(Arc(0, r, outer, Math.PI / 2, -Math.PI / 2, 48)).Append((-outer, 0)).Append((-r, 0)).Concat(Arc(0, r, r, -Math.PI / 2, Math.PI / 2, 48)).Append((r, 0)).ToList();
        Solids.Upright(mesh, Outlines.Clean(arch.ConvertAll(q => (q.X, -q.Y))), null, 0, long_);
        foreach (int side in b.IsOneSided ? new[] { 1 } : new[] { -1, 1 })
            AddScrewed(mesh, Outlines.Rectangle(Rect2.Between((side * (outer - Math.Min(Bite, b.Wall / 2)), 0), (side * (outer + ear), long_))), new[] { (side * (outer + ear / 2 + .5), long_ / 2) }, null, thick, OnWall);
    }
    double SaddleEar => BracketLayout.HeadOf(b) + 5;
    double SaddleThickness => Math.Max(b.Thickness, b.Head == ScrewHead.Countersunk ? WallHook.SinkOf(b.Screw) + .8 : 0);

    // ---- On the plate. The underside of these rises at 45° in the way they are printed.

    /// <summary>The direction that is down on the printer, along the plate.</summary>
    (double X, double Z) Down => layout.Way switch { Way.Standing => (0, -1), Way.UpsideDown => (0, 1), Way.OnSide => (-1, 0), _ => (0, 0) };

    /// <summary>An outline that is swept downwards.</summary>
    Outline Dropped(Outline outline, double by)
    {
        var (dx, dz) = Down;
        if (dx == 0 && dz == 0) return outline;
        double middle = (outline.Max(q => q.X * dx + q.Y * dz) + outline.Min(q => q.X * dx + q.Y * dz)) / 2;
        return outline.ConvertAll(q => q.X * dx + q.Y * dz > middle + 1e-6 ? (q.X + dx * by, q.Y + dz * by) : q);
    }

    /// <summary>Something that stands out from the plate, with holes down to the plate.</summary>
    void AddBoss(TriangleMesh mesh, Outline outline, IReadOnlyList<Outline> holes, double height)
    {
        var place = OnWall;
        Shapes.Levels(mesh, new (double, IReadOnlyList<Outline>)[] { (layout.Plate - .8, holes.Prepend(Dropped(outline, height)).ToList()), (layout.Plate, holes.Prepend(Dropped(outline, height)).ToList()), (layout.Plate + height, holes.Prepend(outline).ToList()) }, null, place);
    }

    void AddSocket(TriangleMesh mesh)
    {
        double r = b.Diameter / 2 + b.Play, outer = r + b.Wall, z = layout.CenterZ;
        if (!b.IsOpen) { AddBoss(mesh, Shapes.Circle(0, z, outer), new[] { Shapes.Circle(0, z, r) }, b.Reach); return; }
        // Open at the top, where the rod is laid in
        Outline cup = Arc(0, z, outer, Math.PI / 2, 1.5 * Math.PI, 36).Append((-outer, z + outer)).Append((-r, z + outer)).Concat(Arc(0, z, r, 1.5 * Math.PI, Math.PI / 2, 36)).Append((r, z + outer)).Append((outer, z + outer)).ToList();
        var low = layout.Way != Way.Standing ? cup : cup.Select((q, i) => i <= 36 ? (q.X, q.Y - b.Reach) : q).ToList();
        Shapes.Levels(mesh, new (double, IReadOnlyList<Outline>)[] { (layout.Plate - .8, new[] { low }), (layout.Plate, new[] { low }), (layout.Plate + b.Reach, new[] { cup }) }, null, OnWall);
    }

    void AddPosts(TriangleMesh mesh)
    {
        double z = layout.CenterZ;
        foreach (int side in new[] { -1, 1 })
            foreach (int up in new[] { -1, 1 })
            {
                var (x, y) = (side * b.BoardWidth / 2, z + up * b.BoardHeight / 2);
                AddBoss(mesh, Shapes.Circle(x, y, BracketLayout.PostOf(b)), new[] { Shapes.Circle(x, y, BracketLayout.HoleOf(b) / 2) }, b.Standoff);
            }
    }

    void AddTieBridges(TriangleMesh mesh)
    {
        double rise = BracketLayout.TieRise, foot = BracketLayout.TieBridge(b), half = (b.TieWidth + 1) / 2;
        for (int i = 0; i < b.Count; i++)
        {
            double z = layout.Foot.Y + foot / 2 + i * (foot + 4);
            Outline Seen(params (double O, double Z)[] points) => points.Select(q => (Front - q.O, z + q.Z)).ToList();
            // The tie goes through below the bridge, and around the cable on it.
            Solids.LeftToRight(mesh, Seen((-Bite, -foot / 2), (0, -foot / 2), (rise, -foot / 2 + rise), (rise, foot / 2 - rise), (0, foot / 2), (-Bite, foot / 2)), new[] { Seen((.2, -half), (2.4, -half), (2.4, half), (.2, half)) }, layout.Foot.X, layout.Foot.Right);
        }
    }

    void AddMagnetBar(TriangleMesh mesh)
    {
        double deep = BracketLayout.MagnetBlock(b), z = layout.Foot.Y + layout.Foot.Height / 2, pitch = b.MagnetDiameter + 3, w = (b.Count * pitch + 3) / 2, h = (b.MagnetDiameter + 5) / 2;
        Outline Edge(double more) => Shapes.Rounded(0, z, w + more, h + more, 2 + more);
        var holes = Row(pitch).Select(x => Shapes.Circle(x, z, b.MagnetDiameter / 2 + .1)).ToList();
        Shapes.Levels(mesh, new (double, IReadOnlyList<Outline>)[] { (layout.Plate - .8, holes.Prepend(Edge(deep)).ToList()), (layout.Plate, holes.Prepend(Edge(deep)).ToList()), (layout.Plate + deep, holes.Prepend(Edge(0)).ToList()) }, null, OnWall);
    }

    // ---- Without a plate for mountings

    /// <summary>The arms of a flat plate as rectangles, each with its screws.</summary>
    void AddFlat(TriangleMesh mesh)
    {
        double w = Math.Max(b.Width, BracketLayout.HeadOf(b) + 4), half = w / 2, arm = Math.Max(b.Reach, half + BracketLayout.HeadOf(b) + 5), thick = SaddleThickness;
        bool left = b.Shape is FlatShape.Tee or FlatShape.Cross, right = b.Shape != FlatShape.Straight, down = b.Shape is FlatShape.Straight or FlatShape.Cross or FlatShape.Tee;
        double low = down ? 0 : arm - half, c = arm;
        // Around it from the lower right corner of the upright arm
        var o = new Outline();
        if (down) o.AddRange(new[] { (-half, 0.0), (half, 0.0), (half, c - half) }); else o.AddRange(new[] { (-half, c - half), (half, c - half) });
        if (right) o.AddRange(new[] { (arm, c - half), (arm, c + half), (half, c + half) });
        if (b.Shape != FlatShape.Tee) o.AddRange(new[] { (half, 2 * arm), (-half, 2 * arm) });
        if (left) o.AddRange(new[] { (-half, c + half), (-arm, c + half), (-arm, c - half), (-half, c - half) });
        var outline = Polygons.RoundPolygon(Outlines.Clean(o), Math.Min(4, half * .8));
        AddScrewed(mesh, outline.ConvertAll(q => (q.X, q.Y - low)), FlatHoles.Select(q => (q.X, q.Y - low)), null, thick, OnWall);
    }

    public IReadOnlyList<(double X, double Y)> FlatHoles
    {
        get
        {
            double head = BracketLayout.HeadOf(b), w = Math.Max(b.Width, head + 4), half = w / 2, arm = Math.Max(b.Reach, half + head + 5), length = arm - half;
            var arms = new List<Rect2>();
            if (b.Shape is not FlatShape.Corner) arms.Add(new(-half, 0, w, length));
            if (b.Shape is not FlatShape.Tee) arms.Add(new(-half, arm + half, w, length));
            if (b.Shape is not FlatShape.Straight) arms.Add(new(half, arm - half, length, w));
            if (b.Shape is FlatShape.Tee or FlatShape.Cross) arms.Add(new(-arm, arm - half, length, w));
            // Slots run up and down.
            return arms.SelectMany(a => BracketLayout.Spread(a, b.Screws, head, head + b.SlotLength)).ToList();
        }
    }

    /// <summary>Three plates at right angles, for the corners of boxes, tables and cabinets.</summary>
    void AddCorner(TriangleMesh mesh)
    {
        double size = CornerSize, t = SaddleThickness;
        var holes = CornerHoles;
        var edge = Outlines.Rectangle(new(0, 0, size, size));
        // Leaning on the wall, on the left side, and on the floor. All heads are inside.
        AddScrewed(mesh, edge, holes, null, t, (x, z, d) => new(x - size / 2, -d, z));
        AddScrewed(mesh, edge, holes, null, t, (z, y, d) => new(d - size / 2, -y, z));
        AddScrewed(mesh, edge, holes, null, t, (y, x, d) => new(x - size / 2, -y, d));
    }

    public double CornerSize => Math.Max(b.Reach, SaddleThickness + BracketLayout.HeadOf(b) + 6 + b.SlotLength);
    public IReadOnlyList<(double X, double Y)> CornerHoles
    {
        get
        {
            double t = SaddleThickness, size = CornerSize, head = BracketLayout.HeadOf(b);
            return BracketLayout.Spread(new(t, t, size - t, size - t), b.Screws, head, head + b.SlotLength);
        }
    }

    /// <summary>A pin for the row of holes in the side of a cabinet. The shelf lies on its flat side.</summary>
    void AddShelfPin(TriangleMesh mesh)
    {
        double r = b.Diameter / 2 - b.Play / 4, flat = r * .55, half = Math.Max(b.Width / 2, r + 1), wide = Math.Acos(flat / r), deep = Math.Max(b.Thickness, r + flat);
        // Both have their flat side in one plane, on which it is printed. The section is drawn as way across and height.
        Outline peg = Arc(0, 0, r, wide, 2 * Math.PI - wide, 40).ToList();
        Solids.FrontToBack(mesh, Outlines.Clean(peg), null, -Bite, b.Length);
        double low = flat - deep, soft = Math.Min(2, deep * .4);
        Solids.FrontToBack(mesh, new() { (-half, flat), (-half, low + soft), (-half + soft, low), (half - soft, low), (half, low + soft), (half, flat) }, null, -b.Reach, 0);
    }

    /// <summary>The part of a French cleat that stays on the wall. Its upper edge slopes towards the wall.</summary>
    void AddCleat(TriangleMesh mesh)
    {
        double thick = Math.Max(b.Gap, SaddleThickness), high = CleatHeight(thick);
        var place = OnWall;
        // The heads of the screws are below the slope, in a part that is flat at both sides.
        AddScrewed(mesh, Outlines.Rectangle(new(-b.Width / 2, 0, b.Width, high - thick)), CleatHoles, null, thick, place);
        Solids.LeftToRight(mesh, new() { (0, high - thick - Bite), (-thick, high - thick - Bite), (-thick, high), (0, high - thick) }, null, -b.Width / 2, b.Width / 2);
    }
    double CleatHeight(double thick) => Math.Max(b.Height, thick + BracketLayout.HeadOf(b) + 6 + b.SlotLength);
    public IReadOnlyList<(double X, double Y)> CleatHoles
    {
        get
        {
            double thick = Math.Max(b.Gap, SaddleThickness);
            return BracketLayout.Spread(new(-b.Width / 2, 0, b.Width, CleatHeight(thick) - thick), b.Screws, BracketLayout.HeadOf(b), BracketLayout.HeadOf(b) + b.SlotLength);
        }
    }

    /// <summary>The convex hull of points.</summary>
    static Outline Hull(Outline points)
    {
        var sorted = points.OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        Outline Side(IEnumerable<(double X, double Y)> all)
        {
            var side = new Outline();
            foreach (var q in all)
            {
                while (side.Count > 1 && Turn(side[^2], side[^1], q) <= 1e-9) side.RemoveAt(side.Count - 1);
                side.Add(q);
            }
            side.RemoveAt(side.Count - 1);
            return side;
        }
        return Side(sorted).Concat(Side(Enumerable.Reverse(sorted))).ToList();
    }
}
