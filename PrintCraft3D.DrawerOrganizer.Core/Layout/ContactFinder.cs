namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>
/// Finds positions where a bin touches slanted or curved walls and neighbors. Those have no fixed coordinates to snap to, so the
/// bin is moved until it meets something.
/// </summary>
public static class ContactFinder
{
    const double Step = 1.25, Precision = .002;
    static readonly (double X, double Y)[] Sides = { (-1, 0), (1, 0), (0, -1), (0, 1) };

    /// <summary>The closest allowed position, if there is one within reach.</summary>
    public static (double X, double Y)? Nearest(double x, double y, double reach, Func<double, double, bool> allowed)
    {
        if (allowed(x, y)) return (x, y);
        for (double radius = Step; radius <= reach; radius += Math.Max(Step, radius * .08))
        {
            (double X, double Y)? best = null;
            double bestDistance = double.PositiveInfinity;
            for (int i = 0; i < 24; i++)
            {
                double a = i * Math.PI / 12, dx = Math.Cos(a), dy = Math.Sin(a);
                if (!allowed(x + dx * radius, y + dy * radius)) continue;
                double low = 0, high = radius;
                while (high - low > Precision)
                {
                    double middle = (low + high) / 2;
                    if (allowed(x + dx * middle, y + dy * middle)) high = middle;
                    else low = middle;
                }
                if (high < bestDistance) (best, bestDistance) = ((x + dx * high, y + dy * high), high);
            }
            if (best is not null) return best;
        }
        return null;
    }

    /// <summary>The nearest allowed position, and those reached from there by sliding to a side and then into the corner.</summary>
    public static List<(double X, double Y)> Around(double x, double y, double reach, bool slide, Func<double, double, bool> allowed)
    {
        var result = new List<(double X, double Y)>();
        if (Nearest(x, y, reach, allowed) is not { } start) return result;
        result.Add(start);
        if (!slide) return result;
        foreach (var side in Sides)
        {
            if (Slide(start, side, reach, allowed) is not { } contact) continue;
            result.Add(contact);
            foreach (var next in Sides.Where(s => s.X * side.X + s.Y * side.Y == 0))
                if (Slide(contact, next, reach, allowed) is { } corner) result.Add(corner);
        }
        return result;
    }

    /// <summary>Moves until something is in the way, or returns null if nothing is within reach.</summary>
    static (double X, double Y)? Slide((double X, double Y) from, (double X, double Y) side, double reach, Func<double, double, bool> allowed)
    {
        bool Allowed(double distance) => allowed(from.X + side.X * distance, from.Y + side.Y * distance);
        double low = 0, high = Step;
        for (; Allowed(high); high += Step)
        {
            if (high >= reach) return null;
            low = high;
        }
        while (high - low > Precision)
        {
            double middle = (low + high) / 2;
            if (Allowed(middle)) low = middle;
            else high = middle;
        }
        return (from.X + side.X * low, from.Y + side.Y * low);
    }
}
