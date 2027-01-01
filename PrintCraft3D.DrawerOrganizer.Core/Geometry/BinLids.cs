using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds loose lids for bins of any outline. A ridge below the plate keeps them in place.</summary>
public sealed class BinLids
{
    /// <summary>How far the ridge reaches down into the bin.</summary>
    public const double Ridge = 3;
    internal const double Play = .3;
    const double RidgeWidth = 1.6, Overlap = .4;

    readonly ITextOutlines text;
    readonly IRegionOperations regions;
    public BinLids(ITextOutlines text, IRegionOperations regions) => (this.text, this.regions) = (text, regions);

    /// <summary>The lid in its place. Null for none.</summary>
    /// <param name="notes">Gets what does not fit.</param>
    public TriangleMesh? Build(Bin b, OrganizerProject p, List<string>? notes = null)
    {
        if (b.Lid is not { } lid) return null;
        if (FlipOf(b, p) is { } flip) return flip.Panel(lid.Finish, text);
        if (lid.Flip.IsUsed) notes?.Add($"The lid lies on the rim and does not flip. {Conflicts.Flip(b, p)}");
        var rings = BinOutlines.Rings(b, p);
        var outline = Outlines.Clean(rings.OuterTop, 1e-3);
        if (outline.Count < 3) return null;
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        var inside = Outlines.Offset(rings.InnerTop, Play + RidgeWidth) is { Count: >= 3 } within ? within : outline;
        var hinge = BinHinge.Of(b, p);
        if (hinge is not null)
        {
            // The lid ends before the strip with the hinge.
            var (bounds, taken) = (Polygons.Bounds(outline), hinge.Whole());
            var window = hinge.Side switch
            {
                HingeSide.Back => new Rect2(bounds.X - 1, bounds.Y - 1, bounds.Width + 2, taken.Y - bounds.Y + 1), HingeSide.Front => new Rect2(bounds.X - 1, taken.Bottom, bounds.Width + 2, bounds.Bottom - taken.Bottom + 1),
                HingeSide.Left => new Rect2(taken.Right, bounds.Y - 1, bounds.Right - taken.Right + 1, bounds.Height + 2), _ => new Rect2(bounds.X - 1, bounds.Y - 1, taken.X - bounds.X + 1, bounds.Height + 2)
            };
            (outline, inside) = (Largest(outline), Largest(inside));
            Outline Largest(Outline o) => Outlines.Clip(o, window).FirstOrDefault() ?? o;
            if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        }
        else if (lid.Hinge != HingeSide.None) notes?.Add($"The lid has no hinge. {Conflicts.Hinge(b, p, lid.Hinge)}");
        var latch = BinHinge.LatchOf(b, p);
        if (hinge is not null && latch is null && lid.Latch.Kind != LidLatchKind.None) notes?.Add($"The lid has no latch. {Conflicts.Latch(b, p, lid.Latch.Kind)}");
        var free = FreeArea(inside);
        // Nothing is cut into the lid above magnets.
        if (latch is { Shape.Into: > 0 } deep) free = Without(free, deep.Hinge.LatchArea(deep.Shape, 0, 1), deep.Hinge.Side);
        var plate = new LidPlate(lid.Finish, free, text);
        var mesh = new TriangleMesh();
        if (latch is { } held) foreach (double u in held.Places) held.Shape.AddToLid(mesh, held.Hinge.LatchPlace, u);
        if (hinge is not null) foreach (double u in hinge.Places) hinge.Shape.AddToLid(mesh, hinge.Place, u);
        plate.AddTo(mesh, outline, (x, y, z) => new(x, y, z), b.Height, b.Height + lid.Thickness);
        var ridge = RidgeOf(b, p, rings.InnerTop);
        foreach (var (piece, holes) in ridge) Solids.Upright(mesh, piece, holes, b.Height - Ridge, b.Height + Math.Min(Overlap, lid.Thickness / 3));
        if (lid.Hold == LidHold.PressFit && ridge.Count > 0) AddRibs(mesh, b, p, rings.InnerTop);
        if (ridge.Count == 0) notes?.Add("The lid has no ridge to keep it in place, because there is no room for one.");
        return mesh;
    }

    /// <summary>The part of an area that is on the side of the hinge.</summary>
    static Outline Without(Outline area, Rect2 latch, HingeSide hinge)
    {
        var r = Polygons.Bounds(area);
        var window = hinge switch
        {
            HingeSide.Back => new Rect2(r.X - 1, latch.Bottom, r.Width + 2, r.Bottom - latch.Bottom + 1), HingeSide.Front => new Rect2(r.X - 1, r.Y - 1, r.Width + 2, latch.Y - r.Y + 1),
            HingeSide.Left => new Rect2(r.X - 1, r.Y - 1, latch.X - r.X + 1, r.Height + 2), _ => new Rect2(latch.Right, r.Y - 1, r.Right - latch.Right + 1, r.Height + 2)
        };
        return Outlines.Clip(area, window).FirstOrDefault() ?? area;
    }

