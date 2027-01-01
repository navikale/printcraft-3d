using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds joints into the walls of bins. A piece of the wall is taken out, and a thicker block with the slot or hole takes its place.</summary>
public static class BinJoints
{
    /// <summary>A slot is wider at its end than at its mouth.</summary>
    const double Mouth = 2.2, End = 3.6, Deep = 2.4, Back = 1.2, Overlap = .3;
    /// <summary>How far a bump reaches into the way of the other bin, how deep its dent is, and where both are below the rim.</summary>
    const double ClickHold = .3, Dent = .5, ClickAt = 6, DentHalf = 1.6;

    /// <summary>Half the length of a block along the wall.</summary>
    public static double Half(WallClips j) => j.Kind switch { BinJointKind.Magnets => Math.Max(5, j.MagnetDiameter / 2 + 2.2), BinJointKind.Screws => j.Screw / 2 + 4, _ => 7 };

    /// <summary>How far a block reaches from the outside of the wall into the bin. 0 if the wall stays as it is.</summary>
    /// <param name="inside">Thickness of the wall with its lip.</param>
    public static double Depth(WallClips j, double inside, bool isFirst) => j.Kind switch
    {
        BinJointKind.Clips => 0,
        BinJointKind.Rails or BinJointKind.RailClick when isFirst => 0,
        BinJointKind.Keys or BinJointKind.Rails or BinJointKind.RailClick => Math.Max(Deep + j.Play + Back + (j.Kind == BinJointKind.RailClick ? Dent : 0), inside + 2 * Overlap),
        BinJointKind.Magnets when j.IsFlat => j.JointWall,
        BinJointKind.Magnets => Math.Max(j.MagnetThickness + 1, inside + 2 * Overlap),
        _ => Math.Max(2.4, inside + 2 * Overlap)
    };

    /// <summary>The lowest place of a joint, which is on the print bed or above a base ring.</summary>
    static double Low(Bin b, OrganizerProject p) => p.BaseRing is { } ring ? ring.Height + BinRing.DepthIn(b.WallThickness(p)) + .1 : 0;

    static double KeyBottom(WallClips j, ClipPlace place, OrganizerProject p) => Math.Max(place.Rim - j.SlotDepth, Math.Max(Low(place.First, p), Low(place.Second, p)) + 1.2);

    /// <summary>All joints of a bin that are built into its walls.</summary>
    public static List<BinJoint> Of(Bin b, OrganizerProject p)
    {
        if (p.Clips is not { Kind: not BinJointKind.Clips }) return new();
        var joints = ClipPlaces.Find(p, b).ConvertAll(c => new BinJoint(c.SideOf(b), c.Rim, c.Apart));
        joints.AddRange(ClipPlaces.WithoutNeighbor(p, b, joints));
        return joints;
    }

    /// <summary>How many magnets all bins need.</summary>
    public static int Magnets(OrganizerProject p) => p.Clips is { Kind: BinJointKind.Magnets } j ? p.Bins.Sum(b => Of(b, p).Sum(q => PocketHeights(j, q.Rim, Low(b, p)).Length)) : 0;

    static double PocketRadius(WallClips j) => (j.MagnetDiameter + j.Play) / 2;
    static double[] PocketHeights(WallClips j, double rim, double low)
    {
        double r = PocketRadius(j), high = rim - r - 2.5, lower = low + r + 2;
        return high - lower > 4 * r + 6 ? new[] { lower, high } : new[] { Math.Max(high, (lower + high) / 2) };
    }

    /// <summary>The areas of the blocks in a bin, seen from above.</summary>
    public static IEnumerable<Rect2> Blocks(Bin b, OrganizerProject p)
    {
        if (p.Clips is not { Kind: not BinJointKind.Clips } j) yield break;
        foreach (var joint in Of(b, p))
            if (joint.Side is { Depth: > 0 } side) yield return j.HasFlatWall ? Polygons.Bounds(side.Placed(Strip(b, p, side))) : side.Area(-Half(j), Half(j), -side.Depth, 0);
    }

