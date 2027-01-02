using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>Builds the printable parts of a bin. Meshes are placed as in the assembled bin, unless they are asked for as printed.</summary>
public sealed class PartMesher
{
    const double TextHeight = .6;

    readonly FrameGeometry g;
    readonly ITextOutlines text;
    readonly double wall, floor;

    public PartMesher(FrameGeometry geometry, ITextOutlines text) => (g, this.text, wall, floor) = (geometry, text, geometry.Frame.Wall, geometry.Frame.Floor);

    // ---- Bins

    public PartMesh Bin(BinLayout layout, bool withCatches = true)
    {
        var solids = new SolidBuilder(g, layout.Front is { } leaning ? leaning.Lean : null);
        AddShell(solids, layout);
        var plan = g.Ring(g.FootInset + wall / 2);
        // The floor of a stackable lid is what is seen of it.
        if (layout.LidFinish is { } finish) new LidPlate(finish, g.Ring(g.FootInset + wall), text, layout.FloorHoles()).AddTo(solids.Mesh, plan, (x, y, z) => new(x, y, z), 0, Math.Min(layout.Bin.Lid.Thickness, layout.UsableTop));
        else solids.Upright(plan, 0, floor, layout.FloorHoles());
        foreach (var rib in layout.Ribs) AddRib(solids, layout, rib);
        layout.AddPattern(solids.Mesh);
        if (withCatches) foreach (var c in layout.Catches) AddCatch(solids, c.Wall, c.Middle);
        foreach (var arm in layout.Arms) AddArm(solids, arm, layout.Bin.Height);
        foreach (var p in layout.Partitions) AddUprightPlate(solids, p.Run, p.Offset, p.Thickness, PlateOutline(layout, p.Run, floor - .2, p.Top, -wall / 2));
        foreach (var slot in layout.Slots) foreach (var guide in slot.Guides) AddGuides(solids, layout, guide);
        if (layout.ScoopRadius > 0) AddScoop(solids, layout);
        if (layout.Bin.HasPrintSupports) foreach (var opening in layout.Openings) AddPrintSupports(solids, opening);
        if (layout.Knob is { } knob && Knobs.IsWide(knob.Kind)) Knobs.AddTo(solids.Mesh, knob.Kind, g.Frame.Width / 2, knob.Middle, knob.Half, knob.HalfWidth, 0);
        if (layout.Label is { } label) AddLabel(solids, layout, label);
        return solids.Finish();
    }

    void AddShell(SolidBuilder solids, BinLayout layout)
    {
        double height = layout.Bin.Height, start = g.WallStart, rim = layout.RimStart, joint = rim + FrameGeometry.Overlap, foot = g.FootInset;
        var footOutside = g.FootOutside();
        var footInside = new Outline { (wall, start), (foot + wall, start - foot), (foot + wall, 0) };
        var rimSection = RimSection(height);
        var holes = FrameGeometry.EachWall.ToDictionary(w => w, layout.WallHoles);
        double? knobHole = layout.Knob is { } knob ? Knobs.Hole(knob.Kind, knob.Half) : null;
        if (layout.Front is null && knobHole is null && layout.Openings.Count == 0 && holes.Values.All(h => h.Count == 0))
        {
            solids.SweepAround(footOutside.Concat(rimSection).Concat(footInside).ToList());
            return;
        }

        solids.SweepAround(footOutside.Append((0, start + FrameGeometry.Overlap)).Append((wall, start + FrameGeometry.Overlap)).Concat(footInside).ToList());
        foreach (var side in FrameGeometry.EachWall)
        {
            var openings = layout.Openings.Where(o => o.Wall == side).ToList();
            double half = g.StraightLength(side) / 2;
            var panel = new Outline { (-half, start), (half, start) };
            var notches = openings.Where(o => o.Design.CutsRim).OrderByDescending(o => o.Bounds.X).SelectMany(o => o.Edge);
            if (layout.Front is { } front && side != Walls.Back)
            {
                double begin = front.Reach - g.Frame.Depth / 2, end = half + front.Extension;
                if (side == Walls.Front) panel.AddRange(new[] { (half, front.Height), (-half, front.Height) });
                else if (side == Walls.Right) panel.AddRange(notches.Prepend((half, joint)).Concat(new[] { (begin, joint), (begin, rim), (-end, front.EdgeStart), (-end, front.Height) }));
                else panel.AddRange(new[] { (end, front.Height), (end, front.EdgeStart), (-begin, rim), (-begin, joint) }.Concat(notches).Append((-half, joint)));
            }
            else panel.AddRange(notches.Prepend((half, joint)).Append((-half, joint)));
            var cutouts = openings.Where(o => !o.Design.CutsRim).Select(o => o.Edge).Concat(holes[side]).ToList();
            if (side == Walls.Front && knobHole is { } radius) cutouts.Add(Circle(0, layout.Knob!.Middle, radius));
            if (layout.Front is { Lid: { } hinge } hinged && side is (Walls.Left or Walls.Right))
            {
                int sign = side == Walls.Right ? 1 : -1;
                double middle = g.Frame.Depth / 2;
                cutouts.Add(Circle(sign * (hinge.PivotY - middle), hinge.PivotZ, HingedLid.HoleRadius));
                if (layout.HasLidStop(hinged)) solids.OnWall(side, Outlines.Rectangle(hinge.Stop).ConvertAll(q => (sign * (q.X - middle), q.Y)), -wall - HingedLid.SidePlay - .35, -wall / 2);
            }
            solids.OnWall(side, panel, -wall, 0, cutouts);
            // The corner behind the left wall and the one behind the front wall belong to the front.
            bool isFront = layout.Front is not null && side is Walls.Left or Walls.Front;
            double top = layout.Front is { } cut && isFront ? cut.Height : joint;
            solids.Sweep(new() { (0, start), (0, top), (wall, top), (wall, start) }, PerimeterPath.CornerPiece(g, side), leans: isFront);
        }
        var gaps = layout.Openings.Where(o => o.Design.CutsRim).Select(o => (o.Wall, o.Bounds.X, o.Bounds.Right)).ToList();
        if (layout.Front is null && gaps.Count == 0) solids.SweepAround(rimSection);
        foreach (var piece in layout.Front is { } open ? PerimeterPath.Behind(g, open.Reach, gaps) : PerimeterPath.Between(g, gaps)) solids.Sweep(rimSection, piece);
    }

