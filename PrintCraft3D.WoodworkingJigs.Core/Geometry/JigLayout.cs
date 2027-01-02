using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <summary>A stop below a plate, seen from above.</summary>
public sealed record Stop(Outline Shape, double Height);

/// <summary>A plate that lies on the wood: its underside is at Z = 0, the front edge of the wood at Y = 0 and the left one at X = 0.</summary>
public sealed record Plate
{
    /// <summary>What is added to the name of the jig.</summary>
    public string Suffix { get; init; } = "";
    public Outline Edge { get; init; } = new();
    public double Thickness { get; init; }
    public IReadOnlyList<Hole> Holes { get; init; } = Array.Empty<Hole>();
    /// <summary>The middle of every hole for a drill, at the wood.</summary>
    public IReadOnlyList<(double X, double Y)> Targets { get; init; } = Array.Empty<(double, double)>();
    public IReadOnlyList<Stop> Stops { get; init; } = Array.Empty<Stop>();
    public string Label { get; init; } = "";
    /// <summary>Where it is cut for the printer, from left to right.</summary>
    public IReadOnlyList<double> Cuts { get; init; } = Array.Empty<double>();
    /// <summary>The middles of joints, as the number of the cut and a place along it.</summary>
    public IReadOnlyList<(int Cut, double Y)> Joints { get; init; } = Array.Empty<(int, double)>();
    /// <summary>The wood, only to look at.</summary>
    public Rect2? Board { get; init; }
    public double BoardThickness { get; init; }
    public Rect2 Bounds => Polygons.Bounds(Edge);

    public Plate Mirrored()
    {
        static (double, double) Map((double X, double Y) q) => (-q.X, q.Y);
        return this with
        {
            Edge = Hole.Turned(Edge.ConvertAll(Map), true), Holes = Holes.Select(h => h.Mapped(Map)).ToList(), Targets = Targets.Select(Map).ToList(), Stops = Stops.Select(s => s with { Shape = Hole.Turned(s.Shape.ConvertAll(Map), true) }).ToList(),
            Board = Board is { } b ? new(-b.Right, b.Y, b.Width, b.Height) : null
        };
    }
}

/// <summary>Works out where everything of a jig goes.</summary>
public sealed class JigLayout
{
    /// <summary>How far the stop of a board reaches into the plate.</summary>
    public const double Bite = .6;
    const double Snug = .1, Beside = 1.8;

    readonly Jig jig;
    readonly Printer printer;
    readonly List<string> notes = new();

    public JigLayout(Jig jig, Printer printer)
    {
        (this.jig, this.printer) = (jig, printer);
        var plates = jig.Kind switch { _ when !jig.IsPlate => Array.Empty<Plate>(), JigKind.Router => Router(), JigKind.Dowels => Dowels(), _ => new[] { Drilled() } };
        if (jig.Fence.IsMirrored && jig.FenceUsed == FenceKind.Corner) plates = plates.Select(p => p.Mirrored()).ToArray();
        Plates = plates.Select(Cut).ToList();
    }

    public IReadOnlyList<Plate> Plates { get; }
    /// <summary>What was changed or needs care.</summary>
    public IReadOnlyList<string> Notes => notes;

    // ---- Holes

    /// <summary>Radius of what goes through the plate: the drill or its sleeve.</summary>
    double Radius => (jig.Drill.HasSleeve && Conflicts.Sleeve(jig) is null ? jig.Drill.Sleeve : jig.Drill.Bit) / 2 + printer.HoleExtra / 2;
    double Lean => jig.Kind is JigKind.Drill ? jig.Drill.Angle * Math.PI / 180 : 0;
    /// <summary>Half of a hole from front to back, which is longer if it leans.</summary>
    double Half => Radius / Math.Cos(Lean);

