using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;
using static PrintCraft3D.DrawerOrganizer.Views.Preview.CanvasDrawing;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>The layout from above, with partitions that can be dragged.</summary>
sealed class TopView : PreviewView
{
    /// <summary>Tags the area of a bin, or of one cell of a merged bin.</summary>
    sealed record BinArea(int Bin);
    /// <summary>Tags a point of a custom outline, or with <paramref name="Insert"/> the middle of the edge after it.</summary>
    sealed record OutlinePoint(bool OfDrawer, int Point, bool Insert);
    sealed record PartitionPart(int Bin, int Partition, PartitionGrip Grip);

    /// <summary>Converts between the drawer and the canvas. The drawer's front is at the bottom.</summary>
    readonly record struct Plan(double Scale, double Left, double Top, double DrawerDepth)
    {
        public Point ToScreen(double x, double y) => new(Left + x * Scale, Top + (DrawerDepth - y) * Scale);
        public Point ToDrawer(Point screen) => new((screen.X - Left) / Scale, DrawerDepth - (screen.Y - Top) / Scale);
    }

    /// <summary>Outlines with more points, usually imported curves, are shown without handles.</summary>
    const int MaximumHandles = 60;
    const double Margin = 120, MinimumZoom = .45, MaximumZoom = 4;
    static readonly Brush LipBrush = Brush(255, 181, 92), PartitionBrush = Brush(245, 172, 88, 220), SelectedPartitionBrush = Brush(255, 190, 99, 245);

    [Part] Canvas TopCanvas = null!;

    readonly JointFillets fillets;
    double zoom = 1;
    Point lastDrag;

    public TopView(FrameworkElement root, DrawerSession session, IUnitPreferences units, JointFillets fillets) : base((Canvas)root.FindName(nameof(TopCanvas)), session, units)
    {
        ViewParts.Bind(this, root);
        this.fillets = fillets;
        TopCanvas.SizeChanged += (_, _) => Draw();
        TopCanvas.MouseLeftButtonDown += OnPress;
        TopCanvas.MouseMove += OnMove;
        TopCanvas.MouseLeftButtonUp += (_, _) => TopCanvas.ReleaseMouseCapture();
        TopCanvas.MouseRightButtonDown += (_, e) =>
        {
            if (e.OriginalSource is FrameworkElement { Tag: OutlinePoint { Insert: false } point })
            {
                Session.Execute(new DeleteOutlinePoint(point.OfDrawer, point.Point));
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is not FrameworkElement { Tag: BinArea area }) return;
            Select(area.Bin, extend: true);
            e.Handled = true;
        };
        TopCanvas.MouseWheel += (_, e) =>
        {
            Zoom(e.Delta > 0 ? ZoomStep : 1 / ZoomStep);
            e.Handled = true;
        };
    }

    public override IReadOnlyList<FrameworkElement> ImageLayers => new FrameworkElement[] { TopCanvas };
    protected override IEnumerable<UIElement> Layers => new[] { TopCanvas };

    public override void Fit()
    {
        zoom = 1;
        Draw();
    }

    public override void Zoom(double factor)
    {
        zoom = Math.Clamp(zoom * factor, MinimumZoom, MaximumZoom);
        Draw();
    }

    Plan CurrentPlan()
    {
        double width = TopCanvas.ActualWidth, height = TopCanvas.ActualHeight;
        double scale = Math.Min((width - Margin) / Project.DrawerWidth, (height - Margin) / Project.DrawerDepth) * zoom;
        return new(scale, (width - Project.DrawerWidth * scale) / 2, (height - Project.DrawerDepth * scale) / 2, Project.DrawerDepth);
    }

    protected override bool TryToDrawer(Point screen, double height, out Point drawer)
    {
        drawer = CurrentPlan().ToDrawer(screen);
        return true;
    }

    // ---- Input

