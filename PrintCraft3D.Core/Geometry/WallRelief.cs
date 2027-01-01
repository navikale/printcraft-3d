namespace PrintCraft3D.Geometry;

/// <summary>Patterns that stand out from flat walls, as plates that are a part of the wall. They run out in a slope of 45° wherever they end, so they print without support.</summary>
public static class WallRelief
{
    const double Root = .4, Beside = .8, Least = 2;

    /// <summary>A pattern for tools whose walls have none at first.</summary>
    public static WallPattern None { get; } = new() { Kind = PatternKind.None, Size = 8, IsRaised = true, Bottom = 1, Top = 1 };

    /// <summary>The pattern with every value within what can be built. Holes are not a relief.</summary>
    /// <param name="deepest">How far it may stand out.</param>
    public static WallPattern Limited(WallPattern? p, double deepest)
    {
        static double Clamp(double v, double low, double high) => double.IsFinite(v) ? Math.Clamp(v, low, Math.Max(low, high)) : low;
        p ??= None;
        double size = Clamp(p.Size, 2, 40);
        return p with { Kind = Enum.IsDefined(p.Kind) && !Patterns.IsHoles(p.Kind) ? p.Kind : PatternKind.None, Faces = Enum.IsDefined(p.Faces) ? p.Faces : default, Size = size, Depth = Clamp(p.Depth, .2, Math.Min(deepest, size * .5)), IsRaised = true, Bottom = Clamp(p.Bottom, 0, 500), Top = Clamp(p.Top, 0, 500) };
    }

    /// <summary>Adds the pattern to the walls, as one piece all the way around. What is taken stays plain.</summary>
    /// <param name="top">The height at which the pattern ends, at every place around.</param>
    /// <param name="taken">What else is on the walls, as (way around, height).</param>
    /// <param name="place">Gets the way around, the height, and the distance out from the wall.</param>
    public static void AddTo(TriangleMesh mesh, WallPattern pattern, WallLoop loop, double bottom, Func<double, double> top, IEnumerable<Rect2> taken, Func<double, double, double, V3> place) => AddTo(mesh, pattern, loop.Length, bottom, top, taken, place);

    /// <param name="length">Of the way around, which has its zero in the middle.</param>
    public static void AddTo(TriangleMesh mesh, WallPattern pattern, double length, double bottom, Func<double, double> top, IEnumerable<Rect2> taken, Func<double, double, double, V3> place)
    {
        if (!pattern.IsRelief) return;
        double start = -length / 2, end = length / 2;
        // Whole cells, so the pattern meets itself.
        double cell = length / Math.Max(1, Math.Round(length / pattern.Size));
        double step = Patterns.Step(pattern.Kind, cell), wide = Patterns.IsUpright(pattern.Kind) ? Math.Min(1.5, cell / 12) : step;
        var blocked = taken.SelectMany(t => new[] { -length, 0, length }.Select(by => t with { X = t.X + by })).Select(t => t.Inflate(Beside)).Where(t => t.X < end && t.Right > start && t.Bottom > bottom).ToList();
        double Out(double u, double z, double high)
        {
            double limit = Math.Min(z - bottom, high - z);
            foreach (var t in blocked) limit = Math.Min(limit, Math.Max(Math.Max(t.X - u, u - t.Right), Math.Max(t.Y - z, z - t.Bottom)));
            double height = limit <= 0 ? 0 : Math.Min(limit, pattern.Depth * Patterns.Wall(pattern.Kind, u / cell, z / cell));
            // Where there is nothing, the plate stays hidden in the wall.
            return height <= .01 ? -.05 : height;
        }
        var stops = blocked.SelectMany(t => new[] { t.X, t.Right }).Where(u => u > start && u < end).Append(start).Append(end).Distinct().OrderBy(u => u).ToList();
        for (int i = 0; i + 1 < stops.Count; i++)
        {
            var (left, right) = (stops[i], stops[i + 1]);
            if (right - left < .05) continue;
            double from = bottom;
            foreach (var t in blocked.Where(t => t.X < right - 1e-9 && t.Right > left + 1e-9).OrderBy(t => t.Y))
            {
                Plates(left, right, from, t.Y);
                from = Math.Max(from, t.Bottom);
            }
            Plates(left, right, from, double.MaxValue);
        }

        // Walls can be cut off at a slant. A plate goes on for as long as there is wall.
        void Plates(double left, double right, double low, double most)
        {
            if (most - low < Least) return;
            int columns = Math.Max(2, (int)Math.Ceiling((right - left) / wide));
            var places = Enumerable.Range(0, columns + 1).Select(k => left + (right - left) * k / columns).ToArray();
            var ends = places.Select(top).ToArray();
            for (int k = 0; k <= columns; k++)
            {
                int first = k;
                while (k <= columns && Math.Min(most, ends[k]) - low >= Least) k++;
                if (k - first >= 3) Plate(places[first..k], ends[first..k], low, most);
            }
        }

        void Plate(double[] places, double[] ends, double low, double most)
        {
            int columns = places.Length - 1;
            var highs = ends.Select(e => Math.Min(most, e)).ToArray();
            int rows = Math.Max(4, (int)Math.Ceiling((highs.Max() - low) / (Patterns.IsUpright(pattern.Kind) ? .5 : step)));
            if (mesh.Vertices.Count > 0) mesh.SolidStarts.Add(mesh.Vertices.Count);
            int first = mesh.Vertices.Count;
            double Z(int k, int j) => low + (highs[k] - low) * j / rows;
            var points = new V3[(rows + 1) * (columns + 1)];
            Parallel.For(0, rows + 1, j => { for (int k = 0; k <= columns; k++) points[j * (columns + 1) + k] = place(places[k], Z(k, j), Out(places[k], Z(k, j), ends[k])); });
            mesh.Vertices.AddRange(points);
            int At(int k, int j) => first + j * (columns + 1) + k;
            for (int j = 0; j < rows; j++)
                for (int k = 0; k < columns; k++)
                {
                    mesh.Faces.Add((At(k, j), At(k + 1, j), At(k + 1, j + 1)));
                    mesh.Faces.Add((At(k, j), At(k + 1, j + 1), At(k, j + 1)));
                }
            // The back follows the wall around corners, with a strip behind every column.
            int back = mesh.Vertices.Count;
            for (int k = 0; k <= columns; k++) { mesh.Vertices.Add(place(places[k], low, -Root)); mesh.Vertices.Add(place(places[k], highs[k], -Root)); }
            for (int k = 0; k < columns; k++)
            {
                int a = back + 2 * k, b = a + 2;
                mesh.Faces.Add((a, a + 1, b + 1));
                mesh.Faces.Add((a, b + 1, b));
                mesh.Faces.Add((a, b, At(k + 1, 0)));
                mesh.Faces.Add((a, At(k + 1, 0), At(k, 0)));
                mesh.Faces.Add((b + 1, a + 1, At(k, rows)));
                mesh.Faces.Add((b + 1, At(k, rows), At(k + 1, rows)));
            }
            Side(back, 0, false);
            Side(back + 2 * columns, columns, true);
            void Side(int lower, int k, bool isRight)
            {
                void Add(int a, int b, int c) => mesh.Faces.Add(isRight ? (a, b, c) : (a, c, b));
                for (int j = 0; j < rows; j++) Add(lower, At(k, j + 1), At(k, j));
                Add(lower, lower + 1, At(k, rows));
            }
        }
    }
}

