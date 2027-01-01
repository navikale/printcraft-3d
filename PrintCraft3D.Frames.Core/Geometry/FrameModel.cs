using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Geometry;

public enum PartKind { Frame, Mat, Spacer, Sheet, Face, Hands, Back, BoughtBack, Letters, Key, Button, Stand }

/// <param name="TextStart">First vertex of the lettering.</param>
public sealed record PartMesh(TriangleMesh Mesh, int TextStart);

/// <param name="Owner">Index of the frame it belongs to.</param>
/// <param name="Assembled">Where the part is when the frame stands with its front towards negative Y.</param>
/// <param name="Printed">Lying as it is printed best, on Z = 0 with its lower left corner at the origin. Equal parts share this mesh.</param>
/// <param name="TextStart">First vertex of the lettering, in both meshes.</param>
/// <param name="Size">Size of the printed part.</param>
public sealed record FramePart(PartKind Kind, string Name, int Owner, TriangleMesh Assembled, TriangleMesh Printed, int TextStart, V3 Size)
{
    /// <summary>What goes into a frame is bought or cut to size.</summary>
    public bool IsPrinted => Kind is not (PartKind.Sheet or PartKind.Hands or PartKind.BoughtBack);
}

/// <param name="Outside">Width, depth and height of the frame.</param>
/// <param name="Opening">Width and height of what is seen of the content.</param>
/// <param name="Material">Volume of all printed parts, in cubic millimeters.</param>
/// <param name="Needs">What to buy or to cut, such as "Glass 100 × 150 × 2 mm".</param>
/// <param name="Notes">What was left out or needs care.</param>
public sealed record FrameSummary(string Name, V3 Outside, (double Width, double Height) Opening, int Pieces, double Material, IReadOnlyList<string> Needs, IReadOnlyList<string> Notes);

public sealed record FrameModel(FrameProject Project, IReadOnlyList<FramePart> Parts, IReadOnlyList<FrameSummary> Frames);

public sealed class FrameModelBuilder
{
    /// <summary>Between frames that are joined.</summary>
    const double Touching = .1;
    readonly ITextOutlines text;
    public FrameModelBuilder(ITextOutlines text) => this.text = text;

    static double OuterWidth(FrameDesign f) => f.Shape == FrameShape.Polygon ? new FrameLayout(f with { Mount = MountKind.None, Label = "", Pieces = 1 }).Bounds.Width : f.Width + 2 * FrameLayout.GrowthOf(f);

    /// <summary>Place of the middle of a frame from left to right. The frames stand side by side.</summary>
    public static double PlaceOf(FrameProject project, int index) =>
        Enumerable.Range(0, index).Sum(i => (OuterWidth(project.Frames[i]) + OuterWidth(project.Frames[i + 1])) / 2 + (IsJoined(project, i) ? Touching : 25));

    /// <summary>True if a frame is joined to the one at its right.</summary>
    static bool IsJoined(FrameProject p, int i) => p.HasSideKeys && i + 1 < p.Frames.Count && FrameLayout.SideKeyObstacle(p.Frames[i]) is null && FrameLayout.SideKeyObstacle(p.Frames[i + 1]) is null;

    /// <summary>The layout of a frame among its neighbors.</summary>
    public static FrameLayout LayoutOf(FrameProject project, int index)
    {
        double? keys = project.HasSideKeys && project.Frames.Count > 1 ? project.Frames.Min(f => f.Height + 2 * FrameLayout.GrowthOf(f)) / 3 : null;
        return new(project.Frames[index], project.Printer, keys);
    }

    public FrameModel Build(FrameProject project, CancellationToken cancel = default)
    {
        var built = Enumerable.Range(0, project.Frames.Count).AsParallel().AsOrdered().WithCancellation(cancel).Select(i => Build(project, i)).ToList();
        return new(project, built.SelectMany(b => b.Item1).ToList(), built.Select(b => b.Item2).ToList());
    }