    /// <summary>A hole whose middle is at a place on the wood. A cone at its lower end stops a sleeve.</summary>
    public Hole Bore(double x, double y, double thickness)
    {
        double tan = Math.Tan(Lean), cos = Math.Cos(Lean), r = Radius;
        (Outline, double) Ring(double radius, double z) => (Outlines.Ellipse(new(x - radius, y + z * tan - radius / cos, 2 * radius, 2 * radius / cos), 48), z);
        double narrow = jig.Drill.Bit / 2 + printer.HoleExtra / 2 + .5;
        if (r - narrow < .1 || 1 + r - narrow > thickness - 2) return new(new[] { Ring(r, 0), Ring(r, thickness) });
        return new(new[] { Ring(narrow, 0), Ring(narrow, 1), Ring(r, 1 + r - narrow), Ring(r, thickness) });
    }

    /// <summary>Leaves out holes that run into others.</summary>
    List<(double X, double Y)> Apart(IEnumerable<(double X, double Y)> wanted)
    {
        var kept = new List<(double X, double Y)>();
        int lost = 0;
        foreach (var q in wanted)
            if (kept.All(k => Outlines.Length(k, q) >= 2 * Half + 1)) kept.Add(q);
            else lost++;
        if (lost > 0) notes.Add($"{(lost == 1 ? "A hole is" : $"{lost} holes are")} left out, because {(lost == 1 ? "it runs" : "they run")} into another one.");
        return kept;
    }

    double AtLeast(double wanted, double least, string what)
    {
        if (wanted >= least - 1e-9) return wanted;
        notes.Add($"{what} is {least:0.#} mm, because the holes need it.");
        return least;
    }

    Plate Drilled()
    {
        bool hasFront = jig.FenceUsed != FenceKind.None, hasSide = jig.FenceUsed == FenceKind.Corner;
        double front = hasFront ? AtLeast(jig.Fence.Front, Half + 1 + Bite, "The distance from the front edge") : 0, side = hasSide ? AtLeast(jig.Fence.Side, Radius + 1, "The distance from the side edge") : 0;
        var targets = new List<(double X, double Y)>();
        var h = jig.Hardware;
        if (jig.Kind != JigKind.Hardware)
        {
            int rows = jig.Kind == JigKind.ShelfPins ? 1 : jig.Drill.Rows;
            double across = jig.Drill.Columns > 1 ? AtLeast(jig.Drill.SpacingX, 2 * Radius + 1.2, "The distance between holes") : 0, back = rows > 1 ? AtLeast(jig.Drill.SpacingY, 2 * Half + 1.2, "The distance between rows") : 0;
            for (int j = 0; j < rows; j++) for (int i = 0; i < jig.Drill.Columns; i++) targets.Add((side + i * across, front + j * back));
        }
        else if (h.Kind == HardwareKind.HingeCup)
        {
            double y = (hasFront ? h.CupEdge : 0) + h.Cup / 2;
            if (hasSide) side = Math.Max(side, h.CupScrews / 2 + Radius + 1);
            targets.AddRange(Apart(new[] { (side, y), (side - h.CupScrews / 2, y + h.CupScrewsBack), (side + h.CupScrews / 2, y + h.CupScrewsBack) }));
        }
        else
        {
            double spacing = h.Kind == HardwareKind.MountingPlate ? 32 : h.Spacing;
            targets.Add((side, front));
            if (h.Kind != HardwareKind.Knob) targets.Add(h.Kind == HardwareKind.Handle && h.IsUpright ? (side, front + spacing) : (side + spacing, front));
            targets = Apart(targets);
        }
        return Around(targets, hasFront, hasSide, Label());
    }

    /// <summary>A plate around holes, with stops at the edges of the board.</summary>
    Plate Around(List<(double X, double Y)> targets, bool hasFront, bool hasSide, string label, string suffix = "", double least = 0)
    {
        var holes = targets.Select(q => Bore(q.X, q.Y, jig.Thickness)).ToList();
        double x0 = holes.Min(h => h.Bounds.X), y0 = holes.Min(h => h.Bounds.Y), x1 = holes.Max(h => h.Bounds.Right), y1 = holes.Max(h => h.Bounds.Bottom), thick = jig.Fence.Thickness;
        var area = Rect2.Between((hasSide ? Math.Min(-thick, x0 - 2) : x0 - jig.Margin, hasFront ? Math.Min(-thick, y0 - 2) : Math.Min(y0 - jig.Margin, -least)), (x1 + jig.Margin, Math.Max(y1 + jig.Margin, least)));
        var edge = Framed(area, targets);
        var stops = new List<Stop>();
        if (hasFront) stops.AddRange(Below(edge, new(area.X - 1, area.Y - 1, area.Width + 2, 1 - area.Y)));
        if (hasSide) stops.AddRange(Below(edge, new(area.X - 1, area.Y - 1, 1 - area.X, area.Height + 2)));
        double left = hasSide ? 0 : area.X - 25, low = hasFront ? 0 : area.Y - 25;
        return new() { Suffix = suffix, Edge = edge, Thickness = jig.Thickness, Holes = holes, Targets = targets, Stops = stops, Label = label, Board = Rect2.Between((left, low), (area.Right + 25, area.Bottom + 25)), BoardThickness = jig.Board };
    }

