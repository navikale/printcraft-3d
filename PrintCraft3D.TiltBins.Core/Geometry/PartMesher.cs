using PrintCraft3D.Geometry;

namespace PrintCraft3D.TiltBins.Geometry;

/// <summary>Builds the parts of one unit in their places, with the bin closed.</summary>
sealed class PartMesher
{
    const double Overlap = .3, Layer = .8, Tie = .1, TextHeight = .8, PinRadius = 1.5, PinHead = 3, PegRadius = 2;

    readonly TiltLayout c;
    readonly TiltUnit u;
    readonly JointMesher joints;
    readonly ITextOutlines text;

    public PartMesher(TiltLayout layout, JointMesher joints, ITextOutlines text) => (c, u, this.joints, this.text) = (layout, layout.Unit, joints, text);

    static V3 Up(double x, double y, double z) => new(x, y, z);
    Outline Body => Shapes.Rounded(0, c.Depth / 2, c.Width / 2, c.Depth / 2, TiltLayout.Corner);

    // ---- Cabinet

    /// <summary>Adds an outline seen from the right, given as (y, z), to the wall at a side.</summary>
    /// <param name="from">Distances from the outside of the wall.</param>
    void AddToSide(TriangleMesh mesh, int side, Outline outline, IEnumerable<Outline>? holes, double from, double to)
    {
        if (side > 0) Solids.LeftToRight(mesh, outline, holes, c.Width / 2 - to, c.Width / 2 - from);
        else Solids.LeftToRight(mesh, outline, holes, from - c.Width / 2, to - c.Width / 2);
    }

    public TriangleMesh Cabinet()
    {
        var mesh = new TriangleMesh();
        double floor = c.FloorTop, ceiling = c.Ceiling, half = c.Width / 2, wall = u.Wall;
        joints.AddFloor(mesh, Body, floor);
        if (joints.IsCovered) joints.AddTop(mesh, Body, ceiling);
        else new LidPlate(u.Top, Outlines.Offset(Body, 2), text).AddTo(mesh, Body, Up, ceiling, u.Height);

        // The back, with both corners
        bool hasMagnets = c.Latch == TiltLatch.Magnets;
        double behind = c.Depth - (hasMagnets ? 1 : c.Back), start = c.Depth - 4.2;
        var back = Outlines.Clip(Body, new(-half, start, 2 * half, 4.2 + 1))[0];
        int at = Enumerable.Range(0, back.Count).First(i => Math.Abs(back[i].Y - start) < 1e-6 && Math.Abs(back[(i + 1) % back.Count].Y - start) < 1e-6);
        back.InsertRange(at + 1, new[] { (wall - half, start), (wall - half, behind), (half - wall, behind), (half - wall, start) });
        Solids.Upright(mesh, back, null, floor - Overlap, ceiling + Overlap);
        if (hasMagnets) Solids.FrontToBack(mesh, Outlines.Rectangle(new(-half + wall - Overlap, floor - Overlap, 2 * (half - wall + Overlap), ceiling - floor + 2 * Overlap)), c.MagnetsAt.Select(x => Shapes.Circle(x, c.MagnetZ, u.MagnetDiameter / 2 + .1)), c.Depth - c.Back, behind + Tie);

        // The lintel, at which the bin stops
        Solids.Upright(mesh, Outlines.Clip(Body, new(-half + wall - Overlap, 0, 2 * (half - wall + Overlap), TiltLayout.LintelDepth))[0], null, ceiling - TiltLayout.LintelDrop, ceiling + Overlap);

        var (low, high) = c.Slot;
        bool hasSlots = u.Pivot == TiltPivot.Slots;
        double seat = TiltLayout.Stud + TiltLayout.SlotPlay, sill = low + c.Lift, front = c.AxisY - (hasSlots ? seat + .3 : PinHead + .5);
        foreach (int side in new[] { -1, 1 })
        {
            void Post(double depth, double from, double to) => Solids.Upright(mesh, Outlines.Clip(Body, new(side > 0 ? half - depth : -half, 0, depth, front + Overlap))[0], null, from, to);
            if (hasSlots)
            {
                Post(wall, floor - Overlap, sill);
                Post(c.Outer + Tie, sill - Overlap, high + Overlap);
                Post(wall, high, ceiling + Overlap);
            }
            else Post(wall, floor - Overlap, ceiling + Overlap);

            var plain = Outlines.Rectangle(new(front, floor - Overlap, c.Depth - 4 - front, ceiling - floor + 2 * Overlap));
            var slotted = plain;
            var holes = new List<Outline>();
            if (hasSlots)
            {
                // A stud gets in along the slot from the front, and drops into its seat at the end.
                double angle = Math.Asin((seat - c.Lift) / seat);
                var slot = new Outline { (front, sill) };
                for (int k = 0; k <= 16; k++) slot.Add(Around(Math.PI + angle + k * (Math.PI - angle) / 16, 0));
                for (int k = 0; k <= 8; k++) slot.Add(Around(k * Math.PI / 16, c.Lift));
                slot.Add((front, high));
                slotted = new() { plain[0], plain[1], plain[2], plain[3] };
                slotted.AddRange(Enumerable.Reverse(slot));
                slotted = Outlines.Clean(slotted);
                (double, double) Around(double a, double lift) => (c.AxisY + seat * Math.Cos(a), c.AxisZ + lift + seat * Math.Sin(a));
            }
            else holes.Add(Shapes.Circle(c.AxisY, c.AxisZ, PinRadius + .25));
            var snap = c.Latch == TiltLatch.Snap ? holes.Append(Shapes.Circle(c.SnapAt.Y, c.SnapAt.Z, 2.7)) : holes;
            AddToSide(mesh, side, slotted, snap, wall - Layer, wall);
            AddToSide(mesh, side, slotted, holes, c.Outer, wall - Layer + Tie);
            // The pattern stands in a sunken panel, so nothing reaches beyond the cabinet.
            var sunk = new List<Outline>();
            if (!hasSlots) sunk.Add(Shapes.Circle(c.AxisY, c.AxisZ, PinHead + .2));
            double under = (hasSlots ? high : c.AxisZ + PinHead) + 1.5, over = ceiling - 1.5, first = 6, last = c.Depth - 6;
            if (u.Sides.IsRelief && over - under > 8)
            {
                double middle = (first + last) / 2, width = last - first;
                sunk.Add(Shapes.Rounded(middle, (under + over) / 2, width / 2, (over - under) / 2, 2));
                WallRelief.AddTo(mesh, u.Sides, width - 1, under + u.Sides.Bottom, _ => over - u.Sides.Top, Array.Empty<Rect2>(), (w, z, h) => new(side * (half - c.Outer + h), middle + side * w, z));
            }
            AddToSide(mesh, side, plain, sunk, 0, c.Outer + Tie);
        }
        if (c.Hooks is { } hooks) foreach (double x in hooks.Places) hooks.Shape.AddToWall(mesh, hooks.Place, x);
        return mesh;
    }