    /// <summary>Adds the hinge for the lid to a bin.</summary>
    public static void AddHinge(TriangleMesh mesh, Bin b, OrganizerProject p)
    {
        if (BinHinge.Of(b, p) is not { } hinge) return;
        foreach (double u in hinge.Places) hinge.Shape.AddToWall(mesh, hinge.Place, u);
        hinge.Shape.AddStrip(mesh, hinge.Place, hinge.Places, -hinge.Half, hinge.Half);
        if (BinHinge.LatchOf(b, p) is { } latch) foreach (double u in latch.Places) latch.Shape.AddToWall(mesh, hinge.LatchPlace, u);
    }

    /// <summary>The lid that is set to flip. Null for others, or if something is in its way.</summary>
    public static FlipLid? FlipOf(Bin b, OrganizerProject p) => b.Lid is { Flip.IsUsed: true } && Conflicts.Flip(b, p) is null ? FindFlip(b, p) : null;

    /// <summary>The lid that flips in a rectangular bin, no matter what is in its way. Its pins end flush, because neighbors are close.</summary>
    internal static FlipLid? FindFlip(Bin b, OrganizerProject p)
    {
        var rings = BinOutlines.Rings(b, p);
        if (b.HasOutline || b.Lid is not { } lid || Outlines.Clean(rings.InnerTop, 1e-3) is not { Count: >= 3 } inside) return null;
        double top = Math.Min(b.Height - .4, FlipLid.TopBelow(b.HasLip ? b.Height - b.LipHeight : b.Height, lid.Thickness));
        return new(lid.Flip, inside, b.X, b.X + b.Width, top, lid.Thickness, p.Floor + 1, hasHeads: false);
    }

    /// <summary>The printed pins that a lid turns on, and those of its levers. Each in its place, and as it is printed.</summary>
    public static IEnumerable<(string Name, TriangleMesh Placed, TriangleMesh Printed)> Pins(Bin b, OrganizerProject p)
    {
        if (FlipOf(b, p) is { } flip) foreach (var pin in flip.Pins()) yield return ("lid pin", pin, flip.PrintedPin());
        if (BinHinge.Of(b, p) is { } hinge) foreach (double u in hinge.Places) yield return ("hinge pin", hinge.Shape.Pin(hinge.Place, u), hinge.Shape.Pin(null, 0));
        if (BinHinge.LatchOf(b, p) is { } latch)
            foreach (double u in latch.Places)
                if (latch.Shape.Pin(latch.Hinge.LatchPlace, u) is { } axle) yield return ("latch pin", axle, latch.Shape.Pin(null, 0)!);
    }

    /// <summary>The loose levers that keep a lid closed, in their places.</summary>
    public static IEnumerable<TriangleMesh> Levers(Bin b, OrganizerProject p) =>
        BinHinge.LatchOf(b, p) is { } latch ? latch.Places.Select(u => latch.Shape.Lever(latch.Hinge.LatchPlace, u)).OfType<TriangleMesh>() : Enumerable.Empty<TriangleMesh>();

    /// <summary>How far a lid with its hinge reaches down into a bin.</summary>
    public static double Below(Bin b, OrganizerProject p) => Math.Max(Ridge, BinHinge.Of(b, p) is { } hinge ? hinge.Shape.Below + Play : 0);