    /// <summary>What makes a whole wall as thick as its joint. It goes on into rounded corners, and ends at the shelf of a label.</summary>
    static List<(double U, double D)> Strip(Bin b, OrganizerProject p, JointSide side)
    {
        double wall = b.WallThickness(p), radius = b.IsComposite ? 0 : BinOutlines.CornerRadius(b, p), start = -wall / 2;
        double low = side.From - side.Along, high = side.To - side.Along, more = 1;
        if (LabelShelves.Find(b, p) is { } shelf)
        {
            var area = Polygons.Bounds(shelf.Outline(shelf.Plate.X - 3, shelf.Plate.Right + 3, -3, shelf.Depth));
            var own = side.Area(low, high, -side.Depth, 0);
            if (area.X < own.Right && own.X < area.Right && area.Y < own.Bottom && own.Y < area.Bottom)
            {
                var (from, to) = side.IsAcross ? (area.Y - side.Along, area.Bottom - side.Along) : (area.X - side.Along, area.Right - side.Along);
                if (to <= 0) low = Math.Max(low, to); else high = Math.Min(high, from);
            }
        }
        var depths = Enumerable.Range(0, 7).Select(k => start + (-side.Depth - start) * k / 6).ToList();
        // How far the corner goes on at a depth, up to the middle of the wall that begins there.
        double Beyond(double depth) => radius <= 0 ? 0 : Math.Max(0, Math.Sqrt(Math.Max(0, radius * radius - Math.Pow(Math.Max(0, radius + depth), 2))) - Math.Min(more, wall / 2));
        double before = low > side.From - side.Along + .01 ? 0 : 1, after = high < side.To - side.Along - .01 ? 0 : 1;
        return depths.Select(d => (high + after * Beyond(d), d)).Concat(Enumerable.Reverse(depths).Select(d => (low - before * Beyond(d), d))).ToList();
    }

    /// <summary>How far blocks reach further into a bin than its walls and lips.</summary>
    public static double Thicker(Bin b, OrganizerProject p) => Of(b, p).Select(q => q.Side.Depth - q.Side.Inside).Append(0).Max();

