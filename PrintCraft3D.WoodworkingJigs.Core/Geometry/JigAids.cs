using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <summary>What is built for a jig, where it is used.</summary>
sealed record Made(List<Solid> Solids, List<string> Notes, List<string> Hints, List<TriangleMesh> Fittings, List<(string One, string Many, int Count)> Hardware)
{
    public Made() : this(new(), new(), new(), new(), new()) { }
}

/// <summary>Builds the jigs that are not plates with holes: a base for a router, holders, spacers, clamping blocks and a gauge.</summary>
sealed class JigAids
{
    const double Bite = .3;

    readonly Jig jig;
    readonly Printer printer;
    readonly JigMesher mesher;
    readonly Made made = new();

    JigAids(Jig jig, Printer printer, ITextOutlines text) => (this.jig, this.printer, mesher) = (jig, printer, new(text));

    public static Made Build(Jig jig, Printer printer, ITextOutlines text)
    {
        var aids = new JigAids(jig, printer, text);
        switch (jig.Kind)
        {
            case JigKind.PocketHoles: aids.PocketHoles(); break;
            case JigKind.Panels: aids.Panels(); break;
            case JigKind.Fronts: aids.Fronts(); break;
            case JigKind.Clamping: aids.Clamping(); break;
            default: aids.Gauge(); break;
        }
        return aids.made;
    }

    string Size(double v) => Measure.WithUnit(v, jig.IsInch);
    static void Box(TriangleMesh mesh, double x0, double x1, double y0, double y1, double z0, double z1) => Solids.Upright(mesh, Outlines.Rectangle(Rect2.Between((x0, y0), (x1, y1))), null, z0, z1);
    static V3 Flat(double x, double y, double z) => new(x, y, z);
    static Outline Map(Outline o, Func<(double X, double Y), (double X, double Y)> map) => Hole.Turned(o.ConvertAll(q => map(q)), true);
    static Hole Through(Outline o, double top) => new(new[] { (Hole.Turned(o, true), 0.0), (Hole.Turned(o, true), top) });
    static Outline Circle(double x, double y, double r) => Outlines.Ellipse(new(x - r, y - r, 2 * r, 2 * r), 48);

