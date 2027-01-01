using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Outlines of bins seen from above.</summary>
public static class BinOutlines
{
    public static double CornerRadius(Bin bin, OrganizerProject project) => CornerRadius(bin, project, bin.Area);
    static double CornerRadius(Bin bin, OrganizerProject project, Rect2 bounds) => Math.Min(bin.CornerRadius ?? project.Radius, Math.Min(bounds.Width, bounds.Height) / 3);

    /// <summary>The sharp-cornered outline of a merged bin: its cells, joined across the gaps between them.</summary>
    public static Outline CompositeOutline(Bin composite, OrganizerProject p)
    {
        if (composite.CompositeBins is not { Count: > 0 } cells)
            return new();
        return CompositeOutline(cells, composite.JoinGap(p));
    }

    /// <summary>The outline around cells that are the given gap apart.</summary>
    public static Outline CompositeOutline(IReadOnlyList<Bin> cells, double gap)
    {
        var rects = cells.Select(c => (X0: c.X, Y0: c.Y, X1: c.X + c.Width, Y1: c.Y + c.Depth)).Concat(GapFillers(cells, gap))
            .Where(r => r.X1 - r.X0 > .01 && r.Y1 - r.Y0 > .01).ToList();
        return rects.Count == 0 ? new() : UnionOutline(rects);
    }

    /// <summary>A rectangle for every gap between two neighboring cells.</summary>
    public static List<(double X0, double Y0, double X1, double Y1)> GapFillers(IReadOnlyList<Bin> cells, double gap)
    {
        const double eps = .25;
        var rects = new List<(double X0, double Y0, double X1, double Y1)>();
        for (int i = 0; i < cells.Count; i++)
        for (int j = i + 1; j < cells.Count; j++)
        {
            var a = cells[i];
            var b = cells[j];
            double oy = Math.Min(a.Y + a.Depth, b.Y + b.Depth) - Math.Max(a.Y, b.Y), ox = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
            if (oy > .01 && Math.Abs(a.X + a.Width + gap - b.X) < eps && b.X > a.X + a.Width + .01)
                rects.Add((a.X + a.Width, Math.Max(a.Y, b.Y), b.X, Math.Min(a.Y + a.Depth, b.Y + b.Depth)));
            else if (oy > .01 && Math.Abs(b.X + b.Width + gap - a.X) < eps && a.X > b.X + b.Width + .01)
                rects.Add((b.X + b.Width, Math.Max(a.Y, b.Y), a.X, Math.Min(a.Y + a.Depth, b.Y + b.Depth)));
            if (ox > .01 && Math.Abs(a.Y + a.Depth + gap - b.Y) < eps && b.Y > a.Y + a.Depth + .01)
                rects.Add((Math.Max(a.X, b.X), a.Y + a.Depth, Math.Min(a.X + a.Width, b.X + b.Width), b.Y));
            else if (ox > .01 && Math.Abs(b.Y + b.Depth + gap - a.Y) < eps && a.Y > b.Y + b.Depth + .01)
                rects.Add((Math.Max(a.X, b.X), b.Y + b.Depth, Math.Min(a.X + a.Width, b.X + b.Width), a.Y));
        }
        return rects;
    }

    static List<double> DistinctSorted(IEnumerable<double> values)
    {
        var result = new List<double>();
        foreach (double v in values.OrderBy(x => x))
            if (result.Count == 0 || Math.Abs(v - result[^1]) > .01)
                result.Add(v);
        return result;
    }