    IEnumerable<Stop> Below(Outline edge, Rect2 window) => Outlines.Clip(edge, window).Where(o => o.Count >= 3 && Polygons.Area(o) > 1).Select(o => new Stop(Hole.Turned(o, true), jig.Fence.Height));

    /// <summary>A rectangle with rounded corners, and notches that show where holes are.</summary>
    Outline Framed(Rect2 area, IReadOnlyList<(double X, double Y)> marks)
    {
        double radius = Math.Min(jig.CornerRadius, Math.Min(jig.Margin, Math.Min(area.Width, area.Height) / 2 - .01)), deep = Math.Min(1.5, jig.Fence.Thickness / 2);
        var corners = RouterShapes.Arcs(Outlines.Rectangle(area), radius);
        if (!jig.HasMarks) return corners;
        List<double> Free(IEnumerable<double> wanted, double low, double high)
        {
            var kept = new List<double>();
            foreach (double v in wanted.Select(v => Math.Round(v, 4)).Distinct().OrderBy(v => v)) if (v > low + radius + deep + 1 && v < high - radius - deep - 1 && (kept.Count == 0 || v - kept[^1] > 2 * deep + .6)) kept.Add(v);
            return kept;
        }
        var (xs, ys) = (Free(marks.Select(q => q.X), area.X, area.Right), Free(marks.Select(q => q.Y), area.Y, area.Bottom));
        var result = new Outline();
        for (int i = 0; i < corners.Count; i++)
        {
            var (a, b) = (corners[i], corners[(i + 1) % corners.Count]);
            result.Add(a);
            const double same = 1e-6;
            // Only the long sides have marks. Each goes to the left around the plate.
            if (Math.Abs(a.Y - b.Y) < same && Math.Abs(a.X - b.X) > 2 * deep)
            {
                int way = Math.Sign(b.X - a.X);
                foreach (double x in way > 0 ? xs : Enumerable.Reverse(xs)) result.AddRange(new[] { (x - way * deep, a.Y), (x, a.Y + way * deep), (x + way * deep, a.Y) });
            }
            else if (Math.Abs(a.X - b.X) < same && Math.Abs(a.Y - b.Y) > 2 * deep)
            {
                int way = Math.Sign(b.Y - a.Y);
                foreach (double y in way > 0 ? ys : Enumerable.Reverse(ys)) result.AddRange(new[] { (a.X, y - way * deep), (a.X - way * deep, y), (a.X, y + way * deep) });
            }
        }
        return result;
    }

    // ---- Dowels

