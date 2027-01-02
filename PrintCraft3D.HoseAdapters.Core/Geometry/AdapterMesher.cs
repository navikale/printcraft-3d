using PrintCraft3D.Geometry;

namespace PrintCraft3D.HoseAdapters.Geometry;

/// <summary>Builds an adapter: one pipe with an outside and an inside, and a plate for every flange.</summary>
static class AdapterMesher
{
    public static TriangleMesh Build(AdapterLayout layout)
    {
        var mesh = new TriangleMesh();
        var stops = layout.Stops();
        List<V3> Ring(double along, bool isOuter) => layout.Angles.Select(a => { double r = layout.Radius(isOuter, a, along); return layout.Place(r * Math.Cos(a), r * Math.Sin(a), along); }).ToList();
        var rings = stops.Select(s => (s, true)).Concat(stops.Reverse().Select(s => (s, false))).AsParallel().AsOrdered().Select(q => Ring(q.s, q.Item2)).ToList();
        Solids.Tube(mesh, rings);
        AddFlange(mesh, layout.Below, layout, t => t);
        AddFlange(mesh, layout.Above, layout, t => layout.Length - t);
        return mesh;
    }

    static void AddFlange(TriangleMesh mesh, EndLayout end, AdapterLayout layout, Func<double, double> along)
    {
        if (end.End.Kind != EndKind.Flange) return;
        double half = end.PlateHalf;
        var plate = end.End.IsPlateSquare ? Shapes.Rounded(0, 0, half, half, Math.Min(5, half / 4)) : Outlines.Ellipse(new(-half, -half, 2 * half, 2 * half), 120);
        // The opening is in the middle of the wall, so that the plate and the pipe are one.
        var middle = end.Base.Grown(end.Wall / 2);
        var holes = new List<Outline> { layout.Angles.Select(a => (middle.At(a) * Math.Cos(a), middle.At(a) * Math.Sin(a))).ToList() };
        holes.AddRange(end.Screws.Select(s => Shapes.Circle(s.X, s.Y, end.ScrewHole / 2)));
        var (a, b) = (along(0), along(end.End.Plate));
        Solids.Prism(mesh, plate, holes, layout.Place, Math.Min(a, b), Math.Max(a, b));
    }

    /// <summary>A piece of the pipe or hose that goes with an end, only to look at. Null for threads, flanges and open ends.</summary>
    public static TriangleMesh? Fitting(AdapterLayout layout, bool isAbove)
    {
        var end = isAbove ? layout.Above : layout.Below;
        var e = end.End;
        if (e.Kind is not (EndKind.Over or EndKind.Into or EndKind.Barb)) return null;
        double stick = Math.Clamp(end.Diameter * .9, 20, 60), thick = Math.Clamp(end.Base.Narrow * .12, .8, 3);
        // What goes over the last step, or into the widest one that is deepest
        double deep = e.Steps > 1 ? Math.Max(3, end.Stops().First(t => t > 1) - .5) : end.Length - .5;
        double fit = e.Steps > 1 ? (e.Steps - 1) * e.Step / 2 * (e.Kind == EndKind.Over ? 1 : -1) : 0;
        var (outer, inner) = e.Kind == EndKind.Over ? (end.Base.Grown(fit), end.Base.Grown(fit - Math.Min(thick, end.Base.Narrow * .4))) : (end.Base.Grown(fit + thick), end.Base.Grown(fit));
        List<V3> Ring(Section s, double t) => layout.Angles.Select(a => layout.Place(s.At(a) * Math.Cos(a), s.At(a) * Math.Sin(a), isAbove ? layout.Length - t : t)).ToList();
        var mesh = new TriangleMesh();
        var (low, high) = isAbove ? (deep, -stick) : (-stick, deep);
        Solids.Tube(mesh, new[] { Ring(outer, low), Ring(outer, high), Ring(inner, high), Ring(inner, low) });
        return mesh;
    }
}
