namespace PrintCraft3D.Geometry;

/// <summary>A straight cut through a part that is too large for the printer, seen from above.</summary>
/// <param name="IsUpright">It goes from the front to the back, with a piece at its left and one at its right. Otherwise one is in front and one behind.</param>
/// <param name="At">Its place from left to right, or from front to back.</param>
/// <param name="Low">The piece at the left or in front, by its number.</param>
public sealed record Seam(bool IsUpright, double At, double From, double To, int Low, int High);

/// <summary>Where a joint goes along a seam.</summary>
/// <param name="Along">Its middle.</param>
/// <param name="Height">Of the material there, from the ground.</param>
public readonly record struct SeamPlace(double Along, double Height);

/// <summary>
/// Joins the pieces of a part that was cut. Nothing stands out, so the pieces lie against each other as before the cut. All joints are open below and closed above:
/// one piece is lowered onto the rails of the other, or keys are pressed in from below. Kinds and their names are those of <see cref="SideJointKind"/>.
/// </summary>
public sealed class SeamJoint
{
    /// <summary>What a rail reaches into the next piece.</summary>
    public const double Reach = 4;
    /// <summary>Half of the gap between two pieces.</summary>
    public const double Slit = .05;
    const double Neck = 3.5, Head = 5.5, Bite = .4, Cover = 1, Wall = 1.6, Beside = .8, KeyHeight = 5;

    readonly SideLink link;
    public SeamJoint(SideLink link) => this.link = link;

    double Play => link.Play;
    double Pocket => link.MagnetDiameter / 2 + Play / 2;
    bool HasMagnets => link.Kind == SideJointKind.Magnets;
    /// <summary>How much a slot is wider than what goes in, across its slanted sides.</summary>
    double Wider => Play * Math.Sqrt(1 + (Head - Neck) / Reach * ((Head - Neck) / Reach));
    double HalfCut => HasMagnets ? Pocket + 1.4 : Head + Wider + Wall;
    double DeepCut => HasMagnets ? Slit + link.MagnetThickness + .1 : Reach + Play + .7 + Wall;

    /// <summary>Half of the material that a joint needs along the seam.</summary>
    public double HalfLength => HalfCut + Bite + Beside;
    /// <summary>The material that it needs at both sides of the seam.</summary>
    public double Depth => DeepCut + (HasMagnets ? 1.2 : Bite + Beside);
    /// <summary>The least height of the material.</summary>
    public double LeastHeight => link.Kind switch { SideJointKind.Magnets => 2 * (HalfCut + Bite) + .2, SideJointKind.RailClick => 7, _ => 2.6 };

    /// <summary>What a piece can stick out by.</summary>
    public double Out => link.HasRail ? Reach : 0;

    /// <summary>Gives both pieces at a seam their half of a joint.</summary>
    public (TriangleMesh Low, TriangleMesh High) Join(TriangleMesh low, TriangleMesh high, Seam seam, SeamPlace place)
    {
        double top = place.Height - Cover;
        if (HasMagnets) return (WithPocket(low, seam, place, -1), WithPocket(high, seam, place, 1));
        if (link.Kind == SideJointKind.Keys)
        {
            top = Math.Min(top, KeyHeight);
            return (WithSlot(low, seam, place.Along, top, -1, null), WithSlot(high, seam, place.Along, top, 1, null));
        }
        double? click = link.Kind == SideJointKind.RailClick ? top / 2 : null;
        var tongue = new TriangleMesh();
        tongue.Append(low);
        double end = top - .2;
        Upright(tongue, seam, place.Along, 1, new() { (-1.2, -Neck), (0, -Neck), (Reach, -Head), (Reach, Head), (0, Neck), (-1.2, Neck) }, 0, end);
        if (click is { } at)
        {
            List<V3> Bump(double height, double z) => Laid(seam, place.Along, 1, new() { (Reach - Bite, 1 - Neck), (Reach + height, 1 - Neck), (Reach + height, Neck - 1), (Reach - Bite, Neck - 1) }).ConvertAll(q => new V3(q.X, q.Y, z));
            Solids.Loft(tongue, new[] { Bump(-.05, at - 1.4), Bump(Play + Hold, at - .4), Bump(Play + Hold, at + .4), Bump(-.05, at + 1.4) });
        }
        return (tongue, WithSlot(high, seam, place.Along, top, 1, click));
    }

    /// <summary>How far a bump reaches into the way of the other piece. The slanted sides have just enough play to let it pass.</summary>
    double Hold => .15 + Play;

