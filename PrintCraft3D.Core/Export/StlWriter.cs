using System.Text;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Export;

/// <summary>Writes binary STL. All parts end up in one mesh, because the format has no bodies.</summary>
public static class StlWriter
{
    const int HeaderLength = 80;

    public static void Write(Stream stream, string header, IReadOnlyList<MeshPart> parts)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Encoding.ASCII.GetBytes(header.PadRight(HeaderLength)[..HeaderLength]));
        w.Write((uint)parts.Sum(p => p.Mesh.Faces.Count));
        foreach (var mesh in parts.Select(p => p.Mesh))
            foreach (var f in mesh.Faces)
            {
                V3 a = mesh.Vertices[f.A], b = mesh.Vertices[f.B], c = mesh.Vertices[f.C];
                WriteVector(Normal(a, b, c));
                WriteVector(a);
                WriteVector(b);
                WriteVector(c);
                w.Write((ushort)0);
            }

        void WriteVector(V3 v)
        {
            w.Write((float)v.X);
            w.Write((float)v.Y);
            w.Write((float)v.Z);
        }
    }

    static V3 Normal(V3 a, V3 b, V3 c)
    {
        var n = V3.Cross(b - a, c - a);
        double length = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
        return length == 0 ? new(0, 0, 1) : new(n.X / length, n.Y / length, n.Z / length);
    }
}
