using System.Windows;
using System.Windows.Media;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Infrastructure;

/// <summary>Region operations on top of WPF geometry.</summary>
public sealed class WpfRegionOperations : IRegionOperations
{
    const double Tolerance = .01;

    sealed record Region(System.Windows.Media.Geometry Shape) : IRegion;

    static System.Windows.Media.Geometry ShapeOf(IRegion region) => ((Region)region).Shape;

    public IRegion Empty { get; } = new Region(System.Windows.Media.Geometry.Empty);

    public IRegion FromOutline(Outline outline)
    {
        var figure = new PathFigure { StartPoint = new Point(outline[0].X, outline[0].Y), IsClosed = true };
        figure.Segments.Add(new PolyLineSegment(outline.Skip(1).Select(q => new Point(q.X, q.Y)), true));
        return new Region(new PathGeometry(new[] { figure }));
    }

    public IRegion FromRectangle(Rect2 r) => new Region(new RectangleGeometry(new Rect(r.X, r.Y, r.Width, r.Height)));
    public IRegion Union(IRegion a, IRegion b) => Combine(a, b, GeometryCombineMode.Union);
    public IRegion Intersect(IRegion a, IRegion b) => Combine(a, b, GeometryCombineMode.Intersect);
    public IRegion Subtract(IRegion a, IRegion b) => Combine(a, b, GeometryCombineMode.Exclude);

    static IRegion Combine(IRegion a, IRegion b, GeometryCombineMode mode) =>
        new Region(System.Windows.Media.Geometry.Combine(ShapeOf(a), ShapeOf(b), mode, null, Tolerance, ToleranceType.Absolute));

    public IRegion BoundaryBand(IRegion region, double distance)
    {
        var pen = new Pen(Brushes.Black, 2 * distance) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        return new Region(ShapeOf(region).GetWidenedPathGeometry(pen, Tolerance, ToleranceType.Absolute));
    }

    // The default hit-test tolerance (.25) is too coarse for points this close to an edge.
    public bool Contains(IRegion region, (double X, double Y) q) => ShapeOf(region).FillContains(new Point(q.X, q.Y), .001, ToleranceType.Absolute);

    public List<Outline> ToOutlines(IRegion region)
    {
        var outlines = new List<Outline>();
        foreach (var figure in ShapeOf(region).GetFlattenedPathGeometry(Tolerance, ToleranceType.Absolute).Figures)
        {
            var points = new Outline { (figure.StartPoint.X, figure.StartPoint.Y) };
            foreach (var segment in figure.Segments)
            {
                IEnumerable<Point> next = segment switch { PolyLineSegment poly => poly.Points, LineSegment line => new[] { line.Point }, _ => Array.Empty<Point>() };
                foreach (var q in next) if (Math.Abs(q.X - points[^1].X) + Math.Abs(q.Y - points[^1].Y) > .001) points.Add((q.X, q.Y));
            }
            points = Polygons.RemoveDuplicateVertices(points);
            if (points.Count >= 3) outlines.Add(points);
        }
        return outlines;
    }
}