    Outline RimSection(double height)
    {
        double lip = g.Frame.LipWidth, start = g.RimStart(height);
        var section = new Outline { (0, start) };
        if (lip > 0) section.AddRange(new[] { (0, height - g.Frame.LipHeight - lip), (-lip, height - g.Frame.LipHeight), (-lip, height) });
        else section.Add((0, height));
        section.AddRange(new[] { (g.RimLand, height), (wall, height - wall + g.RimLand), (wall, start) });
        return section;
    }

    void AddRib(SolidBuilder solids, BinLayout layout, PlacedRib rib)
    {
        double depth = layout.Bin.Ribs.Depth, bottom = rib.Bounds.Y, top = rib.Bounds.Bottom;
        solids.AlongWall(rib.Wall, new() { (-wall / 2, bottom), (0, bottom), (depth, bottom + depth), (depth, top - depth), (0, top), (-wall / 2, top) }, rib.Bounds.X, rib.Bounds.Right);
    }

    void AddCatch(SolidBuilder solids, Walls side, double middle)
    {
        // Ridges snap into a groove of the foot instead.
        if (g.Frame.LatchKind == LatchKind.Snap) return;
        if (g.Frame.LatchKind == LatchKind.Pin)
        {
            double low = g.OutsideStart, high = low + g.CatchHeight, ear = FrameGeometry.EarReach;
            solids.AlongWall(side, new() { (-wall / 2, low), (0, low), (ear, low + ear), (ear, high), (-wall / 2, high) }, middle - g.BetweenLugs, middle + g.BetweenLugs, new[] { Circle(FrameGeometry.PinOut, low + FrameGeometry.PinUp, FrameGeometry.PinHole) });
            return;
        }
        double bottom = g.OutsideStart, top = bottom + g.CatchHeight, reach = g.CatchReach, half = g.Frame.LatchWidth / 2 - .5;
        solids.AlongWall(side, new() { (-wall / 2, bottom), (0, bottom), (reach, bottom + reach), (reach, top), (-wall / 2, top) }, middle - half, middle + half);
    }

    /// <summary>Half the width of the catch between the lugs of a lever.</summary>
    internal double HalfCatch => g.Frame.LatchWidth / 2 - .5;

    /// <summary>What carries one lever, as a mesh of its own.</summary>
    internal TriangleMesh Arm(PlacedArm arm, double height)
    {
        var solids = new SolidBuilder(g);
        AddArm(solids, arm, height);
        return solids.Mesh;
    }

