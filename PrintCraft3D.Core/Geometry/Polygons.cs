namespace PrintCraft3D.Geometry;

/// <summary>Basic polygon helpers. See <see cref="Outlines"/> for offsetting, clipping and distances.</summary>
public static class Polygons
{
    public static double SignedArea(IReadOnlyList<(double X, double Y)> polygon)
    {
        double a = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            var n = polygon[(i + 1) % polygon.Count];
            a += polygon[i].X * n.Y - n.X * polygon[i].Y;
        }
        return a / 2;
    }
    public static double Area(IReadOnlyList<(double X, double Y)> polygon) => Math.Abs(SignedArea(polygon));
    public static Rect2 Bounds(IReadOnlyList<(double X, double Y)> polygon) => Rect2.Between((polygon.Min(q => q.X), polygon.Min(q => q.Y)), (polygon.Max(q => q.X), polygon.Max(q => q.Y)));

    /// <summary>
    /// Rounds the corners and moves the result inwards by <paramref name="inset"/>. Offsetting the source edges, rather than
    /// mitering every arc sample, avoids spikes at joins.
    /// </summary>
    public static Outline OffsetRoundedPolygon(IReadOnlyList<(double X, double Y)> polygon, double radius, double inset, int arcSegments = 8, bool roundConcave = true, double minimumCornerEdge = 0)
    {
        if (polygon.Count < 3)
            return new();
        var points = polygon.ToList();
        if (SignedArea(points) < 0)
            points.Reverse();
        var result = new Outline();
        int n = points.Count;
        for (int i = 0; i < n; i++)
        {
            var prev = points[(i + n - 1) % n];
            var cur = points[i];
            var next = points[(i + 1) % n];
            double ax = cur.X - prev.X, ay = cur.Y - prev.Y, bx = next.X - cur.X, by = next.Y - cur.Y, la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
            if (la < .01 || lb < .01)
                continue;
            ax /= la;
            ay /= la;
            bx /= lb;
            by /= lb;
            double turn = ax * by - ay * bx, n1x = -ay, n1y = ax, n2x = -by, n2y = bx, denom = Math.Max(.01, 1 + n1x * n2x + n1y * n2y);
            if (Math.Abs(turn) < 1e-5)
            {
                result.Add((cur.X + inset * n1x, cur.Y + inset * n1y));
                continue;
            }
            bool concave = turn < 0;
            // An arc of radius r starts r * tan(turn / 2) before the corner, which is r itself only at right angles.
            double tangent = Math.Sqrt(Math.Max(0, (1 - ax * bx - ay * by) / Math.Max(1e-9, 1 + ax * bx + ay * by)));
            double r = Math.Min(Math.Max(0, radius), Math.Min(la, lb) * .49 / tangent);
            if (Math.Min(la, lb) < minimumCornerEdge || concave && !roundConcave)
                r = 0;
            double cx = cur.X + Math.Sign(turn) * r * (n1x + n2x) / denom, cy = cur.Y + Math.Sign(turn) * r * (n1y + n2y) / denom;
            double ri = concave ? r + inset : Math.Max(0, r - inset);
            if (r < .01)
            {
                result.Add((cur.X + inset * (n1x + n2x) / denom, cur.Y + inset * (n1y + n2y) / denom));
                continue;
            }
            double sx = cur.X - ax * r * tangent, sy = cur.Y - ay * r * tangent, ex = cur.X + bx * r * tangent, ey = cur.Y + by * r * tangent, a0 = Math.Atan2(sy - cy, sx - cx), a1 = Math.Atan2(ey - cy, ex - cx), delta = a1 - a0;
            while (turn > 0 && delta < 0)
                delta += Math.PI * 2;
            while (turn < 0 && delta > 0)
                delta -= Math.PI * 2;
            int steps = Math.Max(2, (int)Math.Ceiling(arcSegments * Math.Abs(delta) / (Math.PI / 2)));
            if (ri < .01)
            {
                var corner = (cur.X + inset * (n1x + n2x) / denom, cur.Y + inset * (n1y + n2y) / denom);
                for (int k = 0; k <= steps; k++)
                    result.Add(corner);
                continue;
            }
            for (int k = 0; k <= steps; k++)
            {
                double a = a0 + delta * k / steps;
                result.Add((cx + ri * Math.Cos(a), cy + ri * Math.Sin(a)));
            }
        }
        return result.Count >= 3 ? result : new();
    }

    /// <summary>Rounds the corners.</summary>
    /// <param name="smoothTurn">Sine of the turn up to which a vertex counts as part of a curve and is kept.</param>
    public static Outline RoundPolygon(IReadOnlyList<(double X, double Y)> polygon, double radius, int arcSegments = 8, bool roundConcave = true, double minimumCornerEdge = 0, double smoothTurn = 1e-5)
    {
        if (polygon.Count < 3 || radius <= .01)
            return polygon.ToList();
        var result = new Outline();
        int n = polygon.Count;
        for (int i = 0; i < n; i++)
        {
            var prev = polygon[(i + n - 1) % n];
            var cur = polygon[i];
            var next = polygon[(i + 1) % n];
            double d1x = cur.X - prev.X, d1y = cur.Y - prev.Y, d2x = next.X - cur.X, d2y = next.Y - cur.Y, l1 = Math.Sqrt(d1x * d1x + d1y * d1y), l2 = Math.Sqrt(d2x * d2x + d2y * d2y);
            if (l1 < .01 || l2 < .01)
                continue;
            d1x /= l1;
            d1y /= l1;
            d2x /= l2;
            d2y /= l2;
            double turn = d1x * d2y - d1y * d2x, dot = d1x * d2x + d1y * d2y;
            if (dot > 0 && Math.Abs(turn) < smoothTurn || Math.Min(l1, l2) < minimumCornerEdge || (!roundConcave && turn < 0))
            {
                result.Add(cur);
                continue;
            }
            double tangent = Math.Sqrt(Math.Max(0, (1 - dot) / Math.Max(1e-9, 1 + dot)));
            double r = Math.Min(radius, Math.Min(l1, l2) * .49 / tangent), n1x = -d1y, n1y = d1x, n2x = -d2y, n2y = d2x, denom = Math.Max(.01, 1 + n1x * n2x + n1y * n2y);
            double cx = cur.X + Math.Sign(turn) * r * (n1x + n2x) / denom, cy = cur.Y + Math.Sign(turn) * r * (n1y + n2y) / denom;
            double sx = cur.X - d1x * r * tangent, sy = cur.Y - d1y * r * tangent, ex = cur.X + d2x * r * tangent, ey = cur.Y + d2y * r * tangent, a0 = Math.Atan2(sy - cy, sx - cx), a1 = Math.Atan2(ey - cy, ex - cx), delta = a1 - a0;
            while (turn > 0 && delta < 0)
                delta += Math.PI * 2;
            while (turn < 0 && delta > 0)
                delta -= Math.PI * 2;
            int steps = Math.Max(2, (int)Math.Ceiling(arcSegments * Math.Abs(delta) / (Math.PI / 2)));
            for (int k = 0; k <= steps; k++)
            {
                double a = a0 + delta * k / steps;
                result.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
            }
        }
        return result.Count >= 3 ? result : polygon.ToList();
    }

    public static Outline RemoveDuplicateVertices(IReadOnlyList<(double X, double Y)> polygon)
    {
        var result = new Outline();
        foreach (var point in polygon)
            if (result.Count == 0 || Math.Abs(point.X - result[^1].X) > .00001 || Math.Abs(point.Y - result[^1].Y) > .00001)
                result.Add(point);
        if (result.Count > 1 && Math.Abs(result[0].X - result[^1].X) < .00001 && Math.Abs(result[0].Y - result[^1].Y) < .00001)
            result.RemoveAt(result.Count - 1);
        return result;
    }

    /// <summary>Splits a counter-clockwise polygon into triangles of vertex indices.</summary>
    public static List<(int A, int B, int C)> Triangulate(IReadOnlyList<(double X, double Y)> polygon)
    {
        var result = new List<(int, int, int)>();
        if (polygon.Count < 3)
            return result;
        double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        var ids = Enumerable.Range(0, polygon.Count).ToList();
        bool Inside((double X, double Y) p, (double X, double Y) a, (double X, double Y) b, (double X, double Y) c)
        {
            double x = Cross(a, b, p), y = Cross(b, c, p), z = Cross(c, a, p);
            return x >= -1e-8 && y >= -1e-8 && z >= -1e-8;
        }
        int guard = 0;
        while (ids.Count > 3 && guard++ < polygon.Count * polygon.Count)
        {
            bool clipped = false;
            for (int pass = 0; pass < 4 && !clipped; pass++)
            for (int i = 0; i < ids.Count; i++)
            {
                int ia = ids[(i + ids.Count - 1) % ids.Count], ib = ids[i], ic = ids[(i + 1) % ids.Count];
                double turn = Cross(polygon[ia], polygon[ib], polygon[ic]);
                // Points on a straight line, and outlines that overlap by a hair, leave no proper ear. Then take the best there is:
                // a missing triangle would be a hole in the solid.
                if (pass switch { 0 => turn <= 1e-8, 1 => Math.Abs(turn) > 1e-4, 2 => turn <= 0, _ => false })
                    continue;
                bool contains = false;
                if (pass == 0)
                foreach (int q in ids)
                    if (q != ia && q != ib && q != ic && Inside(polygon[q], polygon[ia], polygon[ib], polygon[ic]))
                    {
                        contains = true;
                        break;
                    }
                if (contains)
                    continue;
                result.Add((ia, ib, ic));
                ids.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
                break;
        }
        if (ids.Count == 3)
            result.Add((ids[0], ids[1], ids[2]));
        return result;
    }
}
