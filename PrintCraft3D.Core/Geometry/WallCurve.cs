namespace PrintCraft3D.Geometry;

/// <summary>
/// A smooth way around an upright wall, for labels that follow its shape. It bridges hollows, so that a plate on it can
/// slide in from above.
/// </summary>
public sealed class WallCurve
{
    readonly List<(double Way, double X, double Y, double NormalX, double NormalY)> stations = new();
    readonly double length, start;

    /// <param name="points">Places on the wall, in any order.</param>
    /// <param name="gap">Distance to the outermost places.</param>
    /// <param name="center">A place within the wall.</param>
    /// <param name="direction">Angle from the center to where the way begins.</param>
    public WallCurve(IEnumerable<(double X, double Y)> points, double gap, (double X, double Y) center, double direction)
    {
        const double finest = Math.PI / 60;
        var hull = Hull(points);
        double Angle(int i) => Math.Atan2(-(hull[(i + 1) % hull.Count].X - hull[i % hull.Count].X), hull[(i + 1) % hull.Count].Y - hull[i % hull.Count].Y);
        for (int i = 0; i < hull.Count; i++)
        {
            double from = Angle(i + hull.Count - 1), turn = Angle(i) - from;
            turn -= 2 * Math.PI * Math.Floor(turn / (2 * Math.PI));
            int pieces = Math.Max(1, (int)Math.Ceiling(turn / finest));
            for (int k = 0; k <= pieces; k++)
            {
                var (y, x) = Math.SinCos(from + turn * k / pieces);
                Add(hull[i].X + gap * x, hull[i].Y + gap * y, x, y);
            }
        }
        var (_, firstX, firstY, normalX, normalY) = stations[0];
        Add(firstX, firstY, normalX, normalY);
        length = stations[^1].Way;

        // Where the ray from the center leaves
        var (sin, cos) = Math.SinCos(direction);
        double Side(double x, double y) => (y - center.Y) * cos - (x - center.X) * sin;
        for (int i = 0; i + 1 < stations.Count; i++)
        {
            var (a, b) = (stations[i], stations[i + 1]);
            double before = Side(a.X, a.Y), after = Side(b.X, b.Y);
            if (before > 0 || after <= 0 || (a.X - center.X) * cos + (a.Y - center.Y) * sin < 0) continue;
            start = a.Way + (b.Way - a.Way) * before / (before - after);
            break;
        }

        void Add(double x, double y, double normalX, double normalY) =>
            stations.Add((stations.Count == 0 ? 0 : stations[^1].Way + Math.Sqrt((x - stations[^1].X) * (x - stations[^1].X) + (y - stations[^1].Y) * (y - stations[^1].Y)), x, y, normalX, normalY));
    }

    /// <summary>A place on the way, counted counterclockwise from the start, and a distance outwards.</summary>
    public (double X, double Y) At(double way, double outwards)
    {
        double at = start + way;
        at -= length * Math.Floor(at / length);
        int low = 0, high = stations.Count - 1;
        while (high - low > 1)
        {
            int middle = (low + high) / 2;
            if (stations[middle].Way <= at) low = middle; else high = middle;
        }
        var (a, b) = (stations[low], stations[high]);
        double share = b.Way - a.Way < 1e-9 ? 0 : (at - a.Way) / (b.Way - a.Way), x = a.NormalX + (b.NormalX - a.NormalX) * share, y = a.NormalY + (b.NormalY - a.NormalY) * share, size = Math.Sqrt(x * x + y * y);
        return (a.X + (b.X - a.X) * share + x / size * outwards, a.Y + (b.Y - a.Y) * share + y / size * outwards);
    }

    /// <summary>True if there is no bend between two places.</summary>
    public bool IsStraight(double from, double to)
    {
        var (a, b, c, d) = (At(from, 0), At(from, 1), At(to, 0), At(to, 1));
        return (b.X - a.X) * (d.X - c.X) + (b.Y - a.Y) * (d.Y - c.Y) > .9999;
    }

    static List<(double X, double Y)> Hull(IEnumerable<(double X, double Y)> points)
    {
        var sorted = points.OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
        var result = new List<(double X, double Y)>();
        foreach (var half in new[] { sorted, Enumerable.Reverse(sorted).ToList() })
        {
            int first = result.Count;
            foreach (var q in half)
            {
                while (result.Count >= first + 2)
                {
                    var (a, b) = (result[^2], result[^1]);
                    if ((b.X - a.X) * (q.Y - a.Y) - (b.Y - a.Y) * (q.X - a.X) > 1e-9) break;
                    result.RemoveAt(result.Count - 1);
                }
                result.Add(q);
            }
            result.RemoveAt(result.Count - 1);
        }
        return result;
    }
}