    /// <summary>What a bin has at its rim to hold the part above.</summary>
    void AddArm(SolidBuilder solids, PlacedArm arm, double height)
    {
        double half = g.Frame.LatchWidth / 2;
        switch (g.Frame.LatchKind)
        {
            case LatchKind.Snap:
            {
                // A ridge with slopes of 45° on the inside of the wall.
                double depth = g.SnapDepth, into = .2, z = g.SnapRim(height);
                solids.AlongWall(arm.Wall, new() { (into - wall, z - depth - into), (-wall - depth, z), (into - wall, z + depth + into) }, arm.Middle - half, arm.Middle + half);
                return;
            }
            case LatchKind.Pin:
            {
                double ear = FrameGeometry.EarReach, top = height + g.ArmAboveRim, free = .6;
                AddLugs(new() { (-wall / 2, arm.Root), (0, arm.Root), (ear, arm.Root + ear), (ear, top), (free, top), (free, height - 1.2), (-wall / 2, height - 1.2) }, Circle(FrameGeometry.PinOut, height + g.RimLand + FrameGeometry.PinUp, FrameGeometry.PinHole));
                return;
            }
            case LatchKind.SwingLever:
            {
                double axle = g.AxleHeight(height), reach = g.LugReach, front = g.ArmGap + FrameGeometry.LeverThickness + .25;
                AddLugs(new() { (-wall / 2, arm.Root), (0, arm.Root), (reach, arm.Root + reach), (reach, arm.Start), (-wall / 2, arm.Start) }, Circle(g.AxleOut, axle, FrameGeometry.AxleHole));
                // The closed lever snaps in behind these.
                foreach (int side in new[] { -1, 1 })
                {
                    double tip = arm.Middle + side * (g.BetweenLugs - .2), root = arm.Middle + side * (half - 1);
                    solids.AlongWall(arm.Wall, Outlines.Rectangle(new(front, axle + 5, .8, 3.5)), Math.Min(tip, root), Math.Max(tip, root));
                }
                return;
            }
        }
        double inside = g.ArmGap, outside = inside + arm.Thickness, hook = height + g.HookAboveRim;
        solids.AlongWall(arm.Wall, Hook(inside, outside, hook, arm.Start).Concat(new[] { (-wall / 2, arm.Start), (-wall / 2, arm.Root), (0, arm.Root), (outside, arm.Root + outside) }).ToList(), arm.Middle - half, arm.Middle + half);

        void AddLugs(Outline section, Outline hole)
        {
            foreach (int side in new[] { -1, 1 })
            {
                double from = arm.Middle + side * half, to = from - side * FrameGeometry.LugThickness;
                solids.AlongWall(arm.Wall, section, Math.Min(from, to), Math.Max(from, to), new[] { hole });
            }
        }
    }

    /// <summary>The upper part of an arm or lever, from its outside to its lower end inside.</summary>
    Outline Hook(double inside, double outside, double hook, double end) => new()
    {
        // The tab at the end is pulled to open the latch. Its inside leads the catch in.
        (outside, hook + 2), (outside + 2, hook + 4), (outside + 2, hook + 5), (outside + .5, hook + 5), (inside, hook + 2.4), (g.HookTip, hook + .8), (g.HookTip, hook), (inside, hook), (inside, end)
    };

    /// <summary>The separate part of a latch, or null if it has none. That is a lever or a pin.</summary>
    /// <param name="asPrinted">Lying as it is strongest.</param>
    public PartMesh? LatchPart(PlacedArm arm, double height, bool asPrinted)
    {
        var solids = new SolidBuilder(g);
        void Bar(Outline section, double from, double to, Outline? hole = null)
        {
            var holes = hole is null ? null : new[] { hole };
            if (asPrinted) solids.Upright(section, from, to, holes);
            else solids.AlongWall(arm.Wall, section, arm.Middle + from, arm.Middle + to, holes);
        }
        if (g.Frame.LatchKind == LatchKind.SwingLever)
        {
            double half = g.BetweenLugs, axle = g.AxleHeight(height), inside = g.ArmGap, outside = inside + FrameGeometry.LeverThickness, end = axle + 1.7;
            Bar(Circle(g.AxleOut, axle, FrameGeometry.BarrelRadius), -half, half, Circle(g.AxleOut, axle, FrameGeometry.AxleHole));
            Bar(Hook(inside, outside, height + g.HookAboveRim, end).Append((outside, end)).ToList(), -half, half);
            return solids.Finish();
        }
        if (g.Frame.LatchKind != LatchKind.Pin) return null;
        // A flat side lets the pin lie on the print bed.
        const double flat = 1.1, head = 3;
        double z = height + g.RimLand + FrameGeometry.PinUp, edge = g.Frame.LatchWidth / 2;
        foreach (var (radius, from, to) in new[] { (FrameGeometry.PinRadius, -edge - 3, edge + 1), (head, edge + .3, edge + 2.8) })
        {
            var section = Outlines.Clean(Circle(0, 0, radius).ConvertAll(q => (q.Item1, Math.Max(q.Item2, -flat))), .001);
            if (asPrinted) solids.Prism(section, null, (x, y, along) => new(along, x, y), from, to);
            else Bar(section.ConvertAll(q => (FrameGeometry.PinOut + q.X, z + q.Y)), from, to);
        }
        return solids.Finish();
    }

    /// <summary>The printed axle of a latch lever. Null for other latches.</summary>
    public TriangleMesh? LeverPin(PlacedArm arm, double height, bool asPrinted)
    {
        if (g.Frame.LatchKind != LatchKind.SwingLever) return null;
        double half = g.Frame.LatchWidth / 2;
        return AxlePin.Create(asPrinted ? null : (d, z, u) => { var (x, y) = g.At(arm.Wall, arm.Middle - u, -d); return new(x, y, z); }, g.AxleOut, g.AxleHeight(height), -half, half, true);
    }

