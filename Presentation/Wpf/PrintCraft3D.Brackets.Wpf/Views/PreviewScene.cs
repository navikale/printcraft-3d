using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.Brackets.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Views;

enum PreviewMode { Use, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(BracketPart Part, MeshGeometry3D Mesh, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(BracketModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(BracketModel model, PreviewMode mode, int? only)
    {
        // Copies are only shown where they are printed.
        var parts = model.Parts.Where(p => (only is null || p.Owner == only) && (mode == PreviewMode.Print || p.Copy == 0)).ToList();
        var meshes = parts.Select(p => mode == PreviewMode.Print ? p.Printed : p.Assembled).Distinct().AsParallel().Select(m => (Source: m, Shown: SmoothMesh.Convert(m, 0, m.Vertices.Count))).ToDictionary(m => m.Source, m => m.Shown);
        var shown = new List<ShownPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            const double gap = 8;
            var offset = mode == PreviewMode.Exploded ? Explode(part) : new Vector3D();
            if (mode == PreviewMode.Print)
            {
                if (x > 0 && x + part.Size.X > model.Project.Printer.Width) (x, y, rowDepth) = (0, y + rowDepth + gap, 0);
                offset = new(x, y, 0);
                x += part.Size.X + gap;
                rowDepth = Math.Max(rowDepth, part.Size.Y);
            }
            shown.Add(new(part, meshes[mode == PreviewMode.Print ? part.Printed : part.Assembled], offset));
        }
        return new(model, mode, shown);
    }

    static Vector3D Explode(BracketPart part) => part.Kind switch { PartKind.Cap => new(0, -25, 0), PartKind.Hook => new(0, 25, -15), PartKind.Knob => new(0, 0, -20), _ => new() };
}