    void Wood(Outline outline, double from, double to)
    {
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, Hole.Turned(outline, true), null, from, to);
        made.Fittings.Add(mesh);
    }

    /// <summary>The label in an area, or a note that it has no room.</summary>
    (List<Hole> Pockets, List<Outline> Islands) Label(string usual, Rect2 area, double top)
    {
        if (!jig.HasLabel) return (new(), new());
        var label = mesher.Letters(jig.Label.Length > 0 ? jig.Label : usual, area, top);
        if (label.Item1.Count == 0) made.Notes.Add("The label has no room on the jig. A shorter one helps, or a larger jig.");
        return label;
    }

    static void Raise(TriangleMesh mesh, List<Outline> islands, double top, Func<double, double, double, V3> place) { foreach (var island in islands) Solids.Prism(mesh, island, null, place, top - JigMesher.Engraving - .2, top); }

    // ---- A sloped base for a router, which cuts pockets for screws

    /// <summary>Where a router goes on its slope, seen from the side: the end of the board is at Y = 0 and its upper face at Z = 0.</summary>
    /// <param name="Front">The front edge of the base.</param>
    /// <param name="Foot">Height of the slope above Y = 0.</param>
    /// <param name="First">The middle of the bit on the slope when the router is in front.</param>
    /// <param name="Last">And where the bit leaves the wood.</param>
    /// <param name="Reach">How far the bit stands out of the router.</param>
    internal readonly record struct Slope(double Front, double Foot, double First, double Last, double Reach, double Tan)
    {
        public double Height(double y) => Foot + y * Tan;
    }

    internal static Slope SlopeOf(Jig jig)
    {
        var p = jig.Pocket;
        double angle = p.Angle * Math.PI / 180, tan = Math.Tan(angle), cos = Math.Cos(angle), sin = Math.Sin(angle), reach = 20, first = 0, front = 0, foot = 0;
        // The height of the slope and the place of the router depend on each other.
        for (int i = 0; i < 60; i++)
        {
            first = p.Distance + p.Bit / 2 * cos - reach * sin;
            front = Math.Min(first - p.Base / 2 - .3 - 5, -8);
            foot = 3 - front * tan;
            // A screw in the middle of the pocket leaves the end of the board in the middle of its thickness.
            reach = (jig.Board / 2 + foot) * cos + p.Bit / 2;
        }
        return new(front, foot, first, (reach / cos - foot) / tan + 2, reach, tan);
    }

    void PocketHoles()
    {
        const double rail = 6;
        var p = jig.Pocket;
        var s = SlopeOf(jig);
        double half = p.Base / 2 + .3, wide = half + jig.Margin, slot = p.Bit / 2 + 1, end = s.Last + s.Height(s.Last) * s.Tan, tray = s.First - half, back = Math.Max(s.Last + half, end + slot + 8);
        var bottom = new Outline { (-wide, s.Front), (wide, s.Front), (wide, back), (-wide, back) };
        if (jig.HasMarks) { bottom.InsertRange(3, new[] { (1.5, back), (0.0, back - 1.5), (-1.5, back) }); bottom.InsertRange(1, new[] { (-1.5, s.Front), (0.0, s.Front + 1.5), (1.5, s.Front) }); }
        // Round in front, and pointed at the other end, which is above as it is printed.
        var opening = Enumerable.Range(0, 25).Select(k => Math.PI + k * Math.PI / 24).Select(a => (slot * Math.Cos(a), s.First + slot * Math.Sin(a))).Concat(new[] { (slot, end), (0.0, end + slot), (-slot, end) }).ToList();
        var mesh = new TriangleMesh();
        Block.Add(mesh, bottom, new[] { Through(opening, 1) }, 0, 1, (x, y, z) => new(x, y, z * s.Height(y)));

        // Rails at three sides, which guide the router and give room for clamps
        var rails = new Outline { (-wide, s.Front), (wide, s.Front), (wide, back), (half, back), (half, tray), (-half, tray), (-half, back), (-wide, back) };
        if (jig.HasMarks) rails.InsertRange(1, new[] { (-1.5, s.Front), (0.0, s.Front + 1.5), (1.5, s.Front) });
        V3 OnSlope(double x, double y, double z) => new(x, y, s.Height(y) + z);
        double length = Math.Min(back - s.Front - 20, 90), middle = (wide + half) / 2;
        // Written along the rail at the right.
        var (pockets, islands) = Label($"{Size(p.Bit)}, {p.Angle:0.#}°", new(s.Front + 10, -middle - Math.Min(8, jig.Margin - 4) / 2, length, Math.Min(8, jig.Margin - 4)), rail);
        static (double, double) Turned((double X, double Y) q) => (-q.Y, q.X);
        Block.Add(mesh, rails, pockets.Select(h => h.Mapped(Turned)).ToList(), -Bite, rail, OnSlope);
        Raise(mesh, islands.ConvertAll(o => Map(o, Turned)), rail, OnSlope);

        // The stop at the end of the board goes down to the front, so it stands on the print bed.
        var stop = new Outline { (-wide, s.Front), (wide, s.Front), (wide, 0), (-wide, 0) };
        if (jig.HasMarks) stop.InsertRange(1, new[] { (-1.5, s.Front), (0.0, s.Front + 1.5), (1.5, s.Front) });
        Solids.Upright(mesh, stop, null, -jig.Fence.Height, Bite);

        made.Solids.Add(new("", mesh, JigModelBuilder.Transformed(mesh, v => new(v.X, -v.Z, v.Y))));
        Wood(Outlines.Rectangle(new(-wide - 20, 0, 2 * wide + 40, back + 30)), -jig.Board, -.02);
        made.Hints.Add($"Set the bit {Size(Math.Round(s.Reach, 1))} below the base of the router. The pocket begins {Size(p.Distance)} from the end of the board.");
        made.Hints.Add("Clamp the jig to the board, and push the router from the high end to the front stop. Cut in several steps if the bit takes much. Then drill the pilot hole along the floor of the pocket.");
        double deep = (s.Reach / Math.Cos(Math.Atan(s.Tan)) - s.Foot) - p.Distance * s.Tan;
        if (deep > jig.Board - 2) made.Notes.Add($"The pocket would be {deep:0.#} mm deep, which is too much for a board of {jig.Board:0.#} mm. A smaller bit or a steeper angle helps.");
        if (jig.Fence.Height > jig.Board) made.Notes.Add("The stop reaches further down than the board. Let it stand out over the table, or make it lower.");
    }

    // ---- Holders for the edges of panels

    /// <summary>Measures of a lever: the play of its disk, its radius, and half of its gap in the wall.</summary>
    static (double Round, double Off, double Gap) LeverOf(Holder h)
    {
        double round = h.Wall + 7, off = h.Play + 1.5, reach = round + off;
        return (round, off, Math.Sqrt(Math.Max(1, reach * reach - 7.9 * 7.9)) + .8);
    }

    /// <summary>Half of the width of the block that guides a drill. A sleeve needs more room than a drill.</summary>
    static double GuideHalf(Jig jig) => (jig.Drill.HasSleeve && Conflicts.Sleeve(jig) is null ? jig.Drill.Sleeve : jig.Cut) / 2 + 4;

    internal static bool HasRoomForLevers(Jig jig) => (jig.Board + jig.Holder.Play) / 2 + jig.Holder.Arm - 2 * LeverOf(jig.Holder).Gap - 5 > GuideHalf(jig) + 1;

    void Panels()
    {
        var h = jig.Holder;
        double c = jig.Board + h.Play, half = c / 2, w = h.Wall, far = half + h.Arm, floor = Math.Max(3, w), high = h.Height, mouth = Math.Min(.8, w / 3);
        bool hasLeft = h.Joint != PanelJoint.Corner, hasFront = h.Joint == PanelJoint.Cross;
        double left = hasLeft ? far : half + w, front = hasFront ? far : half + w, side = half + w;
        var outline = Outlines.Clean(new Outline
        {
            (-side, -front), (side, -front), (side, -side), (far, -side), (far, side), (side, side), (side, far), (-side, far), (-side, side), (-left, side), (-left, -side), (-side, -side)
        });
        var mesh = new TriangleMesh();
        var holes = new List<Hole>();
        if (h.HasWindow) holes.Add(Through(Circle(0, 0, Math.Min(half * .7, 12)), floor));
        var (pockets, islands) = Label(Size(jig.Board), new(half + 1, -Math.Min(8, 2 * side - 4) / 2, h.Arm - 3, Math.Min(8, 2 * side - 4)), floor);
        Block.Add(mesh, outline, holes.Concat(pockets).ToList(), 0, floor, Flat);
        Raise(mesh, islands, floor, Flat);

        // Walls are thinner at their lower end, so that panels find in.
        void Wall(Func<double, Outline> shape) => Solids.Stacked(mesh, new[] { (Hole.Turned(shape(mouth), true), -high), (Hole.Turned(shape(0), true), 2 * mouth - high), (Hole.Turned(shape(0), true), Bite) }, Flat);
        double fillet = Math.Min(w, h.Arm / 4);
        void Inner(int sx, int sy) => Wall(m =>
        {
            double a = half + m;
            return new Outline { (a, a), (far, a), (far, side), (side + fillet, side), (side, side + fillet), (side, far), (a, far) }.ConvertAll(q => (q.Item1 * sx, q.Item2 * sy));
        });
        Inner(1, 1);
        if (hasLeft) Inner(-1, 1);
        if (hasFront) { Inner(1, -1); Inner(-1, -1); }

        // A lever pushes the panel to the other wall, through a gap in the outer one.
        double low = -high;
        bool hasLevers = h.HasLever && Conflicts.Lever(jig) is null;
        bool isGuide = jig.IsGuide;
        var (round, off, gap) = LeverOf(h);
        double play = h.Play, reach = round + off, pivot = -half + play + .6 - reach, at = hasLeft && !isGuide ? 0 : far - gap - 5, guide = GuideHalf(jig);
        static (double, double) Same((double X, double Y) q) => q;
        static (double, double) Swapped((double X, double Y) q) => (q.Y, q.X);
        void Outer(double from, Func<(double X, double Y), (double X, double Y)> map)
        {
            // The drill goes through the wall in front only.
            var gaps = new List<(double From, double To)>();
            if (isGuide && !hasFront && map == Same) gaps.Add((Bite - guide, guide - Bite));
            if (hasLevers) gaps.Add((at - gap, at + gap));
            double begin = from;
            var walls = new List<(double From, double To)>();
            foreach (var (a, b) in gaps) { walls.Add((begin, a)); begin = b; }
            walls.Add((begin, far));
            foreach (var (a, b) in walls)
                if (b - a > .5) Wall(m => Map(Outlines.Rectangle(Rect2.Between((a, -side), (b, -half - m))), map));
        }
        if (!hasFront) Outer(-left, Same);
        if (isGuide) low = -Math.Max(high, DrillGuide(mesh, half + mouth, guide, floor));
        if (!hasLeft) Outer(-front, Swapped);
        double thick = Math.Min(high - 1, 12), screw = 2.1 + printer.HoleExtra / 2;
        var levers = new List<Solid>();
        if (hasLevers)
        {
            foreach (var (map, suffix) in hasLeft ? new (Func<(double X, double Y), (double X, double Y)>, string)[] { (Same, "") } : new (Func<(double X, double Y), (double X, double Y)>, string)[] { (Same, " 1"), (Swapped, " 2") })
            {
                Block.Add(mesh, Map(Outlines.Rectangle(Rect2.Between((at - 7, pivot - 7), (at + 7, 1 - side))), map), new[] { Through(Map(Circle(at, pivot, screw), map), floor) }, 0, floor, Flat);
                // Flat on its back, it is the same for both sides.
                var lever = new TriangleMesh();
                Block.Add(lever, Circle(0, off, round), new[] { Through(Circle(0, 0, screw), thick) }, 0, thick, Flat);
                Box(lever, screw + 1.5, round + 30, -5, 5, 0, thick);
                // Turned as far as it goes before it presses.
                double turn = -Math.Acos(Math.Clamp(1 - .65 / off, -1, 1)), cos = Math.Cos(turn), sin = Math.Sin(turn);
                bool isSwapped = suffix == " 2";
                V3 Place(V3 v)
                {
                    var (x, y) = map((at + v.X * cos - v.Y * sin, pivot + v.X * sin + v.Y * cos));
                    return new(x, y, v.Z - .3 - thick);
                }
                var placed = JigModelBuilder.Transformed(lever, Place);
                levers.Add(new($" - lever{suffix}", isSwapped ? Flipped(placed) : placed, lever));
            }
            int screwLength = (int)Math.Ceiling((floor + thick + .3 + 6) / 5) * 5, count = levers.Count * jig.Copies;
            made.Hardware.Add(($"M4 x {screwLength} screw with lock nut", $"M4 x {screwLength} screws with lock nuts", count));
            made.Hints.Add("Screw the levers on so that they still turn. Put the holder over the panels, and turn the levers along the walls to clamp.");
        }
        made.Solids.Add(new("", mesh, JigModelBuilder.Transformed(mesh, v => new(v.X, -v.Y, floor - v.Z))));
        made.Solids.AddRange(levers);
        if (!hasLevers) made.Hints.Add("Put one on each corner of the edges, above and below, while the glue sets.");

        double t = jig.Board / 2, longer = far + 40;
        Wood(Outlines.Rectangle(Rect2.Between((hasLeft ? -longer : -t, -t), (longer, t))), low - 50, -.02);
        Wood(Outlines.Rectangle(Rect2.Between((-t, t + .05), (t, longer))), low - 50, -.02);
        if (hasFront) Wood(Outlines.Rectangle(Rect2.Between((-t, -longer), (t, -t - .05))), low - 50, -.02);
    }

    /// <summary>A block at the front of a holder that guides a drill through one panel into the middle of the next.</summary>
    /// <param name="from">From the middle of the panel to the block.</param>
    /// <returns>How far it reaches down.</returns>
    double DrillGuide(TriangleMesh mesh, double from, double half, double floor)
    {
        var (holes, d) = (jig.Holes, jig.Drill);
        double r = half - 4 + printer.HoleExtra / 2, narrow = Math.Min(r, jig.Cut / 2 + printer.HoleExtra / 2 + .5), length = holes.Guide;
        bool hasSleeve = r - narrow >= .1;
        if (hasSleeve && 1 + r - narrow > length - 2) length = 3 + r - narrow;
        double first = Math.Max(holes.First, r + 1.5), step = Math.Max(holes.Spacing, 2 * r + 2);
        if (first > holes.First + .01) made.Notes.Add($"The first hole is {first:0.#} mm from the edge, because it needs the room.");
        if (holes.Count > 1 && step > holes.Spacing + .01) made.Notes.Add($"The holes are {step:0.#} mm apart, because they need the room.");
        double end = Math.Max(jig.Holder.Height, first + (holes.Count - 1) * step + r + 4);
        Hole Bore(double z)
        {
            (Outline, double) Ring(double radius, double at) => (Circle(0, z, radius), at);
            return new(hasSleeve ? new[] { Ring(narrow, 0), Ring(narrow, 1), Ring(r, 1 + r - narrow), Ring(r, length) } : new[] { Ring(r, 0), Ring(r, length) });
        }
        Block.Add(mesh, Outlines.Rectangle(Rect2.Between((-half, -end), (half, floor))), Enumerable.Range(0, holes.Count).Select(i => Bore(-first - i * step)).ToList(), 0, length, (u, v, t) => new(u, -from - t, v));
        // The panel has some play, so the block is not quite at the wood.
        double stop = JigModelBuilder.SleeveIn(jig, length, holes.Count * jig.Copies, made.Notes, made.Hardware) + from - jig.Board / 2 + jig.Board + jig.Deep;
        made.Hints.Add($"Stop on the drill: {Size(Math.Round(stop, 1))} from its tip, for holes that go through the first panel and {Size(jig.Deep)} into the next.");
        if (d.HasInsert) made.Hints.Add($"The hole of {Size(jig.Cut)} for the insert goes through the first panel too. Use a bolt with a wide head or a washer there.");
        if (jig.Cut > jig.Board / 2) made.Notes.Add($"Holes of {Size(jig.Cut)} can split the edge of a panel of {Size(jig.Board)}.");
        return end;
    }

    /// <summary>Turns all faces around, after a mesh was mirrored.</summary>
    static TriangleMesh Flipped(TriangleMesh mesh)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(mesh.Vertices);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        result.Faces.AddRange(mesh.Faces.Select(f => f with { B = f.C, C = f.B }));
        return result;
    }

    // ---- Spacers between drawer fronts

    void Fronts()
    {
        var f = jig.Front;
        double w = f.Wall, half = f.Length / 2, low = -jig.Board - f.Play, under = f.HasBack ? low - w : low;
        var mesh = new TriangleMesh();
        // The floor lies at the side edges of the fronts, and is written on from there.
        static V3 Beside(double u, double v, double d) => new(-d, -u, v);
        var (pockets, islands) = Label(Size(f.Gap), Rect2.Between((2 - half, under + 1.5), (half - 2, w - 1.5)) is var room && room.Height > 8 ? room with { Y = room.Y + room.Height / 2 - 4, Height = 8 } : room, w);
        Block.Add(mesh, Outlines.Rectangle(Rect2.Between((-half, under), (half, w))), pockets, 0, w, Beside);
        Raise(mesh, islands, w, Beside);
        Box(mesh, -Bite, f.Reach, -half, half, 0, w);
        if (f.HasBack) Box(mesh, -Bite, f.Reach, -half, half, under, low);
        Box(mesh, -Bite, f.Reach, -f.Gap / 2, f.Gap / 2, f.HasBack ? low - Bite : low, Bite);
        made.Solids.Add(new("", mesh, JigModelBuilder.Transformed(mesh, v => new(v.Y, v.Z, v.X))));
        foreach (int way in new[] { -1, 1 }) Wood(Outlines.Rectangle(Rect2.Between((.02, way * (f.Gap / 2 + .02)), (f.Reach + 60, way * (half + 50)))), -jig.Board, -.02);
        made.Hints.Add(f.HasBack ? $"Push one over the side edges of two fronts at each side. The web keeps them {Size(f.Gap)} apart. Behind the fronts it needs {Size(w + f.Play)} of room." : $"Hold one against the side edges of two fronts at each side. The web keeps them {Size(f.Gap)} apart.");
    }

    // ---- Squares and blocks to clamp corners

    /// <summary>A triangle in a corner, smaller by a rim at every side.</summary>
    static Outline? Within(Outline triangle, double rim)
    {
        var (a, b, c) = (triangle[0], triangle[1], triangle[2]);
        double la = Outlines.Length(b, c), lb = Outlines.Length(a, c), lc = Outlines.Length(a, b), around = la + lb + lc, inner = 2 * Polygons.Area(triangle) / around, scale = (inner - rim) / inner;
        if (inner - rim < 6) return null;
        (double X, double Y) middle = ((la * a.X + lb * b.X + lc * c.X) / around, (la * a.Y + lb * b.Y + lc * c.Y) / around);
        return RouterShapes.Arcs(Hole.Turned(triangle.ConvertAll(q => (middle.X + (q.X - middle.X) * scale, middle.Y + (q.Y - middle.Y) * scale)), true), 3);
    }

    void Clamping()
    {
        var k = jig.Clamp;
        double angle = k.Angle * Math.PI / 180, length = k.Length, high = jig.Thickness, board = jig.Board;
        (double X, double Y) u1 = (1, 0), u2 = (Math.Cos(angle), Math.Sin(angle)), along = (Math.Cos(angle / 2), Math.Sin(angle / 2));
        (double X, double Y) At(params ((double X, double Y) Way, double By)[] steps) => (steps.Sum(q => q.Way.X * q.By), steps.Sum(q => q.Way.Y * q.By));
        // Glue that is pressed out has room at the point.
        const double relief = 3, tip = 5;
        Outline Inside(double size) => new() { At((u1, relief)), At((u1, size)), At((u1, size), (along, tip)), At((u2, size), (along, tip)), At((u2, size)), At((u2, relief)) };
        var outer = At((along, -board / Math.Sin(angle / 2)));
        string text = $"{k.Angle:0.#}°";
        if (k.Kind == ClampKind.Square)
        {
            var edge = Inside(length);
            var hole = Within(new() { (0, 0), At((u1, length)), At((u2, length)) }, jig.Margin);
            if (hole is null) made.Notes.Add("There is no room for an opening for clamps. A longer square or a narrower rim has one.");
            var mesh = new TriangleMesh();
            // Written along the first side, where the rim is straight.
            double from = Math.Max(jig.Margin / Math.Tan(Math.Min(angle, Math.PI / 2 - .001)), 0) + 6, to = length * .7, tall = Math.Min(8, jig.Margin - 4);
            var (pockets, islands) = Label(text, to - from > 4 ? new(from, (jig.Margin - tall) / 2, to - from, tall) : new(0, 0, 0, 0), high);
            Block.Add(mesh, edge, (hole is null ? pockets : pockets.Prepend(Through(hole, high))).ToList(), 0, high, Flat);
            Raise(mesh, islands, high, Flat);
            made.Solids.Add(new("", mesh, mesh));
            made.Hints.Add("Lay it into the corner, and clamp each board to its rim through the opening. Check it with a good square before you rely on it.");
        }
        else
        {
            var inner = new TriangleMesh();
            var edge = Inside(length);
            var middle = At((along, length * Math.Cos(angle / 2) * .62));
            double across = length * Math.Cos(angle / 2) * .62 * Math.Tan(angle / 2) * 1.1, tall = Math.Min(8, length * Math.Cos(angle / 2) * .4);
            var (pockets, islands) = mesher.Letters(text, new(-across / 2, -tall / 2, across, tall), high);
            // The text is read from the flat side.
            double turn = angle / 2 + Math.PI / 2, cos = Math.Cos(turn), sin = Math.Sin(turn);
            (double, double) Placed((double X, double Y) q) => (middle.X + q.X * cos - q.Y * sin, middle.Y + q.X * sin + q.Y * cos);
            if (!jig.HasLabel) (pockets, islands) = (new(), new());
            pockets = pockets.ConvertAll(h => h.Mapped(Placed));
            islands = islands.ConvertAll(o => Map(o, Placed));
            if (jig.HasLabel && (pockets.Count == 0 || !pockets.All(h => Outlines.Surrounds(edge, h.Rings[0].Ring))))
            {
                (pockets, islands) = (new(), new());
                made.Notes.Add("The label has no room on the jig. Larger blocks have room for it.");
            }
            Block.Add(inner, edge, pockets, 0, high, Flat);
            Raise(inner, islands, high, Flat);
            made.Solids.Add(new(" - inside", inner, inner));

            // The other block holds the outside. Its flat back is square to the clamp.
            double depth = length * Math.Cos(angle / 2), back = Math.Max(10, jig.Margin);
            (double X, double Y) o1 = At((u1, length), (along, -board / Math.Sin(angle / 2))), o2 = At((u2, length), (along, -board / Math.Sin(angle / 2)));
            (double X, double Y) side = (along.Y, -along.X);
            (double, double) Off((double X, double Y) q, double by, double toBack) => (q.X + side.X * by - along.X * toBack, q.Y + side.Y * by - along.Y * toBack);
            var notch = new[] { Off(outer, relief * Math.Sin(angle / 2), -relief * Math.Cos(angle / 2)), Off(outer, 0, 2), Off(outer, -relief * Math.Sin(angle / 2), -relief * Math.Cos(angle / 2)) };
            var block = new Outline { notch[0], o1, Off(o1, tip, 0), Off(o1, tip, depth + back), Off(o2, -tip, depth + back), Off(o2, -tip, 0), o2, notch[2], notch[1] };
            var mesh = new TriangleMesh();
            Solids.Upright(mesh, Hole.Turned(block, true), null, 0, high);
            made.Solids.Add(new(" - outside", mesh, mesh));
            made.Hints.Add("One clamp across both blocks presses the corner together. Put tape or wax on the sides that touch glue.");
        }
        foreach (bool isSecond in new[] { false, true })
        {
            var (way, off) = isSecond ? (u2, (-u2.Y, u2.X)) : (u1, (0.0, -1.0));
            Wood(new() { At((way, .03), (off, .03)), At((way, length + 50), (off, .03)), At((way, length + 50), (off, board)), (outer.X + off.Item1 * -.02, outer.Y + off.Item2 * -.02) }, 0, high * .8);
        }
    }

    // ---- A gauge for the radius of a curve, on the end of a caliper

    /// <summary>The radius is the way of the rod times this.</summary>
    internal static double Factor(Jig jig) => 1 / (1 / Math.Sin((jig.Gauge.IsNarrow ? 30 : 45) * Math.PI / 180) - 1);

    void Gauge()
    {
        const double cover = 2.4, wall = 2.6;
        var g = jig.Gauge;
        double half = (g.IsNarrow ? 30 : 45) * Math.PI / 180, sin = Math.Sin(half), cos = Math.Cos(half), tan = Math.Tan(half), factor = Factor(jig);
        double slot = Math.Min(g.Rod / 2 + .5, g.Beam / 2 - 2.2), most = Math.Max(0, g.Beam / 2 - slot - 2), offset = Math.Clamp(g.RodOffset, -most, most);
        if (Math.Abs(offset - g.RodOffset) > .01) made.Notes.Add($"The rod is {Math.Abs(offset):0.#} mm beside the middle, so that the end of the caliper still has a stop.");
        if (slot < g.Rod / 2 + .49) made.Notes.Add("The rod is too wide for the caliper. Check both measures.");
        // The rod is at X = 0, and the end of the caliper at Y = 0, where the faces of the wings would meet. So the rod shows its way from there.
        double play = g.Play, c0 = -offset - g.Beam / 2 - play / 2, c1 = c0 + g.Beam + play, x0 = c0 - wall, x1 = c1 + wall, inside = g.Thickness + play, high = inside + 2 * cover, arm = g.Largest / tan + 4;
        Outline Wing(bool isRight, double outside) { int way = isRight ? 1 : -1; return new() { (way * outside, 0), (way * (arm * sin + 4 * cos), arm * cos - 4 * sin), (way * arm * sin, arm * cos), (way * slot, slot / tan), (way * slot, 0) }; }
        Outline Whole(double length)
        {
            var o = new Outline { (x0, -length), (x1, -length) };
            o.AddRange(Wing(true, x1));
            o.AddRange(Enumerable.Reverse(Wing(false, -x0)));
            return o;
        }
        var (pockets, islands) = Label($"x {factor:0.###}", Rect2.Between((x0 + 2, -g.Sleeve + 2), (x1 - 2, -2)) is var room && room.Height > 8 ? room with { Y = room.Y + room.Height / 2 - 4, Height = 8 } : room, high);
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, Whole(g.Sleeve), null, 0, cover);
        // Between the covers is what holds the sides of the caliper.
        foreach (bool isRight in new[] { true, false })
        {
            var (inner, outside) = isRight ? (c1, x1) : (c0, x0);
            var half_ = new Outline { (inner, 0), (inner, -g.Sleeve), (outside, -g.Sleeve) };
            half_.AddRange(Wing(isRight, Math.Abs(outside)));
            Solids.Upright(mesh, Hole.Turned(half_, true), null, cover - Bite, cover + inside + Bite);
        }
        Block.Add(mesh, Hole.Turned(Whole(g.Sleeve), true), pockets, cover + inside, high, Flat);
        Raise(mesh, islands, high, Flat);
        made.Solids.Add(new("", mesh, mesh));
        if (jig.HasTest)
        {
            // Only the sleeve, and short
            double right = Math.Max(x1, arm * sin + 4 * cos) + 15 - x0;
            var test = new TriangleMesh();
            Box(test, x0 + right, x1 + right, -8, 0, 0, cover);
            Box(test, x0 + right, c0 + right, -8, 0, cover - Bite, cover + inside + Bite);
            Box(test, c1 + right, x1 + right, -8, 0, cover - Bite, cover + inside + Bite);
            Box(test, x0 + right, x1 + right, -8, 0, cover + inside, high);
            made.Solids.Add(new(" - test piece", test, test));
        }
        // What is measured, and the caliper
        double radius = g.Largest * .6, shown = radius / sin;
        Wood(Outlines.Ellipse(new(-radius, shown - radius, 2 * radius, 2 * radius), 96), cover, cover + inside);
        Wood(Outlines.Rectangle(new(c0 + play / 2, -g.Sleeve - 60, g.Beam, g.Sleeve + 59.95)), cover + play / 2, cover + play / 2 + g.Thickness);
        made.Hints.Add($"Radius = depth on the caliper x {factor:0.###}, up to {Size(g.Largest)}.");
        made.Hints.Add("Push the sleeve on until the caliper stops, lay both wings on the curve, and move the rod out to it.");
        made.Hints.Add($"The curve must go around by {(g.IsNarrow ? 120 : 90)}° or more, so that both wings touch it. Measure something of known size first.");
        if (g.Beam > 21) made.Notes.Add("The cover over the caliper is a long bridge. Turn on supports for it, or print it slowly with good cooling.");
    }
}
