using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.Canisters.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Views;

enum PreviewMode { Stack, Open, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Text">The lettering, or null.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(CanisterPart Part, MeshGeometry3D Mesh, MeshGeometry3D? Text, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(CanisterModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(CanisterModel model, PreviewMode mode, int? only)
    {
        var parts = model.Parts.Where(p => only is null || p.Owner == only).ToList();
        var meshes = parts.AsParallel().AsOrdered().Select(part =>
        {
            var source = mode switch { PreviewMode.Print => part.Printed, PreviewMode.Open => part.Opened ?? part.Assembled, _ => part.Assembled };
            return (Body: SmoothMesh.Convert(source, 0, part.TextStart), Text: part.TextStart < source.Vertices.Count ? SmoothMesh.Convert(source, part.TextStart, source.Vertices.Count) : null);
        }).ToList();
        var shown = new List<ShownPart>();
        double x = 0, y = 0, rowDepth = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var offset = new Vector3D(0, 0, mode == PreviewMode.Exploded ? part.Lift : 0);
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
}
