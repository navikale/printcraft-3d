using System.IO.Compression;
using PrintCraft3D.Geometry;
using PrintCraft3D.WoodworkingJigs.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.WoodworkingJigs.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface IJigExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(JigProject project, int selected);
    void Write(Stream stream, JigModel model, int selected);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<JigPart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, JigModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : IJigExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(JigProject project, int selected) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, JigModel model, int selected) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts, model.Project.Printer));
}

public sealed class SelectedJigExporter : IJigExporter
{
    public string Label => "Selected jig with its copies (.stl)";
    public string Extension => "stl";
    public string FileName(JigProject project, int selected) => PrintBed.SafeName(project.Jigs[selected].Name);
    public void Write(Stream stream, JigModel model, int selected) =>
        StlWriter.Write(stream, "PrintCraft-3D jig", PrintBed.Arrange(model.Parts.Where(p => p.Owner == selected), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per part, and a list of what to print.</summary>
public sealed class PrintKitExporter : IJigExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(JigProject project, int selected) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, JigModel model, int selected)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in model.Parts)
        {
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D jig", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm)");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: woodworking jigs");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine("All parts stand as they should be printed, without supports. Use 4 or more walls, so that holes and edges last.");
        guide.WriteLine("Try a jig on scrap wood first. Clamp it and the wood, keep hands away from the cutter, and wear eye protection.");
        guide.WriteLine("Drills wear plastic holes out, and hot bits melt them: drill slowly, use metal sleeves for many holes, and replace worn jigs.");
        guide.WriteLine();
        if (model.Hardware.Count > 0) guide.WriteLine("To buy:");
        foreach (var item in model.Hardware) guide.WriteLine($"  {item}");
        guide.WriteLine();
        foreach (var jig in model.Jigs) foreach (var note in jig.Hints.Concat(jig.Notes)) guide.WriteLine($"{jig.Name}: {note}");
    }
}

/// <summary>Writes the selected jig from above in its true size, to print on paper or to open in a drawing program.</summary>
public sealed class PaperExporter : IJigExporter
{
    public string Label => "Paper template of the selected jig, 1:1 (.svg)";
    public string Extension => "svg";
    public string FileName(JigProject project, int selected) => PrintBed.SafeName(project.Jigs[selected].Name) + " template";

    public void Write(Stream stream, JigModel model, int selected)
    {
        var jig = model.Project.Jigs[selected];
        if (!jig.IsPlate) throw new InvalidOperationException("This jig has no paper template. Choose a jig with a plate.");
        static string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        const double gap = 12, edge = 8;
        // Paper is not limited by the printer.
        var plates = new JigLayout(jig, model.Project.Printer with { Width = 2000, Depth = 2000 }).Plates;
        double width = plates.Sum(p => p.Bounds.Width) + gap * (plates.Count - 1) + 2 * edge, height = plates.Max(p => p.Bounds.Height) + 2 * edge + 8, x = edge;
        using var w = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };
        w.WriteLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{N(width)}mm\" height=\"{N(height)}mm\" viewBox=\"0 0 {N(width)} {N(height)}\" fill=\"none\" stroke=\"#000\" stroke-width=\"0.2\">");
        foreach (var plate in plates)
        {
            var b = plate.Bounds;
            double left = x - b.X, top = edge + b.Bottom;
            string Path(Outline o) => "M" + string.Join("L", o.Select(q => $"{N(left + q.X)},{N(top - q.Y)}")) + "Z";
            w.WriteLine($"<path d=\"{Path(plate.Edge)}\"/>");
            foreach (var stop in plate.Stops) w.WriteLine($"<path d=\"{Path(stop.Shape)}\" stroke-dasharray=\"2 1\"/>");
            foreach (var hole in plate.Holes) w.WriteLine($"<path d=\"{Path(hole.Rings[0].Ring)}\"/>");
            foreach (var (hx, hy) in plate.Targets) w.WriteLine($"<path d=\"M{N(left + hx - 3)},{N(top - hy)}h6M{N(left + hx)},{N(top - hy - 3)}v6\"/>");
            x += b.Width + gap;
        }
        // To check that nothing was scaled.
        w.WriteLine($"<path d=\"M{N(edge)},{N(height - 5)}h50m0,-1.5v3m-50,0v-3\"/>");
        w.WriteLine($"<text x=\"{N(edge + 52)}\" y=\"{N(height - 4)}\" font-family=\"sans-serif\" font-size=\"3\" fill=\"#000\" stroke=\"none\">50 mm. Print at 100 %.</text>");
        w.WriteLine("</svg>");
    }
}
