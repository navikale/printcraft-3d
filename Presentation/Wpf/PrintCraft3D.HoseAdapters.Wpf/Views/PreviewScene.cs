using System.Windows.Media.Media3D;
using PrintCraft3D.Geometry;
using PrintCraft3D.HoseAdapters.Geometry;

namespace PrintCraft3D.HoseAdapters.Views;

enum PreviewMode { Use, Adapter, Print }

/// <param name="IsFitting">A pipe or a hose, which is only there to look at.</param>
/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(int Owner, bool IsFitting, MeshGeometry3D Mesh, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes are large.</summary>
sealed record PreviewScene(AdapterModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    public static PreviewScene Create(AdapterModel model, PreviewMode mode, int? only)
    {
        // Copies are only shown where they are printed.
        var parts = model.Parts.Where(p => (only is null || p.Owner == only) && (mode == PreviewMode.Print || p.Copy == 0)).ToList();
        var fittings = mode != PreviewMode.Use ? new() : model.Adapters.SelectMany((a, i) => a.Fittings.Select(f => (Owner: i, Mesh: f))).Where(f => only is null || f.Owner == only).ToList();
        var meshes = parts.Select(p => mode == PreviewMode.Print ? p.Printed : p.Assembled).Concat(fittings.Select(f => f.Mesh)).Distinct().AsParallel().Select(m => (Source: m, Shown: SmoothMesh.Convert(m, 0, m.Vertices.Count))).ToDictionary(m => m.Source, m => m.Shown);
        var shown = new List<ShownPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            const double gap = 8;
            var offset = new Vector3D();
            if (mode == PreviewMode.Print)
            {
                if (x > 0 && x + part.Size.X > model.Project.Printer.Width) (x, y, rowDepth) = (0, y + rowDepth + gap, 0);
                offset = new(x, y, 0);
                x += part.Size.X + gap;
                rowDepth = Math.Max(rowDepth, part.Size.Y);
            }
            shown.Add(new(part.Owner, false, meshes[mode == PreviewMode.Print ? part.Printed : part.Assembled], offset));
        }
        shown.AddRange(fittings.Select(f => new ShownPart(f.Owner, true, meshes[f.Mesh], new())));
        return new(model, mode, shown);
    }
}
