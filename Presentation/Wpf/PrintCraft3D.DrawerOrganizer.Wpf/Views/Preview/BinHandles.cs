using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Identifies a drawn handle. With one edge it resizes, with two it drags their corner, and without it moves the bin.</summary>
sealed record BinHandle(int Bin, BinEdge? Edge = null, BinEdge? Second = null)
{
    public BinEdge[] Edges => new[] { Edge, Second }.OfType<BinEdge>().ToArray();
}

/// <summary>The handles on the selected bin.</summary>
static class BinHandles
{
    const double GrabWidth = 12, MoveSize = 28, CornerSize = 11, RoomForGrip = 34, RoomForCorners = 26;
    static readonly Brush Fill = Brushes.White, Outline = CanvasDrawing.Brush(24, 96, 138);

    /// <summary>The whole length of every edge can be grabbed. Draw this below what else can be grabbed in the bin.</summary>
    public static void DrawEdges(Canvas canvas, int index, Bin bin, Func<double, double, Point?> toScreen)
    {
        foreach (var edge in Enum.GetValues<BinEdge>())
            if (Ends(bin, edge, toScreen) is var (a, b))
                canvas.Children.Add(new Line
                {
                    X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = Brushes.Transparent, StrokeThickness = GrabWidth, Tag = new BinHandle(index, edge),
                    Cursor = CursorAcross(b - a), ToolTip = "Drag to resize · double-click to expand to the nearest boundary"
                });
    }

    /// <summary>Marks on the edges and corners, as far as the bin is large enough on the screen.</summary>
    public static void DrawGrips(Canvas canvas, int index, Bin bin, Func<double, double, Point?> toScreen)
    {
        if (bin.HasOutline)
            foreach (var edge in Enum.GetValues<BinEdge>())
                if (Ends(bin, edge, toScreen) is var (a, b))
                    canvas.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = CanvasDrawing.Brush(255, 255, 255, 130), StrokeThickness = 1, StrokeDashArray = new() { 4, 4 }, IsHitTestVisible = false });

        double shortest = double.PositiveInfinity;
        foreach (var edge in Enum.GetValues<BinEdge>())
        {
            if (Ends(bin, edge, toScreen) is not var (a, b)) return;
            var along = b - a;
            shortest = Math.Min(shortest, along.Length);
            if (along.Length < RoomForGrip) continue;
            var middle = a + along / 2;
            along.Normalize();
            along *= 9;
            void Stroke(Brush brush, double thickness) => canvas.Children.Add(new Line
            {
                X1 = middle.X - along.X, Y1 = middle.Y - along.Y, X2 = middle.X + along.X, Y2 = middle.Y + along.Y, Stroke = brush, StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
            });
            Stroke(Outline, 8);
            Stroke(Fill, 4.5);
        }
        if (shortest < RoomForCorners) return;
        foreach (var x in new[] { BinEdge.Left, BinEdge.Right })
            foreach (var y in new[] { BinEdge.Front, BinEdge.Back })
            {
                if (toScreen(x.Position(bin), y.Position(bin)) is not { } at || toScreen(bin.X + bin.Width / 2, bin.Y + bin.Depth / 2) is not { } center) continue;
                var outward = at - center;
                canvas.PlaceCentered(new Rectangle
                {
                    Width = CornerSize, Height = CornerSize, RadiusX = 2.5, RadiusY = 2.5, Fill = Fill, Stroke = Outline, StrokeThickness = 1.8, Tag = new BinHandle(index, x, y),
                    Cursor = outward.X * outward.Y > 0 ? Cursors.SizeNWSE : Cursors.SizeNESW, ToolTip = "Drag to resize width and depth"
                }, at);
            }
    }

    static (Point A, Point B)? Ends(Bin bin, BinEdge edge, Func<double, double, Point?> toScreen)
    {
        double at = edge.Position(bin);
        var (a, b) = edge.Axis() == LayoutAxis.X ? (toScreen(at, bin.Y), toScreen(at, bin.Y + bin.Depth)) : (toScreen(bin.X, at), toScreen(bin.X + bin.Width, at));
        return a is { } from && b is { } to ? (from, to) : null;
    }

    /// <summary>The cursor for dragging an edge sideways, whichever way it runs on the screen.</summary>
    static Cursor CursorAcross(Vector along)
    {
        double angle = (Math.Atan2(along.Y, along.X) * 180 / Math.PI + 180) % 180;
        return angle is < 22.5 or >= 157.5 ? Cursors.SizeNS : angle < 67.5 ? Cursors.SizeNESW : angle < 112.5 ? Cursors.SizeWE : Cursors.SizeNWSE;
    }

    public static void DrawMove(Canvas canvas, int index, Point at) => canvas.PlaceCentered(new Border
    {
        Width = MoveSize, Height = MoveSize, CornerRadius = new CornerRadius(MoveSize / 2), BorderThickness = new Thickness(1.5), Tag = new BinHandle(index), Cursor = Cursors.SizeAll, ToolTip = "Drag here to move this bin",
        Background = CanvasDrawing.Brush(20, 47, 64, 247), BorderBrush = CanvasDrawing.Brush(152, 211, 238),
        Child = new TextBlock { Text = "✥", Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.Bold, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    }, at);
}
