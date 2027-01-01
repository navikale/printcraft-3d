using System.Globalization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Export;

/// <summary>A named printable body. X and Y say where it stands; the mesh already includes that position.</summary>
public sealed record MeshPart(string Name, TriangleMesh Mesh, double X, double Y);

public static class ExportNumber
{
    public static string Format(double n) => n.ToString("0.###", CultureInfo.InvariantCulture);
}
