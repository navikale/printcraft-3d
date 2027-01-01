using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Export;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Export;

static class BinParts
{
    public static MeshPart PartOf(this BinMeshes meshes, Bin bin, OrganizerProject project) => new(bin.Name, meshes.Build(bin, project), bin.X, bin.Y);
    /// <summary>All bins in their places, and their inserts, lids, labels and clips lying in front of the drawer.</summary>
    public static List<MeshPart> PartsOf(this BinMeshes meshes, OrganizerProject project)
    {
        var parts = project.Bins.Select(b => meshes.PartOf(b, project)).ToList();
        double x = 0, y = -5, row = 0;
        var loose = project.Bins.SelectMany(b => meshes.LooseOf(b, project)).Concat(ClipsOf(project).SelectMany(c => Enumerable.Range(1, c.Count).Select(k => ($"{c.Name} {k}", c.Mesh))));
        foreach (var (name, mesh) in loose)
        {
            double width = mesh.Vertices.Max(v => v.X), depth = mesh.Vertices.Max(v => v.Y);
            if (x > 0 && x + width > project.DrawerWidth) (x, y, row) = (0, y - row - 5, 0);
            parts.Add(Placed(name, mesh, x, y - depth));
            (x, row) = (x + width + 5, Math.Max(row, depth));
        }
        return parts;
    }

    public static string NameOf(Bin bin) => $"{bin.Name} {(bin.Label?.Style == LabelStyle.RaisedText ? "letters" : "label")}";

    /// <summary>What is printed beside a bin, standing on Z = 0 with its lower left corner at the origin.</summary>
    public static IEnumerable<(string Name, TriangleMesh Mesh)> LooseOf(this BinMeshes meshes, Bin bin, OrganizerProject project)
    {
        if (meshes.Inserts.Build(bin, project) is { } insert)
        {
            var v = insert.Mesh.Vertices;
            yield return ($"{bin.Name} insert", Moved(insert.Mesh, -v.Min(q => q.X), -v.Min(q => q.Y), -v.Min(q => q.Z)));
        }
        if (OutlineBinMesher.BaseRing(bin, project) is { } ring) yield return ($"{bin.Name} base ring", Moved(ring, -ring.Vertices.Min(q => q.X), -ring.Vertices.Min(q => q.Y), 0));
        if (meshes.Lids.Build(bin, project) is { } lid)
        {
            // Upside down, so its flat top lies on the print bed.
            var printed = BinLids.Turned(lid);
            var v = printed.Vertices;
            yield return ($"{bin.Name} lid", Moved(printed, -v.Min(q => q.X), -v.Min(q => q.Y), -v.Min(q => q.Z)));
        }
        if (BinHinge.LatchOf(bin, project) is { } latch && latch.Shape.Lever(null, 0) is { } lever)
        {
            var v = lever.Vertices;
            for (int i = 0; i < latch.Places.Length; i++) yield return ($"{bin.Name} latch lever{(latch.Places.Length > 1 ? $" {i + 1}" : "")}", Moved(lever, -v.Min(q => q.X), -v.Min(q => q.Y), -v.Min(q => q.Z)));
        }
        foreach (var group in BinLids.Pins(bin, project).GroupBy(q => q.Name))
            foreach (var (pin, i) in group.Select((q, i) => (q.Printed, i))) yield return ($"{bin.Name} {group.Key}{(group.Count() > 1 ? $" {i + 1}" : "")}", Standing(pin));
        if (BinHooks.Of(bin, project) is { } hooks && hooks.Shape.Loose(null, 0) is { } hook)
            for (int i = 0; i < hooks.Places.Length; i++) yield return ($"{bin.Name} hook{(hooks.Places.Length > 1 ? $" {i + 1}" : "")}", Standing(hook));
        if (meshes.Labels.Plate(bin, project, out _) is { } plate) yield return (NameOf(bin), plate.Printed);
    }

