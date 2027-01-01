using System.IO.Compression;
using PrintCraft3D.Geometry;
using PrintCraft3D.Frames.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.Frames.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface IFrameExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(FrameProject project, int selected);
    void Write(Stream stream, FrameModel model, int selected);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<FramePart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, FrameModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : IFrameExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(FrameProject project, int selected) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, FrameModel model, int selected) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts.Where(p => p.IsPrinted), model.Project.Printer));
}

public sealed class SelectedFrameExporter : IFrameExporter
{
    public string Label => "Selected frame with its parts (.stl)";
    public string Extension => "stl";
    public string FileName(FrameProject project, int selected) => PrintBed.SafeName(project.Frames[selected].Name);
    public void Write(Stream stream, FrameModel model, int selected) =>
        StlWriter.Write(stream, "PrintCraft-3D frame", PrintBed.Arrange(model.Parts.Where(p => p.IsPrinted && p.Owner == selected), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per part, and a list of what to print.</summary>
public sealed class PrintKitExporter : IFrameExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(FrameProject project, int selected) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, FrameModel model, int selected)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts.Where(p => p.IsPrinted))
        {
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D frame", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm)");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: frames");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts lie as they should be printed, and need no supports.");
        if (model.Frames.Any(f => f.Needs.Count > 0))
        {
            guide.WriteLine();
            guide.WriteLine("What is not printed:");
            foreach (var frame in model.Frames) foreach (var need in frame.Needs) guide.WriteLine($"{frame.Name}: {need}");
        }
        guide.WriteLine();
        if (model.Frames.Any(f => f.Pieces > 1)) guide.WriteLine("Lay the pieces of a frame on their front in the order of their numbers, which run counter-clockwise as seen from the front. Press the keys into the pockets at the back, with a drop of glue.");
        else if (model.Project.HasSideKeys) guide.WriteLine("Lay neighboring frames on their front and press the keys into the pockets at the back.");
        if (model.Project.Frames.Any(f => f.HasRebate)) guide.WriteLine("Put everything in from behind, in this order: glass, mat, spacer, picture, back.");
        if (model.Parts.Any(p => p.Kind == PartKind.Letters)) guide.WriteLine("Glue the letters onto the front. They lie flat, at the distances they have there.");
        if (model.Parts.Any(p => p.Kind == PartKind.Button)) guide.WriteLine("Screw the turning buttons on so that they still turn.");
        foreach (var frame in model.Frames) foreach (var note in frame.Notes) guide.WriteLine($"{frame.Name}: {note}");
    }
}