    /// <summary>The mesh of a bin with its joints.</summary>
    public static TriangleMesh Apply(TriangleMesh mesh, Bin b, OrganizerProject p)
    {
        if (p.Clips is not { Kind: not BinJointKind.Clips } j) return mesh;
        double low = Low(b, p), half = Half(j);
        var joints = Of(b, p);
        if (j.HasFlatWall)
            foreach (var strip in joints.Select(q => (q.Side, Strip: Strip(b, p, q.Side))).GroupBy(q => (q.Side.IsAcross, q.Side.Outside, Math.Round(q.Strip.Max(s => s.U) + q.Side.Along, 2))).Select(g => g.First()))
                if (strip.Side.Depth > b.WallThickness(p) + .05) mesh.AddPrism(strip.Side.Placed(strip.Strip), low > 0 ? low - Overlap : 0, b.Height);
        foreach (var place in joints)
        {
            var side = place.Side;
            if (side.Depth <= 0)
            {
                Rail(mesh, j, place, side, low);
                continue;
            }
            // Nothing else of the bin is between the wall and its neighbor.
            mesh = MeshCut.Without(mesh, side.Area(-half + Overlap, half - Overlap, -side.Depth + Overlap, Math.Max(place.Apart - .01, .01)), low);
            double from = low > 0 ? low - Overlap : 0, deep = -side.Depth;
            if (j.Kind == BinJointKind.Keys || j.HasRail)
            {
                double bottom = j.Kind == BinJointKind.Keys ? KeyBottom(j, ClipPlaces.Find(p, b).First(c => c.SideOf(b) == side), p) : 0;
                Outline Slot(double more) => new() { (-half, deep), (half, deep), (half, 0), (Mouth + j.Play, 0), (End + j.Play, -Deep - j.Play), (End + j.Play, -Deep - j.Play - more), (-End - j.Play, -Deep - j.Play - more), (-End - j.Play, -Deep - j.Play), (-Mouth - j.Play, 0), (-half, 0) };
                var slot = Outlines.Clean(Slot(0));
                double click = place.Rim - ClickAt;
                if (j.Kind == BinJointKind.RailClick && click - DentHalf > from + 1)
                {
                    // Pieces beside the dent end where it begins.
                    mesh.AddPrism(side.Placed(slot), from, click - DentHalf);
                    mesh.AddPrism(side.Placed(Slot(Dent)), click - DentHalf - Overlap, click + DentHalf + Overlap);
                    mesh.AddPrism(side.Placed(slot), click + DentHalf, b.Height);
                    continue;
                }
                if (bottom > 0) mesh.AddPrism(side.Placed(Block(deep, 0)), from, bottom);
                mesh.AddPrism(side.Placed(slot), bottom > 0 ? bottom - Overlap : from, b.Height);
                continue;
            }
            bool isMagnet = j.Kind == BinJointKind.Magnets;
            double r = isMagnet ? PocketRadius(j) : j.Screw / 2 + .2, behind = isMagnet ? -j.MagnetThickness - .1 : deep;
            var heights = isMagnet ? PocketHeights(j, place.Rim, low) : new[] { low + (place.Rim - low) * .6 };
            if (isMagnet) mesh.AddPrism(side.Placed(Block(deep, behind)), from, b.Height);
            side.Plate(mesh, new(-half, from, 2 * half, b.Height - from), heights.Select(z => Outlines.Ellipse(new(-r, z - r, 2 * r, 2 * r), 32)), isMagnet ? behind - Overlap : deep, 0);
        }
        return mesh;

        Outline Block(double back, double front) => new() { (-half, back), (half, back), (half, front), (-half, front) };
    }

    /// <summary>A rail that begins on the print bed, or with a slope that prints without support.</summary>
    static void Rail(TriangleMesh mesh, WallClips j, BinJoint place, JointSide side, double low)
    {
        double tip = place.Apart + Deep, start = low > 0 ? low + .2 : 0;
        // As far as it stands out at a height, it has the outline of the whole rail, so that it fits the slot there too.
        List<V3> Ring(double reach, double z)
        {
            double neck = Math.Min(place.Apart, reach), head = Mouth + (End - Mouth) * Math.Max(0, reach - place.Apart) / Deep;
            return side.Placed(new List<(double, double)> { (-Mouth, -.4), (Mouth, -.4), (Mouth, neck), (head, reach), (-head, reach), (-Mouth, neck) }).ConvertAll(q => new V3(q.X, q.Y, z));
        }
        var rings = new List<List<V3>> { Ring(tip, start + (low > 0 ? tip : 0)), Ring(tip, place.Rim - .2) };
        if (low > 0 && place.Apart > .05) rings.Insert(0, Ring(place.Apart, start + place.Apart));
        if (low > 0) rings.Insert(0, Ring(0, start));
        Solids.Loft(mesh, rings);
        double click = place.Rim - ClickAt;
        if (j.Kind != BinJointKind.RailClick || click - DentHalf <= (low > 0 ? low - Overlap : 0) + 1) return;
        List<V3> Bump(double height, double z) => side.Placed(new[] { (-End + .6, tip - .4), (End - .6, tip - .4), (End - .6, tip + height), (-End + .6, tip + height) }).ConvertAll(q => new V3(q.X, q.Y, z));
        Solids.Loft(mesh, new[] { Bump(-.05, click - 1.8), Bump(j.Play + ClickHold, click - .4), Bump(j.Play + ClickHold, click + .4), Bump(-.05, click + 1.8) });
    }

