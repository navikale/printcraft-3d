namespace PrintCraft3D.Geometry;

/// <summary>Follows the lines along which a grid of values crosses a level.</summary>
public static class Contours
{
    /// <summary>Closed loops around everything below the level, with that on their left. Loops never touch each other.</summary>
    /// <param name="values">Row by row. The border counts as above the level, so every loop is closed.</param>
    /// <returns>Loops in units of the grid.</returns>
    public static List<Outline> Trace(float[] values, int columns, int rows, double level)
    {
        // Every crossing is on an edge of the grid: 2 * node for the edge to the right of a node, and 2 * node + 1 for the one above it.
        var next = new Dictionary<int, int>();
        var edges = new int[4];
        var inside = new bool[4];
        double Value(int x, int y) => x == 0 || y == 0 || x == columns - 1 || y == rows - 1 ? Math.Max(values[y * columns + x], level + 1e-3) : values[y * columns + x];
        for (int y = 0; y + 1 < rows; y++)
            for (int x = 0; x + 1 < columns; x++)
            {
                (inside[0], inside[1], inside[2], inside[3]) = (Value(x, y) < level, Value(x + 1, y) < level, Value(x + 1, y + 1) < level, Value(x, y + 1) < level);
                if (inside[0] == inside[1] && inside[1] == inside[2] && inside[2] == inside[3]) continue;
                int node = y * columns + x;
                (edges[0], edges[1], edges[2], edges[3]) = (2 * node, 2 * (node + 1) + 1, 2 * (node + columns), 2 * node + 1);
                // Where opposite corners are alike, the middle decides if they hang together.
                bool isJoined = inside[0] == inside[2] && inside[1] == inside[3] && (Value(x, y) + Value(x + 1, y) + Value(x + 1, y + 1) + Value(x, y + 1)) / 4 < level;
                for (int k = 0; k < 4; k++)
                {
                    if (!inside[k] || inside[(k + 1) % 4]) continue;
                    // The loop leaves the inside here, and comes back at the next crossing or at the one before.
                    for (int i = 1; i < 4; i++)
                    {
                        int e = isJoined ? (k + i) % 4 : (k + 4 - i) % 4;
                        if (inside[e] || !inside[(e + 1) % 4]) continue;
                        next[edges[k]] = edges[e];
                        break;
                    }
                }
            }

        var result = new List<Outline>();
        while (next.Count > 0)
        {
            int first = next.Keys.First();
            var loop = new Outline();
            for (int e = first; next.Remove(e, out int following); e = following) loop.Add(Crossing(e));
            if (loop.Count >= 3) result.Add(loop);
        }
        return result;

        (double X, double Y) Crossing(int edge)
        {
            int node = edge / 2, x = node % columns, y = node / columns;
            bool isUp = edge % 2 == 1;
            double a = Value(x, y), b = isUp ? Value(x, y + 1) : Value(x + 1, y), t = Math.Clamp((level - a) / (b - a), .005, .995);
            return isUp ? (x, y + t) : (x + t, y);
        }
    }
}

/// <summary>
/// The distance to the edge of an area on a grid, negative inside. Growing, shrinking and joining areas of any shape is safe with it,
/// because the results are never made of edges that cross.
/// </summary>
public sealed class DistanceField
{
    public const double Step = .4;

    /// <summary>Column and row of the first node. All fields have their nodes in the same places.</summary>
    public int Left { get; }
    public int Bottom { get; }
    public int Columns { get; }
    public int Rows { get; }
    /// <summary>Row by row, from below.</summary>
    public float[] Values { get; }

    public DistanceField(Rect2 area, float value)
    {
        (Left, Bottom) = ((int)Math.Floor(area.X / Step), (int)Math.Floor(area.Y / Step));
        (Columns, Rows) = ((int)Math.Ceiling(area.Right / Step) - Left + 1, (int)Math.Ceiling(area.Bottom / Step) - Bottom + 1);
        Values = new float[Columns * Rows];
        Array.Fill(Values, value);
    }

    /// <summary>Where a node is.</summary>
    public (double X, double Y) At(int column, int row) => ((Left + column) * Step, (Bottom + row) * Step);

