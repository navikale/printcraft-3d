using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>
/// The part of a wall that has holes through it. It is laid out in hexagonal tiles, each with a hole in its middle. Their
/// corners lie on the columns of the grid, so the wall joins the rings of a <see cref="GridSolid"/> without gaps.
/// </summary>
sealed class Perforation
{
    const double Margin = .3, Finest = 1.5;

    readonly bool isRound;
    readonly int cells, across, upright, rows;
    readonly double length, hole, tall, first;

    /// <param name="length">Way around the wall.</param>
    /// <param name="columns">The least number of points around.</param>
    public Perforation(WallPattern pattern, double length, double columns, double from, double to)
    {
        (this.length, From, To, isRound) = (length, from, to, pattern.Kind == PatternKind.CircleHoles);
        cells = Math.Max(6, (int)(length / (pattern.Size + pattern.Gap)));
        across = Math.Max(cells > 150 ? 6 : 8, (int)Math.Ceiling(columns / cells));
        across += across % 2;
        upright = Math.Max(1, (int)Math.Round(across / Math.Sqrt(3)));
        double tile = length / cells;
        hole = Math.Min(pattern.Size, tile - pattern.Gap);
        tall = tile / Math.Sqrt(3);
        double room = to - from - 2 * Margin - 2 * tall;
        rows = hole < 1 || room < 0 ? 0 : (int)(room / (1.5 * tall)) + 1;
        first = (from + to - (rows - 1) * 1.5 * tall) / 2;
    }

    public double From { get; }
    public double To { get; }
    public bool IsPossible => rows > 0;
    public int Columns => cells * across;
    /// <summary>The holes that were made.</summary>
    public int Holes { get; private set; }

    /// <summary>Adds the wall between two rings outside and two inside, each given by its first vertex.</summary>
    /// <param name="place">The points outside and inside, for a way around and a height.</param>
    /// <param name="isOpen">Whether there may be a hole of a radius at a way around and a height.</param>
    public void AddTo(TriangleMesh mesh, int outerFrom, int outerTo, int innerTo, int innerFrom, Func<double, double, (V3 Outside, V3 Inside)> place, Func<double, double, double, bool> isOpen)
    {
        int columns = Columns, unitsPerRow = 3 * across * upright;
        double unit = tall / (2 * across * upright);
        // Heights are counted in whole units, so neighboring tiles find the points they share.
        var shared = new Dictionary<(int Column, int Units), (int Outside, int Inside)>();

        (int Outside, int Inside) Point(double x, double z)
        {
            var (outside, inside) = place(x, z);
            mesh.Vertices.Add(outside);
            mesh.Vertices.Add(inside);
            return (mesh.Vertices.Count - 2, mesh.Vertices.Count - 1);
        }
        (int Outside, int Inside) Corner(int column, int units)
        {
            column = (column % columns + columns) % columns;
            if (!shared.TryGetValue((column, units), out var point)) shared[(column, units)] = point = Point(column * length / columns, first + units * unit);
            return point;
        }
        void Quad(int a, int b, int c, int d)
        {
            mesh.Faces.Add((a, b, c));
            mesh.Faces.Add((a, c, d));
        }
        void Strip((int Outside, int Inside) a, (int Outside, int Inside) b, (int Outside, int Inside) c, (int Outside, int Inside) d)
        {
            Quad(a.Outside, b.Outside, c.Outside, d.Outside);
            Quad(d.Inside, c.Inside, b.Inside, a.Inside);
        }

        // Between the straight rings and the zigzag of the first and last row
        int Slope(int column, int shift) => 2 * upright * (across - Math.Abs(((column - shift + across / 2) % across + across) % across - across / 2));
        int last = rows - 1, lastShift = last % 2 * across / 2;
        for (int i = 0; i < columns; i++)
        {
            int k = (i + 1) % columns;
            Strip((outerFrom + i, innerFrom + i), (outerFrom + k, innerFrom + k), Corner(k, -Slope(k, 0)), Corner(i, -Slope(i, 0)));
            Strip(Corner(i, last * unitsPerRow + Slope(i, lastShift)), Corner(k, last * unitsPerRow + Slope(k, lastShift)), (outerTo + k, innerTo + k), (outerTo + i, innerTo + i));
        }

        // One tile, counterclockwise from its lowest corner, as columns and units from its middle
        var tile = new List<(int Column, int Units)>();
        int half = across / 2, side = across * upright;
        for (int t = 0; t < half; t++) tile.Add((t, -2 * upright * (across - t)));
        for (int t = 0; t < upright; t++) tile.Add((half, -side + 2 * across * t));
        for (int t = half; t > 0; t--) tile.Add((t, 2 * upright * (across - t)));
        for (int t = 0; t < half; t++) tile.Add((-t, 2 * upright * (across - t)));
        for (int t = 0; t < upright; t++) tile.Add((-half, side - 2 * across * t));
        for (int t = half; t > 0; t--) tile.Add((-t, -2 * upright * (across - t)));
        double width = length / columns, scale = hole * cells / length;
        var edge = tile.Select(p => (X: p.Column * width, Z: p.Units * unit)).ToList();
        var rim = edge.Select(p =>
        {
            double s = isRound ? hole / 2 / Math.Sqrt(p.X * p.X + p.Z * p.Z) : scale;
            return (X: p.X * s, Z: p.Z * s);
        }).ToList();
        double reach = rim.Max(p => Math.Sqrt(p.X * p.X + p.Z * p.Z));

        for (int row = 0; row < rows; row++)
            for (int cell = 0; cell < cells; cell++)
            {
                int column = cell * across + row % 2 * half;
                double x = column * width, z = first + row * 1.5 * tall;
                bool open = isOpen(x, z, reach);
                var ring = tile.Select(p => Corner(column + p.Column, row * unitsPerRow + p.Units)).ToList();
                // Small steps let the faces follow a curved wall.
                int steps = Math.Max(1, (int)Math.Ceiling((open ? tall - hole / 2 : tall) / Finest));
                for (int step = 1; step <= (open ? steps : steps - 1); step++)
                {
                    double share = (double)step / steps;
                    var next = edge.Select((p, i) =>
                    {
                        var (toX, toZ) = open ? rim[i] : (0, 0);
                        return Point(x + p.X + (toX - p.X) * share, z + p.Z + (toZ - p.Z) * share);
                    }).ToList();
                    for (int i = 0; i < ring.Count; i++) Strip(ring[i], ring[(i + 1) % ring.Count], next[(i + 1) % ring.Count], next[i]);
                    ring = next;
                }
                if (open)
                {
                    Holes++;
                    for (int i = 0; i < ring.Count; i++)
                    {
                        var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
                        Quad(a.Outside, b.Outside, b.Inside, a.Inside);
                    }
                    continue;
                }
                var middle = Point(x, z);
                for (int i = 0; i < ring.Count; i++)
                {
                    var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
                    mesh.Faces.Add((a.Outside, b.Outside, middle.Outside));
                    mesh.Faces.Add((b.Inside, a.Inside, middle.Inside));
                }
            }
    }
}