    (List<FramePart>, FrameSummary) Build(FrameProject project, int index)
    {
        var f = project.Frames[index];
        var layout = LayoutOf(project, index);
        var mesher = new FrameMesher(layout, text);
        var parts = new List<FramePart>();
        var notes = layout.Notes.ToList();
        double x = PlaceOf(project, index);
        V3 Place(V3 v)
        {
            var q = layout.Standing(v);
            return q with { X = q.X + x };
        }

        void Add(PartKind kind, string name, PartMesh? part, bool isFaceDown = false, TriangleMesh? printed = null)
        {
            if (part is null) return;
            printed = OnPrintBed(printed ?? (isFaceDown ? Transformed(part.Mesh, v => new(v.X, -v.Y, -v.Z)) : part.Mesh));
            var size = SizeOf(printed);
            // Turned to where there is room.
            if ((size.X > project.Printer.Width || size.Y > project.Printer.Depth) && size.Y <= project.Printer.Width && size.X <= project.Printer.Depth) (printed, size) = (OnPrintBed(Transformed(printed, v => new(-v.Y, v.X, v.Z))), new(size.Y, size.X, size.Z));
            parts.Add(new(kind, $"{f.Name} {name}", index, Transformed(part.Mesh, Place), printed, part.TextStart, size));
        }
        static PartMesh? Plain(TriangleMesh? mesh) => mesh is null ? null : new(mesh, mesh.Vertices.Count);

        var pieces = mesher.Frame();
        for (int i = 0; i < pieces.Count; i++) Add(PartKind.Frame, pieces.Count == 1 ? "frame" : $"piece {i + 1}", pieces[i], f.IsFaceDown);
        Add(PartKind.Letters, "letters", Plain(mesher.LooseLetters()));
        Add(PartKind.Mat, "mat", Plain(mesher.Mat(notes)));
        Add(PartKind.Spacer, "spacer", Plain(mesher.Spacer()));
        Add(PartKind.Sheet, f.Content == FrameContent.Canvas ? "canvas" : "picture", Plain(mesher.Sheet()));
        Add(PartKind.Face, f.Content == FrameContent.Clock ? "dial" : "plate", mesher.FacePlate(notes));
        Add(PartKind.Hands, "hands", Plain(mesher.Hands()));
        Add(PartKind.Back, f.Back == BackKind.Ring ? "clamping ring" : "back", Plain(mesher.Back()));
        Add(PartKind.BoughtBack, "back", Plain(mesher.BoughtBack()));
        void Repeated(PartKind kind, string name, IEnumerable<(TriangleMesh Printed, TriangleMesh Placed)> all) { foreach (var (printed, placed) in all) Add(kind, name, Plain(placed), printed: printed); }
        Repeated(PartKind.Key, "key", mesher.Keys());
        Repeated(PartKind.Button, "turning button", mesher.Buttons());
        if (IsJoined(project, index) && mesher.SideKey(Touching) is { } key) Add(PartKind.Key, "key to its neighbor", Plain(key.Placed), printed: key.Printed);
        if (mesher.Stand() is { } stand)
        {
            var bed = OnPrintBed(stand);
            parts.Add(new(PartKind.Stand, $"{f.Name} stand", index, Transformed(stand, v => v with { X = v.X + x }), bed, bed.Vertices.Count, SizeOf(bed)));
        }

        if (f.Content == FrameContent.Clock && f.Glass > 0 && f.Space < 10) notes.Add("The hands of a clock need about 12 mm between the dial and the glass. Set the space behind the glass, or leave out the glass.");
        foreach (var part in parts.Where(p => p.IsPrinted && !Fits(p.Size, project.Printer)).DistinctBy(p => p.Name))
            notes.Add($"Too large for the printer: {part.Name}, {part.Size.X:0} × {part.Size.Y:0} × {part.Size.Z:0} mm.{(part.Kind == PartKind.Back ? " Cut it from cardboard or hardboard instead." : "")}");
        double Seen(double size) => size - 2 * (f.Face - FrameLayout.GrowthOf(f));
        return (parts, new(f.Name, new(Math.Round(layout.Bounds.Width, 1), f.Depth, Math.Round(layout.Bounds.Height, 1)), f.Content == FrameContent.Canvas ? (f.Width, f.Height) : (Seen(f.Width), Seen(f.Height)), pieces.Count, parts.Where(p => p.IsPrinted).Sum(p => Volume(p.Printed)), Needs(f, layout), notes));
    }

    static List<string> Needs(FrameDesign f, FrameLayout layout)
    {
        var result = new List<string>();
        string size = $"{f.Width:0.#} × {f.Height:0.#}", shape = f.Shape == FrameShape.Rectangle ? "" : ", cut to the shape of the back";
        if (f.HasRebate && f.Glass > 0) result.Add($"glass or acrylic {size} × {f.Glass:0.#} mm{shape}");
        if (f.HasRebate && !f.HasFace && f.Back == BackKind.Bought) result.Add($"cardboard or hardboard {size} × {f.BackThickness:0.#} mm{shape}");
        if (f.Content == FrameContent.Clock) result.Add($"quartz movement with a threaded shaft of more than {f.BackThickness + 3:0.#} mm, and hands{(f.Behind + layout.Levels.Back < 16 ? ", which stands out at the back" : "")}");
        if (layout.Buttons.Count > 0) result.Add($"{layout.Buttons.Count} × M3 screws of {FrameMesher.ButtonThickness + Math.Min(6, layout.BackTop - .5):0} mm");
        if (layout.LedgeScrews > 0) result.Add($"{layout.LedgeScrews} wood screws of 3.5 mm");
        if (layout.MagnetCount > 0) result.Add($"{layout.MagnetCount} magnets {f.MagnetDiameter:0.#} × {f.MagnetThickness:0.#} mm");
        if (f.Mount == MountKind.Keyholes && layout.Pockets.Any(p => p.From == 2)) result.Add("2 screws with heads of up to 8.5 mm for the wall");
        return result;
    }

    static bool Fits(V3 size, Printer p) => size.Z <= p.Height && (size.X <= p.Width && size.Y <= p.Depth || size.X <= p.Depth && size.Y <= p.Width);
    static V3 SizeOf(TriangleMesh mesh) => new(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));

    /// <summary>The volume of a mesh. Where solids reach into each other counts twice, which is little.</summary>
    public static double Volume(TriangleMesh mesh) => mesh.Faces.Sum(f =>
    {
        var (a, n) = (mesh.Vertices[f.A], V3.Cross(mesh.Vertices[f.B], mesh.Vertices[f.C]));
        return (a.X * n.X + a.Y * n.Y + a.Z * n.Z) / 6;
    });

    static TriangleMesh OnPrintBed(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));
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
