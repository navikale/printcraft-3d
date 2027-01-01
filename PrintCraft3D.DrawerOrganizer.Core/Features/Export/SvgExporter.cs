using System.Security;
using System.Text;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Export;

namespace PrintCraft3D.DrawerOrganizer.Features.Export;

/// <summary>Writes the layout seen from above.</summary>
public sealed class SvgExporter : IProjectExporter
{
    public ExportFormat Format { get; } = new(ExportGroup.Drawing, "SVG top view (.svg)", "SVG top view layout", "svg", "DrawerOrganizer_TopView.svg", "SVG top view exported.");

    static string Mm(double n) => ExportNumber.Format(n);

    static string Path(Outline outline) => $"M{string.Join("L", outline.Select(q => $"{Mm(q.X)} {Mm(q.Y)}"))}Z";

    public void Write(Stream stream, OrganizerProject p)
    {
        using var w = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true);
        string width = Mm(p.DrawerWidth), depth = Mm(p.DrawerDepth);
        w.Write($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}mm\" height=\"{depth}mm\" viewBox=\"0 0 {width} {depth}\"><path d=\"{Path(DrawerArea.Of(p).Outline)}\" fill=\"#ead6bd\" stroke=\"#293d50\" stroke-width=\"0.8\"/>");
        foreach (var b in p.Bins)
        {
            string shape = b.HasOutline ? $"<path d=\"{Path(BinOutlines.OuterOutline(b, p))}\""
                : $"<rect x=\"{Mm(b.X)}\" y=\"{Mm(b.Y)}\" width=\"{Mm(b.Width)}\" height=\"{Mm(b.Depth)}\" rx=\"{Mm(BinOutlines.CornerRadius(b, p))}\"";
            w.Write($"{shape} fill=\"#a8d9ff\" fill-opacity=\".35\" stroke=\"#244b67\" stroke-width=\"0.6\"/>");
            w.Write($"<text x=\"{Mm(b.X + b.Width / 2)}\" y=\"{Mm(b.Y + b.Depth / 2)}\" text-anchor=\"middle\" dominant-baseline=\"middle\" font-family=\"sans-serif\" font-size=\"4\">{SecurityElement.Escape(b.Name)} · {Mm(b.Width)}×{Mm(b.Depth)} mm</text>");
        }
        foreach (var area in p.BlockedAreas) w.Write($"<path d=\"{Path(area.Outline)}\" fill=\"#c0504d\" fill-opacity=\".5\" stroke=\"#7a2e2c\" stroke-width=\"0.5\"/>");
        w.Write("</svg>");
    }
}
