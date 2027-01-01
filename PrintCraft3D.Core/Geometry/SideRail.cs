namespace PrintCraft3D.Geometry;

/// <summary>Which sides join a neighbor. A single side is for the first or the last one in a row.</summary>
public enum SideJoint { None, Both, RightOnly, LeftOnly }

public static class SideJoints
{
    public static bool HasRight(this SideJoint joint) => joint is SideJoint.Both or SideJoint.RightOnly;
    public static bool HasLeft(this SideJoint joint) => joint is SideJoint.Both or SideJoint.LeftOnly;
}

/// <summary>
/// Joins neighbors at their sides, with a rail and a groove, with grooves for a loose key, or with magnets. Everything stands on a pad that is as
/// deep as anything else that sticks out there. A groove can be closed at its lower end, so whoever has it carries the neighbor.
/// </summary>
public sealed class SideRail
{
    /// <summary>Half the width of everything that belongs to a joint.</summary>
    public const double Half = 9;
    const double Reach = 3, Neck = 3.5, Head = 5, Bite = .4, BedStop = 2;
    /// <summary>How far a bump reaches into the way of the neighbor, and where it is below the upper end.</summary>
    const double ClickHold = .3, ClickAt = 5;

    readonly SideLink link;
    readonly double pad, wall;
    double Play => link.Play;

    /// <param name="overhang">How far other things stick out from the sides, which must stay clear of the neighbor.</param>
    /// <param name="wall">Thickness of the thinnest wall, for joints within it.</param>
    public SideRail(SideLink link, double overhang, double wall) => (this.link, this.wall, pad) = (link, wall, link.HasFlatWall ? Math.Max(Math.Max(0, link.JointWall - wall), overhang) : Math.Max(link.Kind == SideJointKind.Magnets ? link.MagnetThickness + .8 : .8, overhang + .4));

    /// <summary>Distance between the sides of two neighbors.</summary>
    public double Distance => link.Kind switch { SideJointKind.Keys => 2 * (pad + Reach) + Play, SideJointKind.Magnets => 2 * pad + .2, _ => 2 * pad + Reach + Play };
    /// <summary>The upper end from which bumps and dents are measured. Neighbors of different heights must share it. Null for the end of each joint.</summary>
    public double? ClickFrom { get; init; }
    /// <summary>How far the pads stick out from the side.</summary>
    public double Pad => pad;
    /// <summary>How many magnets a side gets. The arguments are those of <see cref="AddTo"/> or <see cref="WithFlatSide"/>.</summary>
    /// <param name="wall">Where the pad begins within the wall.</param>
    public int MagnetCount(double from, double to, bool isOnBed, double wall) => Pockets(from + (isOnBed ? BedStop : IsFlat ? pad + Bite + .5 : Furthest - Math.Min(0, wall + Bite) + .5), to).Length;
    bool HasClick => link.Kind == SideJointKind.RailClick;
    double Pocket => link.MagnetDiameter / 2 + Play / 2;
    /// <summary>How far the pads stick out.</summary>
    double Furthest => link.Kind == SideJointKind.Magnets ? pad : pad + Reach;

    /// <summary>The least length of a joint.</summary>
    /// <param name="curve">How far the side curves away beside the middle of the joint.</param>
    public double LeastLength(bool isOnBed = false, double curve = 0) => (isOnBed ? BedStop : Furthest + curve + .5) + (link.Kind == SideJointKind.Magnets ? 2 * Pocket + (IsFlat ? 4 : 2) : Reach + 6 + (HasClick ? ClickAt + 3 : 0));

    /// <summary>True if the whole side becomes one flat wall, with <see cref="WithFlatSide"/>.</summary>
    public bool IsFlat => link.HasFlatWall;