    Plate[] Dowels()
    {
        bool hasSide = jig.FenceUsed == FenceKind.Corner;
        double board = jig.Board, room = Radius + 1.5;
        if (board < 2 * room) notes.Add($"The holes are too large for a board of {board:0.#} mm.");
        double offset = jig.DowelOffset <= 0 || board < 2 * room ? board / 2 : Math.Clamp(jig.DowelOffset, room, board - room);
        if (jig.DowelOffset > 0 && Math.Abs(offset - jig.DowelOffset) > .01) notes.Add($"The dowels are {offset:0.#} mm from the outer face, so that they stay within the board.");
        double across = jig.Drill.Columns > 1 ? AtLeast(jig.Drill.SpacingX, 2 * Radius + 1.2, "The distance between holes") : 0, side = hasSide ? AtLeast(jig.Fence.Side, Radius + 1, "The distance from the side edge") : 0;
        List<(double, double)> Row(double y) => Enumerable.Range(0, jig.Drill.Columns).Select(i => (side + i * across, y)).ToList();

        // The end of a board is seen from the other side than its place on the next one, so the outer face is behind.
        var targets = Row(jig.Joint == DowelJoint.Edge ? offset : board - offset);
        var holes = targets.Select(q => Bore(q.Item1, q.Item2, jig.Thickness)).ToList();
        double thick = jig.Fence.Thickness, x0 = hasSide ? -thick : holes.Min(h => h.Bounds.X) - jig.Margin, x1 = holes.Max(h => h.Bounds.Right) + jig.Margin;
        var area = Rect2.Between((x0, Math.Min(-Snug - thick, holes.Min(h => h.Bounds.Y) - 2)), (x1, Math.Max(board + Snug + thick, holes.Max(h => h.Bounds.Bottom) + 2)));
        var edge = Framed(area, targets);
        var stops = Below(edge, new(area.X - 1, area.Y - 1, area.Width + 2, -Snug - area.Y + 1)).Concat(Below(edge, new(area.X - 1, board + Snug, area.Width + 2, area.Bottom - board))).ToList();
        if (hasSide) stops.AddRange(Below(edge, new(area.X - 1, area.Y - 1, 1 - area.X, area.Height + 2)));
        var end = new Plate { Suffix = jig.Joint == DowelJoint.Edge ? "" : " - end", Edge = edge, Thickness = jig.Thickness, Holes = holes, Targets = targets, Stops = stops, Label = Label(jig.Joint == DowelJoint.Edge ? "" : " end"), Board = Rect2.Between((hasSide ? 0 : x0 - 25, 0), (x1 + 25, board)), BoardThickness = 50 };
        if (jig.Joint == DowelJoint.Edge) return new[] { end };
        // On the face of the other board, at a corner or along a line.
        var face = jig.Joint == DowelJoint.Corner ? Around(Row(offset), true, hasSide, Label(" face"), " - face") : Around(Row(0), false, hasSide, Label(" face"), " - face", least: board / 2);
        return new[] { end, face };
    }

    // ---- Router templates

    Plate[] Router()
    {
        var r = jig.Router;
        double grown = RouterShapes.Offset(r), thick = jig.Fence.Thickness;
        if (r.Shape is RouterShape.Rectangle or RouterShape.Polygon or RouterShape.Corner && RouterShapes.Radius(r) > r.Radius + .01)
            notes.Add($"The corners get a radius of {RouterShapes.Radius(r):0.#} mm, the smallest with this bit and guide.");
        if (r.Shape == RouterShape.Corner) return new[] { Corner() };
        if (r.Use != RouterUse.Opening)
        {
            // Something of the template has to be left.
            double least = 2 * grown + 12;
            if (r.Width < least || r.Shape is RouterShape.Rectangle or RouterShape.Slot && r.Depth < least)
            {
                notes.Add($"The shape is {least:0.#} mm wide at least, because the template is {grown:0.#} mm smaller at every side.");
                r = r with { Width = Math.Max(r.Width, least), Depth = Math.Max(r.Depth, least) };
            }
        }
        var plates = new List<Plate>();
        if (r.Use != RouterUse.Around) plates.Add(Opening(r, grown) with { Suffix = r.Use == RouterUse.Inlay ? " - pocket" : "" });
        if (r.Use != RouterUse.Opening)
        {
            var edge = RouterShapes.Around(r, -grown);
            var bounds = Polygons.Bounds(edge);
            // Corners of a polygon reach far out, but its sides are near.
            double screw = r.Screw / 2 + printer.HoleExtra / 2, apart = (r.Shape == RouterShape.Polygon ? r.Width - 2 * grown : bounds.Width) / 4;
            var holes = r.HasScrews ? new[] { -1, 1 }.Select(k => Round(k * apart, 0, screw)).ToList() : new();
            if (r.HasScrews && (apart < screw + 1 || !holes.All(h => Outlines.Surrounds(edge, Outlines.Rectangle(h.Bounds.Inflate(2)))))) { holes.Clear(); notes.Add("The template has no room for screws."); }
            plates.Add(new() { Suffix = r.Use == RouterUse.Inlay ? " - plug" : "", Edge = edge, Thickness = jig.Thickness, Holes = holes, Label = Label(r.Use == RouterUse.Inlay ? " plug" : ""), Board = new(bounds.X - 30, bounds.Y - 30, bounds.Width + 60, bounds.Height + 60), BoardThickness = jig.Board });
        }
        return plates.ToArray();
    }