    /// <summary>The largest outer loop around the rectangles, traced along the cells of the grid they span.</summary>
    static Outline UnionOutline(List<(double X0, double Y0, double X1, double Y1)> rects)
    {
        var xs = DistinctSorted(rects.SelectMany(r => new[] { r.X0, r.X1 }));
        var ys = DistinctSorted(rects.SelectMany(r => new[] { r.Y0, r.Y1 }));
        if (xs.Count < 2 || ys.Count < 2)
            return new();
        var filled = new bool[xs.Count - 1, ys.Count - 1];
        for (int x = 0; x < xs.Count - 1; x++)
        for (int y = 0; y < ys.Count - 1; y++)
        {
            double mx = (xs[x] + xs[x + 1]) / 2, my = (ys[y] + ys[y + 1]) / 2;
            filled[x, y] = rects.Any(r => mx > r.X0 - .005 && mx < r.X1 + .005 && my > r.Y0 - .005 && my < r.Y1 + .005);
        }
        var edges = new List<(int X1, int Y1, int X2, int Y2)>();
        for (int x = 0; x < xs.Count - 1; x++)
        for (int y = 0; y < ys.Count - 1; y++)
            if (filled[x, y])
            {
                if (y == 0 || !filled[x, y - 1])
                    edges.Add((x, y, x + 1, y));
                if (x == xs.Count - 2 || !filled[x + 1, y])
                    edges.Add((x + 1, y, x + 1, y + 1));
                if (y == ys.Count - 2 || !filled[x, y + 1])
                    edges.Add((x + 1, y + 1, x, y + 1));
                if (x == 0 || !filled[x - 1, y])
                    edges.Add((x, y + 1, x, y));
            }
        var loops = new List<Outline>();
        while (edges.Count > 0)
        {
            var edge = edges[0];
            edges.RemoveAt(0);
            var loop = new Outline { (xs[edge.X1], ys[edge.Y1]) };
            int sx = edge.X1, sy = edge.Y1, ex = edge.X2, ey = edge.Y2, guard = 0;
            while ((ex != sx || ey != sy) && guard++ < edges.Count + xs.Count * ys.Count + 8)
            {
                loop.Add((xs[ex], ys[ey]));
                int dx = ex - edge.X1, dy = ey - edge.Y1, best = -1, bestRank = int.MaxValue;
                for (int k = 0; k < edges.Count; k++)
                    if (edges[k].X1 == ex && edges[k].Y1 == ey)
                    {
                        int ndx = edges[k].X2 - ex, ndy = edges[k].Y2 - ey;
                        int cross = dx * ndy - dy * ndx, dot = dx * ndx + dy * ndy;
                        int rank = cross > 0 ? 0 : dot > 0 ? 1 : cross < 0 ? 2 : 3;
                        if (rank < bestRank)
                        {
                            best = k;
                            bestRank = rank;
                        }
                    }
                if (best < 0)
                {
                    loop.Clear();
                    break;
                }
                edge = edges[best];
                edges.RemoveAt(best);
                ex = edge.X2;
                ey = edge.Y2;
            }
            RemoveStraightVertices(loop);
            if (loop.Count >= 4)
                loops.Add(loop);
        }
        return loops.Where(q => Polygons.SignedArea(q) > 0).OrderByDescending(Polygons.SignedArea).FirstOrDefault() ?? new();
    }

    static void RemoveStraightVertices(Outline loop)
    {
        bool changed = true;
        while (changed && loop.Count > 3)
        {
            changed = false;
            for (int k = 0; k < loop.Count; k++)
            {
                var a = loop[(k + loop.Count - 1) % loop.Count];
                var b = loop[k];
                var c = loop[(k + 1) % loop.Count];
                if ((Math.Abs(a.X - b.X) < .005 && Math.Abs(b.X - c.X) < .005) || (Math.Abs(a.Y - b.Y) < .005 && Math.Abs(b.Y - c.Y) < .005))
                {
                    loop.RemoveAt(k);
                    changed = true;
                    break;
                }
            }
        }
    }

    /// <summary>The outline with sharp corners, in drawer coordinates.</summary>
    public static Outline Sharp(Bin b, OrganizerProject p)
    {
        if (b.IsComposite) return CompositeOutline(b, p);
        if (b.FollowsDrawer) return DrawerArea.Of(p).Trim(b.Area);
        return b.IsShaped ? Outlines.Translate(b.Shape!.Outline(b.Width, b.Depth), b.X, b.Y) : Outlines.Rectangle(b.Area);
    }

