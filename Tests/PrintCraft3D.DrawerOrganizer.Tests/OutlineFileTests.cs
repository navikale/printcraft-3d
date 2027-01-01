using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Infrastructure;

namespace PrintCraft3D.DrawerOrganizer.Tests;

public class OutlineFileTests
{
    static Outline Read(string extension, string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"printcraft-3d-{Guid.NewGuid():N}.{extension}");
        File.WriteAllText(path, text);
        try { return OutlineFile.Read(path); }
        finally { File.Delete(path); }
    }

    static string Dxf(string entities, int units = 4) => string.Join("\n", $"0 SECTION 2 HEADER 9 $INSUNITS 70 {units} 0 ENDSEC 0 SECTION 2 ENTITIES {entities} 0 ENDSEC 0 EOF".Split(' '));

    static void AssertSize(Outline outline, double width, double height, double area, double tolerance = .1)
    {
        var bounds = Polygons.Bounds(outline);
        Assert.InRange(bounds.Width, width - tolerance, width + tolerance);
        Assert.InRange(bounds.Height, height - tolerance, height + tolerance);
        Assert.InRange(Polygons.SignedArea(outline), area * .995, area * 1.005);
    }

    [Fact]
    public void SvgSizesFollowTheViewBox() =>
        AssertSize(Read("svg", """<svg xmlns="http://www.w3.org/2000/svg" width="10cm" height="50mm" viewBox="0 0 200 100"><rect width="20" height="10"/><path d="M0 0H100V40H0Z"/></svg>"""), 50, 20, 1000);

    [Fact]
    public void SvgTransformsAreApplied()
    {
        var outline = Read("svg", """<svg viewBox="0 0 100 100"><g transform="translate(10,20) scale(2)"><polygon transform="rotate(90)" points="0,0 30,0 30,10"/></g><defs><circle r="500"/></defs></svg>""");
        AssertSize(outline, 20, 60, 600);
        // The front is at the bottom: what is further down in the drawing has a lower Y.
        Assert.Equal(-80, outline.Min(q => q.Y), 3);
    }

    [Fact]
    public void SvgArcsMayHaveCompactFlags() =>
        AssertSize(Read("svg", """<svg viewBox="0 0 100 100"><path d="M0 10a10 10 0 0120 0v20a10 10 0 01-20 0z"/></svg>"""), 20, 40, 400 + Math.PI * 100);

    [Fact]
    public void DxfPolylinesHaveArcs() =>
        AssertSize(Read("dxf", Dxf("0 LWPOLYLINE 90 4 70 1 10 0 20 0 10 30 20 0 42 1 10 30 20 20 10 0 20 20 42 1")), 50, 20, 600 + Math.PI * 100);

    [Fact]
    public void DxfLinesAndArcsAreJoinedInAnyOrder() =>
        AssertSize(Read("dxf", Dxf("0 LINE 10 0 20 0 11 2 21 0 0 ARC 10 2 20 1 40 1 50 270 51 90 0 LINE 10 0 20 2 11 2 21 2 0 LINE 10 0 20 2 11 0 21 0", units: 1)), 3 * 25.4, 2 * 25.4, (4 + Math.PI / 2) * 25.4 * 25.4);

    [Fact]
    public void DxfRoundShapes()
    {
        AssertSize(Read("dxf", Dxf("0 CIRCLE 10 5 20 5 40 25")), 50, 50, Math.PI * 625);
        AssertSize(Read("dxf", Dxf("0 ELLIPSE 10 5 20 5 11 0 21 30 40 0.5 41 0 42 6.283185307")), 30, 60, Math.PI * 450);
        // A square frame of control points in four quadratic pieces.
        AssertSize(Read("dxf", Dxf("0 SPLINE 70 1 71 2 40 0 40 0 40 0 40 1 40 1 40 2 40 2 40 3 40 3 40 4 40 4 40 4 10 10 20 0 10 20 20 0 10 20 20 10 10 20 20 20 10 10 20 20 10 0 20 20 10 0 20 10 10 0 20 0 10 10 20 0")), 20, 20, 400 * 5 / 6.0);
    }

    [Fact]
    public void ImportedOutlinesBecomeBinsAndDrawers()
    {
        var outline = Read("svg", """<svg width="60mm" height="36mm" viewBox="0 0 60 36"><path d="M10 0C28 0 28 6 35 6S42 0 50 0C64 0 64 36 50 36C42 36 42 30 35 30S28 36 10 36C-3 36-3 0 10 0Z"/></svg>""");
        using var f = new Fixture();
        Assert.Equal(Commands.CommandOutcome.Applied, f.Session.Execute(new ImportBinOutline(outline)).Outcome);
        Assert.Equal(36, f.Bin.Depth, 1);
        f.AssertValid();
        var large = outline.ConvertAll(q => (q.X * 5, q.Y * 5));
        // Too large for its place, so it is scaled down to it.
        Assert.Equal(Commands.CommandOutcome.Applied, f.Session.Execute(new ImportBinOutline(large)).Outcome);
        f.AssertValid();
        Assert.Equal(Commands.CommandOutcome.Applied, f.Session.Execute(new ImportDrawerOutline(large)).Outcome);
        Assert.Equal(180, f.Project.DrawerDepth, 0);
        f.AssertValid();
    }

    [Fact]
    public void FilesWithoutAnOutlineAreExplained()
    {
        Assert.Throws<InvalidDataException>(() => Read("svg", "<svg><path d='M0 0L10 10'/></svg>"));
        Assert.Throws<InvalidDataException>(() => Read("svg", "not xml"));
        Assert.Throws<InvalidDataException>(() => Read("dxf", "AutoCAD Binary DXF"));
        Assert.Throws<InvalidDataException>(() => Read("dxf", Dxf("0 LINE 10 0 20 0 11 2 21 0")));
    }
}
