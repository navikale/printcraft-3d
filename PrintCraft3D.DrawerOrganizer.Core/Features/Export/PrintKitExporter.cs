using System.IO.Compression;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Export;

namespace PrintCraft3D.DrawerOrganizer.Features.Export;

/// <summary>Writes a ZIP with one STL file per bin and a guide to where each belongs.</summary>
public sealed class PrintKitExporter : IProjectExporter
{
    readonly BinMeshes meshes;
    public PrintKitExporter(BinMeshes meshes) => this.meshes = meshes;
    public ExportFormat Format { get; } = new(ExportGroup.Bundle, "Export all", "Print kit ZIP", "zip", "DrawerOrganizer_PrintKit.zip", "Print kit and assembly guide exported.");

    public void Write(Stream stream, OrganizerProject p)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var b in p.Bins)
        {
            using var entry = zip.CreateEntry($"{b.Name}.stl").Open();
            StlWriter.Write(entry, "PrintCraft-3D STL binary mesh", new[] { meshes.PartOf(b, p) });
        }
        var labeled = p.Bins.Select(b => (Bin: b, Plate: meshes.Labels.Plate(b, p, out _))).Where(q => q.Plate is not null).ToList();
        var clips = BinParts.ClipsOf(p);
        foreach (var (name, mesh) in p.Bins.SelectMany(b => meshes.LooseOf(b, p)).Concat(clips.Select(c => (c.Name, c.Mesh))))
        {
            using var entry = zip.CreateEntry($"{name}.stl").Open();
            StlWriter.Write(entry, "PrintCraft-3D STL binary mesh", new[] { BinParts.Placed(name, mesh, 0, 0) });
        }
        using var guide = new StreamWriter(zip.CreateEntry("Assembly guide.txt").Open()) { NewLine = "\r\n" };
        guide.WriteLine("PrintCraft-3D Drawer Organizer Assembly Guide");
        guide.WriteLine($"Drawer: {p.DrawerWidth:0.##} × {p.DrawerDepth:0.##} mm{(p.DrawerShape is { } drawer ? $", {drawer.Name}" : "")}");
        guide.WriteLine($"Bins: {p.Bins.Count}");
        guide.WriteLine($"Gap: {p.Gap:0.##} mm");
        if (p.Bins.Where(b => !p.Printer.Fits(b)).Select(b => b.Name).ToList() is { Count: > 0 } large) guide.WriteLine($"Too large for the printer: {string.Join(", ", large)}");
        guide.WriteLine();
        guide.WriteLine("Place each bin in the drawer using its numbered label.");
        if (labeled.Any(q => q.Bin.Label!.Style == LabelStyle.RaisedText)) guide.WriteLine("Glue the letters onto the shelf of their bin. They lie flat, at the distances they have there.");
        if (labeled.Any(q => q.Bin.Label!.Style == LabelStyle.Insert)) guide.WriteLine("Slide each label plate onto the shelf of its bin, from the middle of the bin towards the wall.");
        foreach (var c in clips) guide.WriteLine($"Print {c.Count} x {c.Name}.stl, and push them {(p.Clips!.Kind == BinJointKind.Keys ? "into the slots" : "over the walls")} between {string.Join(", ", c.Places.Select(q => $"{q.First.Name} and {q.Second.Name}"))}.");
        if (p.BaseRing is not null) guide.WriteLine("Push the base rings onto their bins from below. Glue them if they are loose.");
        var joints = ClipPlaces.Find(p);
        if (joints.Count > 0 && p.Clips!.HasRail) guide.WriteLine("Put the bins in one after the other, from the right to the left and from the back to the front. Lower each one, so that its rails slide into the slots of its neighbors.");
        if (BinJoints.Magnets(p) is > 0 and var magnets) guide.WriteLine($"Buy {magnets} magnets of {p.Clips!.MagnetDiameter:0.##} x {p.Clips.MagnetThickness:0.##} mm, and glue one into every pocket. All magnets on right sides and backs must show the same pole, and those on left sides and fronts the other one.");
        if (p.Clips is { Kind: BinJointKind.Screws } bolts) foreach (var g in joints.GroupBy(q => BinJoints.ScrewLength(bolts, q)).OrderBy(g => g.Key)) guide.WriteLine($"Buy {g.Count()} screws M{bolts.Screw:0.#} x {g.Key:0} mm with nuts, and put them through the walls between {string.Join(", ", g.Select(q => $"{q.First.Name} and {q.Second.Name}"))}.");
        foreach (var b in p.Bins)
        {
            var notes = new List<string>();
            if (meshes.Inserts.Build(b, p, notes) is not null) guide.WriteLine($"Put the insert into {b.Name}.");
            if (meshes.Lids.Build(b, p, notes) is not null) guide.WriteLine(BinLids.FlipOf(b, p) is { } flip ? $"{b.Name}: {flip.Guide} The lid is printed upside down." : BinHinge.Of(b, p) is not { } hinge ? $"Lay the lid onto {b.Name}. It is printed upside down."
                : $"{b.Name}: {hinge.Shape.Guide(hinge.Places.Length)} The lid is printed upside down.");
            if (BinHooks.Of(b, p) is { } hooks) guide.WriteLine($"{b.Name}: {hooks.Shape.Guide(hooks.Places.Length)}");
            else if (b.Hooks is not null) guide.WriteLine($"{b.Name}: {b.Hooks.Missing} {Conflicts.Hooks(b, p)}");
            if (BinHinge.LatchOf(b, p) is { } latch && latch.Shape.Guide(latch.Places.Length) is { } how) guide.WriteLine($"{b.Name}: {how}");
            foreach (var note in notes) guide.WriteLine($"{b.Name}: {note}");
        }
        foreach (var b in p.Bins) guide.WriteLine($"{b.Name}: X {b.X:0.##}, Y {b.Y:0.##}, width {b.Width:0.##}, depth {b.Depth:0.##} mm{(b.IsShaped ? $", {b.Shape!.Name}" : "")}");
    }
}