    /// <summary>The outside of the walls, in drawer coordinates.</summary>
    public static Outline OuterOutline(Bin b, OrganizerProject p) => OuterOutline(b, p, b.X, b.Y);

    /// <summary>The outside of the walls if the bin stood at another position.</summary>
    public static Outline OuterOutline(Bin b, OrganizerProject p, double x, double y)
    {
        if (b.IsComposite) return Outlines.Translate(CompositeRoundedOutline(b, p), x - b.X, y - b.Y);
        var cached = Cached(b, p, x, y);
        return b.FollowsDrawer ? cached.Outline.ToList() : Outlines.Translate(cached.Outline, x, y);
    }

    /// <summary>The outline at the origin, or in place for a bin that follows the drawer. While dragging, the same one is needed many times.</summary>
    static CachedOutline Cached(Bin b, OrganizerProject p, double x, double y)
    {
        var area = b.FollowsDrawer ? DrawerArea.Of(p) : null;
        var key = (b.Shape, b.Width, b.Depth, b.CornerRadius ?? p.Radius, area, area is null ? 0 : x, area is null ? 0 : y);
        var cached = Cache.GetOrCreateValue(b);
        if (cached.Key == key) return cached;
        Outline outline;
        if (area is null) outline = Round(b.IsShaped ? b.Shape!.Outline(b.Width, b.Depth) : Outlines.Rectangle(new(0, 0, b.Width, b.Depth)), CornerRadius(b, p));
        else
        {
            outline = area.Trim(b.Area with { X = x, Y = y });
            // The radius belongs to what is left of the bin, so it stays the same when the bounds are made to fit that.
            // Where a corner of the drawer points into the bin, rounding would push the bin into the drawer wall.
            if (outline.Count >= 3) outline = Round(outline, CornerRadius(b, p, Polygons.Bounds(outline)), roundConcave: false);
        }
        (cached.Key, cached.Outline, cached.PrintableWall) = (key, outline, null);
        return cached;
    }

    sealed class CachedOutline
    {
        public (FootprintShape? Shape, double Width, double Depth, double Radius, DrawerArea? Drawer, double X, double Y) Key;
        public Outline Outline = new();
        /// <summary>The wall thickness <see cref="IsPrintable"/> was found for.</summary>
        public double? PrintableWall;
        public bool IsPrintable;
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Bin, CachedOutline> Cache = new();

    /// <summary>Rounds corners but leaves curves, whose vertices turn by less than about 20 degrees, as they are.</summary>
    static Outline Round(Outline sharp, double radius, bool roundConcave = true) => Outlines.Clean(Polygons.RoundPolygon(sharp, radius, roundConcave: roundConcave, smoothTurn: .35), 1e-6);

    /// <summary>The inside of the walls, in drawer coordinates.</summary>
    public static Outline InnerOutline(Bin b, OrganizerProject p)
    {
        if (b.IsComposite) return CompositeInnerOutline(b, p);
        return b.IsShaped ? Inset(OuterOutline(b, p), b.WallThickness(p))
            : Polygons.OffsetRoundedPolygon(Outlines.Rectangle(b.Area), CornerRadius(b, p), b.WallThickness(p));
    }

    /// <summary>Moves an outline inwards, or by less if it is too narrow for that.</summary>
    static Outline Inset(Outline outline, double distance)
    {
        for (int i = 0; i < 6; i++, distance *= .6)
            if (Outlines.Offset(outline, distance) is { Count: > 0 } result) return result;
        return new();
    }

