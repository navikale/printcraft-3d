using System.Globalization;
using System.Text;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Solid corner pieces that round the joints between partitions, and between partitions and bin walls.</summary>
public sealed class JointFillets
{
    const int LipSlices = 4;
    readonly IRegionOperations regions;
    readonly PartitionSolids solids;
    readonly Dictionary<string, List<Outline>> cache = new();

    public JointFillets(IRegionOperations regions) => (this.regions, solids) = (regions, new(regions));

    /// <summary>Fillets at floor level, for the top view.</summary>
    public List<Outline> AtFloor(Bin b, OrganizerProject p)
    {
        if (b.Partitions.Count == 0) return new();
        double wall = b.WallThickness(p);
        var inner = BinOutlines.InnerOutline(b, p);
        return Fillets(inner, PartitionSolids.Strips(b, p, wall).Select(s => s.Area).ToList(), BinOutlines.CornerRadius(b, p) - wall, .05, b.IsShaped);
    }

    /// <summary>
    /// Adds the fillets to a bin. The inner wall follows <paramref name="floorOutline"/> up to <paramref name="lipBase"/> and then
    /// slopes to <paramref name="topOutline"/>, so the fillets follow that slope in thin slices.
    /// </summary>
    public void Add(TriangleMesh mesh, Bin b, OrganizerProject p, double wall, Outline floorOutline, Outline topOutline, double lipBase, double lipWidth)
    {
        double radius = BinOutlines.CornerRadius(b, p) - wall;
        var strips = PartitionSolids.Strips(b, p, wall);
        if (strips.Count == 0 || radius < .3) return;
        bool sloped = lipWidth > 0 && b.Height - lipBase > .01 && floorOutline.Count == topOutline.Count;

        var levels = strips.Select(s => s.Top).Append(p.Floor);
        if (sloped) levels = levels.Concat(Enumerable.Range(0, LipSlices).Select(i => lipBase + (b.Height - lipBase) * i / LipSlices));
        var z = levels.Where(v => v >= p.Floor - .001).Select(v => Math.Round(v, 4)).Distinct().OrderBy(v => v).ToList();
        for (int i = 0; i + 1 < z.Count; i++)
        {
            double z0 = z[i], z1 = z[i + 1], t = sloped ? Math.Clamp((z1 - lipBase) / (b.Height - lipBase), 0, 1) : 0;
            var standing = strips.Where(s => s.Top >= z1 - .001).Select(s => s.Area).ToList();
            if (standing.Count == 0) continue;
            var outline = t <= 0 ? floorOutline : floorOutline.Zip(topOutline, (f, u) => (f.X + (u.X - f.X) * t, f.Y + (u.Y - f.Y) * t)).ToList();
            // Reach a little into the walls so slicers see one body, and far enough to meet the lip slope below this slice.
            double overlap = .05 + (t > 0 ? lipWidth / LipSlices : 0);
            foreach (var fillet in Fillets(outline, standing, radius, overlap, b.IsShaped)) mesh.AddPrism(fillet, i == 0 ? z0 - PartitionSolids.FloorOverlap(p) : z0, z1);
        }
    }

    List<Outline> Fillets(Outline inner, List<Rect2> strips, double radius, double overlap, bool followWalls)
    {
        if (inner.Count < 3 || strips.Count == 0 || radius < .3) return new();
        // The preview rebuilds every mesh while dragging, so unchanged joints are reused.
        var key = new StringBuilder();
        void Key(double v) => key.Append(Math.Round(v, 3).ToString(CultureInfo.InvariantCulture)).Append(' ');
        Key(radius); Key(overlap); Key(followWalls ? 1 : 0);
        foreach (var s in strips) { Key(s.X); Key(s.Y); Key(s.Width); Key(s.Height); }
        foreach (var q in inner) { Key(q.X); Key(q.Y); }
        if (cache.TryGetValue(key.ToString(), out var cached)) return cached;
        if (cache.Count > 200) cache.Clear();
        return cache[key.ToString()] = ComputeFillets(inner, strips, radius, overlap, followWalls);
    }