    void AddGuides(SolidBuilder solids, BinLayout layout, (Walls Wall, double U, double Top) guide)
    {
        // The guides follow the slope of the foot down and end in it.
        double depth = Math.Min(1.5, g.FootInset), start = g.WallStart, half = (layout.Bin.Slots.DividerThickness + BinLayout.SlotPlay) / 2;
        var section = new Outline { (-wall / 2, guide.Top), (-wall / 2, start), (-wall - depth, start - depth - wall / 2), (-wall - depth, start), (-wall - depth, guide.Top) };
        solids.AlongWall(guide.Wall, section, guide.U - half - BinLayout.GuideWidth, guide.U - half);
        solids.AlongWall(guide.Wall, section, guide.U + half, guide.U + half + BinLayout.GuideWidth);
    }

    void AddScoop(SolidBuilder solids, BinLayout layout)
    {
        double foot = g.FootInset, start = g.WallStart, half = g.StraightLength(Walls.Front) / 2, radius = layout.ScoopRadius, top = floor + radius;
        var section = new Outline { (-wall / 2, top), (-wall / 2, start), (-foot - wall / 2, start - foot), (-foot - wall / 2, floor - .2), (-wall - radius, floor - .2) };
        // A curve that leaves the floor level and runs into the wall. Its middle point is where the two would meet.
        double lean = layout.Front?.Lean(top) ?? 0, meeting = -wall - (layout.Front?.Slope ?? 0) * (start - floor);
        for (int i = 0; i <= 16; i++)
        {
            double t = i / 16.0, z = floor + radius * t * t;
            double distance = (1 - t) * (1 - t) * (-wall - radius) + 2 * t * (1 - t) * meeting + t * t * (lean - wall);
            // What lies at the front wall is moved by its lean, which is part of the curve already.
            section.Add((distance - (layout.Front?.Lean(z) ?? 0), z));
        }
        solids.AlongWall(Walls.Front, section, -half, half);
    }

    void AddPrintSupports(SolidBuilder solids, PlacedOpening opening)
    {
        const double fin = .5, spacing = 9, gap = .2;
        // Round tops carry themselves.
        if (opening.Design.Shape is not (OpeningShape.Window or OpeningShape.HandHold)) return;
        var area = opening.Bounds;
        double flat = area.Width - (opening.Design.Shape == OpeningShape.HandHold ? Math.Min(area.Width, area.Height) : 6);
        int count = (int)(flat / spacing);
        for (int i = 0; i < count; i++)
        {
            double u = area.X + area.Width / 2 + flat * ((i + .5) / count - .5);
            solids.OnWall(opening.Wall, Outlines.Rectangle(new(u - fin / 2, area.Y - .2, fin, area.Height + .2 - gap)), -wall + .2, -.2);
        }
    }

    // ---- Labels

    void AddLabel(SolidBuilder solids, BinLayout layout, PlacedLabel label)
    {
        var area = label.Area;
        if (label.IsBent)
        {
            V3 Place(double u, double z, double h) => layout.AroundCorners(label, u, z, h);
            if (label.Style == LabelStyle.RaisedText)
            {
                if (layout.Bin.Label.HasLooseLetters) return;
                solids.BeginText();
                foreach (var (outline, holes) in Lettering.Grouped(Lettering.Fitted(text.Outline(label.Text), area), LabelHolder.Piece)) solids.Prism(outline, holes, Place, -.2, TextHeight);
                return;
            }
            // The holder stands out as far as the lip.
            double lip = layout.HolderBack(label.Wall), inner = wall / 2;
            var around = LabelHolder.Around(area);
            if (lip > 0) Solids.Sweep(solids.Mesh, new() { (around.Y - lip - inner, -lip - inner), (around.Y, 0), (around.Bottom, 0), (around.Bottom, -lip - inner) }, (z, h, u) => Place(u, z, h), around.X, around.Right, (int)Math.Ceiling(around.Width / LabelHolder.Piece));
            LabelHolder.AddTo(solids.Mesh, area, Place, isBent: true);
            return;
        }
        if (label.Style == LabelStyle.RaisedText)
        {
            if (!layout.Bin.Label.HasLooseLetters) AddText(solids, label.Text, area, (u, z, distance) => solids.At(label.Wall, u, distance, z), 0);
            return;
        }
        double slant = layout.Slant(label.Wall), back = layout.HolderBack(label.Wall), front = layout.HolderReach(label.Wall), inside = area.Width / 2 + BinLayout.InsertPlay, outside = inside + BinLayout.HolderWall, retainer = front - BinLayout.HolderFront * slant;
        if (back > 0) solids.OnWall(label.Wall, Outlines.Rectangle(new(-outside, area.Y - .5, 2 * outside, area.Height + .5)), -wall / 2, back);
        solids.AlongWall(label.Wall, new() { (-wall / 2, area.Y), (-wall / 2, area.Y - 1 - front), (0, area.Y - 1 - front), (front, area.Y - 1), (front, area.Y) }, -outside, outside);
        foreach (int side in new[] { -1, 1 })
        {
            var plan = new Outline { (outside, -wall / 2), (outside, front), (inside - 1.8, front), (inside - 1.8, retainer), (inside, retainer), (inside, -wall / 2) };
            solids.UprightAtWall(label.Wall, plan.ConvertAll(q => (q.X * side, q.Y)), area.Y - .5, area.Bottom);
        }
    }

