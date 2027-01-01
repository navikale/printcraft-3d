using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>
/// Adds every partition as a closed box. Boxes reach slightly into the floor, the walls and each other: an open or merely
/// touching surface has no defined inside, and slicers leave it out of the print.
/// </summary>
public sealed class PartitionSolids
{
    /// <summary>Distances at which a partition end still counts as touching what lies beyond it.</summary>
    internal static readonly double[] TouchingDistances = { .05, .3, .55, .8 };
    readonly IRegionOperations regions;

    public PartitionSolids(IRegionOperations regions) => this.regions = regions;

    /// <summary>How far solids sink into the floor, so that slicers join them to it.</summary>
    internal static double FloorOverlap(OrganizerProject p) => Math.Min(.5, p.Floor / 2);

    /// <summary>The space each partition takes up, with the height of its top edge.</summary>
    public static List<(Rect2 Area, double Top)> Strips(Bin b, OrganizerProject p, double wall)
    {
        var strips = new List<(Rect2, double)>();
        foreach (var part in b.Partitions)
        {
            double t = part.EffectiveThickness(p);
            if (part.Length <= 0 || t <= 0) continue;
            var area = part.Orientation == PartitionOrientation.Vertical
                ? new Rect2(b.X + wall + part.Offset - t / 2, b.Y + wall + part.Start, t, part.Length)
                : new Rect2(b.X + wall + part.Start, b.Y + wall + part.Offset - t / 2, part.Length, t);
            strips.Add((area, p.Floor + Math.Min(part.Height, b.Height - p.Floor)));
        }
        return strips;
    }

    public void Add(TriangleMesh mesh, Bin b, OrganizerProject p, double wall, Outline floorOutline)
    {
        var strips = Strips(b, p, wall);
        if (strips.Count == 0) return;
        var outlines = Outline(strips.Select(s => s.Area).ToList(), floorOutline, Math.Min(.3, wall / 2), b.IsShaped);
        for (int i = 0; i < strips.Count; i++) mesh.AddPrism(outlines[i], p.Floor - FloorOverlap(p), strips[i].Top);
    }

    /// <summary>The partitions with their ends extended into the walls and partitions they touch.</summary>
    /// <param name="sink">How far they reach into those.</param>
    /// <param name="followWalls">Shape the ends like the walls they meet, instead of cutting them off square.</param>
    internal List<Outline> Outline(List<Rect2> strips, Outline floorOutline, double sink, bool followWalls)
    {
        var inside = regions.FromOutline(floorOutline);
        return strips.Select(s =>
        {
            bool vertical = s.Height >= s.Width;
            double low = Extension(s, vertical, -1), high = Extension(s, vertical, 1);
            if (followWalls && AlongWalls(s, vertical, low, high) is { } outline) return outline;
            return Outlines.Rectangle(vertical ? new(s.X, s.Y - low, s.Width, s.Height + low + high) : new(s.X - low, s.Y, s.Width + low + high, s.Height));
        }).ToList();

        // Slanted and curved walls need ends that follow them.
        Outline? AlongWalls(Rect2 s, bool vertical, double low, double high)
        {
            double reach = 4 * Math.Min(s.Width, s.Height);
            bool MeetsWall(int sign) => TouchingDistances.Any(d => !regions.Contains(inside, s.BeyondEnd(vertical, sign, d)));
            double before = low > 0 && MeetsWall(-1) ? reach : low, after = high > 0 && MeetsWall(1) ? reach : high;
            var window = vertical ? new Rect2(s.X, s.Y - before, s.Width, s.Height + before + after) : new Rect2(s.X - before, s.Y, s.Width + before + after, s.Height);
            var center = (s.X + s.Width / 2, s.Y + s.Height / 2);
            var grown = Outlines.Offset(Outlines.Clean(floorOutline), -sink);
            return grown.Count < 3 ? null : Outlines.Clip(grown, window).FirstOrDefault(o => Outlines.Contains(o, center));
        }

        double Extension(Rect2 s, bool vertical, int sign)
        {
            foreach (double d in TouchingDistances)
            {
                var q = s.BeyondEnd(vertical, sign, d);
                if (!regions.Contains(inside, q) || strips.Any(o => o != s && o.Contains(q))) return d + sink;
            }
            return 0;
        }
    }
}

static class StripEnds
{
    /// <summary>The point on a strip's center line at the given distance beyond one of its ends.</summary>
    public static (double X, double Y) BeyondEnd(this Rect2 strip, bool vertical, int sign, double distance)
    {
        double reach = sign * ((vertical ? strip.Height : strip.Width) / 2 + distance), x = strip.X + strip.Width / 2, y = strip.Y + strip.Height / 2;
        return vertical ? (x, y + reach) : (x + reach, y);
    }
}
