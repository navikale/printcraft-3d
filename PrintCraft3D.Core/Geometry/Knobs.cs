namespace PrintCraft3D.Geometry;

/// <summary>
/// What pulls a drawer or a bin out. A notch is cut into the front. Balls, mushrooms and buttons are separate parts with a peg. Bars, cups, which are
/// open at the top, and handles are printed with the front. Screw is a hole for a bought knob, and a finger hole is in the middle of the front.
/// </summary>
public enum DrawerKnob { Ball, Bar, Notch, None, Mushroom, Button, Cup, Handle, Screw, FingerHole }

/// <summary>The shapes of knobs, for the fronts of all tools. Everything that is printed with a front has slopes below, so it prints without support.</summary>
public static class Knobs
{
    const double Overlap = .3, PegRadius = 3, PegPlay = .15, ScrewRadius = 2.15;

    /// <summary>A part of its own that is glued in with a peg.</summary>
    public static bool IsLoose(DrawerKnob kind) => kind is DrawerKnob.Ball or DrawerKnob.Mushroom or DrawerKnob.Button;
    /// <summary>Printed with the front, and as wide as wanted.</summary>
    public static bool IsWide(DrawerKnob kind) => kind is DrawerKnob.Bar or DrawerKnob.Cup or DrawerKnob.Handle;
    /// <summary>Radius of the hole in the front. Null for none.</summary>
    /// <param name="half">Half the size of the knob.</param>
    public static double? Hole(DrawerKnob kind, double half) => kind == DrawerKnob.FingerHole ? half : IsLoose(kind) ? PegRadius + PegPlay : kind == DrawerKnob.Screw ? ScrewRadius : null;

    /// <summary>Half the height of what a knob takes up on a front.</summary>
    /// <param name="most">What is printed with the front gets lower where there is less room.</param>
    public static double Half(DrawerKnob kind, double size, double most) => kind is DrawerKnob.None or DrawerKnob.Notch ? 0 : IsWide(kind) ? Math.Min(size, most) / 2 : size / 2;

    /// <summary>Adds what is printed with a front.</summary>
    /// <param name="face">Where the front is.</param>
    public static void AddTo(TriangleMesh mesh, DrawerKnob kind, double x, double z, double half, double halfWidth, double face)
    {
        double low = z - half, high = 2 * half, top = z + half, start = face + Overlap;
        // Given as how far out from the start, and up.
        void Add(double from, double to, params (double Out, double Z)[] points) => Solids.LeftToRight(mesh, points.Select(q => (start - q.Out, q.Z)).ToList(), null, x + from, x + to);
        if (kind == DrawerKnob.Bar)
        {
            double reach = high * .7;
            Add(-halfWidth, halfWidth, (0, low), (0, top), (reach, top), (reach, top - Math.Max(2, high - reach)));
            return;
        }
        const double skin = 2, post = 6;
        double depth = Math.Min(kind == DrawerKnob.Cup ? 16 : 22, high - 4);
        var end = new[] { (0, low), (depth, low + depth), (depth, top), (0, top) };
        double cap = kind == DrawerKnob.Cup ? skin : Math.Min(post, halfWidth / 2);
        Add(-halfWidth, -halfWidth + cap, end);
        Add(halfWidth - cap, halfWidth, end);
        if (kind == DrawerKnob.Cup) Add(-halfWidth + cap - Overlap, halfWidth - cap + Overlap, (0, low), (depth, low + depth), (depth, top), (depth - skin, top), (depth - skin, low + depth + .8), (0, low + skin * 1.4));
        else Add(-halfWidth + cap - Overlap, halfWidth - cap + Overlap, (depth - Math.Min(5, depth / 2), top - (high - depth)), (depth, top - (high - depth)), (depth, top), (depth - Math.Min(5, depth / 2), top));
    }

    /// <summary>A separate knob in its place. Null for other kinds.</summary>
    /// <param name="deep">Length of the peg.</param>
    /// <param name="leastNeck">A thin wall needs a wide neck to glue it on.</param>
    public static TriangleMesh? Loose(DrawerKnob kind, double size, double x, double z, double deep, double leastNeck = 0)
    {
        if (!IsLoose(kind)) return null;
        double radius = size / 2, neck = Math.Max(Math.Min(leastNeck, radius * .9), radius * .5);
        // From the tip, which is flat to stand on the print bed
        var profile = new List<(double, double)>();
        if (kind == DrawerKnob.Ball)
        {
            double flat = radius * .3, middle = Math.Sqrt(radius * radius - neck * neck) + 1.5, first = -Math.Asin(Math.Sqrt(1 - flat * flat / radius / radius)), last = Math.Acos(neck / radius);
            profile.AddRange(Enumerable.Range(0, 25).Select(k => first + (last - first) * k / 24).Select(a => (radius * Math.Cos(a), radius * Math.Sin(a) - middle)));
        }
        else if (kind == DrawerKnob.Mushroom)
        {
            double cap = radius * .5, under = radius - neck, length = cap + under + Math.Max(5, radius * .5);
            profile.AddRange(new[] { (radius * .75, -length), (radius, -length + radius * .25), (radius, -length + cap), (neck, -length + cap + under) });
        }
        else
        {
            double length = Math.Max(8, radius * .9);
            profile.AddRange(new[] { (radius - 1.2, -length), (radius, -length + 1.2), (radius, 0) });
        }
        if (kind != DrawerKnob.Button) profile.Add((neck, 0));
        profile.Add((PegRadius, 0));
        if (deep > 1.2) profile.Add((PegRadius, deep - .5));
        profile.Add((PegRadius - .5, deep));
        var mesh = new TriangleMesh();
        Solids.Lathe(mesh, profile, (a, b, h) => new(x + a, h, z - b));
        return mesh;
    }

    /// <summary>A separate knob as it is printed, standing on its tip.</summary>
    public static TriangleMesh Standing(TriangleMesh knob)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(knob.Vertices.Select(v => new V3(v.X, -v.Z, v.Y)));
        result.Faces.AddRange(knob.Faces);
        result.SolidStarts.AddRange(knob.SolidStarts);
        return result;
    }

    /// <summary>What to do after printing. Null if there is nothing.</summary>
    public static string? Guide(DrawerKnob kind) => IsLoose(kind) ? "Glue the knobs into their holes." : kind == DrawerKnob.Screw ? "Screw bought knobs on with M4 screws from the inside." : null;
}
