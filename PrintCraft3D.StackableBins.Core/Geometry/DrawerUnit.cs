using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>A drawer in its sleeve. The front of the sleeve is at Y = 0, its left lower corner at the origin.</summary>
sealed class DrawerUnit
{
    const double Overlap = .3, TextHeight = .8;

    readonly StackFrame f;
    readonly DrawerStyle style;
    readonly BinDesign bin;
    readonly ITextOutlines text;
    readonly double wall, low, high, corner, gap, plateFront, plateBack, back, thickness, slope, floor;
    /// <summary>What the drawer rides on. Null for one that pulls out freely.</summary>
    readonly Carriage? carriage;
    /// <summary>The outside of the front plate, and of the box without its slopes.</summary>
    readonly Rect2 front, box;
    /// <summary>The place of the text, or of the plate with it.</summary>
    readonly Rect2? label;

    public DrawerUnit(StackFrame frame, DrawerStyle style, BinDesign bin, ITextOutlines text)
    {
        (f, this.style, this.bin, this.text) = (frame, style, bin, text);
        wall = Math.Max(1.2, f.Wall);
        thickness = wall;
        gap = style.Clearance;
        // Grooves and pockets are cut into the bottom and the top. These are equally thick everywhere, so drawers of one height can be exchanged.
        (low, high) = SleeveJoint.Thickness(style, wall);
        corner = SleeveJoint.Corner(f, bin);
        double inner = InnerCorner - gap;
        front = new(wall + gap, low + gap, f.Width - 2 * (wall + gap), bin.Height - high - low - 2 * gap);
        plateFront = style.RibWidth > 0 ? RibDepth : 0;
        plateBack = plateFront + Math.Max(2, wall);
        back = f.Depth - wall - 1;
        // The sides end where the sleeve begins to curve. Below, a slope of 45° stays within the curve and prints without support.
        box = new(front.X, front.Y, front.Width, front.Height - Math.Max(2, inner));
        (floor, slope) = (f.Floor, Math.Max(Math.Max(.5, inner), f.Floor));
        if (style.Opening == DrawerOpening.Extended && FindCarriage(f, style, bin) is { Reason: null } found)
        {
            // The groove for the ridge of the carriage is cut into the floor.
            (carriage, box, floor) = (found.Carriage, found.Carriage.Room, Math.Max(f.Floor, Carriage.Groove + 1.3));
            slope = Math.Max(carriage.Slope, floor);
        }
        label = PlaceLabel();
    }

    static (Carriage Carriage, string? Reason) FindCarriage(StackFrame f, DrawerStyle style, BinDesign bin)
    {
        double wall = Math.Max(1.2, f.Wall);
        var (low, high) = SleeveJoint.Thickness(style, wall);
        double from = (style.RibWidth > 0 ? Math.Min(style.RibWidth / 2, 2) : 0) + Math.Max(2, wall) + .5;
        var carriage = new Carriage(new(wall, low, f.Width - 2 * wall, bin.Height - high - low), Math.Max(style.Clearance + .5, SleeveJoint.Corner(f, bin) - wall), style.Clearance, from, f.Depth - wall - 1, wall);
        return (carriage, Carriage.Obstacle(carriage.Half, carriage.Room.Width - 2 * Math.Max(carriage.Slope, f.Floor), carriage.Room.Height));
    }

    /// <summary>Why a drawer cannot ride on a carriage. Null if it can.</summary>
    public static string? NoCarriage(StackFrame f, DrawerStyle style, BinDesign bin) => FindCarriage(f, style, bin).Reason;

    /// <summary>The carriage in its place. Null for a drawer that pulls out freely.</summary>
    public TriangleMesh? CarriagePart() => carriage?.Build();
    /// <summary>How far the drawer and its carriage are out when it is open.</summary>
    public (double Drawer, double Carriage) Travel => carriage is { } c ? (2 * c.Half, c.Half) : (f.Depth / 2, 0);

    string LabelText => bin.Label.Text.Length > 0 ? bin.Label.Text : bin.Name;
    bool HasHolder => bin.Label.Style == LabelStyle.Insert;
    /// <summary>False if a label is wanted that has no room.</summary>
    public bool IsLabelShown => bin.Label.Style == LabelStyle.None || label is not null;
    double NotchRadius => Math.Min(16, Math.Min(front.Height * .35, front.Width * .2));

