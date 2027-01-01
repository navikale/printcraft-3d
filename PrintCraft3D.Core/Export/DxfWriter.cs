using System.Text;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Export;

/// <summary>Writes the meshes as DXF 3D faces, with one layer per part.</summary>
public static class DxfWriter
{
    public static void Write(Stream stream, IReadOnlyList<MeshPart> parts)
    {
        using var w = new StreamWriter(stream, Encoding.ASCII, leaveOpen: true);
        Pair(0, "SECTION");
        Pair(2, "ENTITIES");
        foreach (var part in parts)
            foreach (var f in part.Mesh.Faces)
            {
                Pair(0, "3DFACE");
                Pair(8, part.Name);
                // A 3D face has four corners; a triangle repeats its last one.
                Corner(0, part.Mesh.Vertices[f.A]);
                Corner(1, part.Mesh.Vertices[f.B]);
                Corner(2, part.Mesh.Vertices[f.C]);
                Corner(3, part.Mesh.Vertices[f.C]);
            }
        Pair(0, "ENDSEC");
        Pair(0, "EOF");

        void Corner(int index, V3 v)
        {
            Pair(10 + index, ExportNumber.Format(v.X));
            Pair(20 + index, ExportNumber.Format(v.Y));
            Pair(30 + index, ExportNumber.Format(v.Z));
        }
        void Pair(int code, string value)
        {
            w.WriteLine(code);
            w.WriteLine(value);
        }
    }
}
