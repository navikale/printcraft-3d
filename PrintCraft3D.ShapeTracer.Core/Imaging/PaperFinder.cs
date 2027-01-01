using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>Finds a white sheet in a photo.</summary>
public static class PaperFinder
{
    const int Small = 560;

    /// <summary>The corners as parts of the photo: top left, top right, bottom right, bottom left. Null if there is no sheet to be seen.</summary>
    public static double[]? Find(PhotoPixels photo)
    {
        int step = Math.Max(1, (int)Math.Ceiling(Math.Max(photo.Width, photo.Height) / (double)Small)), columns = photo.Width / step, rows = photo.Height / step;
        if (columns < 20 || rows < 20) return null;
        // White is high in all colors, so the lowest one tells it from anything colored or dark.
        var white = new float[columns * rows];
        Parallel.For(0, rows, y =>
        {
            for (int x = 0; x < columns; x++)
            {
                double b = 0, g = 0, r = 0;
                for (int j = 0; j < step; j++)
                    for (int i = 0; i < step; i++)
                    {
                        int at = ((y * step + j) * photo.Width + x * step + i) * 3;
                        (b, g, r) = (b + photo.Bytes[at], g + photo.Bytes[at + 1], r + photo.Bytes[at + 2]);
                    }
                white[y * columns + x] = (float)(Math.Min(b, Math.Min(g, r)) / (step * step));
            }
        });
        white = Masks.Blurred(white, columns, rows, 1);
        var histogram = new long[256];
        foreach (float w in white) histogram[(int)Math.Clamp(w, 0, 255)]++;
        int split = Masks.Split(histogram), upper = split + Masks.Split(histogram.Skip(split).ToList()), lower = Masks.Split(histogram.Take(split + 1).ToList());

        (double Score, List<(double X, double Y)>? Corners) best = (0, null);
        foreach (int limit in new[] { split, upper, (split + upper) / 2, (split + lower) / 2 }.Distinct())
        {
            var mask = Masks.Opened(Array.ConvertAll(white, w => w > limit), columns, rows, 2.5);
            var part = Masks.Parts(mask, columns, rows).MaxBy(p => p.Count);
            if (part is null || part.Count < .06 * mask.Length) continue;
            var hull = Hull(part.Select(i => (i % columns + .5, i / columns + .5)));
            if (hull.Count < 4 || Corners(hull) is not { } corners) continue;
            double area = Polygons.Area(corners), hullArea = Polygons.Area(hull), straight = Math.Min(hullArea / area, area / hullArea);
            // Things on the sheet leave holes in it, but its edges stay straight. A sheet that fills the photo is likely the table.
            double atEdge = corners.Count(c => c.X < 3 || c.Y < 3 || c.X > columns - 3 || c.Y > rows - 3) / 4.0;
            double score = Math.Pow(straight, 6) * Math.Sqrt(part.Count / hullArea) * (1 - .7 * atEdge) * Math.Pow(area / mask.Length, .25);
            if (score > best.Score) best = (score, corners);
        }
        if (best.Corners is null || best.Score < .25) return null;
        var found = best.Corners.ConvertAll(c => (c.X * step, c.Y * step));
        return Refined(photo, found, 1.8 * step + 2).SelectMany(c => new[] { c.X / photo.Width, c.Y / photo.Height }).ToArray();
    }

    /// <summary>The convex outline of points, clockwise as seen in the photo.</summary>
    internal static List<(double X, double Y)> Hull(IEnumerable<(double X, double Y)> points)
    {
        var sorted = points.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
        if (sorted.Count < 3) return sorted;
        static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        List<(double X, double Y)> Half(IEnumerable<(double X, double Y)> way)
        {
            var half = new List<(double X, double Y)>();
            foreach (var p in way)
            {
                while (half.Count >= 2 && Cross(half[^2], half[^1], p) <= 0) half.RemoveAt(half.Count - 1);
                half.Add(p);
            }
            half.RemoveAt(half.Count - 1);
            return half;
        }
        return Half(sorted).Concat(Half(Enumerable.Reverse(sorted))).ToList();
    }