    /// <summary>The label is above the knob, or below the notch.</summary>
    Rect2? PlaceLabel()
    {
        if (bin.Label.Style == LabelStyle.None) return null;
        bool isNotch = style.Knob == DrawerKnob.Notch;
        double from = isNotch || style.Knob == DrawerKnob.None ? front.Y + 4 : Grip.Z + KnobHalf + 2, below = front.Bottom - (isNotch ? NotchRadius + 3 : 4), width = front.Width - 2 * InnerCorner - 4;
        if (HasHolder) (from, below, width) = (from + LabelHolder.Below + plateFront, below + 1, width - 2 * LabelHolder.Beside);
        (width, double height) = (Math.Min(bin.Label.Width, width), Math.Min(bin.Label.Height, below - from));
        if (HasHolder ? width < LabelHolder.LeastWidth || height < LabelHolder.LeastHeight : width <= 5 || height <= 3) return null;
        return new(Grip.X - width / 2, isNotch ? below - height : (from + below - height) / 2, width, height);
    }

    /// <summary>The front of the ribs, which is as far out as the sleeve. A plate gets in from above there.</summary>
    static V3 OnHolder(double u, double z, double h) => new(u, -h, z);

    /// <summary>Raised letters as a part of their own, in their place and as they are printed.</summary>
    public (PartMesh Placed, TriangleMesh Printed)? LooseLetters()
    {
        if (HasHolder || !bin.Label.HasLooseLetters || label is not { } place) return null;
        var (printed, placed) = Lettering.Loose(Lettering.Fitted(text.Outline(LabelText), place), TextHeight, (u, z, h) => new(u, plateFront - h, z));
        return printed.Faces.Count == 0 ? null : (new(placed, placed.Vertices.Count), printed);
    }

    /// <summary>The plate that slides into the holder of the drawer, in its place and as it is printed.</summary>
    public (PartMesh Inserted, TriangleMesh Printed)? LabelPlate()
    {
        if (!HasHolder || label is not { } place) return null;
        var plate = LabelHolder.Plate(place, text.Outline(LabelText), false, out int textStart);
        return (new(LabelHolder.Inserted(plate, OnHolder), textStart), plate);
    }

    double RibDepth => Math.Min(style.RibWidth / 2, 2);
    double InnerCorner => Math.Max(gap + .5, corner - wall);
    (double X, double Z) Grip => (f.Width / 2, front.Y + front.Height / 2);

    public double InsideWidth => box.Width - 2 * thickness;
    public double InsideDepth => back - thickness - plateBack;
    public double InsideHeight => box.Height - floor;
    public double Capacity => Polygons.Area(Within(0, box.Bottom)) * InsideDepth;

    static Outline Rounded(Rect2 r, double radius) => SleeveJoint.Rounded(r, radius);

    // ---- Sleeve

    /// <param name="shared">The largest corner of all sleeves, which latches reach around.</param>
    public TriangleMesh Sleeve(bool hasBelow, bool hasAbove, double shared)
    {
        var mesh = new SleeveJoint(f, style, bin, shared).Sleeve(Rounded(new(wall, low, f.Width - 2 * wall, bin.Height - high - low), InnerCorner), hasBelow, hasAbove);
        carriage?.AddStop(mesh);
        return mesh;
    }

    // ---- Drawer

    /// <summary>Height of the floor of the drawer above its underside, at a distance from the outside.</summary>
    double FloorAt(double aside) => Math.Max(floor, slope + thickness * Math.Sqrt(2) - aside);

    /// <summary>The space in the box, as seen from the front.</summary>
    /// <param name="into">How far the outline reaches into the walls and the floor.</param>
    Outline Within(double into, double top)
    {
        double side = thickness - into, bottom = floor - into, turn = slope + (thickness - into) * Math.Sqrt(2);
        double up = Math.Max(bottom, turn - side), across = Math.Max(side, turn - bottom);
        return Outlines.Clean(new Outline { (box.X + across, box.Y + bottom), (box.Right - across, box.Y + bottom), (box.Right - side, box.Y + up), (box.Right - side, top), (box.X + side, top), (box.X + side, box.Y + up) });
    }