    List<Outline> ComputeFillets(Outline inner, List<Rect2> strips, double radius, double overlap, bool followWalls)
    {
        var inside = regions.FromOutline(inner);
        var result = new List<Outline>();
        var openEnds = new Outline();
        var partitions = regions.Empty;
        foreach (var s in strips) partitions = regions.Union(partitions, regions.FromRectangle(s));
        var walls = partitions;
        // These partitions already end along the walls, so there are no slivers to close.
        if (followWalls) foreach (var outline in solids.Outline(strips, inner, .05, true)) walls = regions.Union(walls, regions.FromOutline(outline));
        foreach (var s in strips)
        {
            bool vertical = s.Height >= s.Width;
            double thickness = vertical ? s.Width : s.Height;
            foreach (int sign in new[] { -1, 1 })
            {
                (double X, double Y) At(double beyond) => s.BeyondEnd(vertical, sign, beyond);
                // An end within .8 mm of a wall or partition counts as touching it. A wider gap was left on purpose and must stay open.
                bool meetsWall = PartitionSolids.TouchingDistances.Any(d => !regions.Contains(inside, At(d))), meetsPartition = PartitionSolids.TouchingDistances.Any(d => strips.Any(o => o != s && o.Contains(At(d))));
                if (!meetsWall && !meetsPartition) { openEnds.Add(At(.1)); continue; }
                if (followWalls) continue;
                // A square end leaves a sliver against a curved wall: close it with a cap that follows the wall.
                Rect2 Cap(double from, double to)
                {
                    var (a, c) = (At(from), At(to));
                    double across = thickness / 2;
                    return vertical ? Rect2.Between((a.X - across, a.Y), (c.X + across, c.Y)) : Rect2.Between((a.X, a.Y - across), (c.X, c.Y + across));
                }
                var cap = regions.Intersect(regions.FromRectangle(Cap(-.1, meetsWall ? 6 : .8)), inside);
                var sliver = regions.Subtract(cap, partitions);
                // The cap is long enough for a wall that curves away slowly; whatever lies beyond the wall is not part of the joint.
                var tip = Cap(-.05, .05);
                var pieces = regions.ToOutlines(cap).Where(q => Polygons.Bounds(q).IntersectsWith(tip)).ToList();
                foreach (var piece in pieces) walls = regions.Union(walls, regions.FromOutline(piece));
                if (regions.ToOutlines(sliver).Sum(Polygons.Area) < .001) continue;
                foreach (var shape in pieces.Select(regions.FromOutline))
                {
                    var solid = regions.Union(shape, regions.BoundaryBand(shape, overlap));
                    result.AddRange(regions.ToOutlines(regions.Subtract(solid, regions.Subtract(inside, shape))));
                }
            }
        }
        var free = regions.Subtract(inside, walls);
        List<Rect2>? pending = null;
        // Where the full radius would fill a narrow compartment or a gap beside a partition end, use a smaller one there.
        foreach (double r in new[] { radius, radius * .6, radius * .35 })
        {
            // Rolling a disk of radius r inside the free space leaves exactly the corners it cannot reach.
            var reachable = Open(free, r);
            var tooLarge = new List<Rect2>();
            // Shrinking and regrowing drops the hairlines that the subtraction leaves along straight walls.
            var corners = Open(regions.Subtract(free, reachable), .02);
            foreach (var corner in regions.ToOutlines(corners))
            {
                if (Polygons.Area(corner) < .02) continue;
                if (!corner.Any(q => strips.Any(s => s.Inflate(.1).Contains(q)))) continue;
                var bounds = Polygons.Bounds(corner);
                if (pending is not null && !pending.Any(o => o.IntersectsWith(bounds))) continue;
                var shape = regions.FromOutline(corner);
                if (Polygons.Area(corner) > 1.6 * r * r || openEnds.Any(q => regions.Contains(shape, q))) { tooLarge.Add(bounds); continue; }
                var solid = regions.Subtract(regions.Union(shape, regions.BoundaryBand(shape, overlap)), reachable);
                var outline = regions.ToOutlines(solid).OrderByDescending(Polygons.Area).FirstOrDefault();
                if (outline is not null) result.Add(outline);
            }
            if (tooLarge.Count == 0) break;
            pending = tooLarge;
        }
        return result;
    }

    /// <summary>Shrinks and regrows a region, which removes everything narrower than twice the distance.</summary>
    IRegion Open(IRegion region, double distance)
    {
        var shrunk = regions.Subtract(region, regions.BoundaryBand(region, distance));
        return regions.Union(shrunk, regions.BoundaryBand(shrunk, distance));
    }
}