    /// <summary>A key as it is printed, standing on its lower end, with its lower left corner at the origin.</summary>
    public static TriangleMesh Key(WallClips j, ClipPlace place, OrganizerProject p)
    {
        var mesh = new TriangleMesh();
        mesh.AddPrism(KeyOutline(place).ConvertAll(q => (q.D + Deep, q.U + End)), 0, place.Rim - KeyBottom(j, place, p) - .3);
        return Solid(mesh);
    }

    /// <summary>A key in its place.</summary>
    public static TriangleMesh PlacedKey(WallClips j, ClipPlace place, OrganizerProject p)
    {
        var mesh = new TriangleMesh();
        mesh.AddPrism(place.A.Placed(KeyOutline(place)), KeyBottom(j, place, p) + .1, place.Rim - .2);
        return Solid(mesh);
    }

    static List<(double U, double D)> KeyOutline(ClipPlace place) => new() { (-End, -Deep), (End, -Deep), (Mouth, 0), (Mouth, place.Apart), (End, place.Apart + Deep), (-End, place.Apart + Deep), (-Mouth, place.Apart), (-Mouth, 0) };

    /// <summary>The first solid of a mesh needs no mark.</summary>
    static TriangleMesh Solid(TriangleMesh mesh)
    {
        mesh.SolidStarts.Clear();
        return mesh;
    }

    /// <summary>Length of the screws to buy, which reach through both walls and a nut.</summary>
    public static double ScrewLength(WallClips j, ClipPlace place) => Math.Ceiling((place.A.Depth + place.B.Depth + place.Apart + j.Screw) / 2) * 2;
}

/// <summary>A joint as one bin has it.</summary>
/// <param name="Rim">Height of the lower rim.</param>
/// <param name="Apart">Free distance in front of the wall.</param>
public sealed record BinJoint(JointSide Side, double Rim, double Apart);

/// <summary>The wall of one bin at a joint.</summary>
/// <param name="IsAcross">True if the wall faces to the left or right.</param>
/// <param name="Outside">Place of the outside of the wall.</param>
/// <param name="Outwards">1 if the wall faces to the right or the back, -1 for the left or the front.</param>
/// <param name="Along">Place of the joint along the wall.</param>
/// <param name="Inside">Thickness of the wall with its lip.</param>
/// <param name="Depth">How far the block of the joint reaches into the bin. 0 for none.</param>
public sealed record JointSide(bool IsAcross, double Outside, int Outwards, double Along, double Inside, double Depth)
{
    /// <summary>Where the straight part of the whole wall begins and ends.</summary>
    public double From { get; init; }
    public double To { get; init; }

    /// <summary>Places given along the wall, and out from it.</summary>
    public Outline Placed(IEnumerable<(double U, double D)> outline)
    {
        var result = outline.Select(q => IsAcross ? (Outside + Outwards * q.D, Along + q.U) : (Along + q.U, Outside + Outwards * q.D)).ToList();
        if (Polygons.SignedArea(result) < 0) result.Reverse();
        return result;
    }

    public Rect2 Area(double from, double to, double inside, double outside) => Polygons.Bounds(Placed(new[] { (from, inside), (to, inside), (to, outside), (from, outside) }));

    /// <summary>Adds an upright plate with holes, given along the wall and up.</summary>
    public void Plate(TriangleMesh mesh, Rect2 plate, IEnumerable<Outline> holes, double inside, double outside)
    {
        var (a, b) = (Outside + Outwards * inside, Outside + Outwards * outside);
        Outline Moved(Outline o) => o.ConvertAll(q => (q.X + Along, q.Y));
        if (IsAcross) Solids.LeftToRight(mesh, Moved(Outlines.Rectangle(plate)), holes.Select(Moved), Math.Min(a, b), Math.Max(a, b));
        else Solids.FrontToBack(mesh, Moved(Outlines.Rectangle(plate)), holes.Select(Moved), Math.Min(a, b), Math.Max(a, b));
    }
}
