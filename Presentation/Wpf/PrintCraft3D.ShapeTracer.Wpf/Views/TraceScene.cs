using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;
using PrintCraft3D.ShapeTracer.Shapes;
using Shape = System.Windows.Media.Geometry;

namespace PrintCraft3D.ShapeTracer.Views;

/// <param name="Seen">The shape where the thing is in the photo, in millimeters on the sheet.</param>
/// <param name="Opening">The pocket with its finger grabs in the inset, or the area that is filled. Null if it is left out.</param>
/// <param name="Edges">Around the openings in the inset, for lining up with them.</param>
/// <param name="Solid">The thing in its pocket. Null for a pocket that was drawn and is cut back, since nothing of its whole form goes in.</param>
sealed record DrawnPart(TracedPart Part, Shape Seen, Shape? Opening, IReadOnlyList<Outline> Edges, MeshGeometry3D? Solid)
{
    /// <summary>The shape with the clearance around it, in the photo. Null without one.</summary>
    public Shape? Room { get; init; }
}

/// <summary>Everything the views show of a project. Built away from the user interface, and frozen.</summary>
sealed record TraceScene(TraceModel Model, CameraPose? Camera, BitmapSource? Photo, BitmapSource? Sheet, IReadOnlyList<DrawnPart> Parts, MeshGeometry3D? Body, MeshGeometry3D? Text)
{
    /// <summary>The pieces of a block that was cut, each where it is when they are shown apart. Empty for a block in one piece.</summary>
    public IReadOnlyList<(MeshGeometry3D Mesh, V3 Offset)> Pieces { get; init; } = Array.Empty<(MeshGeometry3D, V3)>();

    static IReadOnlyList<(MeshGeometry3D, V3)> Apart(TraceModel model)
    {
        const double gap = 16;
        // As many gaps as there are cuts between a piece and the lower left corner.
        double Offset(double at, IEnumerable<double> edges) => gap * (edges.Select(e => Math.Round(e, 1)).Distinct().Count(e => e < at + .05) - 1);
        var (lefts, fronts) = (model.Pieces.Select(p => p.Area.X).ToList(), model.Pieces.Select(p => p.Area.Y).ToList());
        return model.Pieces.AsParallel().AsOrdered().Select(p => (SmoothMesh.Convert(p.Mesh, 0, p.Mesh.Vertices.Count), new V3(Offset(p.Area.X, lefts), Offset(p.Area.Y, fronts), 0))).ToList();
    }

    public static TraceScene Create(TraceModelBuilder models, TraceStudio studio, TraceProject project, TracePhoto? photo, TraceScene? last, CancellationToken cancel)
    {
        var model = models.Build(project, photo, cancel);
        var (view, sheet) = photo is null ? (null, null) : (studio.View(photo, project.Trace), studio.Sheet(photo, project.Trace));
        // Pictures are large, so those that are the same are used again.
        var picture = view is null ? null : last?.Model.Project.Photo == project.Photo && last.Photo is not null ? last.Photo : Picture(view.Photo.Width, view.Photo.Height, view.Photo.Bytes);
        var above = sheet is null ? null : last?.Sheet is not null && last.Model.Project.Photo == project.Photo && last.Model.Project.Trace.Paper == project.Trace.Paper && last.Model.Project.Trace.Corners.SequenceEqual(project.Trace.Corners) ? last.Sheet : Picture(sheet.Columns, sheet.Rows, Flipped(sheet));
        cancel.ThrowIfCancellationRequested();
        var parts = model.Parts.AsParallel().AsOrdered().Select(part =>
        {
            var seen = Area(part.Shape.Holes.Prepend(part.Shape.Outline).Select(o => o.ConvertAll(q => ShapeFitter.Seen(q, part.Item, view?.Camera))));
            var room = part.Item is { IsDrawn: false, Room: > 0 } ? Area(DistanceField.Grown(new[] { part.OnSheet.Outline }, part.Item.Room).Select(o => o.ConvertAll(q => ShapeFitter.Seen(q, part.Item, view?.Camera)))) : null;
            // The material that stays is shown where the opening of a cutout would be.
            if (part.Filled.Count > 0) return new DrawnPart(part, seen, Area(part.Filled), part.Filled, null) { Room = room };
            if (part.Placed is not { } placed) return new DrawnPart(part, seen, null, Array.Empty<Outline>(), null);
            var shape = InsetShape.Of(new() { Bevel = 0, Pockets = new[] { placed } });
            var solid = new TriangleMesh();
            double floor = model.Height - (placed.Depth > 0 ? Math.Min(placed.Depth, model.Height) : model.Height);
            // The block stands with its middle at the origin.
            var (x, y) = (-model.Area.X - model.Area.Width / 2, -model.Area.Y - model.Area.Height / 2);
            Solids.Upright(solid, Outlines.Translate(placed.Outline, x, y), placed.Holes.Select(h => Outlines.Translate(TracedInset.ToOutline(h), x, y)), floor, floor + model.Height);
            return new DrawnPart(part, seen, Area(shape.Openings.Select(o => o.Lower).Concat(shape.Pegs.SelectMany(p => p.Holes.Prepend(p.Outline)))), shape.Openings.Select(o => o.Lower).ToList(), part.Item.IsDrawn && placed.Kept.Count > 0 ? null : SmoothMesh.Convert(solid, 0, solid.Vertices.Count)) { Room = room };
        }).ToList();
        cancel.ThrowIfCancellationRequested();
        var letters = model.Mesh is { } all && model.TextStart < all.Vertices.Count ? SmoothMesh.Convert(all, model.TextStart, all.Vertices.Count) : null;
        if (model.Mesh is not null && project.Block.CaptionStyle == CaptionStyle.Cut && model.Caption is { } caption)
        {
            // The ground of cut letters is painted, so they can be read.
            var ground = new TriangleMesh();
            var (x, y) = (-model.Area.X - model.Area.Width / 2, -model.Area.Y - model.Area.Height / 2);
            double at = model.Height - Captions.Depth;
            foreach (var (letter, holes) in Lettering.Grouped(caption.Letters.ToList())) Solids.Upright(ground, Outlines.Translate(letter, x, y), holes.Select(h => Outlines.Translate(h, x, y)), at - .1, at + .05);
            letters = SmoothMesh.Convert(ground, 0, ground.Vertices.Count);
        }
        return new(model, view?.Camera, picture, above, parts, model.Mesh is { } mesh ? SmoothMesh.Convert(mesh, 0, model.TextStart) : null, letters) { Pieces = Apart(model) };
    }

    static BitmapSource Picture(int width, int height, byte[] bytes)
    {
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, bytes, width * 3);
        picture.Freeze();
        return picture;
    }

    /// <summary>Row by row from the top, as pictures are.</summary>
    static byte[] Flipped(SheetImage sheet)
    {
        int row = sheet.Columns * 3;
        var result = new byte[sheet.Bytes.Length];
        for (int y = 0; y < sheet.Rows; y++) Buffer.BlockCopy(sheet.Bytes, y * row, result, (sheet.Rows - 1 - y) * row, row);
        return result;
    }

    /// <summary>The area between outlines.</summary>
    public static Shape Area(IEnumerable<Outline> outlines)
    {
        var shape = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (var pen = shape.Open())
            foreach (var outline in outlines)
            {
                pen.BeginFigure(new(outline[0].X, outline[0].Y), true, true);
                pen.PolyLineTo(outline.Skip(1).Select(q => new Point(q.X, q.Y)).ToList(), true, true);
            }
        shape.Freeze();
        return shape;
    }
}
