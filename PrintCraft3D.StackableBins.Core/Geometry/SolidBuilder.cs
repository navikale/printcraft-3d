using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Geometry;

/// <param name="TextStart">Vertices from this one on belong to lettering, which views show in another color.</param>
public sealed record PartMesh(TriangleMesh Mesh, int TextStart);

/// <summary>
/// Puts a part together from closed solids that reach into each other. Slicers print them as one body. Holes are never cut
/// out of a finished solid: they are part of the outlines from the start, which keeps every solid watertight.
/// </summary>
sealed class SolidBuilder
{
    readonly FrameGeometry g;
    readonly Func<double, double>? lean;
    /// <param name="lean">How far everything at the front wall stands out at a height.</param>
    public SolidBuilder(FrameGeometry geometry, Func<double, double>? lean = null) => (g, this.lean) = (geometry, lean);

    public TriangleMesh Mesh { get; } = new();

    /// <summary>First vertex of the lettering, which is always added last. Null without any.</summary>
    public int? TextStart { get; private set; }
    public void BeginText() => TextStart = Mesh.Vertices.Count;

    public PartMesh Finish() => new(Mesh, TextStart ?? Mesh.Vertices.Count);

    /// <summary>Extrudes an area upwards.</summary>
    public void Upright(Outline outline, double bottom, double top, IEnumerable<Outline>? holes = null) =>
        Prism(outline, holes, (x, y, z) => new(x, y, z), bottom, top);

    /// <summary>Extrudes an area drawn on the outside of a wall, given as (u, z).</summary>
    /// <param name="from">Distance from the outside of the wall. Negative values lie within it.</param>
    public void OnWall(Walls wall, Outline outline, double from, double to, IEnumerable<Outline>? holes = null) =>
        Prism(outline, holes, (u, z, distance) => At(wall, u, distance, z), from, to);

    /// <summary>Extrudes an area that stands upright within the bin, facing a wall.</summary>
    public void Facing(Walls wall, Outline outline, double from, double to) =>
        Prism(outline, null, (u, z, distance) => Lift(g.At(wall, u, -distance), z), from, to);

    /// <summary>Extrudes a cross-section of a wall along it. The cross-section is given as (distance from the outside, z).</summary>
    public void AlongWall(Walls wall, Outline section, double from, double to, IEnumerable<Outline>? holes = null) =>
        Prism(section.ConvertAll(q => (q.Y, q.X)), holes?.Select(h => h.ConvertAll(q => (q.Y, q.X))), (z, distance, u) => At(wall, u, distance, z), from, to);

    /// <summary>Extrudes a plan drawn at a wall upwards. The plan is given as (u, distance from the outside).</summary>
    public void UprightAtWall(Walls wall, Outline plan, double bottom, double top) =>
        Prism(plan.ConvertAll(q => (q.Y, q.X)), null, (distance, u, z) => At(wall, u, distance, z), bottom, top);

    public V3 At(Walls wall, double u, double distance, double z)
    {
        var (x, y) = g.At(wall, u, -distance);
        return new(x, wall == Walls.Front && lean is not null ? y - lean(z) : y, z);
    }

    /// <param name="place">Must keep the orientation: its three arguments are right-handed axes.</param>
    public void Prism(Outline outline, IEnumerable<Outline>? holes, Func<double, double, double, V3> place, double from, double to)
    {
        var outer = Polygons.RemoveDuplicateVertices(outline);
        if (outer.Count < 3 || to - from < 1e-6) return;
        var rings = new List<Outline> { Turned(outer, counterClockwise: true) };
        if (holes is not null) rings.AddRange(holes.Select(h => Turned(h, counterClockwise: false)));
        Begin();
        var points = rings.SelectMany(r => r).ToList();
        foreach (var (a, b, c) in HoledPolygons.Triangulate(rings))
        {
            V3 P(int i, double h) => place(points[i].X, points[i].Y, h);
            Mesh.Add(P(a, to), P(b, to), P(c, to));
            Mesh.Add(P(a, from), P(c, from), P(b, from));
        }
        foreach (var ring in rings) Mesh.AddBand(ring.ConvertAll(q => place(q.X, q.Y, from)), ring.ConvertAll(q => place(q.X, q.Y, to)), false);
    }

    /// <summary>Sweeps a cross-section, given as (inset, z), around the whole frame.</summary>
    public void SweepAround(Outline section)
    {
        // Going around the section clockwise leaves its inside on the right, where the material is.
        var profile = Turned(section, counterClockwise: false);
        var path = PerimeterPath.Closed(g);
        Begin();
        var rings = profile.Select(q => path.Select(station => Lift(station(q.X), q.Y)).ToList()).ToList();
        for (int i = 0; i < rings.Count; i++) Mesh.AddBand(rings[i], rings[(i + 1) % rings.Count], false);
    }

    /// <summary>Sweeps a cross-section, given as (inset, z), along a part of the way around the frame.</summary>
    /// <param name="leans">Lean with the front.</param>
    public void Sweep(Outline section, IReadOnlyList<Func<double, (double X, double Y)>> path, bool leans = false)
    {
        V3 Lift((double X, double Y) q, double z) => new(q.X, leans && lean is not null ? q.Y - lean(z) : q.Y, z);
        var profile = Turned(section, counterClockwise: false);
        Begin();
        var rings = path.Select(station => profile.Select(q => Lift(station(q.X), q.Y)).ToList()).ToList();
        for (int i = 0; i + 1 < rings.Count; i++) Mesh.AddBand(rings[i], rings[i + 1], true);
        var flat = Turned(section, counterClockwise: true);
        foreach (var (a, b, c) in HoledPolygons.Triangulate(new[] { flat }))
        {
            V3 P(int i, Func<double, (double X, double Y)> station) => Lift(station(flat[i].X), flat[i].Y);
            Mesh.Add(P(a, path[^1]), P(b, path[^1]), P(c, path[^1]));
            Mesh.Add(P(a, path[0]), P(c, path[0]), P(b, path[0]));
        }
    }

    void Begin() { if (Mesh.Vertices.Count > 0) Mesh.SolidStarts.Add(Mesh.Vertices.Count); }

    static V3 Lift((double X, double Y) q, double z) => new(q.X, q.Y, z);

    static Outline Turned(Outline outline, bool counterClockwise)
    {
        if (Polygons.SignedArea(outline) > 0 == counterClockwise) return outline;
        var result = outline.ToList();
        result.Reverse();
        return result;
    }
}