    // ---- Bin

    /// <summary>A place on the front of the bin, for a distance out from it.</summary>
    V3 OnFront(double x, double z, double h) => new(x, c.FrontAt - h, z);
    double HandleZ => c.AxisZ + c.HandleTop;
    bool HasKnob => !u.HasGrip && c.HandleHeight > 0;
    double KnobZ => HandleZ - c.HandleHeight / 2;
    (double X, double Z)[] Pegs => u.HasGrip && u.HasLooseHandle ? new[] { -1, 1 }.Select(s => (s * c.HandleHalf * .55, HandleZ - c.HandleHeight * .42)).ToArray() : Array.Empty<(double, double)>();
    double PegDepth => Math.Min(5, c.HandleHeight * .58 - 1.6);

    public PartMesh Bin()
    {
        var mesh = new TriangleMesh();
        double half = c.HalfBin, wall = u.BinWall, top = c.AxisZ + c.FrontTop;
        bool hasPins = u.Pivot == TiltPivot.Pins;
        // Pins need more material around them than the shell has.
        double ends = hasPins ? half - 4.7 : half - .2;
        Solids.LeftToRight(mesh, c.Shell(c.Scoop), null, -ends, ends);
        var pin = hasPins ? new[] { Shapes.Circle(c.AxisY, c.AxisZ, PinRadius + .05) } : null;
        foreach (int side in new[] { -1, 1 })
        {
            void Plate(Outline outline, IEnumerable<Outline>? holes, double from, double to) => Solids.LeftToRight(mesh, outline, holes, side > 0 ? half - to : from - half, side > 0 ? half - from : to - half);
            Plate(c.Side(), pin, 0, wall);
            // Turned around the axis from left to right
            V3 Out(double a, double b, double h) => side > 0 ? new(half + h, a, b) : new(-half - h, b, a);
            if (hasPins) Plate(c.Shell(Math.Max(c.Scoop, 19)), pin, .2, 5);
            else Solids.Lathe(mesh, new[] { (TiltLayout.Stud, -.6), (TiltLayout.Stud, TiltLayout.SideGap + .8), (TiltLayout.Stud - .4, TiltLayout.SideGap + 1.2) }, (a, b, h) => side > 0 ? Out(c.AxisY + a, c.AxisZ + b, h) : Out(c.AxisZ + a, c.AxisY + b, h));
            if (c.Latch == TiltLatch.Snap)
            {
                var (y, z) = c.SnapAt;
                Solids.Lathe(mesh, new[] { (2.3, -.4), (2.3, 0.0), (1.3, TiltLayout.SideGap + .5) }, (a, b, h) => side > 0 ? Out(y + a, z + b, h) : Out(z + a, y + b, h));
            }
        }

        // The front, with everything that goes through it
        var plate = Outlines.Rectangle(new(-half, c.ShellFront - Overlap, 2 * half, top - c.ShellFront + Overlap));
        var holes = Pegs.Select(p => Shapes.Circle(p.X, p.Z, PegRadius + .1)).ToList();
        var free = new List<Rect2>();
        if (HasKnob && Knobs.Hole(u.Knob, c.HandleHeight / 2) is { } hole) holes.Add(Shapes.Circle(0, KnobZ, hole));
        if (u.HasGrip || HasKnob) free.Add(new(-c.HandleHalf, HandleZ - c.HandleHeight, 2 * c.HandleHalf, c.HandleHeight + .9));
        if (c.Latch == TiltLatch.TurnLock)
        {
            holes.Add(Shapes.Circle(c.LockAt.X, c.LockAt.Z, LockShaft + .3));
            free.Add(new(c.LockAt.X - 8, c.LockAt.Z - 8, 16, 16));
        }
        if (c.HasNotch)
        {
            double r = c.NotchRadius;
            plate.InsertRange(3, Enumerable.Range(0, 25).Select(k => -k * Math.PI / 24).Select(a => (r * Math.Cos(a), top + r * Math.Sin(a))));
            free.Add(new(-r, top - r, 2 * r, r + 1));
        }
        if (c.LabelPlace is { } area) free.Add(u.LabelStyle == LabelStyle.Insert ? LabelHolder.Around(area) : area.Inflate(1.2));
        Solids.FrontToBack(mesh, plate, holes, c.FrontAt, c.FrontAt + wall);
        double under = c.AxisZ + .5 + u.Front.Bottom, over = top - u.Front.Top;
        if (over - under > 4) WallRelief.AddTo(mesh, u.Front, 2 * half - 1, under, _ => over, free, OnFront);

        double back = c.AxisY + c.BinDepth;
        if (c.Latch == TiltLatch.Magnets)
        {
            double from = c.AxisZ - TiltLayout.Round + .6, end = c.AxisZ + c.TopAt(c.BinDepth);
            Solids.FrontToBack(mesh, Outlines.Rectangle(new(-half, from, 2 * half, end - from)), c.MagnetsAt.Select(x => Shapes.Circle(x, c.MagnetZ, u.MagnetDiameter / 2 + .1)), back - u.MagnetThickness - .2, back);
        }
        double inside = c.AxisZ - TiltLayout.Round + wall;
        if (u.HasWovenBack) WallRelief.AddTo(mesh, new() { Kind = PatternKind.Weave, Size = 7, Depth = .7, IsRaised = true }, 2 * (half - wall) - 1, inside + 3, _ => c.AxisZ + c.TopAt(c.BinDepth) - 2, Array.Empty<Rect2>(), (x, z, h) => new(x, back - c.BinBack - h, z));
        // Partitions keep out of the way of the cam of a lock.
        double before = c.Latch == TiltLatch.TurnLock ? c.CamFrom + 4 : c.FrontAt + wall - Overlap;
        for (int k = 1; k < u.Compartments; k++)
        {
            double x = -half + wall / 2 + (2 * half - wall) * k / u.Compartments;
            Solids.LeftToRight(mesh, Outlines.Clip(c.Side(), new(before, inside - Overlap, back - c.BinBack + Overlap - before, 1000))[0], null, x - wall / 2, x + wall / 2);
        }
        if (u.HasGrip && !u.HasLooseHandle) AddHandle(mesh, true);
        if (HasKnob && Knobs.IsWide(u.Knob)) Knobs.AddTo(mesh, u.Knob, 0, KnobZ, c.HandleHeight / 2, c.HandleHalf, c.FrontAt);
        if (c.LabelPlace is { } holder && u.LabelStyle == LabelStyle.Insert) LabelHolder.AddTo(mesh, holder, OnFront);
        int textStart = mesh.Vertices.Count;
        if (c.LabelPlace is { } place && u.LabelStyle == LabelStyle.Raised && !u.HasLooseLetters)
            foreach (var (outline, inner) in Lettering.Grouped(Lettering.Fitted(text.Outline(u.LabelText), place))) Solids.Prism(mesh, outline, inner, OnFront, -Overlap, TextHeight);
        return new(mesh, textStart);
    }