    Hole Round(double x, double y, double radius) => new(new[] { (Outlines.Ellipse(new(x - radius, y - radius, 2 * radius, 2 * radius), 48), 0.0), (Outlines.Ellipse(new(x - radius, y - radius, 2 * radius, 2 * radius), 48), jig.Thickness) });

    Plate Opening(Routing r, double grown)
    {
        bool hasFront = jig.FenceUsed != FenceKind.None, hasSide = jig.FenceUsed == FenceKind.Corner;
        var shape = RouterShapes.Around(r, grown);
        var own = Polygons.Bounds(shape);
        double x = 0, y = 0, thick = jig.Fence.Thickness;
        // Distances are to what is cut, not to the template.
        if (hasFront) y = AtLeast(jig.Fence.Front, grown + 3, "The distance from the front edge") - own.Y - grown;
        if (hasSide) x = AtLeast(jig.Fence.Side, grown + 3, "The distance from the side edge") - own.X - grown;
        shape = Outlines.Translate(shape, x, y);
        var b = Polygons.Bounds(shape);
        var area = Rect2.Between((hasSide ? -thick : b.X - jig.Margin, hasFront ? -thick : b.Y - jig.Margin), (b.Right + jig.Margin, b.Bottom + jig.Margin));
        var holes = new List<Hole> { new(new[] { (shape, 0.0), (shape, jig.Thickness) }) };
        var edge = Framed(area, new[] { (x, y) });
        if (r.HasScrews)
        {
            // Further in where the corners of the plate are round
            double screw = r.Screw / 2 + printer.HoleExtra / 2, away = screw + 4 + .3 * Math.Min(jig.CornerRadius, jig.Margin);
            var (left, low) = (hasSide ? 0 : area.X, hasFront ? 0 : area.Y);
            var wanted = new[] { (left + away, low + away), (area.Right - away, low + away), (area.Right - away, area.Bottom - away), (left + away, area.Bottom - away) };
            var fit = wanted.Select(q => Round(q.Item1, q.Item2, screw)).Where(h => !(h.Bounds.X < b.Right + 2 && h.Bounds.Right > b.X - 2 && h.Bounds.Y < b.Bottom + 2 && h.Bounds.Bottom > b.Y - 2) && Outlines.Surrounds(edge, Outlines.Rectangle(h.Bounds.Inflate(.8)))).ToList();
            if (fit.Count < 4) notes.Add($"{(fit.Count == 0 ? "No screw hole fits" : $"{4 - fit.Count} of 4 screw holes do not fit")} beside the opening. A wider margin has room for them.");
            holes.AddRange(fit);
        }
        var stops = new List<Stop>();
        if (hasFront) stops.AddRange(Below(edge, new(area.X - 1, area.Y - 1, area.Width + 2, 1 - area.Y)));
        if (hasSide) stops.AddRange(Below(edge, new(area.X - 1, area.Y - 1, 1 - area.X, area.Height + 2)));
        return new() { Edge = edge, Thickness = jig.Thickness, Holes = holes, Stops = stops, Label = Label(r.Use == RouterUse.Inlay ? " pocket" : ""), Board = Rect2.Between((hasSide ? 0 : area.X - 25, hasFront ? 0 : area.Y - 25), (area.Right + 25, area.Bottom + 25)), BoardThickness = jig.Board };
    }

