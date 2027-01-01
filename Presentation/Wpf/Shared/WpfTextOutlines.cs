using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

/// <summary>Takes letter shapes from the installed fonts.</summary>
sealed class WpfTextOutlines : ITextOutlines
{
    const double Tolerance = .15;
    static readonly Typeface Face = new(new FontFamily("Segoe UI, Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    static readonly Typeface HeavyFace = new(new FontFamily("Impact, Arial Black, Segoe UI Black"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public IReadOnlyList<Outline> Outline(string text) => Outline(text, isHeavy: false);

    public IReadOnlyList<Outline> Outline(string text, bool isHeavy)
    {
        var letters = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, isHeavy ? HeavyFace : Face, 100, Brushes.Black, 1).BuildGeometry(new Point());
        // Letters that overlap are joined, so outlines never cross.
        var joined = letters.GetOutlinedPathGeometry(Tolerance, ToleranceType.Absolute).GetFlattenedPathGeometry(Tolerance, ToleranceType.Absolute);
        return joined.Figures.Select(figure =>
        {
            var points = new Outline { (figure.StartPoint.X, -figure.StartPoint.Y) };
            foreach (var segment in figure.Segments)
                points.AddRange(segment switch
                {
                    PolyLineSegment poly => poly.Points.Select(q => (q.X, -q.Y)),
                    LineSegment line => new[] { (line.Point.X, -line.Point.Y) },
                    _ => Array.Empty<(double, double)>()
                });
            return points;
        }).ToList();
    }
}