    /// <summary>Small upright ribs on the ridge that press against the walls.</summary>
    void AddRibs(TriangleMesh mesh, Bin b, OrganizerProject p, Outline inside)
    {
        const double half = .8, press = .12, every = 32;
        if (Outlines.Offset(inside, Play) is not { Count: >= 3 } edge) return;
        if (Polygons.SignedArea(edge) < 0) edge.Reverse();
        var obstacles = Obstacles(b, p, 1);
        double around = edge.Select((q, i) => Distance(q, edge[(i + 1) % edge.Count])).Sum(), step = around / Math.Clamp(Math.Round(around / every), 4, 40), next = step / 2, way = 0;
        for (int i = 0; i < edge.Count; i++)
        {
            var (q, r) = (edge[i], edge[(i + 1) % edge.Count]);
            double length = Distance(q, r);
            for (; next < way + length; next += step)
            {
                double t = (next - way) / length, x = (r.X - q.X) / length, y = (r.Y - q.Y) / length;
                (double X, double Y) At(double along, double outwards) => (q.X + x * (t * length + along) + y * outwards, q.Y + y * (t * length + along) - x * outwards);
                if (obstacles.Any(o => Outlines.Contains(o, At(0, 0)))) continue;
                mesh.AddPrism(new() { At(-half, -.4), At(half, -.4), At(half, 0), At(.2, Play + press), At(-.2, Play + press), At(-half, 0) }, b.Height - Ridge + .6, b.Height + .2);
            }
            way += length;
        }
        static double Distance((double X, double Y) a, (double X, double Y) c) => Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y));
    }

    /// <summary>What stands so high in a bin that the ridge must leave room for it.</summary>
    static List<Outline> Obstacles(Bin b, OrganizerProject p, double free)
    {
        // Fillets make partitions wider where they meet the walls.
        double wall = b.WallThickness(p), more = free + Math.Max(0, BinOutlines.CornerRadius(b, p) - wall);
        var obstacles = PartitionSolids.Strips(b, p, wall).Where(s => s.Top > b.Height - Ridge - Play).Select(s => Outlines.Rectangle(s.Area.Inflate(more))).ToList();
        if (LabelShelves.Find(b, p) is { } shelf) obstacles.Add(shelf.Outline(shelf.Plate.X - 3, shelf.Plate.Right + 3, -3, shelf.Depth + free));
        if (BinHinge.Of(b, p) is { } hinge) obstacles.Add(Outlines.Rectangle(hinge.Whole(free)));
        if (BinHinge.LatchOf(b, p) is { Shape.Into: > 0 } latch) obstacles.AddRange(latch.Places.Select(u => Outlines.Rectangle(latch.Hinge.LatchArea(latch.Shape, u, free))));
        obstacles.AddRange(BinJoints.Blocks(b, p).Select(a => Outlines.Rectangle(a.Inflate(free))));
        return obstacles;
    }

    /// <summary>A ring along the walls, with gaps for partitions and the shelf of a label that reach up to it.</summary>
    List<(Outline Outline, List<Outline> Holes)> RidgeOf(Bin b, OrganizerProject p, Outline inside)
    {
        var none = new List<(Outline, List<Outline>)>();
        if (Outlines.Offset(inside, Play) is not { Count: >= 3 } outer || Outlines.Offset(inside, Play + RidgeWidth) is not { Count: >= 3 } inner) return none;
        var obstacles = Obstacles(b, p, Play);
        if (obstacles.Count == 0) return new() { (outer, new() { inner }) };
        var ring = regions.Subtract(regions.FromOutline(outer), regions.FromOutline(inner));
        foreach (var obstacle in obstacles) ring = regions.Subtract(ring, regions.FromOutline(obstacle));
        return Lettering.Grouped(regions.ToOutlines(ring).Where(o => Polygons.Area(o) > 4).ToList()).Select(g => (g.Outline, g.Holes.ToList())).ToList();
    }

    /// <summary>The outline itself if it is convex, or else a large rectangle in it.</summary>
    public static Outline FreeArea(Outline outline)
    {
        const int cells = 36;
        outline = Outlines.Clean(outline, 1e-3);
        if (Polygons.SignedArea(outline) < 0) outline.Reverse();
        int n = outline.Count;
        bool Turns(int i)
        {
            var (a, b, c) = (outline[i], outline[(i + 1) % n], outline[(i + 2) % n]);
            return (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X) > -1e-6;
        }
        if (Enumerable.Range(0, n).All(Turns)) return outline;

        var bounds = Polygons.Bounds(outline);
        double w = bounds.Width / cells, h = bounds.Height / cells;
        var isIn = new bool[cells + 1, cells + 1];
        for (int i = 0; i <= cells; i++) for (int j = 0; j <= cells; j++) isIn[i, j] = Outlines.Contains(outline, (bounds.X + i * w, bounds.Y + j * h));
        // For every pair of rows, the longest run of columns that are free between them
        var (best, area) = (new Rect2(bounds.X, bounds.Y, 0, 0), 0.0);
        for (int low = 0; low < cells; low++)
        {
            var free = Enumerable.Repeat(true, cells + 1).ToArray();
            for (int high = low; high <= cells; high++)
                for (int i = 0, start = 0; i <= cells; i++)
                {
                    free[i] &= isIn[i, high];
                    if (!free[i]) start = i + 1;
                    else if ((i - start) * w * (high - low) * h > area) (best, area) = (new(bounds.X + start * w, bounds.Y + low * h, (i - start) * w, (high - low) * h), (i - start) * w * (high - low) * h);
                }
        }
        // Narrow notches may be missed by the grid.
        for (int k = 0; k < 30 && !Outlines.IsInside(Outlines.Rectangle(best), outline, .01); k++) best = new(best.X + best.Width * .04, best.Y + best.Height * .04, best.Width * .92, best.Height * .92);
        return Outlines.Rectangle(best);
    }

    /// <summary>The mesh turned upside down.</summary>
    public static TriangleMesh Turned(TriangleMesh source)
    {
        var mesh = new TriangleMesh();
        mesh.Vertices.AddRange(source.Vertices.Select(v => new V3(v.X, -v.Y, -v.Z)));
        mesh.Faces.AddRange(source.Faces);
        mesh.SolidStarts.AddRange(source.SolidStarts);
        return mesh;
    }
}
