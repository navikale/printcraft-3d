using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>A place where two neighboring bins are joined.</summary>
/// <param name="Center">The middle between the inner sides of both walls.</param>
/// <param name="IsAcross">True if the clip reaches from left to right, over walls that run from the front to the back.</param>
/// <param name="Width">Distance between its legs.</param>
/// <param name="Rim">Height of the lower rim.</param>
/// <param name="Apart">Distance between the outsides of both walls.</param>
public sealed record ClipPlace(Bin First, Bin Second, (double X, double Y) Center, bool IsAcross, double Width, double Rim, double Apart, JointSide A, JointSide B)
{
    public JointSide SideOf(Bin bin) => bin == First ? A : B;
}

/// <summary>Finds the places for joints between bins, and builds clips.</summary>
public static class ClipPlaces
{
    const double Play = .15, Free = .4, FarApart = 120;

    sealed record Wall(Bin Bin, bool IsAcross, double At, int Outwards, double From, double To, double Inside);

    /// <summary>One joint for each pair of neighbors, or two if they share a long wall. Clips cannot join bins of different heights.</summary>
    /// <param name="only">Finds only the joints of this bin.</param>
    public static List<ClipPlace> Find(OrganizerProject p, Bin? only = null)
    {
        var result = new List<ClipPlace>();
        if (p.Clips is not { } clips) return result;
        if (only is not null && !p.Bins.Contains(only)) return result;
        bool isClip = clips.Kind == BinJointKind.Clips;
        double length = isClip ? clips.Length : 2 * BinJoints.Half(clips);
        var walls = p.Bins.Select(b => new Lazy<List<Wall>>(() => Walls(b, p))).ToList();
        var obstacles = p.Bins.Select(b => new Lazy<List<(Rect2 Area, double Top)>>(() => Obstacles(b, p))).ToList();
        double near = p.LayoutGap + 1.5;
        for (int i = 0; i < walls.Count; i++)
            for (int j = i + 1; j < walls.Count; j++)
            {
                var (first, second) = (p.Bins[i], p.Bins[j]);
                if (only is not null && first != only && second != only) continue;
                if (first.X > second.X + second.Width + near || second.X > first.X + first.Width + near || first.Y > second.Y + second.Depth + near || second.Y > first.Y + first.Depth + near) continue;
                double rim = Math.Min(first.Height, second.Height);
                // A lid lies where the clip would be.
                if (isClip && (first.Lid is not null || second.Lid is not null)) continue;
                if (isClip ? Math.Abs(first.Height - second.Height) > .1 || rim < p.Floor + clips.Reach + 2 : rim < p.Floor + Math.Max(10, clips.Kind == BinJointKind.Magnets ? clips.MagnetDiameter + 6 : 0)) continue;
                foreach (var a in walls[i].Value)
                    foreach (var b in walls[j].Value.Where(b => b.IsAcross == a.IsAcross && b.Outwards == -a.Outwards))
                    {
                        double apart = (b.At - a.At) * a.Outwards, beside = Math.Max(a.Inside, b.Inside) + (isClip ? clips.Thickness + Free : 1), from = Math.Max(a.From, b.From) + beside, to = Math.Min(a.To, b.To) - beside;
                        if (apart < -.01 || apart > p.LayoutGap + 1 || to - from < length) continue;
                        double inner = a.At - a.Outwards * a.Inside, outer = b.At + a.Outwards * b.Inside, middle = (inner + outer) / 2, width = Math.Abs(outer - inner) + 2 * Play;
                        // Rails are at the right side or the back of a bin, so that all bins of a grid can be lowered in one after the other, from the right to the left and from the back to the front.
                        double deepA = BinJoints.Depth(clips, a.Inside, isFirst: a.Outwards > 0), deepB = BinJoints.Depth(clips, b.Inside, isFirst: b.Outwards > 0);
                        var stretches = to - from > FarApart ? new[] { (from, (from + to) / 2), ((from + to) / 2, to) } : new[] { (from, to) };
                        foreach (var (low, high) in stretches)
                            if (Place(low, high, at => new[] { (i, inner, -a.Outwards, deepA - a.Inside), (j, outer, a.Outwards, deepB - b.Inside) }.All(leg =>
                            {
                                var (bin, side, inwards, more) = leg;
                                if (!isClip && more <= 0) return true;
                                double deep = side + inwards * ((isClip ? clips.Thickness : more) + Free), left = Math.Min(side, deep), wide = Math.Abs(deep - side);
                                var area = a.IsAcross ? new Rect2(left, at - length / 2 - Free, wide, length + 2 * Free) : new Rect2(at - length / 2 - Free, left, length + 2 * Free, wide);
                                return obstacles[bin].Value.All(o => isClip && o.Top < p.Bins[bin].Height - clips.Reach - Free || o.Area.X >= area.Right || o.Area.Right <= area.X || o.Area.Y >= area.Bottom || o.Area.Bottom <= area.Y);
                            }), length) is { } place)
                                result.Add(new(p.Bins[i], p.Bins[j], a.IsAcross ? (middle, place) : (place, middle), a.IsAcross, width, rim, apart, new(a.IsAcross, a.At, a.Outwards, place, a.Inside, deepA) { From = a.From, To = a.To }, new(a.IsAcross, b.At, b.Outwards, place, b.Inside, deepB) { From = b.From, To = b.To }));
                    }
            }
        return result;
    }

