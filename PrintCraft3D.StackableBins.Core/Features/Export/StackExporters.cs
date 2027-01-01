using PrintCraft3D.Geometry;
using System.IO.Compression;
using PrintCraft3D.Export;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins.Features.Export;

/// <summary>Writes a model in one file format. Register an implementation and every user interface offers it.</summary>
public interface IStackExporter
{
    /// <summary>Name of the format in a menu.</summary>
    string Label { get; }
    /// <summary>Without the dot.</summary>
    string Extension { get; }
    string FileName(StackProject project, int selectedBin);
    void Write(Stream stream, StackModel model, int selectedBin);
}

static class PrintBed
{
    const double Gap = 8;

    /// <summary>Lays parts out in rows as wide as the printer.</summary>
    public static List<MeshPart> Arrange(IEnumerable<StackPart> parts, Printer printer)
    {
        var result = new List<MeshPart>();
        double x = 0, y = 0, rowDepth = 0;
        foreach (var part in parts)
        {
            if (x > 0 && x + part.Size.X > printer.Width) (x, y, rowDepth) = (0, y + rowDepth + Gap, 0);
            result.Add(new(part.Name, StackModelBuilder.Moved(part.Printed, x, y, 0), x, y));
            x += part.Size.X + Gap;
            rowDepth = Math.Max(rowDepth, part.Size.Y);
        }
        return result;
    }

    public static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c));
}

public sealed class ThreeMfExporter : IStackExporter
{
    public string Label => "All parts as 3MF (.3mf)";
    public string Extension => "3mf";
    public string FileName(StackProject project, int selectedBin) => PrintBed.SafeName(project.Name);
    public void Write(Stream stream, StackModel model, int selectedBin) => ThreeMfWriter.Write(stream, PrintBed.Arrange(model.Parts, model.Project.Printer));
}

public sealed class SelectedBinExporter : IStackExporter
{
    public string Label => "Selected bin with its parts (.stl)";
    public string Extension => "stl";
    public string FileName(StackProject project, int selectedBin) => PrintBed.SafeName(project.Bins[selectedBin].Name);
    public void Write(Stream stream, StackModel model, int selectedBin) =>
        StlWriter.Write(stream, "PrintCraft-3D stackable bin", PrintBed.Arrange(model.Parts.Where(p => p.Bin == selectedBin), model.Project.Printer));
}

/// <summary>Writes a ZIP with one STL file per different part, and a list of what to print.</summary>
public sealed class PrintKitExporter : IStackExporter
{
    public string Label => "Print kit (.zip)";
    public string Extension => "zip";
    public string FileName(StackProject project, int selectedBin) => PrintBed.SafeName(project.Name) + " print kit";

