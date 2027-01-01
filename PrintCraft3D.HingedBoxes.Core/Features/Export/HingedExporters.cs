using System.IO.Compression;
using PrintCraft3D.Geometry;
using PrintCraft3D.HingedBoxes.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.HingedBoxes.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface IHingedExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(HingedProject project, int selected);
    void Write(Stream stream, HingedModel model, int selected);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<HingedPart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, HingedModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : IHingedExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(HingedProject project, int selected) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, HingedModel model, int selected) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts.Where(p => p.IsPrinted), model.Project.Printer));
}

public sealed class SelectedBoxExporter : IHingedExporter
{
    public string Label => "Selected box with its parts (.stl)";
    public string Extension => "stl";
    public string FileName(HingedProject project, int selected) => PrintBed.SafeName(project.Boxes[selected].Name);
    public void Write(Stream stream, HingedModel model, int selected) =>
        StlWriter.Write(stream, "PrintCraft-3D box", PrintBed.Arrange(model.Parts.Where(p => p.IsPrinted && p.Owner == selected), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per part, and a list of what to print.</summary>
public sealed class PrintKitExporter : IHingedExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(HingedProject project, int selected) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, HingedModel model, int selected)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts.Where(p => p.IsPrinted))
        {
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D box", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm){(part.Kind == PartKind.Gasket ? "  Print in a soft material, such as TPU." : "")}");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: hinged boxes");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts lie as they should be printed.");
        guide.WriteLine("PETG or ABS lasts longer than PLA for latches and hinges. Print latches with four or more walls.");
        guide.WriteLine();
        if (model.Boxes.Any(b => b.Screws.Count > 0)) guide.WriteLine("Screws, which are not printed:");
        foreach (var box in model.Boxes) foreach (var screw in box.Screws) guide.WriteLine($"{box.Name}: {screw}");
        if (model.Boxes.Any(b => b.Screws.Count > 0)) guide.WriteLine("Every screw bites into the last part it goes through, and turns freely in the others. Leave hinges and latches a little loose.");
        if (model.Parts.Any(p => p.Kind == PartKind.LabelInsert)) guide.WriteLine("Slide each label into its holder from above.");
        if (model.Parts.Any(p => p.Kind == PartKind.Letters)) guide.WriteLine("Glue the letters onto the front. They lie flat, at the distances they have there.");
        if (model.Parts.Any(p => p.Kind == PartKind.BaseRing)) guide.WriteLine("Push the base rings on from below. Glue them if they are loose, or print them in TPU as bumpers.");
        if (model.Project.SideJoint != SideJoint.None) guide.WriteLine(model.Project.SideLink.Guide());
        foreach (var box in model.Boxes) foreach (var note in box.Notes) guide.WriteLine($"{box.Name}: {note}");
    }
}
