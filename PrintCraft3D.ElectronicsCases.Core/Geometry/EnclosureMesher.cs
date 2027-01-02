using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Geometry;

/// <summary>Builds the parts of one case.</summary>
sealed class EnclosureMesher
{
    const double Lap = .2, Into = .3;
    readonly EnclosureLayout layout;
    readonly Enclosure e;
    readonly ITextOutlines text;

    public EnclosureMesher(EnclosureLayout layout, ITextOutlines text) => (this.layout, e, this.text) = (layout, layout.Case, text);

    /// <summary>How many holes for air there are in the walls, the floor and the lid.</summary>
    public int WallVents { get; private set; }
    public int FloorVents { get; private set; }

    // ---- The case

    public TriangleMesh Base()
    {
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, layout.Around(0), FloorHoles(), 0, e.Floor);
        foreach (var side in EnclosureLayout.Walls) AddWall(mesh, EnclosureLayout.SideOf(side), layout.Openings(side));
        for (int k = 0; k < 4; k++) AddCorner(mesh, k);
        AddRelief(mesh);
        AddPosts(mesh);
        foreach (var boss in layout.Bosses) AddBoss(mesh, layout.BossAt(boss));
        if (layout.Hinge is { } hinge) foreach (double u in layout.HingePlaces) hinge.AddToWall(mesh, layout.At(e.Hinge, layout.Top), u);
        if (layout.Latch is { } latch) foreach (var (side, places) in layout.LatchSides) foreach (double u in places) latch.AddToWall(mesh, layout.At(side, layout.Top), u);
        if (layout.Hooks is { } hooks) foreach (double u in hooks.Places) hooks.Shape.AddToWall(mesh, hooks.Place, u);
        if (e.Fixing == Fixing.Ears && layout.MountObstacle is null) AddEars(mesh);
        return mesh;
    }

    List<Outline> FloorHoles()
    {
        var holes = new List<Outline>();
        if (e.Fixing == Fixing.FloorKeyholes && layout.MountObstacle is null) holes.AddRange(layout.Keyholes.Select(k => KeyholeShape.Outlines(k.X, k.Y, e.Screw).Opening));
        if (!e.IsFloorVented) return holes;
        var taken = holes.Select(h => Polygons.Bounds(h).Inflate(1.2)).Concat(layout.PostPlaces.Select(p => new Rect2(p.X, p.Y, 0, 0).Inflate(layout.PostRadius + .6))).ToList();
        if (e.Hold == BoardHold.Clips) taken.AddRange(Clips().Concat(Stops()).Select(c => c.Inflate(.6)));
        double across = layout.InnerWidth / 2 - 2, along = layout.InnerDepth / 2 - 2;
        var vents = Vents(new(-across, -along, 2 * across, 2 * along), taken);
        FloorVents = vents.Count;
        holes.AddRange(vents);
        return holes;
    }

    /// <summary>Holes in rows, each set off by half a hole, as far as they have room.</summary>
    List<Outline> Vents(Rect2 area, IReadOnlyList<Rect2> taken, Func<double, double, bool>? isWithin = null)
    {
        var pattern = e.Vents;
        double size = pattern.Size, pitch = size + pattern.Gap, up = pitch * Math.Sqrt(3) / 2;
        // Hexagons stand on a corner, so they print without supports.
        double tall = pattern.Kind == PatternKind.HexHoles ? size / Math.Sqrt(3) * 2 : size;
        int rows = area.Height < tall ? 0 : (int)((area.Height - tall) / up + 1e-9) + 1, columns = area.Width < size ? 0 : (int)((area.Width - size) / pitch + 1e-9) + 1;
        var result = new List<Outline>();
        for (int r = 0; r < rows; r++)
        {
            int count = columns - r % 2;
            for (int c = 0; c < count; c++)
            {
                double x = area.X + area.Width / 2 + (c - (count - 1) / 2.0) * pitch, y = area.Y + area.Height / 2 + (r - (rows - 1) / 2.0) * up;
                if (isWithin?.Invoke(x, y) == false) continue;
                var box = new Rect2(x - size / 2, y - tall / 2, size, tall);
                if (taken.Any(t => t.IntersectsWith(box))) continue;
                result.Add(pattern.Kind == PatternKind.HexHoles ? Enumerable.Range(0, 6).Select(k => (k + .5) * Math.PI / 3).Select(a => (x + tall / 2 * Math.Cos(a), y + tall / 2 * Math.Sin(a))).ToList() : Outlines.Ellipse(new(x - size / 2, y - size / 2, size, size), 20));
            }
        }
        return result;
    }

    void AddWall(TriangleMesh mesh, HingeSide side, IReadOnlyList<Opening> openings)
    {
        double half = layout.Half(side), middle = layout.Loop.Middle(side);
        var holes = openings.Select(o => o.Outline).ToList();
        if (Patterns.IsHoles(e.Pattern.Kind) && (e.Pattern.Faces != PatternFaces.FrontAndBack || side is HingeSide.Front or HingeSide.Back))
        {
            double low = Math.Max(e.Floor + .6, e.Pattern.Bottom), high = Math.Min(layout.Top - EnclosureLayout.Step - 1, layout.Top - e.Pattern.Top), length = layout.Loop.Length;
            var taken = layout.Taken.SelectMany(t => new[] { -length, 0, length }.Select(by => t with { X = t.X + by - middle })).ToList();
            if (high > low) holes.AddRange(Vents(new(-half + 1, low, 2 * half - 2, high - low), taken));
            WallVents += holes.Count - openings.Count;
        }
        var place = layout.At(side, 0);
        // To the right as seen from outside, up, and out
        Solids.Prism(mesh, Outlines.Rectangle(new(-half, 0, 2 * half, layout.Top)), holes, (right, z, d) => place(d, z, -right), -e.Wall, 0);
    }

    void AddCorner(TriangleMesh mesh, int quarter)
    {
        const int pieces = 10;
        double r = layout.Radius, inner = Math.Max(.3, r - e.Wall), x = layout.Width / 2 - r, y = layout.Depth / 2 - r;
        IEnumerable<(double, double)> Arc(double radius) => Enumerable.Range(0, pieces + 1).Select(k => k * Math.PI / 2 / pieces).Select(a => (x + radius * Math.Cos(a), y + radius * Math.Sin(a)));
        var (wide, deep) = (layout.Width / 2, layout.Depth / 2);
        var outline = new Outline { (wide - e.Wall, y - Lap), (wide, y - Lap) };
        outline.AddRange(Arc(r));
        outline.AddRange(new[] { (x - Lap, deep), (x - Lap, deep - e.Wall) });
        // A wall that is thicker than the corner is round has a sharp one inside.
        outline.AddRange(r - e.Wall >= .3 ? Arc(inner).Reverse() : new[] { (wide - e.Wall, deep - e.Wall) });
        var (sx, sy) = (quarter is 0 or 3 ? 1 : -1, quarter < 2 ? 1 : -1);
        Solids.Upright(mesh, Outlines.Clean(outline.ConvertAll(q => (sx * q.X, sy * q.Y))), null, 0, layout.Top);
    }

    void AddRelief(TriangleMesh mesh)
    {
        if (!e.Pattern.IsRelief) return;
        double high = layout.Top - e.Pattern.Top;
        WallRelief.AddTo(mesh, e.Pattern, layout.Loop, Math.Max(.2, e.Pattern.Bottom), _ => high, layout.Taken.Concat(layout.Loop.Plain(e.Pattern.Faces)), (u, z, d) => { var (x, y) = layout.Loop.At(u, d); return new(x, y, z); });
    }

    static void AddRing(TriangleMesh mesh, double x, double y, double radius, double hole, double from, double to) => Solids.Upright(mesh, Shapes.Circle(x, y, radius), new[] { Shapes.Circle(x, y, hole) }, from, to);

    void AddPosts(TriangleMesh mesh)
    {
        double low = e.Floor - Into;
        foreach (var (x, y) in layout.PostPlaces)
        {
            if (e.Hold == BoardHold.Screws) AddRing(mesh, x, y, layout.PostRadius, layout.HoleFor(e.Bolt) / 2, low, layout.BoardBottom);
            else Solids.Upright(mesh, Shapes.Circle(x, y, layout.PostRadius), null, low, layout.BoardBottom);
            if (e.Hold != BoardHold.Pins) continue;
            double pin = e.HoleDiameter / 2 - .15, end = layout.BoardTop + 1.6;
            Solids.Stacked(mesh, new[] { (Shapes.Circle(x, y, pin), layout.BoardBottom - .5), (Shapes.Circle(x, y, pin), end - .5), (Shapes.Circle(x, y, pin - .4), end) }, (a, b, z) => new(a, b, z));
        }
        if (e.Hold != BoardHold.Clips) return;
        foreach (var stop in Stops()) Solids.Upright(mesh, Outlines.Rectangle(stop), null, low, layout.BoardTop);
        double lip = layout.BoardTop + .1;
        // Out from the edge of the board. The barb begins in a slope of 45°, and ends in one that leads the board in.
        var arm = new Outline { (.2, low), (1.8, low), (1.8, lip + 2.8), (.9, lip + 2.8), (-.6, lip + 1.1), (-.6, lip + .8), (.2, lip) };
        foreach (var clip in Clips())
        {
            bool isAcross = layout.IsClippedAcross;
            double near = isAcross ? layout.BoardY : layout.BoardX, far = near + (isAcross ? e.BoardDepth : e.BoardWidth);
            bool isFar = (isAcross ? clip.Y : clip.X) > (near + far) / 2;
            var section = Outlines.Clean(arm.ConvertAll(q => (isFar ? far + q.X : near - q.X, q.Y)));
            if (isAcross) Solids.LeftToRight(mesh, section, null, clip.X, clip.Right);
            else Solids.FrontToBack(mesh, section, null, clip.Y, clip.Bottom);
        }
    }

    /// <summary>The arms at the longer sides of the board, seen from above.</summary>
    IEnumerable<Rect2> Clips()
    {
        bool isAcross = layout.IsClippedAcross;
        double length = isAcross ? e.BoardWidth : e.BoardDepth, half = Math.Min(EnclosureLayout.ClipWidth, length * .4) / 2;
        foreach (bool isFar in new[] { false, true })
        {
            var side = isAcross ? isFar ? PortSide.Back : PortSide.Front : isFar ? PortSide.Right : PortSide.Left;
            var ports = e.Ports.Where(q => q.Side == side).ToList();
            // Beside the connectors of this side, as close to the middle as they allow
            double at = Enumerable.Range(0, 200).SelectMany(k => new[] { length / 2 + k * .5, length / 2 - k * .5 }).Where(u => u >= half && u <= length - half).FirstOrDefault(u => ports.All(q => Math.Abs(q.Along - u) > q.Width / 2 + half + .5), length / 2);
            double near = (isAcross ? e.BoardDepth : e.BoardWidth) * (isFar ? 1 : 0) + (isFar ? .2 : -1.8);
            yield return isAcross ? new(layout.BoardX + at - half, layout.BoardY + near, 2 * half, 1.6) : new(layout.BoardX + near, layout.BoardY + at - half, 1.6, 2 * half);
        }
    }

    /// <summary>What keeps a clipped board from moving along its longer sides.</summary>
    IEnumerable<Rect2> Stops()
    {
        bool isAcross = layout.IsClippedAcross;
        double length = isAcross ? e.BoardWidth : e.BoardDepth, width = isAcross ? e.BoardDepth : e.BoardWidth;
        foreach (bool isFar in new[] { false, true })
            foreach (double at in new[] { 1, width - 3.5 })
            {
                var side = isAcross ? isFar ? PortSide.Right : PortSide.Left : isFar ? PortSide.Back : PortSide.Front;
                if (e.Ports.Any(q => q.Side == side && Math.Abs(q.Along - at - 1.25) < q.Width / 2 + 1.5)) continue;
                double near = isFar ? length + .2 : -2.2;
                yield return isAcross ? new(layout.BoardX + near, layout.BoardY + at, 2, 2.5) : new(layout.BoardX + at, layout.BoardY + near, 2.5, 2);
            }
    }

    void AddBoss(TriangleMesh mesh, (double X, double Y) at)
    {
        double deep = Math.Max(.8, layout.Top - EnclosureLayout.BossDepth);
        Solids.Upright(mesh, Shapes.Circle(at.X, at.Y, layout.BossRadius), null, 0, deep + .1);
        AddRing(mesh, at.X, at.Y, layout.BossRadius, layout.HoleFor(e.LidBolt) / 2, deep, layout.Top);
    }

    void AddEars(TriangleMesh mesh)
    {
        double half = layout.EarHalf, hole = WallHook.HoleOf(e.Screw) / 2, sink = WallHook.SinkOf(e.Screw);
        foreach (int side in new[] { -1, 1 })
            foreach (double y in layout.EarPlaces)
            {
                // A tab with a round end, whose screw is clear of the wall
                double wall = layout.Width / 2, x = side * (wall + half + .5);
                var tab = Enumerable.Range(0, 25).Select(k => (k / 24.0 - .5) * Math.PI).Select(a => (x + side * half * Math.Cos(a), y + half * Math.Sin(a))).Append((side * (wall - .5), y + half)).Prepend((side * (wall - .5), y - half)).ToList();
                Solids.Bevelled(mesh, Outlines.Clean(tab), Array.Empty<Outline>(), new[] { (Shapes.Circle(x, y, hole), Shapes.Circle(x, y, hole + sink)) }, 0, layout.EarThickness, sink);
            }
    }

    // ---- The lid

    public TriangleMesh Lid()
    {
        var mesh = new TriangleMesh();
        double top = layout.Top, high = top + e.LidThickness, play = e.Wall + layout.StepPlay;
        var free = layout.Around(play + EnclosureLayout.StepWall + .6);
        var (finish, vents) = (e.Lid, new List<Outline>());
        var area = Polygons.Bounds(free);
        if (layout.HasLidOpenings)
        {
            finish = finish with { Text = "", OpeningLength = 0, HasHoles = false };
            vents.AddRange(layout.LidOpenings.Select(o => o.Outline));
        }
        if (layout.HasFan) vents.AddRange(FanHoles(layout.LidOpenings.Select(o => o.Area.Inflate(1)).ToList()));
        if (e.IsLidVented && finish is { Text.Length: 0, OpeningLength: 0, HasHoles: false })
        {
            var taken = layout.LidOpenings.Select(o => o.Area.Inflate(1)).ToList();
            if (layout.HasFan) taken.Add(new Rect2(0, 0, 0, 0).Inflate(e.Fan / 2 + 1));
            double round = Math.Max(0, layout.Radius - play) * .3;
            vents.AddRange(Vents(area.Inflate(-round), taken));
        }
        new LidPlate(finish, free, text, vents).AddTo(mesh, layout.Around(0), (x, y, z) => new(x, y, z), top, high);
        // The ring that goes into the case
        Solids.Upright(mesh, layout.Around(play), new[] { layout.Around(play + EnclosureLayout.StepWall) }, top - EnclosureLayout.Step, top + .4);
        foreach (var boss in layout.Bosses)
        {
            var (x, y) = layout.BossAt(boss);
            AddRing(mesh, x, y, layout.BossRadius, e.LidBolt / 2 + .2, top, high);
        }
        if (layout.Hinge is { } hinge) foreach (double u in layout.HingePlaces) hinge.AddToLid(mesh, layout.At(e.Hinge, top), u);
        if (layout.Latch is { } latch) foreach (var (side, places) in layout.LatchSides) foreach (double u in places) latch.AddToLid(mesh, layout.At(side, top), u);
        return mesh;
    }

    /// <summary>A grille and four screws for a fan in the middle of the lid.</summary>
    IEnumerable<Outline> FanHoles(IReadOnlyList<Rect2> taken)
    {
        double size = e.Fan, at = EnclosureLayout.FanPitch(size) / 2, hole = e.Vents.Size, open = size / 2 - 1.5, screw = EnclosureLayout.FanScrew(size) / 2;
        var screws = new[] { (at, at), (-at, at), (-at, -at), (at, -at) };
        var near = taken.Concat(screws.Select(s => new Rect2(s.Item1, s.Item2, 0, 0).Inflate(screw + .8))).ToList();
        return Vents(new(-open, -open, 2 * open, 2 * open), near, (x, y) => Math.Sqrt(x * x + y * y) + hole / 2 <= open)
            .Concat(screws.Where(s => taken.All(t => !t.IntersectsWith(new Rect2(s.Item1, s.Item2, 0, 0).Inflate(screw)))).Select(s => Shapes.Circle(s.Item1, s.Item2, screw)));
    }

    /// <summary>The board with its connectors, only to look at.</summary>
    public TriangleMesh Board()
    {
        var mesh = new TriangleMesh();
        var (x, y, top) = (layout.BoardX, layout.BoardY, layout.BoardTop);
        var holes = e.Hold == BoardHold.Clips ? Array.Empty<Outline>() : e.Holes.Where(h => h.X > e.HoleDiameter / 2 + .3 && h.Y > e.HoleDiameter / 2 + .3 && h.X < e.BoardWidth - e.HoleDiameter / 2 - .3 && h.Y < e.BoardDepth - e.HoleDiameter / 2 - .3)
            .Where((h, i) => !e.Holes.Take(i).Any(o => Math.Abs(o.X - h.X) + Math.Abs(o.Y - h.Y) < 2 * e.HoleDiameter)).Select(h => Shapes.Circle(x + h.X, y + h.Y, e.HoleDiameter / 2)).ToArray();
        Solids.Upright(mesh, Outlines.Rectangle(new(x, y, e.BoardWidth, e.BoardDepth)), holes, layout.BoardBottom, top);
        foreach (var q in e.Ports.Where(q => q.Side != PortSide.Lid && q.Overhang > 0))
        {
            double half = q.Width / 2 - .8, deep = Math.Min(Math.Min(e.BoardWidth, e.BoardDepth) * .4, 12), low = Math.Max(q.Up < 0 ? layout.BoardBottom - 3 : layout.BoardBottom + .2, top + q.Up - (q.IsRound ? half : q.Height / 2 - .6)), high = top + q.Up + (q.IsRound ? half : q.Height / 2 - .6);
            if (half < .5 || high - low < .5) continue;
            var box = q.Side switch
            {
                PortSide.Front => new Rect2(x + q.Along - half, y - q.Overhang, 2 * half, deep + q.Overhang), PortSide.Back => new Rect2(x + q.Along - half, y + e.BoardDepth - deep, 2 * half, deep + q.Overhang),
                PortSide.Left => new Rect2(x - q.Overhang, y + q.Along - half, deep + q.Overhang, 2 * half), _ => new Rect2(x + e.BoardWidth - deep, y + q.Along - half, deep + q.Overhang, 2 * half)
            };
            Solids.Upright(mesh, Outlines.Rectangle(box), null, low, high);
        }
        return mesh;
    }
}