    public void Write(Stream stream, StackModel model, int selectedBin)
    {
        var frame = model.Project.Frame;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        var lines = new List<string>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var same in model.Parts.GroupBy(p => (p.Bin, p.Name)))
        {
            var part = same.First();
            string file = PrintBed.SafeName(part.Name), name = file;
            for (int i = 2; !used.Add(name); i++) name = $"{file} {i}";
            using (var entry = zip.CreateEntry($"{name}.stl").Open()) StlWriter.Write(entry, "PrintCraft-3D stackable bin", new[] { new MeshPart(part.Name, part.Printed, 0, 0) });
            lines.Add($"{same.Count()} x {name}.stl  ({part.Size.X:0.#} x {part.Size.Y:0.#} x {part.Size.Z:0.#} mm)");
        }
        using var guide = new StreamWriter(zip.CreateEntry("Print list.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine($"{model.Project.Name}: stackable bins, {frame.Width:0.##} x {frame.Depth:0.##} mm{(model.Project.IsStepped ? " at the top, each bin deeper than the one above" : "")}");
        guide.WriteLine();
        foreach (var line in lines) guide.WriteLine(line);
        guide.WriteLine();
        guide.WriteLine(model.Project.Bins.Any(b => b.Hooks.Kind == PrintCraft3D.Geometry.HookKind.Fixed) ? "All parts lie as they should be printed. Only fixed hooks need supports." : "All parts lie as they should be printed, without supports.");
        if (model.Project.FoldOut.IsUsed) guide.WriteLine("The links need 16 screws M4 x 16 with lock nuts. Screw two links to each end of a tray and of the base. A screw goes from the outside through the link and the wall, with a lock nut inside. Tighten it so that the link still turns.");
        if (model.Parts.Any(p => p.Kind == PartKind.Handle)) guide.WriteLine("Each side handle needs 2 more screws M4 x 16 with nuts, from the outside through the base.");
        guide.WriteLine(model.Project.FoldOut.IsUsed ? "The base and its trays:" : "Stack from the bottom up:");
        foreach (var bin in model.Bins)
        {
            guide.WriteLine($"  {bin.Name}");
            foreach (var note in bin.Notes) guide.WriteLine($"    Note: {note}");
        }
        if (model.Project.FoldOut is { IsUsed: true, LidHold: TrayLidHold.Levers } && model.Parts.Any(p => p.Kind == PartKind.Latch))
            guide.WriteLine("Put each latch lever between its lugs on the tray and push its printed pin through as the axle. A piece of 1.75 mm filament fits too. Swing the levers over the edge of the lid to close them.");
        if (model.Project.FoldOut.IsUsed) return;
        var style = model.Project.Drawers;
        foreach (var advice in (style.IsUsed ? new[] { style.Knob } : model.Project.Bins.Select(b => b.Knob.Kind)).Select(Knobs.Guide).OfType<string>().Distinct()) guide.WriteLine(advice);
        if (model.Parts.Any(p => p.Kind == PartKind.Carriage)) guide.WriteLine("Push each carriage into its sleeve until it clicks, with the open notch of its floor to the front. Pull it out halfway and push the drawer in until it clicks too. To take a drawer out, open it fully and pull down the tongue below the front edge of the carriage.");
        if (style.IsUsed && model.Project.Bins.Count > 1)
            guide.WriteLine(style.Joint switch
            {
                StackJoint.Loose => "Put the sleeves on each other, so that the ridges stand in the grooves.",
                StackJoint.SpringArm => "Press each sleeve down onto the one below until the latches at the back click. Pull the tabs outwards to release it.",
                StackJoint.RailClick => "Slide each sleeve onto the rails of the one below from behind, until it clicks.",
                StackJoint.Keys => "Put the sleeves on each other and push two keys into the grooves between them from the front, until they click.",
                StackJoint.Magnets => $"Glue a magnet of {style.Link.MagnetDiameter:0.##} x {style.Link.MagnetThickness:0.##} mm into every pocket, {SleeveJoint.MagnetsPerSide} in each top and each underside. All magnets in tops must show the same pole, and those in undersides the other one.",
                _ => "Slide each sleeve onto the rails of the one below from behind, until the fronts are flush."
            });
        if (frame.SideJoint != SideJoint.None) guide.WriteLine(frame.SideLink.Guide(isFromBehind: model.Project.Drawers.IsUsed));
        if (model.Parts.Any(p => p.Kind == PartKind.BaseRing)) guide.WriteLine("Push the base ring onto the foot of the lowest bin from below. Glue it if it is loose.");
        if (model.Parts.Any(p => p.Kind == PartKind.Seal)) guide.WriteLine("Print the seals in a soft material such as TPU, and stretch each one over the foot of its lid until it lies in the groove.");
        if (model.Project.Bins.Any(b => b.HasPrintSupports && b.Openings.Count > 0)) guide.WriteLine("Break the thin fins out of the openings after printing.");
        if (model.Project.Bins.Any(b => b.HasLatchArms) && frame.Latches != LatchSides.None)
            guide.WriteLine(frame.LatchKind switch
            {
                LatchKind.SwingLever => "Put each latch lever between its lugs and push its printed pin through as the axle. A piece of 1.75 mm filament fits too. Swing the levers over the catches to close them.",
                LatchKind.Pin => "Push the latch pins through the ears of both parts. A cable tie or a small padlock fits too.",
                LatchKind.Snap => "Press a bin or lid down until it clicks. Pull it up firmly to release it.",
                _ => "Press a bin or lid down until the latches click. Pull the tabs outwards to release it."
            });
    }
}
