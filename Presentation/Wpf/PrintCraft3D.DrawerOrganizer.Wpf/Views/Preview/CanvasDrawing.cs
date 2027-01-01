using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Shapes and labels both previews draw.</summary>
static class CanvasDrawing
{
    public static SolidColorBrush Brush(byte r, byte g, byte b, byte a = 255) => new(Color.FromArgb(a, r, g, b));

    public static void Place(this Canvas canvas, FrameworkElement element, double left, double top)
    {
        canvas.Children.Add(element);
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
    }

    /// <summary>Places an element around a point. Its size must be set or measured.</summary>
    public static void PlaceCentered(this Canvas canvas, FrameworkElement element, Point center)
    {
        double width = double.IsNaN(element.Width) ? element.DesiredSize.Width : element.Width, height = double.IsNaN(element.Height) ? element.DesiredSize.Height : element.Height;
        canvas.Place(element, center.X - width / 2, center.Y - height / 2);
    }

    public static void Line(this Canvas canvas, Point from, Point to, Brush stroke, double thickness, bool rounded = false)
    {
        var cap = rounded ? PenLineCap.Round : PenLineCap.Flat;
        canvas.Children.Add(new Line { X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Stroke = stroke, StrokeThickness = thickness, StrokeStartLineCap = cap, StrokeEndLineCap = cap, IsHitTestVisible = false });
    }

    public static Polygon Shape(this Canvas canvas, IEnumerable<Point> points, Brush fill, Brush? stroke = null, double thickness = 0)
    {
        var shape = new Polygon { Points = new PointCollection(points), Fill = fill, Stroke = stroke, StrokeThickness = thickness, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
        canvas.Children.Add(shape);
        return shape;
    }

    /// <summary>Marks the divider that moves with a resized edge.</summary>
    public static void DividerGuide(this Canvas canvas, Point from, Point to)
    {
        void Dashes(double thickness, byte alpha) => canvas.Children.Add(new Line
        {
            X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Stroke = Brush(255, 60, 60, alpha), StrokeThickness = thickness, StrokeDashArray = new() { 1.2, 2.1 },
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        });
        Dashes(6, 55);
        Dashes(2, 225);
    }

    /// <summary>Marks edges that are in line.</summary>
    public static void SnapLine(this Canvas canvas, Point from, Point to)
    {
        canvas.Line(from, to, Brush(12, 31, 47, 150), 3.5);
        canvas.Line(from, to, Brush(255, 226, 92), 1.4);
    }

    /// <summary>Places a measurement around a point, but inside the canvas.</summary>
    public static void Measurement(this Canvas canvas, string text, Point center, Brush edge)
    {
        var badge = Badge(text, edge, fontSize: 10, border: 1, radius: 5, new Thickness(5, 2, 5, 2));
        double Fit(double middle, double size, double available) => Math.Clamp(middle - size / 2, 2, Math.Max(2, available - size - 2));
        canvas.Place(badge, Fit(center.X, badge.DesiredSize.Width, canvas.ActualWidth), Fit(center.Y, badge.DesiredSize.Height, canvas.ActualHeight));
    }

    /// <summary>Says below a point what dropping the bin there does.</summary>
    public static void DropStatus(this Canvas canvas, Features.MoveBins.BinMoveGesture move, Point center)
    {
        int displaced = move.Displaced.Count();
        var text = !move.CanDrop ? "Cannot place here" : displaced == 0 ? "Drop here" : $"Drop · {displaced} will make room";
        var badge = Badge(text, move.CanDrop ? Brush(90, 214, 148) : Brush(239, 111, 112), fontSize: 12, border: 1.5, radius: 8, new Thickness(8, 4, 8, 4));
        canvas.Place(badge, center.X - badge.DesiredSize.Width / 2, center.Y + 22);
    }

    static Border Badge(string text, Brush edge, double fontSize, double border, double radius, Thickness padding)
    {
        var badge = new Border
        {
            Background = Brush(12, 31, 47, 238), BorderBrush = edge, BorderThickness = new Thickness(border), CornerRadius = new CornerRadius(radius), Padding = padding, IsHitTestVisible = false,
            Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = fontSize, FontWeight = FontWeights.SemiBold }
        };
        badge.Measure(new Size(160, 32));
        return badge;
    }
}