    /// <summary>The clips or keys between bins. Equal ones are listed once.</summary>
    public static List<(string Name, TriangleMesh Mesh, int Count, List<ClipPlace> Places)> ClipsOf(OrganizerProject project)
    {
        if (project.Clips is { Kind: BinJointKind.Keys } keys)
        {
            var sizes = ClipPlaces.Find(project).Select(c => (Place: c, Mesh: BinJoints.Key(keys, c, project))).GroupBy(q => (Math.Round(q.Place.Apart, 1), Math.Round(q.Mesh.Vertices.Max(v => v.Z), 1))).OrderBy(g => g.Key).ToList();
            return sizes.Select((g, i) => (sizes.Count == 1 ? "Side key" : $"Side key {(char)('A' + i % 26)}{(i < 26 ? "" : $"{i / 26}")}", g.First().Mesh, g.Count(), g.Select(q => q.Place).ToList())).ToList();
        }
        if (project.Clips is not { Kind: BinJointKind.Clips }) return new();
        var groups = ClipPlaces.Find(project).GroupBy(c => Math.Round(c.Width, 1)).OrderBy(g => g.Key).ToList();
        return groups.Select(g => ($"Clip {g.Key.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} mm", ClipPlaces.Printed(project.Clips!, g.Max(c => c.Width)), g.Count(), g.ToList())).ToList();
    }

    static TriangleMesh Standing(TriangleMesh mesh) => Moved(mesh, -mesh.Vertices.Min(v => v.X), -mesh.Vertices.Min(v => v.Y), -mesh.Vertices.Min(v => v.Z));

    static TriangleMesh Moved(TriangleMesh source, double x, double y, double z)
    {
        var mesh = new TriangleMesh();
        mesh.Vertices.AddRange(source.Vertices.Select(v => new V3(v.X + x, v.Y + y, v.Z + z)));
        mesh.Faces.AddRange(source.Faces);
        mesh.SolidStarts.AddRange(source.SolidStarts);
        return mesh;
    }

    public static MeshPart Placed(string name, TriangleMesh mesh, double x, double y) => new(name, Moved(mesh, x, y, 0), x, y);
}

public sealed class ThreeMfExporter : IProjectExporter
{
    readonly BinMeshes meshes;
    public ThreeMfExporter(BinMeshes meshes) => this.meshes = meshes;
    public ExportFormat Format { get; } = new(ExportGroup.Model, "3MF model (.3mf)", "3MF printable model", "3mf", "DrawerOrganizer.3mf", "3MF mesh exported (editable settings remain in .scproj).");
    public void Write(Stream stream, OrganizerProject project) => ThreeMfWriter.Write(stream, meshes.PartsOf(project));
}

public sealed class StlExporter : IProjectExporter
{
    readonly BinMeshes meshes;
    public StlExporter(BinMeshes meshes) => this.meshes = meshes;
    public ExportFormat Format { get; } = new(ExportGroup.Model, "SolidWorks mesh (.stl)", "STL triangle mesh for SolidWorks", "stl", "DrawerOrganizer_SolidWorksMesh.stl", "SolidWorks-compatible STL mesh exported (faceted mesh).");
    public void Write(Stream stream, OrganizerProject project) => StlWriter.Write(stream, "PrintCraft-3D multi-bin STL mesh", meshes.PartsOf(project));
}

public sealed class DxfExporter : IProjectExporter
{
    readonly BinMeshes meshes;
    public DxfExporter(BinMeshes meshes) => this.meshes = meshes;
    public ExportFormat Format { get; } = new(ExportGroup.Model, "AutoCAD drawing (.dxf)", "AutoCAD 3D face mesh drawing", "dxf", "DrawerOrganizer_AutoCAD.dxf", "AutoCAD DXF triangle mesh drawing exported.");
    public void Write(Stream stream, OrganizerProject project) => DxfWriter.Write(stream, meshes.PartsOf(project));
}

/// <summary>Writes only the selected bin.</summary>
public sealed class SelectedBinExporter : IProjectExporter
{
    readonly BinMeshes meshes;
    readonly Bin bin;

    public SelectedBinExporter(BinMeshes meshes, Bin bin)
    {
        (this.meshes, this.bin) = (meshes, bin);
        Format = new(ExportGroup.Model, "Bin mesh (.stl)", "STL mesh", "stl", $"{bin.Name}.stl", "Bin STL exported.");
    }

    public ExportFormat Format { get; }
    public void Write(Stream stream, OrganizerProject project)
    {
        var parts = new List<MeshPart> { meshes.PartOf(bin, project) };
        double y = bin.Y - project.LipOverhang;
        foreach (var (name, mesh) in meshes.LooseOf(bin, project))
        {
            y -= 5 + mesh.Vertices.Max(v => v.Y);
            parts.Add(BinParts.Placed(name, mesh, bin.X, y));
        }
        StlWriter.Write(stream, "PrintCraft-3D STL binary mesh", parts);
    }
}
