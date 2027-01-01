namespace PrintCraft3D.Geometry;

/// <summary>What stands out at the edge of a lid, with a grip cut into it.</summary>
public static class LidEdge
{
    const double Soft = .3;

    static double StepOf(LidFinish f, double around) => f.Grip is LidGrip.Diamonds or LidGrip.Panels ? .4 : f.Grip == LidGrip.Smooth ? 2 : Math.Clamp(around / f.GripCount / 14, .2, 1);
    /// <summary>Knurls also change with the height.</summary>
    static double[] Heights(LidFinish f, double from, double to)
    {
        int count = f.Grip is LidGrip.Diamonds or LidGrip.Panels ? Math.Max(1, (int)Math.Ceiling((to - from) / .4)) : 1;
        return Enumerable.Range(0, count + 1).Select(i => from + (to - from) * i / count).ToArray();
    }

    /// <summary>Adds a band around a lid with round corners.</summary>
    /// <param name="edge">The lid without the band.</param>
    /// <param name="share">How much of the overhang there is on a side, from 0 to 1. The arguments are the outward direction.</param>
    public static void AddBand(TriangleMesh mesh, Rect2 edge, double radius, LidFinish f, double overhang, double from, double to, Func<double, double, double>? share = null)
    {
        double into = Math.Min(1.2, radius - .05), soft = Math.Min(Soft, (to - from) / 4), depth = Math.Min(f.GripDepth, overhang);
        double around = 2 * (edge.Width + edge.Height) - (8 - 2 * Math.PI) * radius, step = StepOf(f, around);
        var path = new List<(double X, double Y, double Nx, double Ny)>();
        double x = edge.Width / 2 - radius, y = edge.Height / 2 - radius, mx = edge.X + edge.Width / 2, my = edge.Y + edge.Height / 2;
        // Each corner is followed by the straight side after it.
        foreach (var (cx, cy, start, length) in new[] { (x, y, 0, 2 * x), (-x, y, 1, 2 * y), (-x, -y, 2, 2 * x), (x, -y, 3, 2 * y) })
        {
            int turns = Math.Max(10, (int)Math.Ceiling(radius * Math.PI / 2 / step)), pieces = Math.Max(1, (int)Math.Ceiling(length / step));
            for (int k = 0; k <= turns; k++)
            {
                double a = (start + (double)k / turns) * Math.PI / 2;
                path.Add((mx + cx + radius * Math.Cos(a), my + cy + radius * Math.Sin(a), Math.Cos(a), Math.Sin(a)));
            }
            var last = path[^1];
            for (int k = 1; k < pieces; k++) path.Add((last.X - last.Ny * length * k / pieces, last.Y + last.Nx * length * k / pieces, last.Nx, last.Ny));
        }
        var at = new double[path.Count];
        for (int i = 1; i < at.Length; i++) at[i] = at[i - 1] + Outlines.Length((path[i - 1].X, path[i - 1].Y), (path[i].X, path[i].Y));
        double whole = at[^1] + Outlines.Length((path[^1].X, path[^1].Y), (path[0].X, path[0].Y)), circle = whole / (2 * Math.PI);

        List<V3> Ring(double z, Func<int, double> outwards) => path.Select((p, i) => new V3(p.X + p.Nx * outwards(i), p.Y + p.Ny * outwards(i), z)).ToList();
        double Out(int i, double z) => (share?.Invoke(path[i].Nx, path[i].Ny) ?? 1) * (overhang - depth * Relief.Grip(f.Grip, f.GripCount, at[i] / circle, z - from, circle));
        var rings = new List<List<V3>> { Ring(from, _ => -into), Ring(from, i => Out(i, from) - soft) };
        rings.AddRange(Heights(f, from + soft, to - soft).Select(z => Ring(z, i => Out(i, z))));
        rings.Add(Ring(to, i => Out(i, to) - soft));
        rings.Add(Ring(to, _ => -into));
        Solids.Tube(mesh, rings);
    }

    /// <summary>Adds a straight strip that ends in a slope at its upper side.</summary>
    /// <param name="place">Gets the distance outwards, the height and the way along the strip, which must be right-handed axes.</param>
    /// <param name="around">Length of the way around the whole lid, for the repeats of the grip.</param>
    public static void AddStrip(TriangleMesh mesh, LidFinish f, double into, double from, double to, double half, double around, Func<double, double, double, V3> place)
    {
        double depth = Math.Min(f.GripDepth, f.Overhang), circle = around / (2 * Math.PI);
        var section = new Outline { (-into, from), (f.Overhang - Soft, from) };
        section.AddRange(Heights(f, from + Soft, to).Select(z => (f.Overhang, z)));
        section.Add((-into, to + f.Overhang + into));
        Solids.Sweep(mesh, section, (o, z, way) => place(o > 0 ? o - depth * Relief.Grip(f.Grip, f.GripCount, way / circle, z - from, circle) : o, z, way), -half, half, Math.Max(1, (int)Math.Ceiling(2 * half / StepOf(f, around))));
    }
}