    /// <summary>False if a shaped bin is so narrow somewhere that its walls would meet.</summary>
    public static bool IsPrintable(Bin b, OrganizerProject p, double x, double y)
    {
        if (!b.IsShaped) return true;
        var cached = Cached(b, p, x, y);
        double wall = b.WallThickness(p);
        if (cached.PrintableWall != wall) (cached.PrintableWall, cached.IsPrintable) = (wall, IsPrintable(b, p, cached.Outline, wall));
        return cached.IsPrintable;
    }

    static bool IsPrintable(Bin b, OrganizerProject p, Outline outer, double wall)
    {
        // Other shapes always fill their width and depth.
        if (b.FollowsDrawer && outer.Count >= 3 && Polygons.Bounds(outer) is var bounds && Math.Min(bounds.Width, bounds.Height) < p.MinimumBinSize - .001) return false;
        return outer.Count >= 3 && Outlines.Offset(outer, wall + .2).Count > 0;
    }

    /// <summary>The outlines a bin is built from: at the floor and at the rim, outside and inside of the walls.</summary>
    public sealed record BinRings(Outline Outer, Outline Inner, Outline OuterTop, Outline InnerTop);

    public static BinRings Rings(Bin b, OrganizerProject p)
    {
        var outer = OuterOutline(b, p);
        double wall = b.WallThickness(p);
        if (!b.IsShaped)
        {
            var inner = InnerOutline(b, p);
            double width = b.HasLip && (!b.IsComposite || b.CompositeLipConfigured) ? b.EffectiveLipWidth(p) : 0;
            return new(outer, inner, b.Lip == LipContour.Outside ? OffsetLipContour(outer, width, b.LipWalls, true) : outer,
                b.Lip == LipContour.Inside ? OffsetLipContour(inner, width, b.LipWalls, false) : inner);
        }
        var inside = Inset(outer, wall);
        var (outerTop, innerTop) = (outer, inside);
        if (!b.HasLip || inside.Count == 0) return new(outer, inside, outerTop, innerTop);
        // A lip may be too wide for the narrow parts of a shape.
        for (double lip = b.EffectiveLipWidth(p); lip > .05; lip *= .7)
        {
            double width = lip;
            var edge = Outlines.Offset(outer, (x, y) => b.Lip == LipContour.Outside ? -width * LipShare(b.LipWalls, x, y) : wall + width * LipShare(b.LipWalls, x, y));
            if (edge.Count == 0) continue;
            return b.Lip == LipContour.Outside ? new(outer, inside, edge, inside) : new(outer, inside, outer, edge);
        }
        return new(outer, inside, outerTop, innerTop);
    }

    /// <summary>1 if a wall has a lip, from its inward normal: a slanted or curved wall belongs to the side it faces most.</summary>
    public static double LipShare(LipWalls walls, double x, double y) => walls.HasFlag(SideFacing(-x, -y)) ? 1 : 0;

    /// <summary>The side of the drawer a wall with this outward normal faces.</summary>
    public static LipWalls SideFacing(double x, double y) =>
        Math.Abs(x) >= Math.Abs(y) ? x < 0 ? LipWalls.Left : LipWalls.Right : y < 0 ? LipWalls.Front : LipWalls.Back;

    /// <summary>The free stretches for a partition at the given position, in drawer coordinates.</summary>
    public static List<(double Start, double End)> PartitionSpans(Bin bin, OrganizerProject project, PartitionOrientation orientation, double worldPosition)
    {
        double wall = bin.WallThickness(project);
        if (!bin.HasOutline)
            return orientation == PartitionOrientation.Vertical ? new() { (bin.Y + wall, bin.Y + bin.Depth - wall) } : new() { (bin.X + wall, bin.X + bin.Width - wall) };
        var polygon = InnerOutline(bin, project);
        if (polygon.Count < 3)
            return new();
        bool vertical = orientation == PartitionOrientation.Vertical;
        double Axis((double X, double Y) q) => vertical ? q.X : q.Y;
        double Along((double X, double Y) q) => vertical ? q.Y : q.X;
        var crossings = new List<double>();
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            double aAxis = Axis(a), bAxis = Axis(b);
            if ((aAxis <= worldPosition && worldPosition < bAxis) || (bAxis <= worldPosition && worldPosition < aAxis))
            {
                double t = (worldPosition - aAxis) / (bAxis - aAxis);
                crossings.Add(Along(a) + (Along(b) - Along(a)) * t);
            }
        }
        crossings = DistinctSorted(crossings);
        var spans = new List<(double Start, double End)>();
        for (int i = 0; i + 1 < crossings.Count; i += 2)
            if (crossings[i + 1] - crossings[i] > 2)
                spans.Add((crossings[i], crossings[i + 1]));
        return spans;
    }