    /// <summary>A plate for the corner of a board, with stops that end where the router goes.</summary>
    Plate Corner()
    {
        var r = jig.Router;
        double radius = RouterShapes.Radius(r), inset = RouterShapes.Offset(r), thick = jig.Fence.Thickness, from = radius + r.Guide / 2 + 6, size = from + 35;
        var edge = new Outline { (from, -thick), (size, -thick), (size, size), (-thick, size), (-thick, from), (inset, from) };
        for (int k = 0; k <= 24; k++) { double a = Math.PI + k * Math.PI / 48; edge.Add((radius + (radius - inset) * Math.Cos(a), radius + (radius - inset) * Math.Sin(a))); }
        edge.Add((from, inset));
        var stops = new[] { new Stop(Outlines.Rectangle(new(from, -thick, size - from, thick)), jig.Fence.Height), new Stop(Outlines.Rectangle(new(-thick, from, thick, size - from)), jig.Fence.Height) };
        return new() { Edge = Outlines.Clean(edge), Thickness = jig.Thickness, Stops = stops, Label = Label(), Board = new(0, 0, size + 40, size + 40), BoardThickness = jig.Board };
    }

    // ---- Text

    string Label(string what = "")
    {
        if (!jig.HasLabel) return "";
        if (jig.Label.Length > 0) return jig.Label + what;
        string S(double v) => Measure.Text(v, jig.IsInch);
        string unit = jig.IsInch ? "in" : "mm";
        var (d, h, r) = (jig.Drill, jig.Hardware, jig.Router);
        return jig.Kind switch
        {
            JigKind.Dowels => $"{S(d.Bit)} {unit}{what}",
            JigKind.Hardware => h.Kind switch { HardwareKind.Handle => $"{S(h.Spacing)} {unit}", HardwareKind.HingeCup => $"Cup {S(h.Cup)} {unit}", HardwareKind.MountingPlate => $"{S(jig.Fence.Front)} x {S(32)} {unit}", _ => $"{S(d.Bit)} {unit}" },
            JigKind.Router => $"{r.Shape switch { RouterShape.Circle => $"D {S(r.Width)}", RouterShape.Polygon => S(r.Width), RouterShape.Corner => $"R {S(RouterShapes.Radius(r))}", _ => $"{S(r.Width)} x {S(r.Depth)}" }} {unit}{what}",
            _ => d.Columns * d.Rows > 1 ? $"{S(d.Bit)} x {S(d.Columns > 1 ? d.SpacingX : d.SpacingY)} {unit}" : $"{S(d.Bit)} {unit}"
        };
    }

    // ---- Pieces

    public SeamJoint? Seam => jig.Split.IsGlued ? null : new(jig.Split.Link);

    public bool HasKeys => !jig.Split.IsGlued && jig.Split.Link.Kind == SideJointKind.Keys;

