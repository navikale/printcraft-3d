using System.IO.Compression;
using System.Xml.Linq;
using PrintCraft3D.Geometry;
using static PrintCraft3D.Export.ExportNumber;

namespace PrintCraft3D.Export;

/// <summary>Writes a 3MF package with one object per part.</summary>
public static class ThreeMfWriter
{
    static readonly XNamespace Core = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
    static readonly XNamespace Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    public static void Write(Stream stream, IReadOnlyList<MeshPart> parts)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
        Add(zip, "[Content_Types].xml", new XElement(ContentTypes + "Types",
            new XElement(ContentTypes + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ContentTypes + "Override", new XAttribute("PartName", "/3D/3dmodel.model"), new XAttribute("ContentType", "application/vnd.ms-package.3dmanufacturing-3dmodel+xml"))));
        Add(zip, "_rels/.rels", new XElement(Relationships + "Relationships",
            new XElement(Relationships + "Relationship", new XAttribute("Target", "/3D/3dmodel.model"), new XAttribute("Id", "rel0"), new XAttribute("Type", "http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel"))));
        Add(zip, "3D/3dmodel.model", new XElement(Core + "model",
            new XAttribute("unit", "millimeter"), new XAttribute(XNamespace.Xml + "lang", "en-US"),
            new XElement(Core + "resources", parts.Select((part, i) => MeshObject(part, i + 1))),
            new XElement(Core + "build", parts.Select((part, i) => new XElement(Core + "item", new XAttribute("objectid", i + 1),
                new XAttribute("transform", $"1 0 0 0 1 0 0 0 1 {Format(part.X)} {Format(part.Y)} 0"))))));
    }

    static void Add(ZipArchive zip, string name, XElement root)
    {
        using var entry = zip.CreateEntry(name).Open();
        new XDocument(root).Save(entry);
    }

    static XElement MeshObject(MeshPart part, int id)
    {
        var (vertices, faces) = Weld(part);
        return new XElement(Core + "object", new XAttribute("id", id), new XAttribute("type", "model"), new XAttribute("name", part.Name),
            new XElement(Core + "mesh",
                new XElement(Core + "vertices", vertices.Select(v => new XElement(Core + "vertex", new XAttribute("x", v.X), new XAttribute("y", v.Y), new XAttribute("z", v.Z)))),
                new XElement(Core + "triangles", faces.Select(f => new XElement(Core + "triangle", new XAttribute("v1", f.A), new XAttribute("v2", f.B), new XAttribute("v3", f.C))))));
    }

    /// <summary>3MF readers take solids from shared vertices. Vertices are joined as written, but never across two overlapping solids.</summary>
    static (List<(string X, string Y, string Z)> Vertices, List<(int A, int B, int C)> Faces) Weld(MeshPart part)
    {
        var mesh = part.Mesh;
        var vertices = new List<(string X, string Y, string Z)>();
        var index = new Dictionary<(string, string, string), int>();
        var map = new int[mesh.Vertices.Count];
        var starts = mesh.SolidStarts.ToHashSet();
        for (int i = 0; i < map.Length; i++)
        {
            if (starts.Contains(i)) index.Clear();
            var v = mesh.Vertices[i];
            var key = (Format(v.X - part.X), Format(v.Y - part.Y), Format(v.Z));
            if (index.TryGetValue(key, out map[i])) continue;
            index[key] = map[i] = vertices.Count;
            vertices.Add(key);
        }
        var faces = mesh.Faces.Select(f => (A: map[f.A], B: map[f.B], C: map[f.C])).Where(f => f.A != f.B && f.B != f.C && f.A != f.C).ToList();
        return (vertices, faces);
    }
}