    /// <summary>Raised letters as a part of their own, in their place and as they are printed. Null for other labels.</summary>
    public (PartMesh Placed, TriangleMesh Printed)? LooseLetters(BinLayout layout)
    {
        if (layout.Label is not { Style: LabelStyle.RaisedText } label || !layout.Bin.Label.HasLooseLetters) return null;
        if (label.IsBent)
        {
            var (flat, bent) = Lettering.Loose(Lettering.Fitted(text.Outline(label.Text), label.Area), TextHeight, (u, z, h) => layout.AroundCorners(label, u, z, h), LabelHolder.Piece);
            return flat.Faces.Count == 0 ? null : (new(bent, bent.Vertices.Count), flat);
        }
        var solids = new SolidBuilder(g, layout.Front is { } leaning ? leaning.Lean : null);
        // Letters on a leaning wall are as long as its slope.
        double slant = layout.Slant(label.Wall);
        var area = label.Area with { Height = label.Area.Height * slant };
        var (printed, placed) = Lettering.Loose(Lettering.Fitted(text.Outline(label.Text), area), TextHeight, (u, z, h) => solids.At(label.Wall, u, h, area.Y + (z - area.Y) / slant));
        return printed.Faces.Count == 0 ? null : (new(placed, placed.Vertices.Count), printed);
    }

    /// <summary>The plate that slides into a label holder.</summary>
    /// <param name="asPrinted">Lying flat with the text on top. A plate that goes around corners is printed standing.</param>
    public PartMesh Insert(BinLayout layout, PlacedLabel label, bool asPrinted)
    {
        if (label.IsBent)
        {
            var bent = LabelHolder.Inserted(LabelHolder.Plate(label.Area, text.Outline(label.Text), false, out int textStart, isBent: true), (u, z, h) => layout.AroundCorners(label, u, z, h));
            return new(asPrinted ? LabelHolder.Standing(bent) : bent, textStart);
        }
        var solids = new SolidBuilder(g);
        // On a leaning wall, the plate is as long as the slope and is turned back with it. It stands on its front edge.
        double slant = layout.Slant(label.Wall), slope = label.Wall == Walls.Front ? layout.Front?.Slope ?? 0 : 0, lift = BinLayout.InsertThickness * slope / slant;
        double back = layout.HolderBack(label.Wall) + BinLayout.SlotPlay / 2 * slant + (slope > 0 ? layout.Front!.Lean(label.Area.Y) + slope * lift : 0);
        var plate = label.Area with { Height = label.Area.Height * slant };
        Func<double, double, double, V3> place = asPrinted ? (u, z, h) => new(u, z, h) : (u, z, h) =>
        {
            double along = z - plate.Y;
            var (x, y) = g.At(label.Wall, u, -back - (along * slope + h) / slant);
            return new(x, y, plate.Y + lift + (along - h * slope) / slant);
        };
        solids.Prism(Outlines.Rectangle(plate), null, place, 0, BinLayout.InsertThickness);
        // The sides stay free for the holder.
        AddText(solids, label.Text, new(plate.X + 3, plate.Y + 2, plate.Width - 6, plate.Height - 4), place, BinLayout.InsertThickness);
        return solids.Finish();
    }

    void AddText(SolidBuilder solids, string content, Rect2 area, Func<double, double, double, V3> place, double surface)
    {
        var outlines = text.Outline(content).Where(o => o.Count >= 3).ToList();
        if (outlines.Count == 0) return;
        var all = Polygons.Bounds(outlines.SelectMany(o => o).ToList());
        if (all.Width <= 0 || all.Height <= 0) return;
        solids.BeginText();
        double scale = Math.Min(area.Width / all.Width, area.Height / all.Height);
        var (x, y) = (area.X + (area.Width - all.Width * scale) / 2, area.Y + (area.Height - all.Height * scale) / 2);
        var placed = outlines.Select(o => Outlines.Clean(o.ConvertAll(q => (x + (q.X - all.X) * scale, y + (q.Y - all.Y) * scale)), .005)).Where(o => o.Count >= 3).ToList();
        // An outline within an odd number of others is a hole.
        var depth = placed.Select(o => placed.Count(other => other != o && Outlines.Contains(other, o[0]))).ToList();
        for (int i = 0; i < placed.Count; i++)
        {
            if (depth[i] % 2 == 1) continue;
            var holes = placed.Where((o, k) => depth[k] == depth[i] + 1 && Outlines.Contains(placed[i], o[0]));
            solids.Prism(placed[i], holes, place, surface - .2, surface + TextHeight);
        }
    }