    void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (TryPressHandle(e)) e.Handled = true;
        else if (e.OriginalSource is FrameworkElement { Tag: OutlinePoint point })
        {
            Focus();
            Session.BeginPointDrag(point.OfDrawer, point.Point, point.Insert);
            TopCanvas.CaptureMouse();
            e.Handled = true;
        }
        else if (e.OriginalSource is FrameworkElement { Tag: PartitionPart part })
        {
            Focus();
            lastDrag = e.GetPosition(TopCanvas);
            Session.BeginPartitionDrag(part.Bin, part.Partition, part.Grip);
            TopCanvas.CaptureMouse();
            e.Handled = true;
        }
        else if (e.OriginalSource is FrameworkElement { Tag: BinArea area })
        {
            if (IsExtending) Select(area.Bin, extend: true);
            else PressBin(area.Bin, e);
            e.Handled = true;
        }
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (TryDragHandle(e)) return;
        if (Session.Gesture is OutlinePointGesture && e.LeftButton == MouseButtonState.Pressed)
        {
            var at = CurrentPlan().ToDrawer(e.GetPosition(TopCanvas));
            Session.ContinuePointDrag(at.X, at.Y);
            return;
        }
        if (Session.Gesture is not PartitionDragGesture || e.LeftButton != MouseButtonState.Pressed) return;
        var now = e.GetPosition(TopCanvas);
        double scale = CurrentPlan().Scale;
        var moved = (now - lastDrag) / scale;
        lastDrag = now;
        Session.ContinuePartitionDrag(moved.X, -moved.Y, joinReach: Math.Max(1, 8 / Math.Max(.01, scale)));
    }

    // ---- Drawing

    public override void Draw()
    {
        if (!IsShown || TopCanvas.ActualWidth < 10 || TopCanvas.ActualHeight < 10) return;
        TopCanvas.Children.Clear();
        var plan = CurrentPlan();
        TopCanvas.Shape(ToScreen(plan, DrawerArea.Of(Project).Outline), Brush(192, 141, 102), Brushes.BurlyWood, 3);
        foreach (var blocked in Project.BlockedAreas) TopCanvas.Shape(ToScreen(plan, blocked.Outline), Brush(120, 58, 52), Brush(224, 130, 118), 1.5);
        DrawDrawerSize(plan);
        for (int i = 0; i < Project.Bins.Count; i++)
            if (Move?.Index != i && i != Project.SelectedBin) DrawBin(plan, i);
        // The selected bin comes last, so that its neighbors do not cover its handles.
        if (Move is null && Project.SelectedBin < Project.Bins.Count) DrawBin(plan, Project.SelectedBin);
        if (Move is { } move) DrawMove(plan, move);
        else
        {
            DrawOutlinePoints(plan, ofDrawer: true);
            DrawOutlinePoints(plan, ofDrawer: false);
        }
        DrawClearances(plan);
        if (Session.Gesture is BinResizeGesture resize)
        {
            foreach (var s in resize.DividerSegments()) TopCanvas.DividerGuide(plan.ToScreen(s.X1, s.Y1), plan.ToScreen(s.X2, s.Y2));
            DrawSnapLines(plan, resize.Guides);
        }
    }

    void DrawSnapLines(Plan plan, IEnumerable<SnapGuide> guides)
    {
        foreach (var g in guides) TopCanvas.SnapLine(plan.ToScreen(g.X1, g.Y1), plan.ToScreen(g.X2, g.Y2));
    }

    void Place(Plan plan, double x, double y, double width, double depth, Rectangle shape)
    {
        var corner = plan.ToScreen(x, y + depth);
        (shape.Width, shape.Height) = (width * plan.Scale, depth * plan.Scale);
        TopCanvas.Place(shape, corner.X, corner.Y);
    }

    static IEnumerable<Point> ToScreen(Plan plan, Outline outline) => outline.Select(q => plan.ToScreen(q.X, q.Y));

    double ScreenRadius(Plan plan, Bin bin) => Math.Min(BinOutlines.CornerRadius(bin, Project) * plan.Scale, Math.Min(bin.Width, bin.Depth) * plan.Scale / 2);

    void DrawBin(Plan plan, int index)
    {
        var bin = Project.Bins[index];
        bool isSelected = Session.Active.SelectedBins.Contains(index);
        var color = ColorOf(index);
        var fill = isSelected ? Brush(104, 185, 224, 235) : Brush(color.R, color.G, color.B, 205);
        var edge = isSelected ? Brush(226, 247, 255) : Brush(200, 235, 245);
        double thickness = isSelected ? 3 : 2, lipThickness = isSelected ? 2.8 : 2.1;
        if (bin.HasOutline)
        {
            var area = TopCanvas.Shape(ToScreen(plan, BinOutlines.OuterOutline(bin, Project)), fill, edge, thickness);
            (area.IsHitTestVisible, area.Tag) = (true, new BinArea(index));
            DrawOutlineLip(plan, bin, lipThickness);
        }
        else
        {
            Place(plan, bin.X, bin.Y, bin.Width, bin.Depth, new Rectangle { RadiusX = ScreenRadius(plan, bin), RadiusY = ScreenRadius(plan, bin), Fill = fill, Stroke = edge, StrokeThickness = thickness, Tag = new BinArea(index) });
            DrawLip(plan, bin, lipThickness);
        }
        bool hasHandles = index == Project.SelectedBin;
        if (hasHandles) BinHandles.DrawEdges(TopCanvas, index, bin, (x, y) => plan.ToScreen(x, y));
        DrawPartitions(plan, bin, index);
        DrawShelf(plan, bin);
        DrawLabel(plan, bin);
        if (!hasHandles) return;
        var corner = plan.ToScreen(bin.X, bin.Y + bin.Depth);
        // Small bins have no room for it, and can be dragged anywhere anyway.
        if (Math.Min(bin.Width, bin.Depth) * plan.Scale > 90) BinHandles.DrawMove(TopCanvas, index, corner + new Vector(27, 27));
        BinHandles.DrawGrips(TopCanvas, index, bin, (x, y) => plan.ToScreen(x, y));
    }

    /// <summary>The label on its shelf, as it is read from above.</summary>
    void DrawShelf(Plan plan, Bin bin)
    {
        if (LabelShelves.Find(bin, Project) is not { } shelf) return;
        var area = shelf.Plate;
        TopCanvas.Shape(ToScreen(plan, shelf.Outline(area.X, area.Right, area.Y, area.Bottom)), Brush(240, 240, 234, 240), Brush(40, 46, 54), 1).IsHitTestVisible = false;
        double wide = area.Width * plan.Scale, high = area.Height * plan.Scale, turn = Math.Atan2(-shelf.Along.Y, shelf.Along.X) * 180 / Math.PI + (shelf.IsTurned ? 180 : 0);
        var text = new Viewbox { Width = wide, Height = high, IsHitTestVisible = false, RenderTransformOrigin = new(.5, .5), RenderTransform = new RotateTransform(turn), Child = new TextBlock { Text = bin.Label!.Text.Length > 0 ? bin.Label.Text : bin.Name, FontWeight = FontWeights.Bold, Foreground = Brush(40, 46, 54), Margin = new(4, 0, 4, 0) } };
        var middle = plan.ToScreen(shelf.Middle.X, shelf.Middle.Y);
        TopCanvas.Place(text, middle.X - wide / 2, middle.Y - high / 2);
    }

    void DrawLabel(Plan plan, Bin bin)
    {
        var label = new TextBlock
        {
            Text = $"{bin.Name}\n{Units.Format(bin.Width)} × {Length(bin.Depth)}", Width = bin.HasOutline ? 130 : Math.Max(25, Math.Min(bin.Width * plan.Scale - 4, 160)),
            TextAlignment = TextAlignment.Center, Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 11, Background = Brush(10, 30, 40, 175), Padding = new Thickness(4, 2, 4, 2), IsHitTestVisible = false
        };
        var middle = LabelSpot(bin);
        var center = plan.ToScreen(middle.X, middle.Y);
        TopCanvas.Place(label, center.X - label.Width / 2, center.Y - (bin.HasOutline ? 12 : 20));
    }

    /// <summary>The center of the bin's area, or of its widest part if the center is cut out.</summary>
    (double X, double Y) LabelSpot(Bin bin)
    {
        var middle = (X: bin.X + bin.Width / 2, Y: bin.Y + bin.Depth / 2);
        if (!bin.HasOutline) return middle;
        var outline = BinOutlines.OuterOutline(bin, Project);
        if (outline.Count < 3) return middle;
        var triangles = Polygons.Triangulate(outline).Select(t => (A: outline[t.A], B: outline[t.B], C: outline[t.C])).Select(t => (X: (t.A.X + t.B.X + t.C.X) / 3, Y: (t.A.Y + t.B.Y + t.C.Y) / 3, Area: Polygons.Area(new[] { t.A, t.B, t.C }))).ToList();
        double area = Math.Max(1e-9, triangles.Sum(t => t.Area));
        middle = (triangles.Sum(t => t.X * t.Area) / area, triangles.Sum(t => t.Y * t.Area) / area);
        if (Outlines.Contains(outline, middle)) return middle;
        const int slices = 8;
        return Enumerable.Range(0, slices).SelectMany(i => Outlines.Clip(outline, new(bin.X, bin.Y + bin.Depth * i / slices, bin.Width, bin.Depth / slices)))
            .Select(Polygons.Bounds).OrderByDescending(r => r.Width).Select(r => (r.X + r.Width / 2, r.Y + r.Height / 2)).DefaultIfEmpty(middle).First();
    }

    /// <summary>Handles for the points of a custom outline, and between them for adding more.</summary>
    void DrawOutlinePoints(Plan plan, bool ofDrawer)
    {
        var points = OutlinePoints.Of(Session.Active, ofDrawer);
        if (points.Count is 0 or > MaximumHandles) return;
        var color = ofDrawer ? Brush(255, 205, 140) : Brushes.White;
        for (int i = 0; i < points.Count; i++)
        {
            var (a, b) = (plan.ToScreen(points[i].X, points[i].Y), plan.ToScreen(points[(i + 1) % points.Count].X, points[(i + 1) % points.Count].Y));
            if ((b - a).Length > 44)
                TopCanvas.PlaceCentered(new Ellipse
                {
                    Width = 9, Height = 9, Fill = Brush(20, 50, 70), Stroke = color, StrokeThickness = 1.5, Opacity = .8, Cursor = Cursors.Cross,
                    Tag = new OutlinePoint(ofDrawer, i, Insert: true), ToolTip = "Drag to add a point"
                }, a + (b - a) * .38);
            TopCanvas.PlaceCentered(new Rectangle
            {
                Width = 12, Height = 12, Fill = color, Stroke = Brush(30, 110, 150), StrokeThickness = 2, Cursor = Cursors.SizeAll,
                Tag = new OutlinePoint(ofDrawer, i, Insert: false), ToolTip = "Drag to reshape, right-click to remove"
            }, a);
        }
    }

    void DrawLip(Plan plan, Bin bin, double thickness)
    {
        double lip = bin.EffectiveLipWidth(Project);
        if (!bin.HasLip || lip <= .05) return;
        // How far the lip's edge is inside the bin.
        double inset = bin.Lip == LipContour.Outside ? -lip : bin.WallThickness(Project) + lip;
        double left = bin.X, right = bin.X + bin.Width, front = bin.Y, back = bin.Y + bin.Depth;
        void Edge(LipWalls wall, double x0, double y0, double x1, double y1)
        {
            if (bin.LipWalls.HasFlag(wall)) TopCanvas.Line(plan.ToScreen(x0, y0), plan.ToScreen(x1, y1), LipBrush, thickness);
        }
        Edge(LipWalls.Front, left, front + inset, right, front + inset);
        Edge(LipWalls.Back, left, back - inset, right, back - inset);
        Edge(LipWalls.Left, left + inset, front, left + inset, back);
        Edge(LipWalls.Right, right - inset, front, right - inset, back);
    }

    void DrawOutlineLip(Plan plan, Bin bin, double thickness)
    {
        var outline = BinOutlines.LipOutline(bin, Project);
        if (outline.Count <= 2) return;
        for (int i = 0; i < outline.Count; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
            double normalX = b.Y - a.Y, normalY = a.X - b.X;
            var wall = BinOutlines.SideFacing(normalX, normalY);
            if (bin.LipWalls.HasFlag(wall)) TopCanvas.Line(plan.ToScreen(a.X, a.Y), plan.ToScreen(b.X, b.Y), LipBrush, thickness);
        }
    }

    void DrawPartitions(Plan plan, Bin bin, int index)
    {
        foreach (var fillet in fillets.AtFloor(bin, Project)) TopCanvas.Shape(ToScreen(plan, fillet), PartitionBrush);
        double wall = bin.WallThickness(Project);
        for (int i = 0; i < bin.Partitions.Count; i++)
        {
            var part = bin.Partitions[i];
            bool isVertical = part.Orientation == PartitionOrientation.Vertical, isSelected = index == Project.SelectedBin && i == Session.Active.SelectedPartitionIndex;
            double thickness = part.EffectiveThickness(Project), across = wall + part.Offset - thickness / 2, along = wall + part.Start;
            var (x, y, width, depth) = isVertical ? (bin.X + across, bin.Y + along, thickness, part.Length) : (bin.X + along, bin.Y + across, part.Length, thickness);
            Place(plan, x, y, width, depth, new Rectangle { Fill = isSelected ? SelectedPartitionBrush : PartitionBrush, IsHitTestVisible = false });

            // Thin partitions get a wider area to grab.
            TopCanvas.PlaceCentered(new Rectangle
            {
                Width = Math.Max(10, width * plan.Scale), Height = Math.Max(10, depth * plan.Scale), Fill = Brushes.Transparent, Cursor = Cursors.SizeAll, Tag = new PartitionPart(index, i, PartitionGrip.Whole),
                ToolTip = $"{part.Name} · {part.Orientation} · {Units.Format(part.Length)} × {Length(thickness)}"
            }, plan.ToScreen(x + width / 2, y + depth / 2));
            if (!isSelected) continue;
            void Grip(PartitionGrip grip, double gripX, double gripY) => TopCanvas.PlaceCentered(new Ellipse
            {
                Width = 14, Height = 14, Fill = Brushes.White, Stroke = Brush(210, 118, 46), StrokeThickness = 2, Tag = new PartitionPart(index, i, grip),
                Cursor = isVertical ? Cursors.SizeNS : Cursors.SizeWE, ToolTip = $"Drag to resize partition {grip.ToString().ToLowerInvariant()}"
            }, plan.ToScreen(gripX, gripY));
            Grip(PartitionGrip.Start, isVertical ? x + width / 2 : x, isVertical ? y : y + depth / 2);
            Grip(PartitionGrip.End, isVertical ? x + width / 2 : x + width, isVertical ? y + depth : y + depth / 2);
        }
    }

    void DrawMove(Plan plan, Features.MoveBins.BinMoveGesture move)
    {
        foreach (var (bin, spot) in move.Displaced) DrawGhost(plan, bin.CloneAt(spot.X, spot.Y), Brush(128, 201, 232, 70), Brush(161, 222, 247));
        var (fill, edge) = move.CanDrop ? (Brush(86, 224, 144, 92), Brush(151, 255, 192)) : (Brush(239, 92, 100, 105), Brush(255, 157, 157));
        var at = move.Landing ?? (move.X, move.Y);
        // The bin is shown where it will land, with a faint outline at the pointer.
        if (move.CanDrop) DrawGhost(plan, move.Bin.CloneAt(move.X, move.Y), Brushes.Transparent, Brush(255, 255, 255, 90));
        DrawGhost(plan, move.Bin.CloneAt(at.X, at.Y), fill, edge);
        DrawSnapLines(plan, move.Guides);
        TopCanvas.DropStatus(move, plan.ToScreen(at.X + move.Bin.Width / 2, at.Y + move.Bin.Depth / 2));
    }

    void DrawGhost(Plan plan, Bin ghost, Brush fill, Brush edge)
    {
        if (ghost.HasOutline) TopCanvas.Shape(ToScreen(plan, GhostOutline(ghost)), fill, edge, 2);
        else Place(plan, ghost.X, ghost.Y, ghost.Width, ghost.Depth, new Rectangle { RadiusX = ScreenRadius(plan, ghost), RadiusY = ScreenRadius(plan, ghost), Fill = fill, Stroke = edge, StrokeThickness = 2, IsHitTestVisible = false });
    }

    // ---- Dimensions

    void Arrow(Point tip, Vector direction, Brush brush)
    {
        var side = new Vector(-direction.Y, direction.X) * 4;
        TopCanvas.Shape(new[] { tip, tip + direction * 8 + side, tip + direction * 8 - side }, brush);
    }

    void DrawDrawerSize(Plan plan)
    {
        var pen = MeasureBrush;
        var (topLeft, bottomRight) = (plan.ToScreen(0, Project.DrawerDepth), plan.ToScreen(Project.DrawerWidth, 0));
        Vector right = new(1, 0), down = new(0, 1);
        double top = topLeft.Y - 27, left = topLeft.X - 29;

        Point widthStart = new(topLeft.X, top), widthEnd = new(bottomRight.X, top);
        TopCanvas.Line(new(widthStart.X, topLeft.Y - 4), widthStart + down * 2, pen, 1);
        TopCanvas.Line(new(widthEnd.X, topLeft.Y - 4), widthEnd + down * 2, pen, 1);
        TopCanvas.Line(widthStart, widthEnd, pen, 1.4);
        Arrow(widthStart, right, pen);
        Arrow(widthEnd, -right, pen);
        var label = SizeLabel(Project.DrawerWidth);
        TopCanvas.Place(label, (widthStart.X + widthEnd.X - label.DesiredSize.Width) / 2, top - 20);

        Point depthStart = new(left, topLeft.Y), depthEnd = new(left, bottomRight.Y);
        TopCanvas.Line(new(topLeft.X - 4, depthStart.Y), depthStart + right * 2, pen, 1);
        TopCanvas.Line(new(topLeft.X - 4, depthEnd.Y), depthEnd + right * 2, pen, 1);
        TopCanvas.Line(depthStart, depthEnd, pen, 1.4);
        Arrow(depthStart, down, pen);
        Arrow(depthEnd, -down, pen);
        label = SizeLabel(Project.DrawerDepth);
        (label.RenderTransformOrigin, label.RenderTransform) = (new Point(.5, .5), new RotateTransform(-90));
        TopCanvas.Place(label, left - 18, (depthStart.Y + depthEnd.Y - label.DesiredSize.Width) / 2);
    }

    TextBlock SizeLabel(double size)
    {
        var label = new TextBlock { Text = Length(size), Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, Background = Brush(16, 37, 58, 230), Padding = new Thickness(7, 3, 7, 3) };
        label.Measure(new Size(200, 35));
        return label;
    }

    void DrawClearances(Plan plan)
    {
        if (ClearanceMeasurements.Of(Project) is not { } m) return;
        void Measure(Point from, Point to, string text, Vector labelOffset)
        {
            var direction = to - from;
            if (direction.Length < 1)
            {
                direction = labelOffset.X == 0 ? new Vector(1, 0) : new Vector(0, 1);
                to = from + direction;
            }
            direction.Normalize();
            TopCanvas.Line(from, to, MeasureBrush, 1.6);
            Arrow(from, direction, MeasureBrush);
            Arrow(to, -direction, MeasureBrush);
            TopCanvas.Measurement(text, from + (to - from) / 2 + labelOffset, MeasureBrush);
        }
        double leftY = m.Left.Y + m.Left.Depth / 2, rightY = m.Right.Y + m.Right.Depth / 2, frontX = m.Front.X + m.Front.Width / 2, backX = m.Back.X + m.Back.Width / 2;
        Measure(plan.ToScreen(m.LeftWall, leftY), plan.ToScreen(m.Left.X, leftY), $"L {Length(m.LeftGap)}", new(0, -35));
        Measure(plan.ToScreen(m.Right.X + m.Right.Width, rightY), plan.ToScreen(m.RightWall, rightY), $"R {Length(m.RightGap)}", new(0, -15));
        Measure(plan.ToScreen(frontX, m.FrontWall), plan.ToScreen(frontX, m.Front.Y), $"F {Length(m.FrontGap)}", new(70, 0));
        Measure(plan.ToScreen(backX, m.BackWall), plan.ToScreen(backX, m.Back.Y + m.Back.Depth), $"B {Length(m.BackGap)}", new(70, 0));
    }
}
