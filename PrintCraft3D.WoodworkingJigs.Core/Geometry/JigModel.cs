using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <param name="Owner">Index of the jig.</param>
/// <param name="Copy">0 for the first of several equal jigs.</param>
/// <param name="Assembled">Where the part is used, with the wood below Z = 0.</param>
/// <param name="Printed">Standing as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record JigPart(string Name, int Owner, int Copy, TriangleMesh Assembled, TriangleMesh Printed, V3 Size);

/// <param name="Size">Of the largest part, or of the whole jig if it is printed in pieces.</param>
/// <param name="Shift">How far the jig was moved to the right, to stand beside the others.</param>
/// <param name="Notes">What was changed or needs care.</param>
/// <param name="Hints">How to use it, such as where the stop on the drill goes.</param>
/// <param name="Fittings">Pieces of the wood, only to look at.</param>
public sealed record JigSummary(string Name, V3 Size, double Shift, double Material, IReadOnlyList<string> Notes, IReadOnlyList<string> Hints, IReadOnlyList<TriangleMesh> Fittings);

public sealed record JigModel(JigProject Project, IReadOnlyList<JigPart> Parts, IReadOnlyList<JigSummary> Jigs)
{
    /// <summary>What to buy, such as "4 drill sleeves".</summary>
    public IReadOnlyList<string> Hardware { get; init; } = Array.Empty<string>();
}

public sealed class JigModelBuilder
{
    const double Between = 25;

    readonly ITextOutlines text;
    public JigModelBuilder(ITextOutlines text) => this.text = text;

    public JigModel Build(JigProject project, CancellationToken cancel = default)
    {
        var made = new Made[project.Jigs.Count];
        Parallel.For(0, made.Length, new ParallelOptions { CancellationToken = cancel }, i => made[i] = Build(project, project.Jigs[i]));
        // Side by side on a table
        var parts = new List<JigPart>();
        var summaries = new List<JigSummary>();
        double x = 0;
        for (int i = 0; i < made.Length; i++)
        {
            var (one, jig) = (made[i], project.Jigs[i]);
            var all = one.Solids.Select(s => s.Placed).Concat(one.Fittings).ToList();
            double left = all.Min(m => m.Vertices.Min(v => v.X)), right = all.Max(m => m.Vertices.Max(v => v.X)), dx = x - left;
            var solids = one.Solids.Select(s => (Solid: s, Placed: Moved(s.Placed, dx, 0, 0), Printed: OnPrintBed(s.Printed))).ToList();
            foreach (var (solid, _, printed) in solids)
                if (SizeOf(printed) is var size && !Fits(size, project.Printer)) one.Notes.Add($"{(solids.Count == 1 ? "Too" : $"The part{solid.Suffix.Replace(" - ", " ")} is too")} large for the printer: {size.X:0} × {size.Y:0} × {size.Z:0} mm.");
            for (int copy = 0; copy < jig.Copies; copy++) foreach (var (solid, placed, printed) in solids) parts.Add(new(jig.Name + solid.Suffix, i, copy, placed, printed, SizeOf(printed)));
            summaries.Add(new(jig.Name, WholeSize(one.Solids), dx, one.Solids.Sum(s => Volume(s.Printed)) * jig.Copies, one.Notes.Distinct().ToList(), one.Hints, one.Fittings.Select(f => Moved(f, dx, 0, 0)).ToList()));
            x += right - left + Between;
        }
        var hardware = made.SelectMany(m => m.Hardware).Where(h => h.Count > 0).GroupBy(h => h.One).Select(g => $"{g.Sum(h => h.Count)} {(g.Sum(h => h.Count) == 1 ? g.Key : g.First().Many)}").ToList();
        return new(project, parts, summaries) { Hardware = hardware };
    }