    // ---- Partitions and dividers

    /// <summary>The side view of a plate from wall to wall. It gets narrower where the foot begins.</summary>
    /// <param name="clearance">Distance from the walls. A negative one reaches into them.</param>
    Outline PlateOutline(BinLayout layout, Run run, double bottom, double top, double clearance)
    {
        double half = (run == Run.LeftToRight ? g.Frame.Width : g.Frame.Depth) / 2 - clearance;
        var right = new Outline { (half - g.InnerInset(bottom), bottom) };
        foreach (double z in new[] { g.WallStart - g.FootInset, g.WallStart }) if (z > bottom && z < top) right.Add((half - g.InnerInset(z), z));
        right.Add((half - g.InnerInset(top), top));
        var left = right.Select(q => (X: -q.X, Y: q.Y)).ToList();
        if (run == Run.FrontToBack && layout.Front is { } front)
        {
            // Seen from the right, the front is on the left. The plate leans with it and ends where the side walls do.
            double end = Math.Min(top, front.Height - (front.Lid is null ? 0 : .5));
            left = left.Where(q => q.Y < end).Append((X: g.InnerInset(end) - half, Y: end)).Select(q => (X: q.X - front.Lean(q.Y), q.Y)).ToList();
            if (top > end && front.Lid is { } lid)
            {
                // Below the closed lid, and around the space in which it turns.
                double middle = g.Frame.Depth / 2, share = (top - end) / (lid.TurnBottom - end), start = left[^1].X;
                if (share <= 1) left.Add((start + (lid.TurnFrom - middle - start) * share, top));
                else left.AddRange(new[] { (lid.TurnFrom - middle, lid.TurnBottom), (lid.TurnTo - middle, lid.TurnBottom), (lid.TurnTo - middle, top) });
            }
            else if (top > end) left.AddRange(new[] { (front.SideStart - g.Frame.Depth / 2, end), (front.EdgePlace(top) - g.Frame.Depth / 2, top) });
        }
        return right.Concat(left.AsEnumerable().Reverse()).ToList();
    }

    void AddUprightPlate(SolidBuilder solids, Run run, double offset, double thickness, Outline outline)
    {
        // Seen from the front, a plate from left to right is as deep in the bin as its place; seen from the right, so is one from front to back.
        var (side, inset) = run == Run.LeftToRight ? (Walls.Front, g.Frame.Depth / 2 + offset) : (Walls.Right, g.Frame.Width / 2 - offset);
        solids.Facing(side, outline, -inset - thickness / 2, -inset + thickness / 2);
    }

    /// <summary>A separate divider for the slots.</summary>
    /// <param name="asPrinted">Lying flat.</param>
    public PartMesh Divider(BinLayout layout, PlacedSlot slot, bool asPrinted)
    {
        const double clearance = .3;
        var design = layout.Bin.Slots;
        double bottom = floor + .2, top = design.DividerHeight > 0 ? Math.Clamp(floor + design.DividerHeight, g.WallStart + 3, layout.UsableTop) : layout.UsableTop;
        var outline = PlateOutline(layout, slot.Run, bottom, top, clearance);
        if (design.Layout == SlotLayout.Both)
        {
            // Crossing dividers are notched halfway, so they can be pushed into each other at any slot.
            double half = (design.DividerThickness + BinLayout.SlotPlay) / 2, middle = (bottom + top) / 2;
            var crossings = layout.Slots.Where(s => s.Run != slot.Run).Select(s => s.Offset).OrderBy(o => o).ToList();
            bool fromAbove = slot.Run == Run.LeftToRight;
            int at = fromAbove ? outline.FindIndex(q => q.Y == top) + 1 : outline.Count;
            outline.InsertRange(at, (fromAbove ? crossings.AsEnumerable().Reverse() : crossings).SelectMany(c => fromAbove
                ? new[] { (c + half, top), (c + half, middle - .15), (c - half, middle - .15), (c - half, top) }
                : new[] { (c - half, bottom), (c - half, middle + .15), (c + half, middle + .15), (c + half, bottom) }));
        }
        var solids = new SolidBuilder(g);
        if (asPrinted) solids.Upright(outline, 0, design.DividerThickness);
        else AddUprightPlate(solids, slot.Run, slot.Offset, design.DividerThickness, outline);
        return solids.Finish();
    }

    // ---- Lids

    /// <summary>Height of the edge of a flat lid above the rim it closes. With latches, it is as high as their hooks need.</summary>
    public double FlatLidEdge(Lid lid, bool isLatched) => isLatched ? Math.Max(lid.Thickness, g.CatchHeight) : lid.Thickness;

    /// <summary>How far the edge of a flat lid can stand out. Hooks go around it like around a catch, but the ears of pins are beside it.</summary>
    public double LidOverhang(Lid lid, bool isLatched) => !isLatched || g.Frame.LatchKind == LatchKind.Snap ? lid.Finish.Overhang
        : g.Frame.LatchKind == LatchKind.Pin ? 0 : Math.Min(lid.Finish.Overhang, lid.Thickness > g.CatchHeight ? g.HookTip - .3 : g.CatchReach);