    /// <summary>
    /// Gives a side one flat wall with pockets for magnets in it. The wall gets as thick as the joint needs, over its whole length, and is flush with
    /// anything that stands out there.
    /// </summary>
    /// <param name="textStart">First vertex of the lettering, which stays last.</param>
    /// <param name="to">Upper end of the pockets.</param>
    /// <param name="top">Upper end of the wall.</param>
    /// <param name="along">The flat stretch of the side, with the middle of the joint at 0.</param>
    /// <param name="bite">A place within the wall, as a distance out from the side. It is negative.</param>
    public TriangleMesh WithFlatSide(TriangleMesh mesh, ref int textStart, double from, double to, double top, bool isOnBed, (double Low, double High) along, Func<double, double, double, V3> place, double bite)
    {
        var (body, text) = Split(mesh, textStart);
        if (pad > .01)
        {
            double end = Math.Min(pad, (along.High - along.Low) / 4);
            List<V3> Ring(double share, double z) => new[] { (along.Low, bite), (along.High, bite), (along.High, 0), (along.High - end, pad * share), (along.Low + end, pad * share), (along.Low, 0) }.Select(q => place(q.Item1, q.Item2, z)).ToList();
            var slab = new TriangleMesh();
            Solids.Loft(slab, isOnBed ? new[] { Ring(1, from), Ring(1, top) } : new[] { Ring(0, from), Ring(1, from + pad), Ring(1, top) });
            body.Append(slab);
        }
        double r = Pocket, back = pad - link.MagnetThickness - .1, cut = r + 1, fill = cut + Bite, stop = from + (isOnBed ? BedStop : pad + Bite + .5);
        foreach (double z in Pockets(stop, to))
        {
            var (a, b) = (place(-cut, back, z - cut), place(cut, pad + 5, z + cut));
            body = MeshCut.Without(body, new V3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z)), new V3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z)));
            var plate = new List<(double, double)> { (-fill, z - fill), (fill, z - fill), (fill, z + fill), (-fill, z + fill) };
            var patch = new TriangleMesh();
            V3 At(double u, double up, double d) => place(u, -d, up);
            Solids.Prism(patch, plate, new[] { Outlines.Ellipse(new(-r, z - r, 2 * r, 2 * r), 32) }, At, -pad, -back + Bite);
            // What is behind the magnet may have a pattern of holes.
            Solids.Prism(patch, plate, null, At, -back, wall - .05);
            body.Append(patch);
        }
        textStart = body.Vertices.Count;
        body.Append(text);
        return body;
    }

    static (TriangleMesh Body, TriangleMesh Text) Split(TriangleMesh mesh, int at)
    {
        var (body, text) = (new TriangleMesh(), new TriangleMesh());
        body.Vertices.AddRange(mesh.Vertices.Take(at));
        body.Faces.AddRange(mesh.Faces.Where(f => f.A < at));
        body.SolidStarts.AddRange(mesh.SolidStarts.Where(s => s < at));
        text.Vertices.AddRange(mesh.Vertices.Skip(at));
        text.Faces.AddRange(mesh.Faces.Where(f => f.A >= at).Select(f => (f.A - at, f.B - at, f.C - at)));
        text.SolidStarts.AddRange(mesh.SolidStarts.Where(s => s > at).Select(s => s - at));
        return (body, text);
    }

    /// <summary>The middles of the pockets: two where there is room.</summary>
    double[] Pockets(double stop, double to) => to - stop >= 4 * Pocket + 8 ? new[] { stop + Pocket + .5, to - Pocket - 1.5 } : new[] { (stop + to) / 2 };

    /// <param name="isRight">False for the left side. A rail is on the right side, and its groove on the left.</param>
    /// <param name="isClosed">False for a groove that is open below, so that whole stacks slide in.</param>
    /// <param name="isOnBed">True if the lower end lies on the print bed. Otherwise it begins with a slope that prints without support.</param>
    /// <param name="place">Gets a place across the joint, out from the side, and up along the joint, which are right-handed axes.</param>
    /// <param name="wall">Where the pad begins within the wall, as a distance out from the side, at a place across the joint.</param>
    /// <returns>Where a key for the groove begins.</returns>
    public double AddTo(TriangleMesh mesh, bool isRight, double from, double to, bool isOnBed, Func<double, double, double, V3> place, Func<double, double> wall, bool isClosed = true)
    {
        // Where the side curves away, slopes begin at the furthest place that still lies in the wall.
        double begin = Math.Min(0, Enumerable.Range(0, 13).Min(k => wall(Half * (k / 6.0 - 1))) + Bite), stop = from + (isOnBed ? BedStop : Furthest - begin + .5);
        List<(double U, double D)> Block(double depth) => Enumerable.Range(0, 13).Select(k => Half * (k / 6.0 - 1)).Select(u => (u, wall(u))).Append((Half, depth)).Append((-Half, depth)).ToList();
        // What reaches further out than the start grows by 45°. A rail is narrow there at first, like its neck, and a groove wide, like its opening, to fit into each other.
        void Add(List<(double U, double D)> plan, double low, double high, double start, bool isSloped, double narrow = 0, double wide = 0)
        {
            double furthest = plan.Max(q => q.D);
            double Across(double u, double share) => narrow > 0 ? Math.Clamp(u, -narrow - (Half - narrow) * share, narrow + (Half - narrow) * share) : wide > 0 ? Math.Sign(u) * Math.Max(Math.Abs(u), wide + (Math.Abs(u) - wide) * share) : u;
            List<V3> Ring(double share, double z) => plan.ConvertAll(q => place(Across(q.U, share), q.D > start ? start + (q.D - start) * share : q.D, z));
            var rings = new List<List<V3>>();
            if (isSloped) rings.Add(Ring(0, low));
            rings.Add(Ring(1, isSloped ? low + furthest - start : low));
            rings.Add(Ring(1, high));
            Solids.Loft(mesh, rings);
        }

        if (link.Kind == SideJointKind.Magnets)
        {
            // The pockets lie between a back and a lower part, which carries what is around them.
            double back = pad - link.MagnetThickness - .1, low = stop - Bite, r = Pocket;
            var places = Pockets(stop, to);
            Add(Block(pad), from, stop, begin, !isOnBed);
            Add(Block(back), low, to, begin, false);
            Solids.Prism(mesh, new() { (-Half, low), (Half, low), (Half, to), (-Half, to) }, places.Select(z => Outlines.Ellipse(new(-r, z - r, 2 * r, 2 * r), 32)), (u, z, d) => place(u, -d, z), -pad, -back + Bite);
            return stop;
        }
        double click = (ClickFrom ?? to) - ClickAt;
        if (HasClick && !isRight)
        {
            // The dent is as wide as the inside of the groove.
            const double dent = ClickHold + .2, half = 1.6;
            Add(Block(pad), from, click - half, begin, !isOnBed);
            Add(Block(pad - dent), click - half - 2 * Bite, to, begin, false);
            Add(Block(pad), click + half, to, begin, false);
            foreach (int side in new[] { -1, 1 })
            {
                var beside = new List<(double U, double D)> { (side * (Head + .5), pad - dent - Bite), (side * Half, pad - dent - Bite), (side * Half, pad), (side * (Head + .5), pad) };
                if (side < 0) beside.Reverse();
                Add(beside, click - half - Bite, click + half + Bite, pad, false);
            }
        }
        else Add(Block(pad), from, to, begin, !isOnBed);
        if (isRight && link.HasRail)
        {
            if (HasClick)
            {
                List<V3> Bump(double height, double z) => new[] { (-Head + 1, pad + Reach - Bite), (Head - 1, pad + Reach - Bite), (Head - 1, pad + Reach + height), (-Head + 1, pad + Reach + height) }.Select(q => place(q.Item1, q.Item2, z)).ToList();
                Solids.Loft(mesh, new[] { Bump(-.05, click - 2), Bump(Play + ClickHold, click - .4), Bump(Play + ClickHold, click + .4), Bump(-.05, click + 2) });
            }
            Add(new() { (-Neck, pad - Bite), (Neck, pad - Bite), (Neck, pad), (Head, pad + Reach), (-Head, pad + Reach), (-Neck, pad) }, stop + Play, to, pad, true, Neck);
            return stop;
        }
        if (isClosed) Add(Block(pad + Reach), from, stop, begin, !isOnBed);
        // The rail reaches in from the other side, so its neck is at the opening.
        double SlotAt(double d) => Head + Play - (d - pad) * (Head - Neck) / Reach;
        foreach (int side in new[] { -1, 1 })
        {
            var guide = new List<(double U, double D)> { (side * SlotAt(pad), pad - Bite), (side * Half, pad - Bite), (side * Half, pad + Reach), (side * SlotAt(pad + Reach), pad + Reach) };
            if (side < 0) guide.Reverse();
            Add(guide, isClosed ? stop - Play : from + pad - begin, to, pad, !isClosed, wide: isClosed ? 0 : SlotAt(pad));
        }
        return stop;
    }

    /// <summary>The loose key between two grooves, at the right side of one that has the groove.</summary>
    /// <param name="start">Where the groove ends below.</param>
    public TriangleMesh Key(double start, double to, Func<double, double, double, V3> place)
    {
        var mesh = new TriangleMesh();
        double deep = pad + .15, face = pad + Reach;
        Solids.Prism(mesh, new() { (-Head, deep), (Head, deep), (Neck, face), (Neck, face + Play), (Head, 2 * face + Play - deep), (-Head, 2 * face + Play - deep), (-Neck, face + Play), (-Neck, face) }, null, place, start + .2, to);
        return mesh;
    }

    /// <summary>The key as it is printed, standing.</summary>
    public TriangleMesh PrintedKey(double start, double to) => Key(start, to, (u, d, s) => new(u + Head, d - pad - .15, s - start - .2));
    public bool HasKeys => link.Kind == SideJointKind.Keys;
}
