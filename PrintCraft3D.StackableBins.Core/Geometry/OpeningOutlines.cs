using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>Outlines of openings and holes, drawn on the outside of a wall.</summary>
static class OpeningOutlines
{
    /// <summary>The edge of a notch, from its upper right end down and up again to the left one.</summary>
    public static Outline Notch(OpeningShape shape, double left, double right, double bottom, double rimStart, double top)
    {
        double width = right - left, middle = (left + right) / 2;
        var path = new Outline { (right, top) };
        switch (shape)
        {
            case OpeningShape.SlopedNotch:
                path.AddRange(new[] { (right, rimStart), (middle + width * .3, bottom), (middle - width * .3, bottom), (left, rimStart) });
                break;
            case OpeningShape.FingerNotch:
                double height = Math.Min(width / 2, rimStart - bottom);
                for (int i = 0; i <= 20; i++) path.Add((middle + width / 2 * Math.Cos(Math.PI * i / 20), bottom + height - height * Math.Sin(Math.PI * i / 20)));
                break;
            default:
                double r = Math.Min(6, Math.Min(width / 2, rimStart - bottom) * .9);
                for (int i = 0; i <= 6; i++) path.Add((right - r + r * Math.Cos(Math.PI / 12 * i), bottom + r - r * Math.Sin(Math.PI / 12 * i)));
                for (int i = 6; i >= 0; i--) path.Add((left + r - r * Math.Cos(Math.PI / 12 * i), bottom + r - r * Math.Sin(Math.PI / 12 * i)));
                break;
        }
        path.Add((left, top));
        return Polygons.RemoveDuplicateVertices(path);
    }

    public static Outline RoundedRectangle(Rect2 r, double radius)
    {
        radius = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        var result = new Outline();
        foreach (var (x, y, start) in new[] { (r.Right - radius, r.Y + radius, -90), (r.Right - radius, r.Bottom - radius, 0), (r.X + radius, r.Bottom - radius, 90), (r.X + radius, r.Y + radius, 180) })
            for (int i = 0; i <= 8; i++)
            {
                double a = (start + 90.0 * i / 8) * Math.PI / 180;
                result.Add((x + radius * Math.Cos(a), y + radius * Math.Sin(a)));
            }
        return Polygons.RemoveDuplicateVertices(result);
    }
}

/// <summary>Fills an area with holes.</summary>
static class HolePatterns
{
    const int MaximumHoles = 1500;

    /// <param name="isFree">Tells whether a hole may be made in the given bounds.</param>
    public static List<Outline> Fill(Rect2 area, Perforation p, Func<Rect2, bool> isFree)
    {
        var holes = new List<Outline>();
        if (area.Width <= 0 || area.Height <= 0) return holes;
        double size = p.Size, web = p.Web;
        // Many tiny holes would take a slicer very long, so they get larger instead.
        double estimate = area.Width * area.Height / ((size + web) * (size + web) * (p.Pattern == HolePattern.Slot ? 4 : 1));
        if (estimate > MaximumHoles) (size, web) = (size * Math.Sqrt(estimate / MaximumHoles), web * Math.Sqrt(estimate / MaximumHoles));

        double length = p.Pattern == HolePattern.Slot ? Math.Min(size * 4, area.Height) : size;
        var (across, up, staggered) = p.Pattern switch
        {
            HolePattern.Slot => (size + web, length + web, false),
            HolePattern.Diamond => (size + web * Math.Sqrt(2), (size + web * Math.Sqrt(2)) / 2, true),
            _ => (size + web, (size + web) * Math.Sqrt(3) / 2, true)
        };
        // A hexagon stands on its tip, which prints without support, and is a little higher than wide.
        double height = p.Pattern == HolePattern.Hexagon ? size * 2 / Math.Sqrt(3) : length;
        if (length < size || height > area.Height || size > area.Width) return holes;
        int rows = (int)((area.Height - height) / up + 1e-6) + 1;
        double middleX = area.X + area.Width / 2, middleY = area.Y + area.Height / 2;
        for (int row = 0; row < rows; row++)
        {
            double y = middleY + (row - (rows - 1) / 2.0) * up;
            bool shifted = staggered && row % 2 == 1;
            int half = (int)((area.Width - size) / 2 / across) + 1;
            for (int i = -half; i <= half; i++)
            {
                double x = middleX + (i + (shifted ? .5 : 0)) * across;
                if (Math.Abs(x - middleX) > (area.Width - size) / 2 + 1e-6) continue;
                if (isFree(new(x - size / 2, y - height / 2, size, height))) holes.Add(Hole(p.Pattern, x, y, size, length));
            }
        }
        return holes;
    }

    static Outline Hole(HolePattern pattern, double x, double y, double size, double length)
    {
        if (pattern == HolePattern.Slot) return OpeningOutlines.RoundedRectangle(new(x - size / 2, y - length / 2, size, length), size / 2);
        var (corners, radius) = pattern switch { HolePattern.Hexagon => (6, size / Math.Sqrt(3)), HolePattern.Diamond => (4, size / 2), _ => (16, size / 2) };
        return Enumerable.Range(0, corners).Select(i => Math.PI / 2 + 2 * Math.PI * i / corners).Select(a => (x + radius * Math.Cos(a), y + radius * Math.Sin(a))).ToList();
    }
}