    public PartMesh Drawer()
    {
        var mesh = new TriangleMesh();
        var outside = new Outline { (box.X + slope, box.Y), (box.Right - slope, box.Y), (box.Right, box.Y + slope), (box.Right, box.Bottom), (box.X, box.Bottom), (box.X, box.Y + slope) };
        var shell = outside.Take(4).ToList();
        var within = Within(0, box.Bottom);
        // Down the inside of the right wall, along the floor, and up the left wall
        shell.AddRange(Enumerable.Reverse(within).OrderBy(q => q.X > f.Width / 2 ? 0 : 1).ThenBy(q => q.X > f.Width / 2 ? -q.Y : q.Y));
        shell.AddRange(outside.Skip(4));
        if (carriage is null) Solids.FrontToBack(mesh, shell, null, plateBack - Overlap, back);
        else
        {
            var (from, to) = carriage.DrawerGroove;
            double middle = f.Width / 2, half = Carriage.GrooveHalf, up = box.Y + Carriage.Groove;
            var grooved = shell.ToList();
            grooved.InsertRange(1, new[] { (middle - half, box.Y), (middle - half, up), (middle + half, up), (middle + half, box.Y) });
            Solids.FrontToBack(mesh, shell, null, plateBack - Overlap, from);
            Solids.FrontToBack(mesh, grooved, null, from - Overlap, to + Overlap);
            Solids.FrontToBack(mesh, shell, null, to, back);
        }
        Solids.FrontToBack(mesh, outside, null, back - thickness, back);

        var plate = Rounded(front, Math.Min(InnerCorner - gap, front.Height / 2 - .1));
        var (x, z) = Grip;
        var free = new List<Rect2>();
        var holes = new List<Outline>();
        if (Knobs.Hole(style.Knob, KnobHalf) is { } hole)
        {
            holes.Add(Outlines.Ellipse(new(x - hole, z - hole, 2 * hole, 2 * hole), 48));
            free.Add(new(x - hole - .2, z - hole - .2, 2 * hole + .4, 2 * hole + .4));
        }
        else if (style.Knob == DrawerKnob.Notch)
        {
            double radius = NotchRadius;
            int at = plate.FindIndex(q => q.X < x);
            plate.InsertRange(at, Enumerable.Range(0, 25).Select(k => -k * Math.PI / 24).Select(a => (x + radius * Math.Cos(a), front.Bottom + radius * Math.Sin(a))));
            free.Add(new(x - radius, front.Bottom - radius, 2 * radius, radius + 1));
        }
        if (label is { } area)
        {
            var around = LabelHolder.Around(area);
            free.Add(HasHolder ? around with { Y = around.Y - plateFront, Height = around.Height + plateFront } : new(area.X - 1.5, area.Y - 1.5, area.Width + 3, area.Height + 3));
        }
        Solids.FrontToBack(mesh, plate, holes, plateFront, plateBack);
        if (Knobs.IsWide(style.Knob)) Knobs.AddTo(mesh, style.Knob, x, z, KnobHalf, Math.Min(style.KnobWidth / 2, front.Width * .3), plateFront);
        if (style.RibWidth > 0) AddRibs(mesh, free);
        foreach (var partition in bin.Partitions) AddPartition(mesh, partition);
        if (HasHolder && label is { } plateArea)
        {
            // Without ribs, the front is as far out as the holder needs.
            var around = LabelHolder.Around(plateArea);
            if (plateFront > 0) Solids.LeftToRight(mesh, new() { (0, around.Y), (0, around.Bottom), (plateFront + Overlap, around.Bottom), (plateFront + Overlap, around.Y - plateFront - Overlap) }, null, around.X, around.Right);
            LabelHolder.AddTo(mesh, plateArea, OnHolder);
        }
        int textStart = mesh.Vertices.Count;
        if (!HasHolder && !bin.Label.HasLooseLetters && label is { } place)
            foreach (var (outline, inner) in Lettering.Grouped(Lettering.Fitted(text.Outline(LabelText), place)))
                Solids.FrontToBack(mesh, outline, inner, plateFront - TextHeight, plateFront + .2);
        return new(mesh, textStart);
    }

    const double BlockPlay = .3;
    double BlockAside => Math.Max(thickness, slope + thickness * Math.Sqrt(2) - floor) + BlockPlay;
    /// <summary>The place of a loose block, seen from above.</summary>
    public Rect2 BlockArea => new(box.X + BlockAside, plateBack + BlockPlay, box.Width - 2 * BlockAside, back - thickness - plateBack - 2 * BlockPlay);