    static Outline CompositeInnerOutline(Bin b, OrganizerProject p)
    {
        double wall = b.WallThickness(p);
        return Polygons.OffsetRoundedPolygon(CompositeOutline(b, p), CornerRadius(b, p), wall, minimumCornerEdge: wall * 2);
    }
    static Outline CompositeRoundedOutline(Bin b, OrganizerProject p)
    {
        double wall = b.WallThickness(p);
        return Polygons.RoundPolygon(CompositeOutline(b, p), CornerRadius(b, p), minimumCornerEdge: wall * 2);
    }

    /// <summary>Moves the selected walls of an outline sideways.</summary>
    public static Outline OffsetLipContour(IReadOnlyList<(double X, double Y)> polygon, double distance, LipWalls walls, bool outside)
    {
        if (polygon.Count < 3 || distance <= 0)
            return polygon.ToList();
        var result = new Outline(polygon.Count);
        int n = polygon.Count;
        double sign = outside ? 1 : -1;
        for (int i = 0; i < n; i++)
        {
            var prev = polygon[(i + n - 1) % n];
            var cur = polygon[i];
            var next = polygon[(i + 1) % n];
            double ax = cur.X - prev.X, ay = cur.Y - prev.Y, bx = next.X - cur.X, by = next.Y - cur.Y, la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
            if (la < 1e-8 || lb < 1e-8)
            {
                result.Add(cur);
                continue;
            }
            ax /= la;
            ay /= la;
            bx /= lb;
            by /= lb;
            double o1x = ay, o1y = -ax, o2x = by, o2y = -bx, denom = Math.Max(.05, 1 + o1x * o2x + o1y * o2y), onx = (o1x + o2x) / denom, ony = (o1y + o2y) / denom, nx = onx * sign, ny = ony * sign;
            double dx = (onx < 0 && walls.HasFlag(LipWalls.Left) || onx > 0 && walls.HasFlag(LipWalls.Right)) ? nx * distance : 0;
            double dy = (ony < 0 && walls.HasFlag(LipWalls.Front) || ony > 0 && walls.HasFlag(LipWalls.Back)) ? ny * distance : 0;
            result.Add((cur.X + dx, cur.Y + dy));
        }
        return result;
    }

    /// <summary>The edge of the lip of a merged or shaped bin, or an empty outline without a lip.</summary>
    public static Outline LipOutline(Bin b, OrganizerProject p)
    {
        if (b.IsShaped)
        {
            if (!b.HasLip) return new();
            var rings = Rings(b, p);
            return b.Lip == LipContour.Outside ? rings.OuterTop : rings.InnerTop;
        }
        if (!b.CompositeLipConfigured || !b.HasLip)
            return new();
        var outer = CompositeRoundedOutline(b, p);
        double width = b.EffectiveLipWidth(p);
        if (b.Lip == LipContour.Outside)
            return OffsetLipContour(outer, width, b.LipWalls, true);
        if (b.Lip != LipContour.Inside)
            return new();
        var inner = CompositeInnerOutline(b, p);
        return inner.Count > 2 ? OffsetLipContour(inner, width, b.LipWalls, false) : new();
    }
}