    // ---- Handle

    void AddHandle(TriangleMesh mesh, bool isFixed)
    {
        double height = c.HandleHeight, reach = c.HandleReach, z = HandleZ, full = reach * .5;
        // Slices that get smaller away from the front, so the handle prints on its back, and with the bin too.
        (double, IReadOnlyList<Outline>) At(double h, double from)
        {
            double half = c.HandleHalf - Math.Max(0, from - full), top = z - 2 * Math.Max(0, (from - reach * .72) / (reach * .28));
            return (h, new[] { new Outline { (-half, z - height + Math.Max(0, from - 1)), (half, z - height + Math.Max(0, from - 1)), (half, top), (-half, top) } });
        }
        Shapes.Levels(mesh, new[] { isFixed ? At(-Overlap, 0) : At(0, 0), At(1, 1), At(full, full), At(reach * .72, reach * .72), At(reach, reach) }, isFixed ? null : Pegs.Select(p => new[] { (Shapes.Circle(p.X, p.Z, PegRadius + .1), PegDepth) }), OnFront);
        // Studs on top, in shifted rows
        const double pitch = 3.6;
        int rows = Math.Max(1, (int)((reach * .72 - 1) / (pitch * .75)));
        for (int r = 0; r < rows; r++)
        {
            double h = reach * .36 + .3 + (r - (rows - 1) / 2.0) * pitch * .75, across = c.HandleHalf - 2.5 - Math.Max(0, h + 1.1 - full) - (r % 2) * pitch / 2;
            int count = (int)(across / pitch);
            for (double x = -count * pitch - (r % 2) * pitch / 2; x <= across + 1e-6; x += pitch)
            {
                List<V3> Ring(double half, double up) => Outlines.Rectangle(new(x - half, c.FrontAt - h - half, 2 * half, 2 * half)).ConvertAll(q => new V3(q.X, q.Y, z + up));
                Solids.Loft(mesh, new[] { Ring(1.05, -.2), Ring(1.05, 0), Ring(.45, .7) });
            }
        }
        // Ribs under it, for the fingers
        double tip = reach - .5, low = z - height, wide = c.HandleHalf - (reach - full) - 1.2;
        var section = new Outline { (.4, low), (1.9, low), (tip + .7, low + tip - 1.2), (tip + .7, low + tip), (tip - .8, low + tip) }.ConvertAll(q => (c.FrontAt - q.Item1, q.Item2));
        int ribs = (int)(wide / 4.6);
        for (int k = -ribs; k <= ribs; k++) Solids.LeftToRight(mesh, section, null, k * 4.6 - .9, k * 4.6 + .9);
    }