    /// <param name="loops">Areas and their holes: whatever is within an odd number of loops is inside.</param>
    /// <param name="band">Distances are exact up to this one, and not larger.</param>
    public static DistanceField Of(IReadOnlyList<Outline> loops, double band)
    {
        var field = new DistanceField(Polygons.Bounds(loops.SelectMany(o => o).ToList()).Inflate(band + 2 * Step), (float)band);
        var (values, columns, rows) = (field.Values, field.Columns, field.Rows);
        foreach (var loop in loops)
            for (int i = 0; i < loop.Count; i++)
            {
                var (a, b) = (loop[i], loop[(i + 1) % loop.Count]);
                // Pieces keep the area to look at small for lines that are not upright or level.
                int pieces = Math.Max(1, (int)Math.Ceiling(Outlines.Length(a, b) / 12));
                for (int k = 0; k < pieces; k++)
                {
                    (double X, double Y) p = (a.X + (b.X - a.X) * k / pieces, a.Y + (b.Y - a.Y) * k / pieces), q = (a.X + (b.X - a.X) * (k + 1) / pieces, a.Y + (b.Y - a.Y) * (k + 1) / pieces);
                    int x0 = Math.Max(0, (int)Math.Floor((Math.Min(p.X, q.X) - band) / Step) - field.Left), x1 = Math.Min(columns - 1, (int)Math.Ceiling((Math.Max(p.X, q.X) + band) / Step) - field.Left);
                    int y0 = Math.Max(0, (int)Math.Floor((Math.Min(p.Y, q.Y) - band) / Step) - field.Bottom), y1 = Math.Min(rows - 1, (int)Math.Ceiling((Math.Max(p.Y, q.Y) + band) / Step) - field.Bottom);
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float distance = (float)Outlines.DistanceToSegment(field.At(x, y), p, q);
                            if (distance < values[y * columns + x]) values[y * columns + x] = distance;
                        }
                }
            }

        var crossings = new List<double>();
        for (int y = 0; y < rows; y++)
        {
            double height = (field.Bottom + y) * Step;
            crossings.Clear();
            foreach (var loop in loops)
                for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
                {
                    var (a, b) = (loop[i], loop[j]);
                    if (a.Y > height != b.Y > height) crossings.Add((b.X - a.X) * (height - a.Y) / (b.Y - a.Y) + a.X);
                }
            crossings.Sort();
            for (int i = 0; i + 1 < crossings.Count; i += 2)
                for (int x = Math.Max(0, (int)Math.Ceiling(crossings[i] / Step) - field.Left); x < columns && (field.Left + x) * Step < crossings[i + 1]; x++) values[y * columns + x] = -values[y * columns + x];
        }
        return field;
    }

    /// <summary>The distance at any place. Outside of the grid it is that of its nearest node.</summary>
    public double Distance((double X, double Y) q)
    {
        double x = Math.Clamp(q.X / Step - Left, 0, Columns - 1.001), y = Math.Clamp(q.Y / Step - Bottom, 0, Rows - 1.001);
        int i = (int)x, j = (int)y, node = j * Columns + i;
        double u = x - i, v = y - j;
        return (Values[node] * (1 - u) + Values[node + 1] * u) * (1 - v) + (Values[node + Columns] * (1 - u) + Values[node + Columns + 1] * u) * v;
    }

    /// <summary>The edges of everything nearer than a distance: areas counter-clockwise, and holes in them clockwise.</summary>
    /// <param name="tolerance">How far the result may be from the exact line, for fewer points.</param>
    /// <param name="least">Loops with a smaller area are left out.</param>
    public List<Outline> Contour(double distance, double tolerance = .02, double least = 3) => Contours.Trace(Values, Columns, Rows, distance).ConvertAll(loop => loop.ConvertAll(q => ((Left + q.X) * Step, (Bottom + q.Y) * Step)))
        .Where(loop => Polygons.Area(loop) >= least).Select(loop =>
        {
            bool isHole = Polygons.SignedArea(loop) < 0;
            var simple = Outlines.Simplify(loop, tolerance);
            if (isHole) simple.Reverse();
            return simple;
        }).Where(loop => loop.Count >= 3).ToList();

    /// <summary>Makes areas larger, or smaller for a negative distance. Holes shrink while the area grows.</summary>
    public static List<Outline> Grown(IReadOnlyList<Outline> loops, double by) => loops.Count == 0 ? new() : Of(loops, Math.Abs(by) + 2 * Step).Contour(by);

    /// <summary>Closes gaps and notches that are narrower than a width.</summary>
    public static List<Outline> Closed(IReadOnlyList<Outline> loops, double width) => width < .1 ? loops.ToList() : Grown(Grown(loops, width / 2), -width / 2);
}
