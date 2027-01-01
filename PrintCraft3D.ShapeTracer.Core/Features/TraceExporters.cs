using System.Text;
using PrintCraft3D.Export;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Geometry;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface ITraceExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    /// <summary>Goes behind the name of the project in the suggested file name.</summary>
    string Suffix { get; }
    void Write(Stream stream, TraceModel model);
}

static class Printed
{
    public static MeshPart Of(TraceModel model, TriangleMesh? mesh, string name)
    {
        if (mesh is null) throw new InvalidOperationException("There is no block yet. Trace something first, and make sure that it fits the block.");
        var result = new TriangleMesh();
        var (x, y) = (mesh.Vertices.Min(v => v.X), mesh.Vertices.Min(v => v.Y));
        result.Vertices.AddRange(mesh.Vertices.Select(v => new V3(v.X - x, v.Y - y, v.Z)));
        result.Faces.AddRange(mesh.Faces);
        result.SolidStarts.AddRange(mesh.SolidStarts);
        return new(name, result, 0, 0);
    }

    /// <summary>The block, or all of its pieces with their keys in rows as wide as the printer.</summary>
    public static IReadOnlyList<MeshPart> Parts(TraceModel model)
    {
        if (model.Pieces.Count == 0) return new[] { Of(model, model.Mesh, model.Project.Name) };
        return Rows(model, Each(model));
    }

    /// <summary>Every piece and key, turned so that it fits the printer.</summary>
    public static IEnumerable<(string Name, TriangleMesh Mesh, double Width, double Depth)> Each(TraceModel model)
    {
        foreach (var (name, mesh) in model.Pieces.Select(p => (p.Name, p.Mesh)).Concat(model.Keys))
        {
            var (laid, width, depth) = PieceEdges.Laid(mesh);
            var printer = model.Project.Printer;
            if ((width > printer.Width || depth > printer.Depth) && depth <= printer.Width && width <= printer.Depth) (laid, width, depth) = PieceEdges.Laid(mesh, isTurned: true);
            yield return (name, laid, width, depth);
        }
    }

    public static IReadOnlyList<MeshPart> Rows(TraceModel model, IEnumerable<(string Name, TriangleMesh Mesh, double Width, double Depth)> parts)
    {
        const double gap = 8;
        var result = new List<MeshPart>();
        double x = 0, y = 0, row = 0;
        foreach (var (name, mesh, width, depth) in parts)
        {
            if (x > 0 && x + width > model.Project.Printer.Width) (x, y, row) = (0, y + row + gap, 0);
            var placed = new TriangleMesh();
            placed.Vertices.AddRange(mesh.Vertices.Select(v => new V3(v.X + x, v.Y + y, v.Z)));
            placed.Faces.AddRange(mesh.Faces);
            placed.SolidStarts.AddRange(mesh.SolidStarts);
            result.Add(new(name, placed, x, y));
            (x, row) = (x + width + gap, Math.Max(row, depth));
        }
        return result;
    }
}

public sealed class ThreeMfExporter : ITraceExporter
{
    public string Label => "Block as 3MF (.3mf)";
    public string Extension => "3mf";
    public string Suffix => "";
    public void Write(Stream stream, TraceModel model) => ThreeMfWriter.Write(stream, Printed.Parts(model));
}

public sealed class StlExporter : ITraceExporter
{
    public string Label => "Block as STL (.stl)";
    public string Extension => "stl";
    public string Suffix => "";
    public void Write(Stream stream, TraceModel model) => StlWriter.Write(stream, "PrintCraft-3D traced inset", Printed.Parts(model));
}

public sealed class TestPieceExporter : ITraceExporter
{
    public string Label => "Thin test piece to try the fit (.stl)";
    public string Extension => "stl";
    public string Suffix => " test piece";
    public void Write(Stream stream, TraceModel model)
    {
        if (model.Pieces.Count == 0 || model.TestPiece is null) StlWriter.Write(stream, "PrintCraft-3D test piece", new[] { Printed.Of(model, model.TestPiece, model.Project.Name) });
        else
        {
            // Cut like the block, but without joints.
            double x = model.Area.X + model.Area.Width / 2, y = model.Area.Y + model.Area.Height / 2;
            StlWriter.Write(stream, "PrintCraft-3D test piece", Printed.Rows(model, model.Pieces.Select(p =>
            {
                var (mesh, width, depth) = PieceEdges.Laid(MeshCut.Within(model.TestPiece, new(p.Area.X - x, p.Area.Y - y, p.Area.Width, p.Area.Height)));
                return (p.Name, mesh, width, depth);
            })));
        }
    }
}

/// <summary>Writes a ZIP with one STL file for each piece, and how to put them together.</summary>
public sealed class PieceKitExporter : ITraceExporter
{
    public string Label => "Every piece as its own STL (.zip)";
    public string Extension => "zip";
    public string Suffix => " pieces";

    public void Write(Stream stream, TraceModel model)
    {
        using var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true);
        var parts = model.Pieces.Count > 0 ? Printed.Each(model).ToList() : new() { (model.Project.Name, Printed.Of(model, model.Mesh, model.Project.Name).Mesh, model.Area.Width, model.Area.Height) };
        var lines = new List<string>();
        foreach (var (name, mesh, width, depth) in parts)
        {
            string file = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c)) + ".stl";
            using (var entry = zip.CreateEntry(file).Open()) StlWriter.Write(entry, "PrintCraft-3D traced inset", new[] { new MeshPart(name, mesh, 0, 0) });
            lines.Add($"{file}  ({width:0.#} x {depth:0.#} mm)");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine(model.Project.Name);
        guide.WriteLine();
        foreach (string line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts lie as they should be printed, and need no supports.");
        if (model.Pieces.Count == 0) return;
        guide.WriteLine("Pieces are numbered in rows from the upper left corner.");
        guide.WriteLine(model.Split?.Joint?.Guide ?? "The pieces have flat faces. Lay them beside each other, or glue them.");
    }
}

/// <summary>The openings in their true size, for cutting foam with a laser or by hand.</summary>
public sealed class SvgExporter : ITraceExporter
{
    public string Label => "Outlines in true size, for foam (.svg)";
    public string Extension => "svg";
    public string Suffix => " outlines";

    public void Write(Stream stream, TraceModel model)
    {
        if (model.Inset is null) throw new InvalidOperationException("There is nothing to cut out yet.");
        var (area, shape) = (model.Area, InsetShape.Of(model.Inset));
        static string F(double v) => ExportNumber.Format(v);
        string Path(Outline o) => "M" + string.Join(" L", o.Select(q => $"{F(q.X - area.X)},{F(area.Bottom - q.Y)}")) + " Z";
        using var w = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
        w.WriteLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(area.Width)}mm\" height=\"{F(area.Height)}mm\" viewBox=\"0 0 {F(area.Width)} {F(area.Height)}\" fill=\"none\" stroke=\"black\" stroke-width=\"0.1\">");
        double radius = Math.Min(model.Project.Block.CornerRadius, Math.Min(area.Width, area.Height) * .45);
        w.WriteLine($"  <rect width=\"{F(area.Width)}\" height=\"{F(area.Height)}\" rx=\"{F(radius)}\"/>");
        foreach (var loop in shape.Openings.Select(o => o.Lower).Concat(shape.Pegs.SelectMany(p => p.Holes.Prepend(p.Outline)))) w.WriteLine($"  <path d=\"{Path(loop)}\"/>");
        w.WriteLine("</svg>");
    }
}
