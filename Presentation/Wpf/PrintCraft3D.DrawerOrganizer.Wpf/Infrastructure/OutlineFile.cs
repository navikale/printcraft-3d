using System.IO;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Infrastructure;

/// <summary>Reads the largest closed outline from an SVG or DXF file, in millimeters.</summary>
public static class OutlineFile
{
    const double CurveTolerance = .03;
    /// <summary>Enough for any drawer or bin; more only makes editing slow.</summary>
    const int MaximumPoints = 300;

    /// <exception cref="InvalidDataException">The file has no closed outline that can be read.</exception>
    public static Outline Read(string path)
    {
        bool isDxf = Path.GetExtension(path).Equals(".dxf", StringComparison.OrdinalIgnoreCase);
        var outlines = isDxf ? DxfOutlines.Read(File.ReadLines(path)) : SvgOutlines.Read(path);
        var largest = outlines.Select(o => Outlines.Clean(o, .005)).Where(o => o.Count >= 3 && Polygons.Area(o) > 1).MaxBy(o => Polygons.Area(o))
            ?? throw new InvalidDataException("The file contains no closed outline. Join its lines into one closed shape, and convert text to paths.");
        double tolerance = CurveTolerance;
        var result = Outlines.Simplify(largest, tolerance);
        while (result.Count > MaximumPoints) result = Outlines.Simplify(largest, tolerance *= 1.5);
        if (Polygons.SignedArea(result) < 0) result.Reverse();
        return result;
    }
}