    Made Build(JigProject project, Jig jig)
    {
        var mesher = new JigMesher(text);
        if (jig.Kind == JigKind.Setup)
        {
            var (own, tips) = (new List<string>(), new List<string>());
            var blocks = mesher.Setup(jig, own);
            if (jig.Setup.Kind != SetupKind.Wedge) tips.Add("Print with a layer height that goes into the sizes, and check them with calipers.");
            return new(blocks, own, tips, new(), new());
        }
        if (!jig.IsPlate) return JigAids.Build(jig, project.Printer, text);
        var layout = new JigLayout(jig, project.Printer);
        var notes = layout.Notes.ToList();
        var (solids, hints, fittings, hardware) = (new List<Solid>(), new List<string>(), new List<TriangleMesh>(), new List<(string, string, int)>());
        double right = 0;
        for (int i = 0; i < layout.Plates.Count; i++)
        {
            var plate = layout.Plates[i];
            var wood = plate.Board;
            double left = Math.Min(plate.Bounds.X, wood?.X ?? double.MaxValue), dx = i == 0 ? 0 : right + Between - left;
            foreach (var s in mesher.Build(layout, plate, notes)) solids.Add(s with { Placed = Moved(s.Placed, dx, 0, 0) });
            if (wood is { } area)
            {
                var board = new TriangleMesh();
                Solids.Upright(board, Outlines.Rectangle(area with { X = area.X + dx }), null, -plate.BoardThickness, -.02);
                fittings.Add(board);
            }
            right = Math.Max(plate.Bounds.Right, wood?.Right ?? double.MinValue) + dx;
        }
        var d = jig.Drill;
        if (jig.Kind == JigKind.ShelfPins) solids.Add(JigMesher.Pin(jig, layout.Plates[0].Targets[0]));
        if (jig.IsDrilled)
        {
            int drilled = layout.Plates.Sum(p => p.Holes.Count);
            double lean = jig.Kind == JigKind.Drill ? Math.Cos(d.Angle * Math.PI / 180) : 1;
            double stop = SleeveIn(jig, jig.Thickness / lean, drilled * jig.Copies, notes, hardware);
            hints.Add($"Stop on the drill: {Measure.WithUnit(stop + jig.Deep, jig.IsInch)} from its tip, for holes of {Measure.WithUnit(jig.Deep, jig.IsInch)}.");
            if (jig.HasTest) solids.Add(JigMesher.Test(jig, layout, right + 10));
            if (jig.Fence.Height > jig.Board && jig.Kind != JigKind.Dowels && jig.FenceUsed != FenceKind.None) notes.Add("The stops reach further down than the board. Let it stand out over the table, or make them lower.");
        }
        if (jig.Kind == JigKind.Router)
        {
            double offset = RouterShapes.Offset(jig.Router);
            hints.Add(offset < .005 ? "For a bit whose bearing is as large as the bit." : $"The template is {Measure.WithUnit(offset, jig.IsInch)} {(jig.Router.Use switch { RouterUse.Opening => "larger", RouterUse.Around => "smaller", _ => "larger or smaller" })} at every side, for a bit of {Measure.WithUnit(jig.Router.Bit, jig.IsInch)} and a guide of {Measure.WithUnit(jig.Router.Guide, jig.IsInch)}.");
        }
        int cuts = layout.Plates.Sum(p => p.Cuts.Count);
        if (cuts > 0 && layout.Seam?.Guide is { } guide) hints.Add(guide);
        if (cuts > 0 && !jig.Split.IsGlued && jig.Split.Link.Kind == SideJointKind.Magnets) { int count = 2 * layout.Plates.Sum(p => p.Joints.Count) * jig.Copies; string size = $"{jig.Split.Link.MagnetDiameter:0.##} x {jig.Split.Link.MagnetThickness:0.##} mm"; hardware.Add(($"magnet {size}", $"magnets {size}", count)); }
        return new(solids, notes, hints, fittings, hardware);
    }

    /// <summary>What holes with sleeves need.</summary>
    /// <returns>From the wood to where the stop on the drill meets the jig, or a sleeve that stands out of it.</returns>
    internal static double SleeveIn(Jig jig, double guide, int count, List<string> notes, List<(string, string, int)> hardware)
    {
        var d = jig.Drill;
        if (!d.HasSleeve || Conflicts.Sleeve(jig) is not null) return guide;
        // The sleeve stands on a shoulder above the wood.
        double room = guide - 1 - Math.Max(0, (d.Sleeve - jig.Cut) / 2 - .5), length = d.SleeveLength > 0 ? d.SleeveLength : Math.Floor(room * 10) / 10, over = length - room;
        string Name(string what) => $"{what} {jig.Cut:0.##} x {d.Sleeve:0.##} mm, {(d.SleeveLength > 0 ? "" : "up to ")}{length:0.#} mm long";
        hardware.Add((Name("drill sleeve"), Name("drill sleeves"), count));
        if (over > length / 2) notes.Add($"The sleeves stand out by {over:0.#} mm of their {length:0.#} mm. Make the jig thicker where it guides the drill, so that they are held.");
        return guide + Math.Max(0, over);
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);
    /// <summary>The largest part, or all pieces of it together.</summary>
    static V3 WholeSize(IReadOnlyList<Solid> solids)
    {
        static string Plate(Solid s) => s.Suffix.Split(" - piece")[0];
        var largest = solids.GroupBy(Plate).MaxBy(g => g.Sum(s => Volume(s.Printed)))!.SelectMany(s => s.Placed.Vertices).ToList();
        double Long(Func<V3, double> of) => largest.Max(of) - largest.Min(of);
        return new(Long(v => v.X), Long(v => v.Y), Long(v => v.Z));
    }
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
