namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>Operations on black and white images, stored row by row.</summary>
static class Masks
{
    /// <summary>The squared distance of every pixel to the nearest one that is set.</summary>
    public static float[] Distances(bool[] mask, int columns, int rows)
    {
        const float far = 1e12f;
        var result = new float[mask.Length];
        // First down every column, then along the rows over the lower envelope of parabolas.
        Parallel.For(0, columns, x =>
        {
            float d = far;
            for (int y = 0, i = x; y < rows; y++, i += columns) result[i] = d = mask[i] ? 0 : d >= far ? far : d + 1;
            d = far;
            for (int y = rows - 1, i = y * columns + x; y >= 0; y--, i -= columns)
            {
                d = mask[i] ? 0 : d >= far ? far : d + 1;
                float nearest = Math.Min(result[i], d);
                result[i] = nearest >= far ? far : nearest * nearest;
            }
        });
        Parallel.For(0, rows, () => (Line: new float[columns], At: new int[columns], From: new double[columns + 1]), (y, _, w) =>
        {
            int start = y * columns, count = 0;
            Array.Copy(result, start, w.Line, 0, columns);
            for (int x = 0; x < columns; x++)
            {
                if (w.Line[x] >= far) continue;
                double from = double.NegativeInfinity;
                while (count > 0)
                {
                    int other = w.At[count - 1];
                    from = (w.Line[x] + (double)x * x - w.Line[other] - (double)other * other) / (2.0 * (x - other));
                    if (from > w.From[count - 1]) break;
                    count--;
                    from = double.NegativeInfinity;
                }
                (w.At[count], w.From[count]) = (x, from);
                count++;
            }
            if (count == 0) return w;
            for (int x = 0, k = 0; x < columns; x++)
            {
                while (k + 1 < count && w.From[k + 1] <= x) k++;
                float dx = x - w.At[k];
                result[start + x] = dx * dx + w.Line[w.At[k]];
            }
            return w;
        }, _ => { });
        return result;
    }

    public static bool[] Not(bool[] mask) => Array.ConvertAll(mask, m => !m);

    public static bool[] Grown(bool[] mask, int columns, int rows, double by) => Array.ConvertAll(Distances(mask, columns, rows), d => d <= by * by);
    public static bool[] Shrunk(bool[] mask, int columns, int rows, double by) => Array.ConvertAll(Distances(Not(mask), columns, rows), d => d > by * by);
    /// <summary>Closes gaps up to twice the radius.</summary>
    public static bool[] Closed(bool[] mask, int columns, int rows, double radius) => Shrunk(Grown(mask, columns, rows, radius), columns, rows, radius);
    /// <summary>Takes away what is thinner than twice the radius.</summary>
    public static bool[] Opened(bool[] mask, int columns, int rows, double radius) => Grown(Shrunk(mask, columns, rows, radius), columns, rows, radius);

    /// <summary>Everything that hangs together with a set pixel of the seed, within the mask.</summary>
    public static bool[] Reached(bool[] mask, bool[] seed, int columns, int rows)
    {
        var result = new bool[mask.Length];
        var open = new Stack<int>();
        void Visit(int i)
        {
            if (!mask[i] || result[i]) return;
            result[i] = true;
            open.Push(i);
        }
        for (int i = 0; i < seed.Length; i++) if (seed[i]) Visit(i);
        while (open.TryPop(out int i))
        {
            int x = i % columns;
            if (x > 0) Visit(i - 1);
            if (x < columns - 1) Visit(i + 1);
            if (i >= columns) Visit(i - columns);
            if (i < mask.Length - columns) Visit(i + columns);
        }
        return result;
    }

    /// <summary>The pixels that hang together, area by area.</summary>
    public static List<List<int>> Parts(bool[] mask, int columns, int rows)
    {
        var (result, seen) = (new List<List<int>>(), new bool[mask.Length]);
        for (int start = 0; start < mask.Length; start++)
        {
            if (!mask[start] || seen[start]) continue;
            var part = new List<int> { start };
            seen[start] = true;
            for (int k = 0; k < part.Count; k++)
            {
                int i = part[k], x = i % columns;
                void Visit(int j)
                {
                    if (!mask[j] || seen[j]) return;
                    seen[j] = true;
                    part.Add(j);
                }
                if (x > 0) Visit(i - 1);
                if (x < columns - 1) Visit(i + 1);
                if (i >= columns) Visit(i - columns);
                if (i < mask.Length - columns) Visit(i + columns);
            }
            result.Add(part);
        }
        return result;
    }

    /// <summary>The mean of a square around every pixel.</summary>
    public static float[] Blurred(float[] values, int columns, int rows, int radius)
    {
        var between = new float[values.Length];
        var result = new float[values.Length];
        Parallel.For(0, rows, y =>
        {
            int start = y * columns;
            double sum = 0;
            for (int k = -radius; k <= radius; k++) sum += values[start + Math.Clamp(k, 0, columns - 1)];
            for (int x = 0; x < columns; x++)
            {
                between[start + x] = (float)(sum / (2 * radius + 1));
                sum += values[start + Math.Min(columns - 1, x + radius + 1)] - values[start + Math.Max(0, x - radius)];
            }
        });
        Parallel.For(0, columns, x =>
        {
            double sum = 0;
            for (int k = -radius; k <= radius; k++) sum += between[Math.Clamp(k, 0, rows - 1) * columns + x];
            for (int y = 0; y < rows; y++)
            {
                result[y * columns + x] = (float)(sum / (2 * radius + 1));
                sum += between[Math.Min(rows - 1, y + radius + 1) * columns + x] - between[Math.Max(0, y - radius) * columns + x];
            }
        });
        return result;
    }

    /// <summary>The value that best splits a histogram in two groups, as its index.</summary>
    public static int Split(IReadOnlyList<long> histogram)
    {
        double total = histogram.Sum(), all = histogram.Select((n, i) => (double)n * i).Sum(), below = 0, sum = 0, most = -1;
        int from = 0, to = 0;
        for (int i = 0; i < histogram.Count - 1; i++)
        {
            below += histogram[i];
            sum += (double)histogram[i] * i;
            if (below == 0 || below == total) continue;
            double difference = sum / below - (all - sum) / (total - below), between = below * (total - below) * difference * difference;
            // Any value within an empty stretch is as good, so its middle is taken.
            if (between > most * (1 + 1e-9)) (most, from, to) = (between, i, i);
            else if (between >= most * (1 - 1e-9)) to = i;
        }
        return (from + to) / 2;
    }
}
