using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Imaging;

/// <param name="Edge">In millimeters on the sheet, counter-clockwise.</param>
/// <param name="IsCut">It reaches the edge of the sheet, so a part of it may be missing.</param>
public sealed record FoundThing(Outline Edge, IReadOnlyList<Outline> Holes, bool IsCut);

/// <summary>Finds what lies on a sheet of white paper.</summary>
public static class ThingFinder
{
    /// <summary>What is this close to the edge of the sheet does not count, since the edge itself is dark.</summary>
    const double Margin = 1.5;
    /// <summary>Shadows are not darker than this part of the paper, and their color is not further off.</summary>
    const double Darkest = .5, Tinted = .035;
    /// <summary>How far blurred colors reach, in millimeters.</summary>
    const double Halo = 4;

    public static List<FoundThing> Find(SheetImage sheet, TraceSettings settings)
    {
        var (columns, rows, scale) = (sheet.Columns, sheet.Rows, sheet.Scale);
        var (light, color, red, blue) = Compared(sheet);
        var score = new float[light.Length];
        // Colors tell a thing from its shadow, so they count more than darkness. Shiny things can be brighter than the paper.
        for (int i = 0; i < score.Length; i++) score[i] = Math.Max(1.8f * color[i] - .05f, light[i] < 1 ? 1 - light[i] : (light[i] - 1) * 1.5f - .03f);
        score = Masks.Blurred(score, columns, rows, 1);

        var histogram = new long[256];
        foreach (float s in score) histogram[(int)Math.Clamp(s * 255, 0, 255)]++;
        // With shadows taken care of below, things that are hardly darker than the paper can be found too.
        double limit = Math.Clamp(Masks.Split(histogram) / 255.0, .12, settings.RemovesShadows ? .13 : .4) * Math.Pow(2, (50 - settings.Sensitivity) / 20);
        // Photos are saved with blurred colors, so bright things have a faint halo of their color. It does not count beside them.
        var soft = Masks.Blurred(light, columns, rows, 1);
        var tint = Tints(soft, red, blue, columns, rows, scale);
        var around = Highest(tint, columns, rows, Halo * scale);
        double pale = settings.RemovesShadows ? .045 * Math.Pow(2, (50 - settings.Sensitivity) / 20) : double.MaxValue;
        var mask = new bool[score.Length];
        for (int i = 0; i < mask.Length; i++) mask[i] = score[i] > limit && (1 - soft[i] > limit || soft[i] > 1 || tint[i] > .3 * around[i]) || soft[i] < .95 && tint[i] > Math.Max(pale, .3 * around[i]);
        if (settings.RemovesShadows) RemoveShadows(mask, soft, tint, around, columns, rows, scale);
        mask = Sharpened(Sharpened(mask, soft, tint, columns, rows, scale), soft, tint, columns, rows, scale);

        // What is behind the sheet is not a frame around everything.
        ClearBorder();
        mask = Masks.Closed(mask, columns, rows, .7 * scale);
        // Highlights on shiny things look like holes.
        double leastHole = settings.KeepsHoles ? 20 : double.MaxValue;
        foreach (var gap in Masks.Parts(Masks.Not(mask), columns, rows))
            if (gap.Count < leastHole * scale * scale && !gap.Any(i => i % columns == 0 || i % columns == columns - 1 || i < columns || i >= mask.Length - columns)) foreach (int i in gap) mask[i] = true;
        mask = Masks.Opened(mask, columns, rows, .5 * scale);
        foreach (var stroke in settings.Strokes) Paint(mask, stroke, columns, rows, scale);
        ClearBorder();

        // A little blur turns the steps between pixels into smooth edges.
        var even = Masks.Blurred(Masks.Blurred(Array.ConvertAll(mask, m => m ? 0f : 1f), columns, rows, 1), columns, rows, 1);
        double least = settings.LeastSize * settings.LeastSize * Math.PI / 4;
        var loops = Contours.Trace(even, columns, rows, .5).ConvertAll(loop => loop.ConvertAll(q => ((q.X + .5) / scale, (q.Y + .5) / scale)));
        var holes = loops.Where(o => Polygons.SignedArea(o) <= -4).Select(o => Outlines.Simplify(o, .05)).Where(o => o.Count >= 3).ToList();
        return loops.Where(o => Polygons.SignedArea(o) >= least).Select(o => Outlines.Simplify(o, .05)).OrderByDescending(Polygons.Area).Select(o =>
        {
            var area = Polygons.Bounds(o);
            const double near = Margin + .8;
            return new FoundThing(o, holes.Where(h => Outlines.Contains(o, h[0])).ToList(), area.X < near || area.Y < near || area.Right > sheet.Width - near || area.Bottom > sheet.Height - near);
        }).ToList();

        void ClearBorder()
        {
            int border = (int)Math.Ceiling(Margin * scale);
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++) if (x < border || y < border || x >= columns - border || y >= rows - border) mask[y * columns + x] = false;
        }
    }

    /// <summary>Every pixel compared with the paper around it: how bright it is, how far its color is off, and how much more red and blue it has than its brightness.</summary>
    static (float[] Light, float[] Color, float[] Red, float[] Blue) Compared(SheetImage sheet)
    {
        var (columns, rows) = (sheet.Columns, sheet.Rows);
        int tile = Math.Max(4, (int)(8 * sheet.Scale)), across = Math.Max(3, columns / tile), up = Math.Max(3, rows / tile);
        // The paper is the brighter part of every tile, unless a thing covers all of it.
        var tiles = Enumerable.Range(0, across * up).AsParallel().AsOrdered().Select(t =>
        {
            int x0 = t % across * columns / across, x1 = (t % across + 1) * columns / across, y0 = t / across * rows / up, y1 = (t / across + 1) * rows / up;
            var histograms = new int[3, 256];
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    for (int c = 0; c < 3; c++) histograms[c, sheet.Bytes[(y * columns + x) * 3 + c]]++;
            var values = new double[3];
            for (int c = 0; c < 3; c++)
            {
                int left = (int)((x1 - x0) * (y1 - y0) * .3), v = 255;
                while (v > 0 && (left -= histograms[c, v]) > 0) v--;
                values[c] = v;
            }
            return (X: (x0 + x1) / 2.0 / columns * 2 - 1, Y: (y0 + y1) / 2.0 / rows * 2 - 1, Values: values);
        }).ToList();
        // The light on the sheet changes slowly. Tiles that are much darker than the rest of it are covered.
        static double[] Terms(double x, double y) => new[] { 1, x, y, x * x, x * y, y * y };
        double brightest = tiles.Select(t => t.Values.Average()).OrderByDescending(v => v).ElementAt(tiles.Count / 10);
        var used = tiles.Where(t => t.Values.Average() >= .6 * brightest).ToList();
        var surface = new double[3][];
        for (int round = 0; round < 8; round++)
        {
            for (int c = 0; c < 3; c++) surface[c] = LeastSquares(used.Select(t => (Terms(t.X, t.Y), t.Values[c])).ToList());
            double At((double X, double Y, double[] Values) t) => surface.Average(s => Terms(t.X, t.Y).Zip(s).Sum(q => q.First * q.Second));
            var kept = tiles.Where(t => t.Values.Average() > .94 * At(t) && t.Values.Average() > .4 * brightest).ToList();
            if (kept.Count < 12 || kept.Count == used.Count) break;
            used = kept;
        }

        var light = new float[columns * rows];
        var (color, red, blue) = (new float[columns * rows], new float[columns * rows], new float[columns * rows]);
        Parallel.For(0, rows, y =>
        {
            for (int x = 0; x < columns; x++)
            {
                var terms = (X: (x + .5) / columns * 2 - 1, Y: (y + .5) / rows * 2 - 1);
                double sum = 0, low = double.MaxValue, high = 0, first = 0, last = 0;
                for (int c = 0; c < 3; c++)
                {
                    var s = surface[c];
                    double paper = Math.Max(20, s[0] + s[1] * terms.X + s[2] * terms.Y + s[3] * terms.X * terms.X + s[4] * terms.X * terms.Y + s[5] * terms.Y * terms.Y), part = sheet.Bytes[(y * columns + x) * 3 + c] / paper;
                    sum += part;
                    if (c == 0) first = part;
                    last = part;
                    (low, high) = (Math.Min(low, part), Math.Max(high, part));
                }
                (light[y * columns + x], color[y * columns + x]) = ((float)(sum / 3), (float)(high - low));
                double mean = Math.Max(.1, sum / 3);
                (red[y * columns + x], blue[y * columns + x]) = ((float)(last / mean - 1), (float)(first / mean - 1));
            }
        });
        return (light, color, red, blue);
    }

    static double[] LeastSquares(IReadOnlyList<(double[] Terms, double Value)> samples)
    {
        int n = samples[0].Terms.Length;
        var a = new double[n, n + 1];
        foreach (var (terms, value) in samples)
            for (int i = 0; i < n; i++)
            {
                for (int k = 0; k < n; k++) a[i, k] += terms[i] * terms[k];
                a[i, n] += terms[i] * value;
            }
        for (int c = 0; c < n; c++)
        {
            // Keeps terms small that the samples say nothing about.
            a[c, c] += 1e-6 * samples.Count;
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double f = a[r, c] / a[c, c];
                for (int k = c; k <= n; k++) a[r, k] -= f * a[c, k];
            }
        }
        return Enumerable.Range(0, n).Select(i => a[i, n] / a[i, i]).ToArray();
    }

    /// <summary>How much brightness changes from one side of a pixel to the other.</summary>
    static double Slope(float[] soft, int i, int columns, int rows, int half)
    {
        int x = i % columns, y = i / columns;
        double dx = soft[y * columns + Math.Min(columns - 1, x + half)] - soft[y * columns + Math.Max(0, x - half)], dy = soft[Math.Min(rows - 1, y + half) * columns + x] - soft[Math.Max(0, y - half) * columns + x];
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>How far the color of every pixel is from that of paper, in the light or in a shadow.</summary>
    /// <param name="soft">Brightness, slightly blurred.</param>
    static float[] Tints(float[] soft, float[] red, float[] blue, int columns, int rows, double scale)
    {
        int half = Math.Max(1, (int)Math.Round(.5 * scale));
        (red, blue) = (Masks.Blurred(red, columns, rows, 3), Masks.Blurred(blue, columns, rows, 3));
        // Shadows get their light from the sky or the walls, which gives them a color of their own. It is that of their soft beginning,
        // where the light changes slowly. On a pale thing it hardly changes at all.
        var begin = Enumerable.Range(0, soft.Length / 3).Select(i => 3 * i).Where(i => soft[i] is > .8f and < .93f && Slope(soft, i, columns, rows, half) is > .02 and < .08 && Math.Abs(red[i]) < .1 && Math.Abs(blue[i]) < .1).ToList();
        double Middle(float[] tone) => begin.Count < 200 ? 0 : begin.Select(i => tone[i] / (1 - soft[i])).OrderBy(v => v).ElementAt(begin.Count / 2);
        double warm = Middle(red), cold = Middle(blue);
        var result = new float[soft.Length];
        Parallel.For(0, rows, y =>
        {
            for (int i = y * columns; i < (y + 1) * columns; i++)
            {
                double r = red[i] - warm * (1 - soft[i]), b = blue[i] - cold * (1 - soft[i]), g = -r - b;
                result[i] = (float)(Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)));
            }
        });
        return result;
    }

    /// <summary>The highest value within some distance of every pixel.</summary>
    static float[] Highest(float[] values, int columns, int rows, double distance)
    {
        // Tiles are exact enough for this.
        int tile = Math.Max(1, (int)(distance / 3)), across = columns / tile + 1, up = rows / tile + 1;
        var tiles = new float[across * up];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++) tiles[y / tile * across + x / tile] = Math.Max(tiles[y / tile * across + x / tile], values[y * columns + x]);
        var wide = new float[tiles.Length];
        for (int y = 0; y < up; y++)
            for (int x = 0; x < across; x++)
                for (int v = Math.Max(0, y - 3); v <= Math.Min(up - 1, y + 3); v++)
                    for (int u = Math.Max(0, x - 3); u <= Math.Min(across - 1, x + 3); u++) wide[y * across + x] = Math.Max(wide[y * across + x], tiles[v * across + u]);
        var result = new float[values.Length];
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++) result[y * columns + x] = wide[y / tile * across + x / tile];
        return result;
    }

    /// <summary>
    /// Shadows begin softly and have the color of the paper. They are eaten away from outside, up to the first sharp edge, which is that of the thing.
    /// </summary>
    /// <param name="mask">What is darker than the paper. Loses the shadows.</param>
    static void RemoveShadows(bool[] mask, float[] soft, float[] tint, float[] around, int columns, int rows, double scale)
    {
        int half = Math.Max(1, (int)Math.Round(.5 * scale));
        var isSoft = new bool[mask.Length];
        Parallel.For(0, rows, y =>
        {
            for (int x = 0; x < columns; x++)
            {
                int i = y * columns + x;
                if (!mask[i])
                {
                    isSoft[i] = true;
                    continue;
                }
                isSoft[i] = tint[i] < Math.Max(Tinted, .18 * around[i]) && soft[i] > Darkest && Slope(soft, i, columns, rows, half) < .11;
            }
        });
        // Only ways that are wide enough count, so a faint spot in the edge of a thing does not let the inside be eaten.
        double way = .7 * scale;
        var wide = Masks.Shrunk(isSoft, columns, rows, way);
        var eaten = Masks.Grown(Masks.Reached(wide, Masks.Not(mask), columns, rows), columns, rows, way);
        for (int i = 0; i < mask.Length; i++) eaten[i] &= isSoft[i] && mask[i];
        for (int i = 0; i < mask.Length; i++) mask[i] &= !eaten[i];
    }

    /// <summary>
    /// Moves the edges to where they are exactly: halfway between what a thing looks like a little inside, and what is a little outside, which
    /// can be paper or a shadow. Brightness tells it best, since photos are saved with blurred colors. Those tell a thing from a shadow that is just as dark.
    /// </summary>
    static bool[] Sharpened(bool[] mask, float[] soft, float[] tint, int columns, int rows, double scale)
    {
        double reach = Math.Max(2, 1.2 * scale), beyond = reach + .3 * scale;
        var (outside, inside) = (Masks.Distances(Masks.Not(mask), columns, rows), Masks.Distances(mask, columns, rows));
        var even = Array.ConvertAll(mask, m => m ? 1f : 0f);
        for (int k = 0; k < 2; k++) even = Masks.Blurred(even, columns, rows, Math.Max(2, (int)(.8 * scale)));
        var result = (bool[])mask.Clone();
        Parallel.For(1, rows - 1, y =>
        {
            for (int x = 1; x < columns - 1; x++)
            {
                int i = y * columns + x;
                // Up to the edge, positive outside.
                double away = mask[i] ? -Math.Sqrt(outside[i]) : Math.Sqrt(inside[i]);
                if (Math.Abs(away) > reach) continue;
                double nx = even[i - 1] - even[i + 1], ny = even[i - columns] - even[i + columns], length = Math.Sqrt(nx * nx + ny * ny);
                if (length < 1e-6) continue;
                (nx, ny) = (nx / length, ny / length);
                float At(float[] values, double along) => values[Math.Clamp((int)Math.Round(y + ny * along), 0, rows - 1) * columns + Math.Clamp((int)Math.Round(x + nx * along), 0, columns - 1)];
                foreach (var (values, least) in new[] { (soft, .06), (tint, .02) })
                {
                    double own = At(values, -away - beyond), other = At(values, -away + beyond);
                    if (Math.Abs(own - other) < least) continue;
                    result[i] = Math.Abs(values[i] - own) < Math.Abs(values[i] - other);
                    break;
                }
            }
        });
        return result;
    }

    static void Paint(bool[] mask, Stroke stroke, int columns, int rows, double scale)
    {
        var points = TracedInset.ToOutline(stroke.Points).ConvertAll(q => (X: q.X * scale - .5, Y: q.Y * scale - .5));
        double radius = stroke.Width / 2 * scale;
        for (int k = 0; k < Math.Max(1, points.Count - 1); k++)
        {
            var (a, b) = (points[k], points[Math.Min(k + 1, points.Count - 1)]);
            int x0 = Math.Max(0, (int)(Math.Min(a.X, b.X) - radius)), x1 = Math.Min(columns - 1, (int)(Math.Max(a.X, b.X) + radius) + 1), y0 = Math.Max(0, (int)(Math.Min(a.Y, b.Y) - radius)), y1 = Math.Min(rows - 1, (int)(Math.Max(a.Y, b.Y) + radius) + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) if (Outlines.DistanceToSegment((x, y), a, b) <= radius) mask[y * columns + x] = stroke.IsAdded;
        }
    }
}
