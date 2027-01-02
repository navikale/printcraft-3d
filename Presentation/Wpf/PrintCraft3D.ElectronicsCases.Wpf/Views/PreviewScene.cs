using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.ElectronicsCases.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Views;

enum PreviewMode { Use, Open, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
/// <param name="Part">Null for a board, which is only there to look at.</param>
sealed record ShownPart(EnclosurePart? Part, int Owner, MeshGeometry3D Mesh, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(EnclosureModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(EnclosureModel model, PreviewMode mode, int? only)
    {
        // Copies are only shown where they are printed.
        var parts = model.Parts.Where(p => (only is null || p.Owner == only) && (mode == PreviewMode.Print || p.Copy == 0) && !(mode == PreviewMode.Open && p.Kind is PartKind.Lid or PartKind.Lever && model.Parts.All(o => o.Owner != p.Owner || o.Opened is null))).ToList();
        TriangleMesh MeshOf(EnclosurePart p) => mode == PreviewMode.Print ? p.Printed : mode == PreviewMode.Open && p.Opened is not null ? p.Opened : p.Assembled;
        var boards = mode == PreviewMode.Print ? new() : model.Enclosures.Select((e, i) => (Owner: i, e.Board)).Where(b => only is null || b.Owner == only).ToList();
        var meshes = parts.Select(MeshOf).Concat(boards.Select(b => b.Board)).Distinct().AsParallel().Select(m => (Source: m, Shown: SmoothMesh.Convert(m, 0, m.Vertices.Count))).ToDictionary(m => m.Source, m => m.Shown);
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
            shown.Add(new(part, part.Owner, meshes[MeshOf(part)], offset));
        }
        shown.AddRange(boards.Select(b => new ShownPart(null, b.Owner, meshes[b.Board], mode == PreviewMode.Exploded ? new(0, 0, 45) : new())));
        return new(model, mode, shown);
    }

    static Vector3D Explode(EnclosurePart part) => part.Kind switch { PartKind.Lid => new(0, 0, 80), PartKind.Hook => new(0, 20, -20), PartKind.Pin => new(0, 0, 60), PartKind.Lever => new(0, 0, 60), _ => new() };
}