    // A soft ring in a groove of the foot, which presses on the inside of the bin.
    double SealHeight => Math.Min(1.6, g.Frame.FootHeight - 1);
    double SealFrom => (g.Frame.FootHeight - SealHeight) / 2;
    double SealTo => SealFrom + SealHeight;
    double SealDepth => Math.Min(.8, wall * .45);

    /// <summary>True if there is a groove for a seal. An open front cannot be sealed, and snap latches have their own groove there.</summary>
    public bool HasSeal(Lid lid, bool hasOpenFront) => lid is { Style: LidStyle.Flat, Finish.HasSeal: true } && !hasOpenFront && !(g.Frame.LatchKind == LatchKind.Snap && g.Frame.Latches != LatchSides.None);

    public PartMesh Seal()
    {
        const double press = .15, play = .1;
        var solids = new SolidBuilder(g);
        solids.Upright(g.Ring(wall - press), SealFrom + play, SealTo - play, new[] { g.Ring(g.FootInset + SealDepth - play) });
        return solids.Finish();
    }

    /// <summary>Distance between the cover of a front and the walls below it.</summary>
    public const double CoverGap = .4;

    /// <summary>A lid without a rim.</summary>
    /// <param name="front">The extended front to close, if any.</param>
    /// <param name="height">Height of the bin under the lid.</param>
    /// <param name="snap">The frame whose foot has a groove, for a hinged lid that snaps on.</param>
    /// <param name="isShort">Whether the lid ends behind an open front, where nothing can hold it.</param>
    public PartMesh FlatLid(Lid lid, bool isLatched, Perforation holes, FrontCut? front, double height, bool isShort = false, double catchBack = 0, bool hasSeal = false, FrameGeometry? snap = null)
    {
        double foot = g.FootInset, top = g.OutsideStart + FlatLidEdge(lid, isLatched);
        // The cover goes from the edge of the lid out to the edge of the front wall. Heights count from the foot of the lid.
        double drop = g.StackHeight(height), end = g.OutsideStart, low = front is null ? 0 : front.Height + CoverGap - drop;
        var solids = new SolidBuilder(g, front is null ? null : z => front.Extension * Math.Clamp((end - z) / (end - low), 0, 1));
        var outside = (snap ?? g).FootOutside();
        if (hasSeal) outside.InsertRange(1, new[] { (foot, SealFrom), (foot + SealDepth, SealFrom), (foot + SealDepth, SealTo), (foot, SealTo) });
        solids.SweepAround(outside.Concat(new[] { (0, top), (foot + wall, top), (foot + wall, 0) }).ToList());
        double overhang = LidOverhang(lid, isLatched);
        // Nothing stands out over an open front.
        if (overhang > 0) LidEdge.AddBand(solids.Mesh, new(0, 0, g.Frame.Width, g.Frame.Depth), g.Frame.CornerRadius, lid.Finish, overhang, g.OutsideStart, top, front is null && !isShort ? null : (_, y) => y < 0 ? 1 + y : 1);
        var vents = lid.IsVented ? new BinLayout(g, new() { Perforation = holes with { Floor = true, Walls = Walls.None } }).FloorHoles() : null;
        new LidPlate(lid.Finish, g.Ring(foot + wall), text, vents).AddTo(solids.Mesh, g.Ring(foot + wall / 2), (x, y, z) => new(x, y, z), top - lid.Thickness, top);
        if (isLatched) foreach (var side in FrameGeometry.EachWall.Where(w => !isShort || w != Walls.Front)) foreach (double u in g.LatchPositions(side, catchBack)) AddCatch(solids, side, u);
        if (front is not null) AddFrontCover(solids, front, drop, low, end);
        return solids.Finish();
    }

    void AddFrontCover(SolidBuilder solids, FrontCut front, double drop, double low, double end)
    {
        double joint = end + FrameGeometry.Overlap, halfFront = g.StraightLength(Walls.Front) / 2, middle = g.Frame.Depth / 2, corner = g.Frame.CornerRadius, back = front.Reach - CoverGap;
        // Extra vertices at the edge of the lid, where the cover stops leaning.
        solids.OnWall(Walls.Front, new() { (-halfFront, low), (halfFront, low), (halfFront, end), (halfFront, joint), (-halfFront, joint), (-halfFront, end) }, -wall, 0);
        foreach (var side in new[] { Walls.Left, Walls.Front })
            solids.Sweep(new() { (0, low), (0, end), (0, joint), (wall, joint), (wall, end), (wall, low) }, PerimeterPath.CornerPiece(g, side), leans: true);
        // The side walls are met along their slope.
        double rise = (front.RimStart - front.Height) / (front.Reach - front.SideStart), gap = CoverGap * Math.Sqrt(1 + rise * rise);
        var cheek = new Outline { (front.SideStart, low), (front.SideStart + .01, front.Height + gap - drop), (back, front.EdgeHeight(back) + gap - drop), (back, joint), (corner, joint), (corner, end) };
        solids.OnWall(Walls.Right, cheek.ConvertAll(q => (q.X - middle, q.Y)), -wall, 0);
        solids.OnWall(Walls.Left, cheek.ConvertAll(q => (middle - q.X, q.Y)), -wall, 0);
    }

