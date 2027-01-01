using PrintCraft3D.Geometry;
using System.IO.Compression;
using PrintCraft3D.Canisters.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.Canisters.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface ICanisterExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(CanisterProject project, int selected);
    void Write(Stream stream, CanisterModel model, int selected);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<CanisterPart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, CanisterModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : ICanisterExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(CanisterProject project, int selected) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, CanisterModel model, int selected) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts, model.Project.Printer));
}

public sealed class SelectedCanisterExporter : ICanisterExporter
{
    public string Label => "Selected canister with its parts (.stl)";
    public string Extension => "stl";
    public string FileName(CanisterProject project, int selected) => PrintBed.SafeName(project.Canisters[selected].Name);
    public void Write(Stream stream, CanisterModel model, int selected) =>
        StlWriter.Write(stream, "PrintCraft-3D canister", PrintBed.Arrange(model.Parts.Where(p => p.Owner == selected), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per part, and a list of what to print.</summary>
public sealed class PrintKitExporter : ICanisterExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(CanisterProject project, int selected) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, CanisterModel model, int selected)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts)
        {
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D canister", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm){(part.Kind == PartKind.Seal ? "  Print in a soft material, such as TPU." : "")}");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: canisters and trays");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts lie as they should be printed.");
        if (model.Parts.Any(p => p.Kind == PartKind.Floor)) guide.WriteLine("Drop each floor in through the neck onto its ledge. A little glue around it makes it tight.");
        if (model.Parts.Any(p => p.Kind == PartKind.BaseRing)) guide.WriteLine("Push the base rings on from below. Glue them if they are loose.");
        if (model.Parts.Any(p => p.Kind == PartKind.Foot && model.Project.Canisters[p.Owner].Feet.Mount == FootMount.Peg)) guide.WriteLine("Push the pegs of the feet into the sockets below the floor. Glue them if they are loose.");
        if (model.Parts.Any(p => p.Kind == PartKind.LabelInsert)) guide.WriteLine("Slide each label into its holder from above. Change the color of the filament for its letters.");
        if (model.Parts.Any(p => p.Kind == PartKind.Letters)) guide.WriteLine("Glue the letters onto the front. They lie flat, at the distances they have there.");
        if (model.Project.Frame.SideJoint != SideJoint.None) guide.WriteLine(model.Project.Frame.SideLink.Guide());
        foreach (var canister in model.Project.Canisters.Where(c => model.Project.Frame.IsOpen && c.ScrewHoles > 0)) guide.WriteLine($"{canister.Name}: fasten it with {canister.ScrewHoles} countersunk screws of {canister.ScrewDiameter:0.#} mm.");
        foreach (var canister in model.Canisters) foreach (var note in canister.Notes) guide.WriteLine($"{canister.Name}: {note}");
    }
}
