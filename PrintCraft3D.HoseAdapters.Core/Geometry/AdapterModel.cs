using PrintCraft3D.Geometry;

namespace PrintCraft3D.HoseAdapters.Geometry;

/// <param name="Owner">Index of the adapter.</param>
/// <param name="Copy">0 for the first of several equal adapters.</param>
/// <param name="Assembled">Where the part is in the project, with its lower end below.</param>
/// <param name="Printed">Standing as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record AdapterPart(string Name, int Owner, int Copy, TriangleMesh Assembled, TriangleMesh Printed, V3 Size);

/// <param name="Length">Along the middle of the pipe.</param>
/// <param name="Narrowest">The smallest way across the inside.</param>
/// <param name="Shift">How far the adapter was moved to the right, to stand beside the others.</param>
/// <param name="Notes">What was changed or needs care.</param>
/// <param name="Fittings">Pieces of the pipes and hoses that go with the ends, only to look at.</param>
public sealed record AdapterSummary(string Name, double Length, double Narrowest, double Shift, bool IsTurnedOver, double Material, IReadOnlyList<string> Notes, IReadOnlyList<TriangleMesh> Fittings);

public sealed record AdapterModel(AdapterProject Project, IReadOnlyList<AdapterPart> Parts, IReadOnlyList<AdapterSummary> Adapters)
{
    /// <summary>What to buy, such as "2 hose clamps".</summary>
    public IReadOnlyList<string> Hardware { get; init; } = Array.Empty<string>();
}

public sealed class AdapterModelBuilder
{
    const double Between = 25;

    public AdapterModel Build(AdapterProject project, CancellationToken cancel = default)
    {
        var made = new (TriangleMesh Mesh, TriangleMesh Printed, AdapterSummary Summary, List<(string One, string Many, int Count)> Hardware)[project.Adapters.Count];
        Parallel.For(0, made.Length, new ParallelOptions { CancellationToken = cancel }, i => made[i] = Build(project, i));
        // Side by side on a table
        var parts = new List<AdapterPart>();
        var summaries = new List<AdapterSummary>();
        double x = 0;
        for (int i = 0; i < made.Length; i++)
        {
            var one = made[i];
            double left = one.Mesh.Vertices.Min(v => v.X), right = one.Mesh.Vertices.Max(v => v.X), dx = x - left;
            var (placed, size) = (Moved(one.Mesh, dx, 0, 0), SizeOf(one.Printed));
            for (int copy = 0; copy < project.Adapters[i].Copies; copy++) parts.Add(new(project.Adapters[i].Name, i, copy, placed, one.Printed, size));
            summaries.Add(one.Summary with { Shift = dx, Fittings = one.Summary.Fittings.Select(f => Moved(f, dx, 0, 0)).ToList() });
            x += right - left + Between;
        }
        var hardware = made.SelectMany(m => m.Hardware).Where(h => h.Count > 0).GroupBy(h => h.One).Select(g => $"{g.Sum(h => h.Count)} {(g.Sum(h => h.Count) == 1 ? g.Key : g.First().Many)}").ToList();
        return new(project, parts, summaries) { Hardware = hardware };
    }

    (TriangleMesh, TriangleMesh, AdapterSummary, List<(string, string, int)>) Build(AdapterProject project, int index)
    {
        var a = project.Adapters[index];
        var layout = new AdapterLayout(a);
        var mesh = AdapterMesher.Build(layout);
        var printed = OnPrintBed(layout.IsTurnedOver ? Transformed(mesh, layout.TurnedOver) : mesh);
        var notes = new List<string>();
        var hardware = new List<(string, string, int)>();
        if (layout.Middle > a.Middle + .05) notes.Add($"The part between the ends is {layout.Middle:0.#} mm long, so that it slopes by 45° at most and prints without supports.");
        if (layout.BendRadius > a.BendRadius + .05 && a.Bend > 0) notes.Add($"The radius of the bend is {layout.BendRadius:0.#} mm. A smaller one would close the inside of the bend.");
        if (a.Bend > 45) notes.Add("Bends of more than 45° need supports below the upper end.");
        foreach (var (end, name) in new[] { (layout.Below, "lower"), (layout.Above, "upper") })
        {
            var e = end.End;
            if (end.IsThinner) notes.Add($"The wall of the {name} end is {end.Wall:0.#} mm thick. A thicker one would leave no opening.");
            if (end.Length > e.Length + .05) notes.Add($"The {name} end is {end.Length:0.#} mm long, because its {(e.Kind == EndKind.Barb ? "barbs" : e.Kind == EndKind.Flange ? "plate" : "steps")} need it.");
            if (e.Kind == EndKind.Barb) hardware.Add(($"hose clamp for a hose of {e.Size:0.#} mm inside", $"hose clamps for a hose of {e.Size:0.#} mm inside", a.Copies));
            if (e.Kind == EndKind.ThreadInside) hardware.Add(($"flat rubber washer for a thread of {end.Diameter:0.#} mm", $"flat rubber washers for a thread of {end.Diameter:0.#} mm", a.Copies));
            if (e.Kind != EndKind.Flange) continue;
            if (end.PlateHalf > e.PlateSize / 2 + .05) notes.Add($"The flange of the {name} end is {2 * end.PlateHalf:0.#} mm wide, because its opening needs it.");
            if (end.MissingScrews > 0) notes.Add($"{(end.Screws.Count == 0 ? "No screw hole fits" : $"{end.MissingScrews} screw holes do not fit")} on the flange of the {name} end. They have to be between the pipe and the edge, and apart from each other.");
            hardware.Add(($"screw M{e.Screw:0.#} for the flange", $"screws M{e.Screw:0.#} for the flange", end.Screws.Count * a.Copies));
        }
        if (a.Below.Kind == EndKind.Flange && a.Above.Kind == EndKind.Flange) notes.Add("The flange of the upper end needs supports. With a flange at only one end, the adapter is printed standing on it.");
        var size = SizeOf(printed);
        if (!Fits(size, project.Printer)) notes.Add($"Too large for the printer: {size.X:0} × {size.Y:0} × {size.Z:0} mm.");
        double narrowest = 2 * layout.Stops().Min(s => layout.Angles.Where((_, i) => i % 12 == 0).Min(x => layout.Radius(false, x, s)));
        var fittings = new[] { AdapterMesher.Fitting(layout, false), AdapterMesher.Fitting(layout, true) }.OfType<TriangleMesh>().ToList();
        return (mesh, printed, new(a.Name, layout.Length, narrowest, 0, layout.IsTurnedOver, Volume(mesh) * a.Copies, notes, fittings), hardware);
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);
    static V3 SizeOf(TriangleMesh mesh) => new(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));

    /// <summary>The volume of a mesh. Where solids reach into each other counts twice, which is little.</summary>
    public static double Volume(TriangleMesh mesh) => mesh.Faces.Sum(f =>
    {
        var (a, n) = (mesh.Vertices[f.A], V3.Cross(mesh.Vertices[f.B], mesh.Vertices[f.C]));
        return (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
    });

    internal static TriangleMesh OnPrintBed(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));
    public static TriangleMesh Moved(TriangleMesh mesh, double dx, double dy, double dz) => Transformed(mesh, v => new(v.X + dx, v.Y + dy, v.Z + dz));

    public static TriangleMesh Transformed(TriangleMesh mesh, Func<V3, V3> place)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(mesh.Vertices.Select(place));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return result;
    }
}
