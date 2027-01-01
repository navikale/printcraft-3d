using System.Windows.Media.Media3D;
using PrintCraft3D.Frames.Geometry;

namespace PrintCraft3D.Frames.Views;

enum PreviewMode { Standing, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Text">The lettering, or null.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(FramePart Part, MeshGeometry3D Mesh, MeshGeometry3D? Text, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(FrameModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(FrameModel model, PreviewMode mode, int? only)
    {
        var parts = model.Parts.Where(p => (only is null || p.Owner == only) && (mode != PreviewMode.Print || p.IsPrinted)).ToList();
        var meshes = parts.AsParallel().AsOrdered().Select(part =>
        {
            var source = mode == PreviewMode.Print ? part.Printed : part.Assembled;
            return (Body: SmoothMesh.Convert(source, 0, part.TextStart), Text: part.TextStart < source.Vertices.Count ? SmoothMesh.Convert(source, part.TextStart, source.Vertices.Count) : null);
        }).ToList();
        var shown = new List<ShownPart>();
        double x = 0, y = 0, rowDepth = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var offset = mode == PreviewMode.Exploded ? Explode(model, part) : new Vector3D();
            if (mode == PreviewMode.Print)
            {
                const double gap = 8;
                if (x > 0 && x + part.Size.X > model.Project.Printer.Width) (x, y, rowDepth) = (0, y + rowDepth + gap, 0);
                offset = new(x, y, 0);
                x += part.Size.X + gap;
                rowDepth = Math.Max(rowDepth, part.Size.Y);
            }
            shown.Add(new(part, meshes[i].Body, meshes[i].Text, offset));
        }
        return new(model, mode, shown);
    }

    static Vector3D Explode(FrameModel model, FramePart part)
    {
        var size = model.Frames[part.Owner].Outside;
        double gap = Math.Max(30, Math.Min(size.X, size.Z) * .3);
        // From the front to the back, in the order in which the parts are put in.
        double back = part.Kind switch { PartKind.Letters => -1, PartKind.Frame or PartKind.Stand => 0, PartKind.Mat => 1, PartKind.Spacer => 2, PartKind.Sheet => 3, PartKind.Hands => 1.4, PartKind.Face or PartKind.Back or PartKind.BoughtBack => 4, _ => 5 };
        var offset = new Vector3D(0, back * gap, part.Kind == PartKind.Stand ? -gap * .6 : 0);
        if (part.Kind != PartKind.Frame || model.Frames[part.Owner].Pieces == 1) return offset;
        // Pieces move away from the middle of their frame.
        double x = FrameModelBuilder.PlaceOf(model.Project, part.Owner), dx = Middle(part.Assembled.Vertices.Min(v => v.X), part.Assembled.Vertices.Max(v => v.X)) - x, dz = Middle(part.Assembled.Vertices.Min(v => v.Z), part.Assembled.Vertices.Max(v => v.Z)) - size.Z / 2;
        double length = Math.Max(1, Math.Sqrt(dx * dx + dz * dz));
        return offset + new Vector3D(dx / length * 16, 0, dz / length * 16);
        static double Middle(double a, double b) => (a + b) / 2;
    }
}