    public TriangleMesh? Handle()
    {
        if (!u.HasGrip || !u.HasLooseHandle) return null;
        var mesh = new TriangleMesh();
        AddHandle(mesh, false);
        return mesh;
    }

    /// <summary>A knob that is glued into its hole.</summary>
    public TriangleMesh? Knob() => HasKnob && Knobs.Loose(u.Knob, c.HandleHeight, 0, KnobZ, u.BinWall - .1, 5.5) is { } knob ? TiltModelBuilder.Moved(knob, 0, c.FrontAt, 0) : null;

    /// <summary>The pegs between the handle and the front, in their places and as one is printed.</summary>
    public (IReadOnlyList<TriangleMesh> Placed, TriangleMesh Printed)? HandlePegs()
    {
        if (Pegs.Length == 0) return null;
        double length = PegDepth + u.BinWall - .4;
        TriangleMesh Peg(Func<double, double, double, V3> place)
        {
            var mesh = new TriangleMesh();
            Solids.Lathe(mesh, new[] { (PegRadius - .4, 0), (PegRadius, .4), (PegRadius, length - .4), (PegRadius - .4, length) }, place);
            return mesh;
        }
        return (Pegs.Select(p => Peg((a, b, h) => OnFront(p.X + a, p.Z + b, h - u.BinWall + .1))).ToList(), Peg(Up));
    }