/// <summary>The way around walls with round corners, with zero in the middle of the front. It goes to the right as seen from outside, and has the same length on both sides of the zero.</summary>
/// <param name="Radius">Of the corners, outside.</param>
public sealed record WallLoop(double Width, double Depth, double Radius)
{
    double Across => Width / 2 - Radius;
    double Along => Depth / 2 - Radius;
    public double Corner => Radius * Math.PI / 2;
    public double Length => 4 * (Across + Along + Corner);

    /// <summary>Half the length of the flat part of a side.</summary>
    public double Half(HingeSide side) => side is HingeSide.Left or HingeSide.Right ? Along : Across;
    public double Middle(HingeSide side) => side switch { HingeSide.Right => Length / 4, HingeSide.Left => -Length / 4, HingeSide.Back => Length / 2, _ => 0 };
    /// <summary>A side over its whole height, to keep it plain.</summary>
    public Rect2 Whole(HingeSide side, bool withCorners = false)
    {
        double half = Half(side) + (withCorners ? Corner : 0);
        return new(Middle(side) - half, -1e4, 2 * half, 2e4);
    }
    /// <summary>The corners over their whole height.</summary>
    public IEnumerable<Rect2> Corners => new[] { HingeSide.Left, HingeSide.Right }.SelectMany(s => new[] { Middle(s) - Along - Corner, Middle(s) + Along }).Select(u => new Rect2(u, -1e4, Corner, 2e4));

    /// <summary>What stays plain at the choice of the user.</summary>
    public IEnumerable<Rect2> Plain(PatternFaces faces) => faces switch
    {
        PatternFaces.FrontAndBack => new[] { Whole(HingeSide.Left, true), Whole(HingeSide.Right, true) },
        PatternFaces.Flat => Corners,
        _ => Array.Empty<Rect2>()
    };

    /// <summary>A place around the middle of the walls, with the front at negative Y.</summary>
    public (double X, double Y) At(double u, double distance)
    {
        if (u < 0)
        {
            var (x, y) = At(-u, distance);
            return (-x, y);
        }
        double r = Radius + distance;
        if (u <= Across) return (u, -Depth / 2 - distance);
        u -= Across;
        if (u < Corner) return (Across + r * Math.Sin(u / Radius), -Along - r * Math.Cos(u / Radius));
        u -= Corner;
        if (u <= 2 * Along) return (Width / 2 + distance, u - Along);
        u -= 2 * Along;
        if (u < Corner) return (Across + r * Math.Cos(u / Radius), Along + r * Math.Sin(u / Radius));
        return (Across - (u - Corner), Depth / 2 + distance);
    }
}