    /// <summary>The loose block in the drawer. It stands between the slopes at the sides of the floor.</summary>
    public InsertMesh? Insert(List<string> notes)
    {
        if (!bin.Insert.IsUsed) return null;
        if (bin.Partitions.Count > 0)
        {
            notes.Add("There is no insert, because fixed partitions are in its way.");
            return null;
        }
        double low = box.Y + floor + .1, top = box.Bottom - .5;
        return InsertBlock.Build(bin.Insert, Outlines.Rectangle(BlockArea), low, bin.Insert.Height > 0 ? Math.Min(top, low + bin.Insert.Height) : top, text, notes);
    }

    double KnobHalf => style.Knob == DrawerKnob.FingerHole ? Math.Min(style.KnobSize, Math.Min(front.Width * .6, front.Height - 2 * (floor + 3))) / 2 : Knobs.Half(style.Knob, style.KnobSize, front.Height * .4);

    /// <summary>Round ribs over the whole front, except where something else is.</summary>
    void AddRibs(TriangleMesh mesh, List<Rect2> free)
    {
        int count = Math.Max(1, (int)Math.Round(front.Width / style.RibWidth));
        double width = front.Width / count, radius = InnerCorner - gap, half = width / 2 * .94;
        for (int i = 0; i < count; i++)
        {
            double x = front.X + (i + .5) * width;
            // Ribs end at the rounded corners of the plate.
            double beside = Math.Max(0, radius - Math.Min(x - half - front.X, front.Right - x - half)), end = radius - Math.Sqrt(Math.Max(0, radius * radius - beside * beside));
            var spans = new List<(double From, double To)> { (front.Y + end, front.Bottom - end) };
            foreach (var area in free.Where(a => x + half > a.X && x - half < a.Right))
                spans = spans.SelectMany(s => new[] { (s.From, Math.Min(s.To, area.Y)), (Math.Max(s.From, area.Bottom), s.To) }).Where(s => s.Item2 - s.Item1 > .5).ToList();
            var outline = Enumerable.Range(0, 13).Select(k => Math.PI + k * Math.PI / 12).Select(a => (x + half * Math.Cos(a), plateFront + RibDepth * Math.Sin(a))).ToList();
            outline.Add((x + half, plateFront + Overlap));
            outline.Add((x - half, plateFront + Overlap));
            foreach (var (from, to) in spans) Solids.Upright(mesh, outline, null, from, to);
        }
    }

    double TopOf(Partition p) => box.Y + (p.Height > 0 ? Math.Min(InsideHeight, p.Height) + floor : box.Height) - .01;

    /// <summary>The partitions, which can be moved.</summary>
    internal IEnumerable<InsideItem> Partitions() => BinInside.Partitions(bin, f, new(box.X + thickness, plateBack, InsideWidth, InsideDepth), box.Y + floor, (p, _) => TopOf(p) > box.Y + floor + 1 ? TopOf(p) : null);

    void AddPartition(TriangleMesh mesh, Partition p)
    {
        double top = TopOf(p), half = p.Thickness / 2;
        if (p.Run == Run.LeftToRight)
        {
            double y = plateBack + p.Position / (f.Depth - 2 * f.Wall) * InsideDepth;
            if (top > box.Y + FloorAt(thickness) + 1) Solids.FrontToBack(mesh, Within(Overlap, top), null, y - half, y + half);
            return;
        }
        double x = box.X + thickness + p.Position / (f.Width - 2 * f.Wall) * InsideWidth, aside = Math.Min(x - half - box.X, box.Right - x - half);
        double bottom = box.Y + FloorAt(aside) - Overlap;
        if (top > bottom + 1) Solids.FrontToBack(mesh, Outlines.Rectangle(new(x - half, bottom, 2 * half, top - bottom)), null, plateBack - Overlap, back - thickness + Overlap);
    }

    // ---- Knob

    /// <summary>A knob with a peg that is glued into the front. Null for other knobs.</summary>
    public TriangleMesh? Knob() => Knobs.Loose(style.Knob, style.KnobSize, Grip.X, Grip.Z, plateBack - .2);
}
