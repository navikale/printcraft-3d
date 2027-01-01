using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.HingedBoxes.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Views;

enum PreviewMode { Open, Closed, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Text">The lettering, or null.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(HingedPart Part, MeshGeometry3D Mesh, MeshGeometry3D? Text, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(HingedModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(HingedModel model, PreviewMode mode, int? only)
    {
        var parts = model.Parts.Where(p => (only is null || p.Owner == only) && (mode != PreviewMode.Print || p.IsPrinted)).ToList();
        var meshes = parts.AsParallel().AsOrdered().Select(part =>
        {
            var source = mode switch { PreviewMode.Print => part.Printed, PreviewMode.Open => part.Opened, _ => part.Assembled };
            return (Body: SmoothMesh.Convert(source, 0, part.TextStart), Text: part.TextStart < source.Vertices.Count ? SmoothMesh.Convert(source, part.TextStart, source.Vertices.Count) : null);
        }).ToList();
        var shown = new List<ShownPart>();
        double x = 0, y = 0, rowDepth = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var offset = new Vector3D();
            if (mode == PreviewMode.Exploded) offset = Explode(model, part);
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

    static Vector3D Explode(HingedModel model, HingedPart part)
    {
        const double gap = 22;
        var box = model.Project.Boxes[part.Owner];
        // Everything is lifted off the base ring, and the lid off what is in the box.
        double up = model.Parts.Any(p => p.Kind == PartKind.BaseRing) ? gap : 0, inside = model.Parts.Any(p => p.Owner == part.Owner && p.Kind == PartKind.Insert) ? 2 * box.BaseHeight : gap;
        // Screws and latches go out at the side where they are.
        var layout = new BoxLayout(box);
        double x = HingedModelBuilder.PlaceOf(model.Project, part.Owner);
        V3 outwards = layout.Turn(new(0, 1, 0)), at = new(part.Assembled.Vertices.Average(v => v.X) - x, part.Assembled.Vertices.Average(v => v.Y), 0);
        bool isLatch = at.X * outwards.X + at.Y * outwards.Y < 0;
        Vector3D Out(double far) => new(outwards.X * far, outwards.Y * far, up);
        return part.Kind switch
        {
            PartKind.BaseRing => new(),
            PartKind.Insert or PartKind.Key => new(0, 0, up + box.BaseHeight + gap / 2),
            PartKind.Gasket => new(0, 0, up + inside + gap),
            PartKind.Lid => new(0, 0, up + inside + 2 * gap),
            PartKind.Latch => Out(-gap * 2),
            PartKind.Screw or PartKind.Pin => Out(isLatch ? -gap * 3 : gap * 1.5),
            PartKind.Hook => new(0, gap, up - 8),
            PartKind.LabelInsert or PartKind.Letters => new(0, -gap, up),
            _ => new Vector3D(0, 0, up)
        };
    }
}
