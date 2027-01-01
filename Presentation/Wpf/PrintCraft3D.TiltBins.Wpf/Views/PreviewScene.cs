using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.TiltBins.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.TiltBins.Views;

enum PreviewMode { Open, Closed, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Text">The lettering, or null.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(TiltPart Part, MeshGeometry3D Mesh, MeshGeometry3D? Text, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(TiltModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(TiltModel model, PreviewMode mode, int? only)
    {
        var parts = model.Parts.Where(p => (only is null || p.Owner == only)).ToList();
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

    static Vector3D Explode(TiltModel model, TiltPart part)
    {
        const double gap = 22;
        // Upper units are lifted off those below.
        double up = TiltModelBuilder.PlaceOf(model.Project, part.Owner).Z > 5 ? 1 + model.Project.Units.Take(part.Owner).Count(u => u.IsOnTop) : 0;
        up *= gap;
        double depth = model.Units[part.Owner].Outside.Y, x = (part.Assembled.Vertices.Average(v => v.X) - TiltModelBuilder.PlaceOf(model.Project, part.Owner).X) > 0 ? gap : -gap;
        return part.Kind switch
        {
            PartKind.Bin => new(0, -depth - gap, up),
            PartKind.Handle or PartKind.Lock or PartKind.LabelInsert or PartKind.Letters => new(0, -depth - 2.5 * gap, up),
            PartKind.Peg => new(0, -depth - 1.8 * gap, up),
            PartKind.Cam => new(0, -depth - gap, up + gap),
            PartKind.Pin => new(x, 0, up),
            PartKind.Key => new(0, -gap, up + gap / 2),
            PartKind.Hook => new(0, gap, up),
            _ => new Vector3D(0, 0, up)
        };
    }
}
