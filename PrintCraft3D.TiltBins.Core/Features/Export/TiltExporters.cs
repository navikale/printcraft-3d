using System.IO.Compression;
using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.TiltBins.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface ITiltExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(TiltProject project, int selected);
    void Write(Stream stream, TiltModel model, int selected);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<TiltPart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, TiltModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : ITiltExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(TiltProject project, int selected) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, TiltModel model, int selected) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts, model.Project.Printer));
}

public sealed class SelectedUnitExporter : ITiltExporter
{
    public string Label => "Selected unit with its parts (.stl)";
    public string Extension => "stl";
    public string FileName(TiltProject project, int selected) => PrintBed.SafeName(project.Units[selected].Name);
    public void Write(Stream stream, TiltModel model, int selected) =>
        StlWriter.Write(stream, "PrintCraft-3D tilt-out bin", PrintBed.Arrange(model.Parts.Where(p => p.Owner == selected), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per part, and a list of what to print.</summary>
public sealed class PrintKitExporter : ITiltExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(TiltProject project, int selected) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, TiltModel model, int selected)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts)
        {
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D tilt-out bin", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm)");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: tilt-out bins");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts lie as they should be printed.");
        guide.WriteLine("Cabinets lie on their backs, so nothing has to be bridged. With a mounting at the back, they stand. Only fixed hooks need supports.");
        guide.WriteLine();
        foreach (var magnets in model.Magnets) guide.WriteLine($"Magnets to buy: {magnets}.");
        if (CabinetJoints.StackGuide(model.Project) is { } stacked) guide.WriteLine(stacked);
        if (model.Project.Joints.Sides != SideJoint.None) guide.WriteLine(model.Project.Joints.SideLink.Guide(isFromBehind: true));
        if (model.Parts.Any(p => p.Kind == PartKind.LabelInsert)) guide.WriteLine("Slide each label into its holder from above.");
        if (model.Parts.Any(p => p.Kind == PartKind.Letters)) guide.WriteLine("Glue the letters onto the front. They lie flat, at the distances they have there.");
        foreach (var unit in model.Units) foreach (var note in unit.Notes) guide.WriteLine($"{unit.Name}: {note}");
    }
}