    /// <summary>Cuts a plate from the front to the back if it is too long for the printer.</summary>
    Plate Cut(Plate plate)
    {
        var all = plate.Bounds;
        double small = Math.Min(printer.Width, printer.Depth), large = Math.Max(printer.Width, printer.Depth);
        if (all.Width <= small && all.Height <= large || all.Width <= large && all.Height <= small) return plate;
        var joint = Seam;
        double bed = (all.Height <= small ? large : small) - (joint?.Out ?? 0) - .5;
        if (all.Width <= bed) return plate;
        double wanted = joint is null ? 3 : joint.Depth + 1;
        double Clear(double x) => plate.Holes.Select(h => x < h.Bounds.X ? h.Bounds.X - x : x > h.Bounds.Right ? x - h.Bounds.Right : -1).Append(wanted).Min();
        List<double>? best = null;
        double most = double.NegativeInfinity;
        int least = (int)Math.Ceiling(all.Width / bed);
        // One more piece is better than a cut through a hole.
        for (int pieces = least; pieces <= least + 2; pieces++)
        {
            var cuts = new List<double>();
            for (int k = 1; k < pieces; k++)
            {
                double last = cuts.Count > 0 ? cuts[^1] : all.X, low = Math.Max(last + 15, all.Right - (pieces - k) * bed), high = Math.Min(last + bed, all.Right - 15), even = all.X + all.Width * k / pieces;
                if (high < low) high = low;
                cuts.Add(Enumerable.Range(0, 201).Select(i => Math.Clamp(Math.Round(low + (high - low) * i / 200, 1), low, high)).MaxBy(x => 4 * Clear(x) - Math.Abs(x - even) / 20));
            }
            double clear = cuts.Min(Clear) - .5 * (pieces - least);
            if (clear > most + 1e-6) (best, most) = (cuts, clear);
            if (cuts.Min(Clear) >= wanted - .01) break;
        }
        if (best!.Any(x => Clear(x) < .5)) notes.Add("A cut goes through a hole, since there is no other way.");
        var joints = new List<(int, double)>();
        if (joint is not null)
        {
            int bare = 0;
            for (int i = 0; i < best!.Count; i++)
            {
                double x = best[i], half = joint.HalfLength, length = all.Height;
                int count = jig.Split.Joints > 0 ? jig.Split.Joints : Math.Clamp((int)Math.Round(length / 70) + 1, 1, 8);
                var free = new List<double>();
                if (jig.Thickness >= joint.LeastHeight)
                    for (double y = all.Y + half + 3; y <= all.Bottom - half - 3; y += .5)
                        if (plate.Holes.All(h => h.Bounds.X > x + joint.Depth + .5 || h.Bounds.Right < x - joint.Depth - .5 || h.Bounds.Y > y + half + .5 || h.Bounds.Bottom < y - half - .5) && Outlines.Surrounds(plate.Edge, Outlines.Rectangle(new(x - joint.Depth, y - half, 2 * joint.Depth, 2 * half)))) free.Add(y);
                int placed = 0;
                for (int k = 0; k < count && free.Count > 0; k++)
                {
                    double goal = count == 1 ? all.Y + length / 2 : free[0] + (free[^1] - free[0]) * k / (count - 1), y = free.MinBy(f => Math.Abs(f - goal));
                    joints.Add((i, y));
                    placed++;
                    free.RemoveAll(f => Math.Abs(f - y) < 2 * half + 1);
                }
                if (placed == 0) bare++;
            }
            if (bare > 0) notes.Add(jig.Thickness < joint.LeastHeight ? $"The plate is too thin for these joints, so glue the pieces. They need {joint.LeastHeight:0.#} mm." : "There is no room for a joint at a cut, so glue the pieces there.");
        }
        return plate with { Cuts = best!, Joints = joints };
    }

    /// <summary>Where a label has room, as large as possible and near the middle.</summary>
    /// <param name="aspect">Width of the text for a height of 1.</param>
    public Rect2? LabelPlace(Plate plate, double aspect)
    {
        var all = plate.Bounds;
        double step = Math.Max(1, Math.Max(all.Width, all.Height) / 120);
        var taken = plate.Holes.Select(h => h.Bounds).Concat(plate.Cuts.Select(x => new Rect2(x - .6, all.Y, 1.2, all.Height)));
        if (Seam is { } joint) taken = taken.Concat(plate.Joints.Select(j => new Rect2(plate.Cuts[j.Cut] - joint.Depth, j.Y - joint.HalfLength, 2 * joint.Depth, 2 * joint.HalfLength)));
        var blocked = taken.ToList();
        foreach (double high in new[] { 8, 7, 6, 5, 4.2, 3.5 })
        {
            double wide = high * aspect;
            (double Cost, Rect2 Area)? found = null;
            for (double y = all.Y + Beside; y + high <= all.Bottom - Beside; y += step)
                for (double x = all.X + Beside; x + wide <= all.Right - Beside; x += step)
                {
                    double cost = Math.Abs(x + wide / 2 - all.X - all.Width / 2) + .5 * Math.Abs(y + high / 2 - all.Y - all.Height / 2);
                    if (found is { } other && cost >= other.Cost) continue;
                    if (blocked.Any(b => b.X < x + wide + 1.2 && b.Right > x - 1.2 && b.Y < y + high + 1.2 && b.Bottom > y - 1.2)) continue;
                    if (!Outlines.Surrounds(plate.Edge, Outlines.Rectangle(new(x - 1.2, y - 1.2, wide + 2.4, high + 2.4)))) continue;
                    found = (cost, new(x, y, wide, high));
                }
            if (found is { } best) return best.Area;
        }
        return null;
    }
}