    static Outline Circle(double x, double y, double radius) =>
        Enumerable.Range(0, 32).Select(i => (x + radius * Math.Cos(Math.PI * i / 16), y + radius * Math.Sin(Math.PI * i / 16))).ToList();

    /// <summary>The lid that turns on pins in the side walls.</summary>
    /// <param name="angle">How far it is turned down from level, or null to lie on its inside as it is printed.</param>
    public PartMesh Hinged(BinLayout layout, HingedLid lid, double? angle)
    {
        const double below = HingedLid.Below, knuckle = HingedLid.KnuckleRadius, into = 1;
        var solids = new SolidBuilder(g);
        double width = g.Frame.Width, from = wall + HingedLid.SidePlay, to = width - from, top = layout.HingedThickness - below, length = lid.Length, round = Math.Max(1, g.Frame.CornerRadius - from);
        V3 Place(double x, double along, double up)
        {
            if (angle is not { } turned) return new(x, along, up);
            var (y, z) = lid.At(along, up, turned);
            return new(width - x, y, z);
        }
        // The front corners are as round as those of the bin.
        var panel = new Outline { (from, 0), (to, 0) };
        for (int i = 0; i <= 10; i++) panel.Add((to - round + round * Math.Cos(Math.PI * i / 20), length - round + round * Math.Sin(Math.PI * i / 20)));
        for (int i = 0; i <= 10; i++) panel.Add((from + round - round * Math.Sin(Math.PI * i / 20), length - round + round * Math.Cos(Math.PI * i / 20)));
        double margin = Math.Max(4, round), first = knuckle + 3, last = length - Math.Max(8, round);
        var vents = (layout.Bin.Lid.IsHingedVented ?? layout.Bin.Lid.IsVented) && last - first > 4 ? HolePatterns.Fill(new(from + margin, first, to - from - 2 * margin, last - first), layout.Bin.Perforation, _ => true) : null;
        // Seen from the front, the pins are above and the front edge is below.
        static Outline Facing(Outline o, double width) => o.ConvertAll(q => (width - q.X, -q.Y));
        V3 OnPanel(double u, double v, double up) => Place(width - u, -v, up);
        if (last - first > 4) new LidPlate(layout.Bin.Lid.HingedFinish, Outlines.Rectangle(new(from + margin - 2, 2 - last, to - from - 2 * margin + 4, last - first - 2)), text, vents?.ConvertAll(o => Facing(o, width))).AddTo(solids.Mesh, Outlines.Clean(Facing(panel, width)), OnPanel, -below, top);
        else solids.Prism(panel, null, Place, -below, top);

        // Bars from side to side, drawn as (along, up).
        void Bar(Outline section, double start, double end) => solids.Prism(section, null, (along, up, x) => Place(x, along, up), start, end);
        Outline Flat(double radius) => Outlines.Clean(Circle(0, 0, radius).ConvertAll(q => (q.Item1, Math.Max(q.Item2, -below))), .001);
        Bar(Flat(knuckle), from, to);
        double grip = Math.Min(60, (to - from) / 2) / 2;
        Bar(new() { (length - 5, top - .2), (length - 3, top - .2), (length - 3, knuckle), (length - 5, knuckle) }, width / 2 - grip, width / 2 + grip);
        // The narrower ends help to snap the pins in.
        double end = .15, step = Math.Min(.7, wall / 2);
        foreach (bool isRight in new[] { false, true })
            foreach (var (radius, tip) in new[] { (HingedLid.PinRadius, step), (HingedLid.PinRadius - .5, end) })
                Bar(Flat(radius), isRight ? to - into : tip, isRight ? width - tip : from + into);
        return solids.Finish();
    }

    /// <summary>A stackable lid is a bin without any space in it.</summary>
    public BinLayout StackableLid(Lid lid, bool isLatched, Perforation holes, double catchBack = 0)
    {
        double rim = 100 - g.RimStart(100), height = g.WallStart + .5 + rim;
        // Latch arms from below must not touch the bin that stands on the lid.
        if (isLatched) height = Math.Max(height, g.OutsideStart + g.ArmAboveRim - g.RimLand + .5 + (g.Frame.LatchKind == LatchKind.Pin && g.Frame.LipWidth > 0 ? g.Frame.LipHeight + g.Frame.LipWidth : 0));
        return new(g, new() { Height = height, HasLatchArms = false, Lid = lid, Perforation = holes with { Floor = lid.IsVented, Walls = Walls.None } }, null, catchBack) { LidFinish = lid.Finish };
    }
}