    /// <summary>Places for magnets in the walls of a bin that have none for a neighbor.</summary>
    /// <param name="taken">The joints with its neighbors.</param>
    public static List<BinJoint> WithoutNeighbor(OrganizerProject p, Bin b, IReadOnlyList<BinJoint> taken)
    {
        var result = new List<BinJoint>();
        if (p.Clips is not { Kind: BinJointKind.Magnets, HasMagnetsAllAround: true } j || b.Height < p.Floor + Math.Max(10, j.MagnetDiameter + 6)) return result;
        double half = BinJoints.Half(j), lip = b.HasLip && b.Lip == LipContour.Outside ? b.EffectiveLipWidth(p) : 0;
        var obstacles = Obstacles(b, p);
        foreach (var w in Walls(b, p))
        {
            double from = w.From + w.Inside + 1, to = w.To - w.Inside - 1, depth = BinJoints.Depth(j, w.Inside, false);
            if (to - from < 2 * half) continue;
            foreach (var (low, high) in to - from > FarApart ? new[] { (from, (from + to) / 2), ((from + to) / 2, to) } : new[] { (from, to) })
            {
                if (taken.Any(t => t.Side.IsAcross == w.IsAcross && t.Side.Outwards == w.Outwards && Math.Abs(t.Side.Outside - w.At) < .01 && t.Side.Along > low && t.Side.Along < high)) continue;
                JointSide At(double along) => new(w.IsAcross, w.At, w.Outwards, along, w.Inside, depth) { From = w.From, To = w.To };
                if (Place(low, high, along => At(along).Area(-half - Free, half + Free, -depth - Free, -w.Inside) is var area && obstacles.All(o => o.Area.X >= area.Right || o.Area.Right <= area.X || o.Area.Y >= area.Bottom || o.Area.Bottom <= area.Y), 2 * half) is { } place)
                    result.Add(new(At(place), b.Height, lip + .5));
            }
        }
        return result;
    }

    /// <summary>The free place closest to the middle.</summary>
    static double? Place(double from, double to, Func<double, bool> isFree, double length)
    {
        double middle = (from + to) / 2, most = (to - from - length) / 2;
        for (double aside = 0; aside <= most + 1e-6; aside += 1)
            foreach (int side in new[] { 1, -1 })
                if (isFree(middle + side * aside)) return middle + side * aside;
        return null;
    }

    /// <summary>The straight walls that run along the sides of the drawer.</summary>
    static List<Wall> Walls(Bin b, OrganizerProject p)
    {
        var outline = Outlines.Clean(BinOutlines.OuterOutline(b, p));
        var result = new List<Wall>();
        if (outline.Count < 3) return result;
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        bool hasLip = b.HasLip && b.Lip == LipContour.Inside && (!b.IsComposite || b.CompositeLipConfigured);
        for (int i = 0; i < outline.Count; i++)
        {
            var (q, r) = (outline[i], outline[(i + 1) % outline.Count]);
            double dx = r.X - q.X, dy = r.Y - q.Y;
            bool isAcross = Math.Abs(dx) < .01;
            if (!isAcross && Math.Abs(dy) >= .01 || Math.Abs(dx) + Math.Abs(dy) < 5) continue;
            // The outside is at the right of each edge.
            int outwards = isAcross ? Math.Sign(dy) : -Math.Sign(dx);
            double inside = b.WallThickness(p) + (hasLip && b.LipWalls.HasFlag(BinOutlines.SideFacing(isAcross ? outwards : 0, isAcross ? 0 : outwards)) ? b.EffectiveLipWidth(p) : 0);
            result.Add(isAcross ? new(b, true, q.X, outwards, Math.Min(q.Y, r.Y), Math.Max(q.Y, r.Y), inside) : new(b, false, q.Y, outwards, Math.Min(q.X, r.X), Math.Max(q.X, r.X), inside));
        }
        return result;
    }

    /// <summary>What stands in a bin near its walls: partitions and the shelf of a label.</summary>
    static List<(Rect2 Area, double Top)> Obstacles(Bin b, OrganizerProject p)
    {
        // Fillets round the corners beside partitions.
        double round = Math.Max(0, BinOutlines.CornerRadius(b, p) - b.WallThickness(p));
        var result = PartitionSolids.Strips(b, p, b.WallThickness(p)).Select(s => (Area: s.Area.Inflate(round), s.Top)).ToList();
        if (LabelShelves.Find(b, p) is { } shelf)
        {
            double half = shelf.Plate.Width / 2 + 3;
            result.Add((Polygons.Bounds(shelf.Outline(-half, half, -1, shelf.Depth)), b.Height));
        }
        return result;
    }

    /// <summary>A clip as it is printed, lying on its upper side, with its lower left corner at the origin.</summary>
    public static TriangleMesh Printed(WallClips clips, double width)
    {
        var mesh = new TriangleMesh();
        double t = clips.Thickness, wide = width + 2 * t, high = clips.Reach + t, tip = Math.Min(.6, t / 2);
        // The legs are bevelled at their ends, so they find their way over the walls.
        Solids.LeftToRight(mesh, new() { (0, 0), (wide, 0), (wide, high), (wide - t + tip, high), (wide - t, high - 2 * tip), (wide - t, t), (t, t), (t, high - 2 * tip), (t - tip, high), (0, high) }, null, 0, clips.Length);
        return mesh;
    }

    /// <summary>A clip in its place.</summary>
    public static TriangleMesh Placed(WallClips clips, ClipPlace place)
    {
        var mesh = Printed(clips, place.Width);
        double half = clips.Length / 2, wide = place.Width / 2 + clips.Thickness;
        for (int i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            var (along, across, z) = (v.X - half, v.Y - wide, place.Rim + clips.Thickness - v.Z);
            // Both turn the clip over without mirroring it.
            mesh.Vertices[i] = place.IsAcross ? new(place.Center.X + across, place.Center.Y + along, z) : new(place.Center.X + along, place.Center.Y - across, z);
        }
        return mesh;
    }
}