    /// <summary>The largest quadrilateral with its corners on the hull, beginning at the top left.</summary>
    static List<(double X, double Y)>? Corners(List<(double X, double Y)> hull)
    {
        // Corners that are nearly straight cannot be corners of the sheet. Those that cut off least go first.
        var points = hull.ToList();
        while (points.Count > 28)
            points.RemoveAt(Enumerable.Range(0, points.Count).MinBy(i => Polygons.Area(new[] { points[(i + points.Count - 1) % points.Count], points[i], points[(i + 1) % points.Count] })));
        int n = points.Count;
        double most = 0;
        List<(double X, double Y)>? best = null;
        for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
                for (int c = b + 1; c < n; c++)
                    for (int d = c + 1; d < n; d++)
                    {
                        double area = Math.Abs((points[c].X - points[a].X) * (points[d].Y - points[b].Y) - (points[c].Y - points[a].Y) * (points[d].X - points[b].X)) / 2;
                        if (area > most) (most, best) = (area, new() { points[a], points[b], points[c], points[d] });
                    }
        if (best is null) return null;
        int first = Enumerable.Range(0, 4).MinBy(i => best[i].X + best[i].Y);
        return Enumerable.Range(0, 4).Select(i => best[(first + i) % 4]).ToList();
    }

    /// <summary>Puts lines through the places where the photo gets darkest along each side, and corners where the lines meet.</summary>
    static List<(double X, double Y)> Refined(PhotoPixels photo, List<(double X, double Y)> corners, double reach)
    {
        double White(double x, double y)
        {
            int at = (Math.Clamp((int)y, 0, photo.Height - 1) * photo.Width + Math.Clamp((int)x, 0, photo.Width - 1)) * 3;
            return Math.Min(photo.Bytes[at], Math.Min(photo.Bytes[at + 1], photo.Bytes[at + 2]));
        }
        var lines = Enumerable.Range(0, 4).Select(side =>
        {
            var (a, b) = (corners[side], corners[(side + 1) % 4]);
            double length = Outlines.Length(a, b), ux = (b.X - a.X) / length, uy = (b.Y - a.Y) / length;
            // Clockwise as seen in the photo, so the sheet is on the side of (-uy, ux).
            var found = new List<(double X, double Y)>();
            const int samples = 90;
            for (int i = 0; i < samples; i++)
            {
                double t = length * (.05 + .9 * i / (samples - 1)), x = a.X + ux * t, y = a.Y + uy * t;
                int half = (int)Math.Ceiling(reach);
                double Across(int k) => Enumerable.Range(-2, 5).Average(s => White(x - uy * k + ux * s, y + ux * k + uy * s));
                var values = Enumerable.Range(-half - 2, 2 * half + 5).Select(Across).ToArray();
                var rise = Enumerable.Range(2, 2 * half + 1).Select(k => values[k + 1] + values[k + 2] - values[k - 1] - values[k - 2]).ToArray();
                int peak = Array.IndexOf(rise, rise.Max());
                if (rise[peak] < 24) continue;
                double offset = peak - half;
                if (peak > 0 && peak < rise.Length - 1 && rise[peak - 1] + rise[peak + 1] - 2 * rise[peak] is var bend && bend < -1e-6) offset += (rise[peak - 1] - rise[peak + 1]) / (2 * bend);
                // Pixels count from their middle.
                found.Add((x - uy * offset, y + ux * offset));
            }
            if (found.Count < samples / 4) return (At: (X: a.X, Y: a.Y), Along: (X: ux, Y: uy));
            return Line(found);
        }).ToList();
        return Enumerable.Range(0, 4).Select(i =>
        {
            var ((p, u), (q, v)) = (lines[(i + 3) % 4], lines[i]);
            double cross = u.X * v.Y - u.Y * v.X;
            if (Math.Abs(cross) < .05) return corners[i];
            double t = ((q.X - p.X) * v.Y - (q.Y - p.Y) * v.X) / cross;
            (double X, double Y) meet = (p.X + u.X * t, p.Y + u.Y * t);
            return Outlines.Length(meet, corners[i]) < 6 * reach ? meet : corners[i];
        }).ToList();
    }

    /// <summary>The line closest to most of the points. Those far from it, as where a thing covers the edge, do not count.</summary>
    static ((double X, double Y) At, (double X, double Y) Along) Line(List<(double X, double Y)> points)
    {
        var kept = points;
        for (int round = 0; ; round++)
        {
            var (at, along) = Fits.Line(kept);
            double Away((double X, double Y) q) => Math.Abs((q.X - at.X) * along.Y - (q.Y - at.Y) * along.X);
            if (round == 6) return (at, along);
            double limit = Math.Max(.6, 2.2 * points.Select(Away).OrderBy(d => d).ElementAt(points.Count / 2));
            kept = points.Where(q => Away(q) <= limit).ToList();
        }
    }
}