    // ---- Pins and lock

    public (IReadOnlyList<TriangleMesh> Placed, TriangleMesh Printed)? Pins()
    {
        if (u.Pivot != TiltPivot.Pins) return null;
        double sunk = c.Outer - .1, head = Math.Min(1.2, sunk), length = u.Wall + TiltLayout.SideGap + u.BinWall + 2.5;
        TriangleMesh Pin(Func<double, double, double, V3> place)
        {
            var mesh = new TriangleMesh();
            Solids.Lathe(mesh, new[] { (PinHead, 0), (PinHead, head), (PinRadius, head), (PinRadius, length - .5), (PinRadius - .4, length) }, place);
            return mesh;
        }
        double from = c.Outer - head - .05;
        return (new[] { Pin((a, b, h) => new(-c.Width / 2 + from + h, c.AxisY + a, c.AxisZ + b)), Pin((a, b, h) => new(c.Width / 2 - from - h, c.AxisY + b, c.AxisZ + a)) }, Pin(Up));
    }

    const double LockShaft = 3, LockSquare = 2, CamThickness = 3;

    /// <summary>The knob of the lock with its shaft, and the cam that goes onto it from inside. Both are in the locked position.</summary>
    public (TriangleMesh Knob, TriangleMesh Cam)? Lock()
    {
        if (c.Latch != TiltLatch.TurnLock) return null;
        var (x, z) = c.LockAt;
        var (knob, cam) = (new TriangleMesh(), new TriangleMesh());
        double start = c.CamFrom - c.FrontAt;
        var wing = Shapes.Rounded(x, z, 3.4, 6.8, 3.3);
        Solids.Prism(knob, wing, null, OnFront, .3, 5);
        Solids.Prism(knob, Shapes.Circle(x, z, 6.4), null, OnFront, .3, 2);
        Solids.Prism(knob, Shapes.Circle(x, z, LockShaft), null, OnFront, -start + .2, .5);
        Solids.Prism(knob, Outlines.Rectangle(new(x - LockSquare, z - LockSquare, 2 * LockSquare, 2 * LockSquare)), null, OnFront, -start - CamThickness, -start + .5);
        var arm = Shapes.Rounded(x, z + (c.CamReach - 5) / 2, 3.6, (c.CamReach + 5) / 2, 3.4);
        Solids.Prism(cam, arm, new[] { Outlines.Rectangle(new(x - LockSquare - .1, z - LockSquare - .1, 2 * LockSquare + .2, 2 * LockSquare + .2)) }, OnFront, -start - CamThickness, -start);
        return (knob, cam);
    }
    /// <summary>A place of the knob or the cam after a quarter turn, which unlocks it.</summary>
    public V3 Unlocked(V3 v) => new(c.LockAt.X - (v.Z - c.LockAt.Z), v.Y, c.LockAt.Z + (v.X - c.LockAt.X));

    // ---- Label

    public (PartMesh Placed, TriangleMesh Printed)? LabelPlate()
    {
        if (u.LabelStyle != LabelStyle.Insert || c.LabelPlace is not { } place) return null;
        var plate = LabelHolder.Plate(place, text.Outline(u.LabelText), false, out int textStart);
        return (new(LabelHolder.Inserted(plate, OnFront), textStart), plate);
    }

    public (TriangleMesh Placed, TriangleMesh Printed)? LooseLetters()
    {
        if (u.LabelStyle != LabelStyle.Raised || !u.HasLooseLetters || c.LabelPlace is not { } place) return null;
        var (printed, placed) = Lettering.Loose(Lettering.Fitted(text.Outline(u.LabelText), place), TextHeight, OnFront);
        return printed.Faces.Count == 0 ? null : (placed, printed);
    }
}