    /// <summary>The loose key of a joint, lying as it is printed, with its middle at the origin.</summary>
    public TriangleMesh Key(SeamPlace place)
    {
        var mesh = new TriangleMesh();
        double long_ = Reach - .1;
        Solids.Upright(mesh, new() { (-long_, -Head), (0, -Neck), (long_, -Head), (long_, Head), (0, Neck), (-long_, Head) }, null, 0, Math.Min(place.Height - Cover, KeyHeight) - .2);
        return mesh;
    }

    public string? Guide => link.Kind switch
    {
        SideJointKind.Keys => "Lay the pieces upside down beside each other, and press the keys into the slots, with a drop of glue if they shall stay together.",
        SideJointKind.Magnets => $"Glue a magnet of {link.MagnetDiameter:0.##} x {link.MagnetThickness:0.##} mm into every pocket. Those that face each other must attract.",
        SideJointKind.RailClick => "Lower the piece with the slots onto the rails of the other, until it clicks.",
        _ => "Lower the piece with the slots onto the rails of the other."
    };

    /// <summary>Takes a box out of a piece, and puts a plate with the slot in its place.</summary>
    TriangleMesh WithSlot(TriangleMesh mesh, Seam seam, double along, double top, int side, double? click)
    {
        double half = HalfCut, fill = half + Bite, slope = (Head - Neck) / Reach, end = Reach + Play;
        mesh = Without(mesh, seam, along, side, half, DeepCut, -1, top);
        List<(double, double)> Plate(double deep) => new()
        {
            (Slit, -fill), (DeepCut + Bite, -fill), (DeepCut + Bite, fill), (Slit, fill), (Slit, Neck + Wider + slope * Slit), (end, Head + Wider), (deep, Head + Wider), (deep, -Head - Wider), (end, -Head - Wider), (Slit, -Neck - Wider - slope * Slit)
        };
        if (click is not { } at) Upright(mesh, seam, along, side, Plate(end + .01), 0, top + Bite);
        else
        {
            const double dent = 1.6;
            Upright(mesh, seam, along, side, Plate(end + .01), 0, at - dent);
            Upright(mesh, seam, along, side, Plate(end + Hold + .15), at - dent - Bite, at + dent + Bite);
            Upright(mesh, seam, along, side, Plate(end + .01), at + dent, top + Bite);
        }
        return mesh;
    }

    TriangleMesh WithPocket(TriangleMesh mesh, Seam seam, SeamPlace place, int side)
    {
        double half = HalfCut, fill = half + Bite, z = place.Height / 2, r = Pocket;
        mesh = Without(mesh, seam, place.Along, side, half, DeepCut, z - half, z + half);
        // Seen from the side that keeps the axes right-handed.
        int turn = seam.IsUpright == side > 0 ? 1 : -1;
        var hole = Outlines.Ellipse(new(-r, z - r, 2 * r, 2 * r), 32);
        V3 At(double u, double up, double deep)
        {
            var q = Placed(seam, place.Along, side, (deep, turn * u));
            return new(q.X, q.Y, up);
        }
        Solids.Prism(mesh, new() { (-fill, z - fill), (fill, z - fill), (fill, z + fill), (-fill, z + fill) }, new[] { hole }, At, Slit, DeepCut + Bite);
        return mesh;
    }

    static TriangleMesh Without(TriangleMesh mesh, Seam seam, double along, int side, double half, double deep, double bottom, double top)
    {
        var (a, b) = (Placed(seam, along, side, (-1, -half)), Placed(seam, along, side, (deep, half)));
        return MeshCut.Without(mesh, new V3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), bottom), new V3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), top));
    }

    static void Upright(TriangleMesh mesh, Seam seam, double along, int side, Outline shape, double from, double to) => Solids.Upright(mesh, Laid(seam, along, side, shape), null, from, to);

    /// <param name="q">How deep in the piece, and how far along the seam.</param>
    /// <param name="side">1 for the piece at the right or behind, -1 for the other one.</param>
    static (double X, double Y) Placed(Seam seam, double along, int side, (double Deep, double Along) q) => seam.IsUpright ? (seam.At + side * q.Deep, along + q.Along) : (along + q.Along, seam.At + side * q.Deep);
    static Outline Laid(Seam seam, double along, int side, Outline shape)
    {
        var placed = shape.ConvertAll(q => Placed(seam, along, side, q));
        if (Polygons.SignedArea(placed) < 0) placed.Reverse();
        return placed;
    }
}
