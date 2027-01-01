using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>A plate that goes on above the back of an open container, with countersunk holes. Screws are reached from the front there.</summary>
public static class MountPlate
{
    const int Around = 48;

    public static double Hole(double screw) => screw + .5;
    public static double Head(double screw) => screw * 2.2;
    public static double Height(double screw) => Head(screw) + 10;
    static double Half(CanisterFrame f) => f.Length / 2 - f.CornerRadius;
    public static int MostScrews(CanisterFrame f, double screw) => Math.Min(4, (int)((2 * Half(f) - 2) / (Head(screw) + 4)));

    public static void AddTo(TriangleMesh mesh, OpenLayout c)
    {
        var (f, d) = (c.Frame, c.Design);
        double skin = OpenLayout.Skin(f, d), sink = (Head(d.ScrewDiameter) - Hole(d.ScrewDiameter)) / 2, thickness = Math.Max(skin, Math.Max(d.TabThickness, sink + .8));
        // A thicker plate begins with a slope above the rim, so nothing below it hangs in the air.
        double back = f.Size / 2, inside = back - skin, front = back - thickness, half = Half(f), low = d.Height + thickness - skin, top = low + Height(d.ScrewDiameter), round = Math.Min(6, half / 2);
        Solids.LeftToRight(mesh, Outlines.Clean(new Outline { (inside + .1, d.Height - 1 - skin), (back, d.Height - 1), (back, low + .3), (front, low + .3), (front, low), (inside + .1, d.Height - .1) }), null, -half, half);

        var outline = new Outline { (-half, low), (half, low) };
        foreach (var (x, start) in new[] { (half - round, 0.0), (round - half, Math.PI / 2) })
            outline.AddRange(Enumerable.Range(0, 9).Select(k => start + k * Math.PI / 16).Select(a => (x + round * Math.Cos(a), top - round + round * Math.Sin(a))));
        var middles = Enumerable.Range(0, d.ScrewHoles).Select(k => d.ScrewHoles == 1 ? 0 : (half - 1 - Head(d.ScrewDiameter) / 2 - 1.5) * (2.0 * k / (d.ScrewHoles - 1) - 1)).ToList();
        double middle = (low + top) / 2;
        mesh.SolidStarts.Add(mesh.Vertices.Count);
        // Holes turn the other way than the outline.
        List<V3> Ring(double x, double radius, double y) => Enumerable.Range(0, Around).Select(i => -2 * Math.PI * i / Around).Select(a => new V3(x + radius * Math.Cos(a), y, middle + radius * Math.Sin(a))).ToList();
        List<V3> Edge(double y) => outline.ConvertAll(q => new V3(q.X, y, q.Y));
        foreach (var (y, radius, isFront) in new[] { (front, Head(d.ScrewDiameter) / 2, true), (back, Hole(d.ScrewDiameter) / 2, false) })
        {
            var rings = middles.Select(x => Ring(x, radius, y)).Prepend(Edge(y)).ToList();
            var points = rings.SelectMany(r => r).ToList();
            foreach (var (p, q, r) in HoledPolygons.Triangulate(rings.ConvertAll(o => o.ConvertAll(v => (v.X, v.Z)))))
                if (isFront) mesh.Add(points[p], points[q], points[r]);
                else mesh.Add(points[p], points[r], points[q]);
        }
        mesh.AddBand(Edge(back), Edge(front), false);
        foreach (double x in middles)
        {
            var neck = Ring(x, Hole(d.ScrewDiameter) / 2, front + sink);
            mesh.AddBand(Ring(x, Hole(d.ScrewDiameter) / 2, back), neck, false);
            mesh.AddBand(neck, Ring(x, Head(d.ScrewDiameter) / 2, front), false);
        }
    }
}
