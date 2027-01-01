using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <summary>Measures a mesh of solids that reach into each other, counting shared space once.</summary>
public static class MeshMeasure
{
    /// <summary>The volume in cubic millimeters, from samples.</summary>
    public static double Volume(TriangleMesh mesh)
    {
        const double step = .8;
        // Turned, so walls do not run along the sampling grid.
        const double angle = .47;
        var (cos, sin) = (Math.Cos(angle), Math.Sin(angle));
        var turned = mesh.Vertices.Select(v => (X: v.X * cos - v.Y * sin, Y: v.X * sin + v.Y * cos, v.Z)).ToArray();
        if (turned.Length == 0) return 0;
        double x0 = turned.Min(v => v.X), y0 = turned.Min(v => v.Y);
        int columns = (int)((turned.Max(v => v.X) - x0) / step) + 2, rows = (int)((turned.Max(v => v.Y) - y0) / step) + 2;
        var crossings = new List<(double Z, int Entering)>?[columns * rows];
        foreach (var (ia, ib, ic) in mesh.Faces)
        {
            var (a, b, c) = (turned[ia], turned[ib], turned[ic]);
            double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            if (Math.Abs(area) < 1e-9) continue;
            int left = (int)Math.Ceiling((Math.Min(a.X, Math.Min(b.X, c.X)) - x0) / step), right = (int)((Math.Max(a.X, Math.Max(b.X, c.X)) - x0) / step);
            int bottom = (int)Math.Ceiling((Math.Min(a.Y, Math.Min(b.Y, c.Y)) - y0) / step), top = (int)((Math.Max(a.Y, Math.Max(b.Y, c.Y)) - y0) / step);
            for (int row = bottom; row <= top; row++)
                for (int column = left; column <= right; column++)
                {
                    double x = x0 + column * step, y = y0 + row * step;
                    double u = ((b.X - x) * (c.Y - y) - (b.Y - y) * (c.X - x)) / area, v = ((c.X - x) * (a.Y - y) - (c.Y - y) * (a.X - x)) / area, w = 1 - u - v;
                    if (u < 0 || v < 0 || w < 0) continue;
                    (crossings[row * columns + column] ??= new()).Add((u * a.Z + v * b.Z + w * c.Z, area < 0 ? 1 : -1));
                }
        }
        double length = 0;
        foreach (var column in crossings)
        {
            if (column is null) continue;
            int depth = 0;
            double entered = 0;
            foreach (var (z, entering) in column.OrderBy(q => q.Z).ThenByDescending(q => q.Entering))
            {
                if (depth == 0 && entering > 0) entered = z;
                depth += entering;
                if (depth == 0 && entering < 0) length += z - entered;
            }
        }
        return length * step * step;
    }
}
