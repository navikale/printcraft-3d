using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.Geometry;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins.Views;

enum PreviewMode { Stack, Exploded, Print }

/// <param name="Mesh">Frozen, so it can come from another thread.</param>
/// <param name="Text">The lettering, or null.</param>
/// <param name="Offset">Where the mesh goes in the view.</param>
sealed record ShownPart(StackPart Part, MeshGeometry3D Mesh, MeshGeometry3D? Text, Vector3D Offset);

/// <summary>What the preview shows of a model. Built away from the user interface, because meshes can be large.</summary>
sealed record PreviewScene(StackModel Model, PreviewMode Mode, IReadOnlyList<ShownPart> Parts)
{
    /// <summary>True if lids, drawers and trays are open.</summary>
    public bool IsOpen { get; init; }

    public static PreviewScene Create(StackModel model, PreviewMode mode, int? onlyBin, bool isOpen)
    {
        var parts = model.Parts.Where(p => onlyBin is null || p.Bin == onlyBin).ToList();
        var shown = new List<ShownPart>();
        var meshes = new Dictionary<TriangleMesh, (MeshGeometry3D Body, MeshGeometry3D? Text)>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            var source = mode == PreviewMode.Print ? part.Printed : isOpen && part.Opened is not null ? part.Opened : part.Assembled;
            if (!meshes.TryGetValue(source, out var mesh)) meshes[source] = mesh = (Convert(source, 0, part.TextStart), part.TextStart < source.Vertices.Count ? Convert(source, part.TextStart, source.Vertices.Count) : null);
            var offset = new Vector3D();
            // Everything else is lifted off the base ring.
            if (mode == PreviewMode.Exploded) offset = part.Kind == PartKind.BaseRing ? new() : Explode(model, part) + new Vector3D(0, 0, model.Parts.Any(p => p.Kind == PartKind.BaseRing) ? 15 : 0);
            if (mode == PreviewMode.Print)
            {
                const double gap = 8;
                if (x > 0 && x + part.Size.X > model.Project.Printer.Width) (x, y, rowDepth) = (0, y + rowDepth + gap, 0);
                offset = new(x, y, 0);
                x += part.Size.X + gap;
                rowDepth = Math.Max(rowDepth, part.Size.Y);
            }
            shown.Add(new(part, mesh.Body, mesh.Text, offset));
        }
        return new(model, mode, shown) { IsOpen = isOpen };
    }

    static Vector3D Explode(StackModel model, StackPart part)
    {
        const double gap = 30;
        var bins = model.Project.Bins;
        // Parts that come out of a bin at the top need room below the next one.
        double Space(BinDesign b) => gap + (!b.Insert.IsUsed && (b.Slots.Layout == SlotLayout.None || b.Slots.Dividers == 0) ? 0 : b.Height) + (b.Lid.Style == LidStyle.None ? 0 : gap);
        double below = bins.Take(part.Bin).Sum(Space);
        var bin = bins[part.Bin];
        if (model.Project.FoldOut.IsUsed)
        {
            double middle = model.Project.Frame.Depth / 2, lift = part.Bin == 0 ? 0 : gap * 2;
            var (x, y) = (part.Assembled.Vertices.Average(v => v.X), part.Assembled.Vertices.Average(v => v.Y));
            var side = new Vector3D(0, part.Bin == 0 ? 0 : y < middle ? -gap : gap, lift);
            return part.Kind switch
            {
                PartKind.Link => new(x < model.Project.Frame.Width / 2 ? -gap : gap, 0, gap),
                PartKind.Handle => new(x < model.Project.Frame.Width / 2 ? -gap : gap, 0, 0),
                PartKind.Lid => side + new Vector3D(0, 0, gap * 2 + bin.Height),
                PartKind.Insert => side + new Vector3D(0, 0, bin.Height + 5),
                PartKind.LabelInsert or PartKind.Letters => side + new Vector3D(0, y < middle ? -gap : gap, 0),
                _ => side
            };
        }
        // Sleeve, carriage and drawer one behind the other
        double depth = model.Project.Frame.Depth, drawn = model.Parts.Any(p => p.Kind == PartKind.Carriage) ? depth * 2.2 : depth * .75;
        return part.Kind switch
        {
            PartKind.Lid => new(0, 0, below + Space(bin) - gap / 2),
            PartKind.Seal => new(0, 0, below + Space(bin) - gap),
            PartKind.Carriage => new(0, -drawn / 2, below),
            PartKind.Drawer => new(0, -drawn, below),
            PartKind.Key when part.Name.EndsWith("stack key") => new(0, -gap * 1.5, below + gap / 2),
            PartKind.Knob when !model.Project.Drawers.IsUsed => new(0, -gap, below),
            PartKind.Knob => new(0, -drawn - gap, below),
            PartKind.HingedLid => new(0, -gap * 1.5, below + gap / 2),
            PartKind.Hook => new(0, gap, below - 8),
            PartKind.Pin when part.Name.EndsWith("lever pin") => Outwards(1.5),
            PartKind.Pin => new(0, 0, below + Space(bin) - gap),
            PartKind.Latch => Outwards(),
            PartKind.Insert when model.Project.Drawers.IsUsed => new(0, -drawn, below + bin.Height * .85),
            PartKind.Divider or PartKind.Insert => new(0, 0, below + bin.Height * .85),
            PartKind.LabelInsert or PartKind.Letters when model.Project.Drawers.IsUsed => new(0, -drawn - gap * .5, below),
            PartKind.LabelInsert or PartKind.Letters => bin.Label.Wall switch { Walls.Front => new(0, -gap, below), Walls.Back => new(0, gap, below), Walls.Left => new(-gap, 0, below), _ => new Vector3D(gap, 0, below) },
            _ => new(0, 0, below)
        };

        // Latches come off sideways.
        Vector3D Outwards(double times = 1)
        {
            var (x, y) = (part.Assembled.Vertices.Average(v => v.X), part.Assembled.Vertices.Average(v => v.Y));
            bool isSideways = part.Name.EndsWith("lid latch lever") ? bin.Lid.Hinge is HingeSide.Left or HingeSide.Right : model.Project.Frame.Latches == LatchSides.LeftAndRight;
            return isSideways ? new(times * (x < model.Project.Frame.Width / 2 ? -gap : gap), 0, below) : new(0, times * (y < SteppedStack.FrameOf(model.Project, 0).Depth / 2 ? -gap : gap), below);
        }
    }

    /// <summary>Converts a mesh, with normals that are smooth around rounded corners but not across edges.</summary>
    static MeshGeometry3D Convert(TriangleMesh mesh, int from, int to)
    {
        const double smooth = .9;
        var all = mesh.Faces.Where(f => f.A >= from && f.A < to).ToList();
        int count = all.Count * 3;
        var positions = new Point3DCollection(count);
        var normals = new Vector3DCollection(count);
        var indices = new Int32Collection(count);
        var faceNormals = new Vector3D[all.Count];
        var around = new Dictionary<(long, long, long), List<int>>();
        static (long, long, long) Place(V3 v) => ((long)Math.Round(v.X * 1000), (long)Math.Round(v.Y * 1000), (long)Math.Round(v.Z * 1000));
        for (int i = 0; i < faceNormals.Length; i++)
        {
            var (a, b, c) = all[i];
            var n = V3.Cross(mesh.Vertices[b] - mesh.Vertices[a], mesh.Vertices[c] - mesh.Vertices[a]);
            // Kept as long as the face is large, so slivers do not tint their surroundings.
            faceNormals[i] = new(n.X, n.Y, n.Z);
            foreach (int corner in new[] { a, b, c })
            {
                var place = Place(mesh.Vertices[corner]);
                if (!around.TryGetValue(place, out var faces)) around[place] = faces = new();
                faces.Add(i);
            }
        }
        for (int i = 0; i < faceNormals.Length; i++)
        {
            var own = faceNormals[i];
            if (own.LengthSquared < 1e-12) continue;
            own.Normalize();
            foreach (int corner in new[] { all[i].A, all[i].B, all[i].C })
            {
                var v = mesh.Vertices[corner];
                var sum = new Vector3D();
                foreach (int other in around[Place(v)]) if (Vector3D.DotProduct(own, faceNormals[other]) >= smooth * faceNormals[other].Length) sum += faceNormals[other];
                sum.Normalize();
                indices.Add(positions.Count);
                positions.Add(new(v.X, v.Y, v.Z));
                normals.Add(sum);
            }
        }
        var result = new MeshGeometry3D { Positions = positions, Normals = normals, TriangleIndices = indices };
        result.Freeze();
        return result;
    }
}
