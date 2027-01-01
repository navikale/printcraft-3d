using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Clearances;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;
using PrintCraft3D.ToolViews;
using static PrintCraft3D.DrawerOrganizer.Views.Preview.CanvasDrawing;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>The printable bins in 3D.</summary>
sealed class PerspectiveView : PreviewView
{
    /// <summary>Overlays are drawn a little above the rim, so dragging follows the same height.</summary>
    const double Lift = .2;

    [Part] Viewport3D Viewport = null!;
    [Part] Canvas OrbitCanvas = null!, DimensionOverlay = null!, AxisOverlay = null!;
    [Part] Border OrbitHint = null!;

    readonly BinMeshes meshes;
    readonly OrbitCamera camera;
    readonly SizeMarks sizes;
    readonly InsideMarks inside;
    readonly Dictionary<GeometryModel3D, int> binOf = new();
    enum PartOfBin { Body, Ring, Insert, Lid, Label }
    /// <param name="Inside">What can be moved in an insert.</param>
    sealed record Piece(GeometryModel3D Model, PartOfBin Part, IReadOnlyList<InsideItem>? Inside = null);
    /// <summary>What can be picked inside of the bins.</summary>
    readonly List<(InsideItem Item, Vector3D Shift)> items = new();
    /// <summary>How far models are from their places while all is pulled apart.</summary>
    readonly Dictionary<GeometryModel3D, Vector3D> awayOf = new();
    /// <summary>What the last drawing used, and what the current one uses.</summary>
    Dictionary<string, IReadOnlyList<Piece>> built = new(), used = new();
    enum CameraDrag { None, Orbit, Pan }
    CameraDrag cameraDrag;
    bool hasPanned;
    Point lastPoint;
    int hovered = -1;

    public PerspectiveView(FrameworkElement root, DrawerSession session, IUnitPreferences units, BinMeshes meshes) : base((Canvas)root.FindName(nameof(OrbitCanvas)), session, units)
    {
        ViewParts.Bind(this, root);
        this.meshes = meshes;
        camera = new(Viewport);
        sizes = new(q => Projection.Of(Viewport)?.ToScreen(q.X, q.Y, q.Z), units);
        // Below the handles, above the scene.
        var surface = (Grid)Viewport.Parent;
        surface.Children.Insert(surface.Children.IndexOf(Viewport) + 1, sizes);
        surface.Children.Insert(surface.Children.IndexOf(OrbitCanvas) + 1, sizes.Grips);
        inside = new(q => Projection.Of(Viewport)?.ToScreen(q.X, q.Y, q.Z), (at, z) => Projection.Of(Viewport)?.ToPlane(at, z), HitAt, units, session.Inside);
        surface.Children.Insert(surface.Children.IndexOf(sizes) + 1, inside);
        // The rest of the bin is only drawn again when the cells are let go.
        inside.Dropped += step =>
        {
            if (step?.Block is { } block) Session.Execute(new Features.Inserts.SetInsert(block));
        };
        OrbitCanvas.LostMouseCapture += (_, _) => inside.Drop(isCancelled: true);
        OrbitCanvas.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !inside.IsDragging) return;
            inside.Drop(isCancelled: true);
            e.Handled = true;
        };
        sizes.CanDrag = (mark, side) => !IsExploded && (mark.IsSelected || side != SizeSide.Height);
        sizes.Begin = BeginSize;
        OrbitCanvas.MouseLeftButtonDown += OnPress;
        OrbitCanvas.MouseLeftButtonUp += (_, e) => Release(e);
        OrbitCanvas.MouseRightButtonDown += (_, e) =>
        {
            hasPanned = false;
            BeginCameraDrag(CameraDrag.Pan, e);
        };
        OrbitCanvas.MouseRightButtonUp += (_, e) =>
        {
            bool isClick = cameraDrag == CameraDrag.Pan && !hasPanned;
            Release(e);
            if (isClick && BinAt(e.GetPosition(OrbitCanvas)) is var bin and >= 0) Select(bin, extend: true);
        };
        OrbitCanvas.MouseMove += OnMove;
        OrbitCanvas.MouseLeave += (_, _) => Hover(-1);
        OrbitCanvas.LostMouseCapture += (_, _) => cameraDrag = CameraDrag.None;
        OrbitCanvas.MouseWheel += (_, e) =>
        {
            Zoom(e.Delta > 0 ? ZoomStep : 1 / ZoomStep);
            e.Handled = true;
        };
        OrbitCanvas.SizeChanged += (_, _) => DrawOverlay();
        Viewport.SizeChanged += (_, _) => DrawOverlay();
        Viewport.Loaded += (_, _) => { if (IsShown) Fit(); };
    }

    /// <summary>False to look into bins that have a lid.</summary>
    public bool HasLids { get; set; } = true;

    /// <summary>Shows bins and their loose parts pulled apart. Only what is inside of them can be dragged then.</summary>
    public bool IsExploded { get; set; }
    public bool IsOnlySelected { get; set; }
    /// <summary>Shows or hides the sizes.</summary>
    public CheckBox SizeSwitch => sizes.Switch;

    /// <summary>Raised with the bin under the pointer, or -1.</summary>
    public event Action<int>? Hovered;

    public override IReadOnlyList<FrameworkElement> ImageLayers => new FrameworkElement[] { Viewport, sizes, inside, OrbitCanvas, DimensionOverlay, AxisOverlay };
    protected override IEnumerable<UIElement> Layers => new UIElement[] { Viewport, sizes, inside, OrbitCanvas, sizes.Grips, DimensionOverlay, AxisOverlay, OrbitHint };

    public override void Fit()
    {
        var bins = Project.Bins.Where((_, i) => IsVisible(i)).ToList();
        if (!IsExploded && !IsOnlySelected || bins.Count == 0) camera.Reset(Project.DrawerWidth, Project.DrawerDepth, Project.Height);
        else
        {
            // What is pulled apart stands higher, and further out.
            var places = bins.ConvertAll(b => (Bin: b, Away: Spread(b)));
            double left = places.Min(q => q.Bin.X + q.Away.X), right = places.Max(q => q.Bin.X + q.Bin.Width + q.Away.X), front = places.Min(q => q.Bin.Y + q.Away.Y), back = places.Max(q => q.Bin.Y + q.Bin.Depth + q.Away.Y);
            camera.Reset(right - left, back - front, bins.Max(b => b.Height) * (IsExploded ? 3 : 1), left, front);
        }
        DrawOverlay();
    }

    bool IsVisible(int bin) => !IsOnlySelected || Session.Active.SelectedBins.Contains(bin);

    /// <summary>How far a bin moves when all are pulled apart.</summary>
    Vector3D Spread(Bin b) => !IsExploded ? new() : new((b.X + b.Width / 2 - Project.DrawerWidth / 2) * .3, (b.Y + b.Depth / 2 - Project.DrawerDepth / 2) * .3, 0);

    Vector3D Away(Bin b, PartOfBin part)
    {
        if (!IsExploded) return new();
        const double gap = 12;
        double body = Project.BaseRing is null ? 0 : gap;
        return Spread(b) + part switch
        {
            PartOfBin.Ring => new(),
            PartOfBin.Insert => new(0, 0, body + b.Height),
            PartOfBin.Lid => new(0, 0, body + gap + (b.Insert is { IsUsed: true } ? 2 * b.Height : b.Height * .5)),
            PartOfBin.Label => new(0, 0, body + gap),
            _ => new Vector3D(0, 0, body)
        };
    }

    static Model3D Moved(Model3D model, Vector3D by) => by == new Vector3D() ? model : new Model3DGroup { Children = { model }, Transform = new TranslateTransform3D(by) };

    public override void Zoom(double factor)
    {
        camera.Zoom(factor);
        DrawOverlay();
    }

    protected override bool TryToDrawer(Point screen, double height, out Point drawer)
    {
        var hit = Projection.Of(Viewport)?.ToPlane(screen, height + Lift);
        drawer = hit ?? default;
        return hit is not null;
    }

    // ---- Input

    void OnPress(object sender, MouseButtonEventArgs e)
    {
        if (TryPressHandle(e)) e.Handled = true;
        else if (!IsExtending && TryPressInside(e.GetPosition(OrbitCanvas))) e.Handled = true;
        else if (BinAt(e.GetPosition(OrbitCanvas)) is var bin and >= 0)
        {
            Session.Inside.Set(null);
            Select(bin, IsExtending);
            e.Handled = true;
        }
        else BeginCameraDrag(CameraDrag.Orbit, e);
    }

    /// <summary>Picks a divider or cells, and begins to drag them.</summary>
    bool TryPressInside(Point at)
    {
        if (inside.Find(at) is not var (item, _, point)) return false;
        var id = item.Id;
        Focus();
        if (id.Part == InsidePart.Divider)
        {
            if (Projection.Of(Viewport)?.ToPlane(at, point.Z) is not { } from) return false;
            (dividerAt, dividerHeight) = (from, point.Z);
            Session.Inside.Set(id);
            Session.BeginPartitionDrag(id.Owner, id.Index, Features.Partitions.PartitionGrip.Whole);
        }
        else
        {
            Session.SelectBin(id.Owner);
            Session.SelectPartition(-1);
            Session.Inside.Set(id);
            if (!inside.Press(at)) return true;
        }
        OrbitCanvas.CaptureMouse();
        return true;
    }

    void DragDivider(Point at)
    {
        if (Projection.Of(Viewport)?.ToPlane(at, dividerHeight) is not { } now) return;
        var by = now - dividerAt;
        dividerAt = now;
        Session.ContinuePartitionDrag(by.X, by.Y, joinReach: 3);
    }

    Point dividerAt;
    double dividerHeight;

    (Point3D, int)? HitAt(Point at) =>
        VisualTreeHelper.HitTest(Viewport, at) is RayMeshGeometry3DHitTestResult { ModelHit: GeometryModel3D model } hit && binOf.TryGetValue(model, out int bin) ? (InsideMarks.PointOf(hit) + awayOf[model], bin) : null;

    /// <summary>The partitions of a bin, which are dragged as in the top view.</summary>
    IEnumerable<InsideItem> Partitions(int index)
    {
        var bin = Project.Bins[index];
        double wall = bin.WallThickness(Project);
        for (int i = 0; i < bin.Partitions.Count; i++)
        {
            var p = bin.Partitions[i];
            bool isAcross = p.Orientation == PartitionOrientation.Horizontal;
            double x = bin.X + wall, y = bin.Y + wall, thick = p.EffectiveThickness(Project);
            yield return new(new(index, InsidePart.Divider, 0, isAcross, i), isAcross ? new(x + p.Start, y + p.Offset - thick / 2, p.Length, thick) : new(x + p.Offset - thick / 2, y + p.Start, thick, p.Length),
                Project.Floor, Math.Min(bin.Height, Project.Floor + p.Height), (_, _, _) => new(0, 0, default, null, default));
        }
    }

    void BeginCameraDrag(CameraDrag drag, MouseButtonEventArgs e)
    {
        lastPoint = e.GetPosition(OrbitCanvas);
        OrbitCanvas.CaptureMouse();
        cameraDrag = drag;
        e.Handled = true;
    }

    void Release(MouseButtonEventArgs e)
    {
        inside.Drop();
        if (Session.Gesture is Features.Partitions.PartitionDragGesture) Session.CompleteGesture();
        OrbitCanvas.ReleaseMouseCapture();
        e.Handled = true;
    }

    void OnMove(object sender, MouseEventArgs e)
    {
        if (TryDragHandle(e)) return;
        var point = e.GetPosition(OrbitCanvas);
        if (inside.IsDragging)
        {
            inside.Move(point);
            return;
        }
        if (Session.Gesture is Features.Partitions.PartitionDragGesture && e.LeftButton == MouseButtonState.Pressed)
        {
            DragDivider(point);
            return;
        }
        if (cameraDrag == CameraDrag.None)
        {
            Hover(BinAt(point));
            OrbitCanvas.Cursor = inside.Hover(point);
            return;
        }
        var moved = point - lastPoint;
        lastPoint = point;
        if (cameraDrag == CameraDrag.Orbit) camera.Orbit(moved, new Point3D(Project.DrawerWidth / 2, Project.DrawerDepth / 2, Project.Height / 2));
        else
        {
            hasPanned |= Math.Abs(moved.X) + Math.Abs(moved.Y) > 1;
            camera.Pan(moved);
        }
        DrawOverlay();
    }

    int BinAt(Point point) =>
        VisualTreeHelper.HitTest(Viewport, point) is RayMeshGeometry3DHitTestResult { ModelHit: GeometryModel3D model } && binOf.TryGetValue(model, out int bin) ? bin : -1;

    void Hover(int bin)
    {
        if (bin == hovered) return;
        hovered = bin;
        Hovered?.Invoke(bin);
    }

    // ---- Scene

    public override void Draw()
    {
        if (!IsShown) return;
        Viewport.Children.Clear();
        binOf.Clear();
        awayOf.Clear();
        items.Clear();
        (built, used) = (used, new());
        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(40, 46, 54)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(154, 166, 180), new(-1, -1, -2)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(58, 72, 88), new(1, 1, -.6)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(108, 123, 141), new(0, 0, -1)));
        scene.Children.Add(ViewportMeshes.Model(ViewportMeshes.Prism(DrawerArea.Of(Project).Outline, -1, 0), Color.FromRgb(178, 128, 92)));
        foreach (var blocked in Project.BlockedAreas) scene.Children.Add(ViewportMeshes.Model(ViewportMeshes.Prism(blocked.Outline, 0, Project.Height), Color.FromRgb(150, 74, 66)));
        for (int i = 0; i < Project.Bins.Count; i++)
        {
            if (Move?.Index == i || !IsVisible(i)) continue;
            var color = Session.Active.SelectedBins.Contains(i) ? Color.FromRgb(118, 166, 192) : ColorOf(i);
            items.AddRange(Partitions(i).Select(q => (q, Away(Project.Bins[i], PartOfBin.Body))));
            foreach (var piece in Models(Project.Bins[i], color))
            {
                var away = Away(Project.Bins[i], piece.Part);
                if (piece.Inside is { } own) items.AddRange(own.Select(q => (q.Of(i), away)));
                (binOf[piece.Model], awayOf[piece.Model]) = (i, away);
                scene.Children.Add(Moved(piece.Model, away));
            }
        }
        if (Move is null && !IsOnlySelected && Project.Clips is { Kind: BinJointKind.Clips or BinJointKind.Keys } clips)
            foreach (var place in ClipPlaces.Find(Project)) scene.Children.Add(Moved(ViewportMeshes.Model(ViewportMeshes.Convert(clips.Kind == BinJointKind.Keys ? BinJoints.PlacedKey(clips, place, Project) : ClipPlaces.Placed(clips, place)), Color.FromRgb(236, 200, 110)), IsExploded ? (Spread(place.First) + Spread(place.Second)) / 2 + new Vector3D(0, 0, place.Rim + 12) : new()));
        if (Move is { } move)
        {
            foreach (var (bin, spot) in move.Displaced) scene.Children.Add(BinModel(bin.CloneAt(spot.X, spot.Y), Color.FromArgb(55, 146, 204, 233)));
            var at = move.Landing ?? (move.X, move.Y);
            scene.Children.Add(BinModel(move.Bin.CloneAt(at.X, at.Y), move.CanDrop ? Color.FromArgb(128, 96, 220, 150) : Color.FromArgb(140, 238, 104, 110)));
        }
        Viewport.Children.Add(new ModelVisual3D { Content = scene });
        if (Viewport.Camera is null) Fit();
        DrawOverlay();
    }

    /// <summary>The models of a bin. Those that did not change since the last time are used again: a drag redraws often, but changes few bins.</summary>
    IReadOnlyList<Piece> Models(Bin bin, Color color)
    {
        var shape = bin.FollowsDrawer ? DrawerArea.Of(Project).Usable.Aggregate(0, HashCode.Combine) : 0;
        var key = $"{ProjectJson.Serialize(bin)}|{color}|{HasLids}|{Project.Wall:R}|{Project.Floor:R}|{Project.Radius:R}|{Project.LayoutGap:R}|{Project.Clips}|{Project.BaseRing}|{(Project.Clips is { Kind: not BinJointKind.Clips } ? string.Join(",", BinJoints.Of(bin, Project).Select(q => q.ToString())) : "")}|{shape}|{BinHinge.LatchOf(bin, Project) is null}|{bin.Lid is { Flip.IsUsed: true } && BinLids.FlipOf(bin, Project) is null}|{bin.Hooks is not null && BinHooks.Of(bin, Project) is null}";
        if (!built.TryGetValue(key, out var models))
            models = new[] { ViewportMeshes.Model(ViewportMeshes.Convert(meshes.Build(bin, Project, withLetters: false)), color), ViewportMeshes.InteriorFloor(bin, Project, color) }.OfType<GeometryModel3D>().Select(m => new Piece(m, PartOfBin.Body)).Concat(LooseModels(bin)).ToList();
        if (!built.ContainsKey(key) && HasLids) models = models.Concat(BinLids.Levers(bin, Project).Concat(BinLids.Pins(bin, Project).Select(q => q.Placed)).Select(m => new Piece(ViewportMeshes.Model(ViewportMeshes.Convert(m), Color.FromRgb(40, 46, 54)), PartOfBin.Lid))).ToList();
        if (!built.ContainsKey(key) && HasLids && meshes.Lids.Build(bin, Project) is { } lid) models = models.Append(new(ViewportMeshes.Model(ViewportMeshes.Convert(lid), Color.FromRgb((byte)(color.R * .86), (byte)(color.G * .86), (byte)(color.B * .86))), PartOfBin.Lid)).ToList();
        used[key] = models;
        return models;
    }

    /// <summary>The insert, and the plate of a label with its letters, which stand out by their colors.</summary>
    IEnumerable<Piece> LooseModels(Bin bin)
    {
        var dark = Color.FromRgb(40, 46, 54);
        if (meshes.Inserts.Build(bin, Project) is { } insert)
        {
            yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(Part(insert.Mesh, 0, insert.TextStart)), Color.FromRgb(206, 212, 218)), PartOfBin.Insert, insert.Inside);
            if (insert.TextStart < insert.Mesh.Vertices.Count) yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(Part(insert.Mesh, insert.TextStart, insert.Mesh.Vertices.Count)), dark), PartOfBin.Insert);
        }
        if (BinHooks.Of(bin, Project) is { } hooks) foreach (var hook in hooks.Loose()) yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(hook), dark), PartOfBin.Body);
        if (OutlineBinMesher.BaseRing(bin, Project) is { } ring) yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(ring), dark), PartOfBin.Ring);
        if (meshes.Labels.Letters(bin, Project) is { } letters) yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(letters), dark), PartOfBin.Label);
        if (meshes.Labels.Plate(bin, Project, out int textStart) is not { } plate || bin.Label!.Style != LabelStyle.Insert) yield break;
        yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(Part(plate.Inserted, 0, textStart)), Color.FromRgb(236, 236, 230)), PartOfBin.Label);
        yield return new(ViewportMeshes.Model(ViewportMeshes.Convert(Part(plate.Inserted, textStart, plate.Inserted.Vertices.Count)), dark), PartOfBin.Label);

        static TriangleMesh Part(TriangleMesh mesh, int from, int to)
        {
            var part = new TriangleMesh();
            foreach (var (a, b, c) in mesh.Faces) if (a >= from && a < to) part.Add(mesh.Vertices[a], mesh.Vertices[b], mesh.Vertices[c]);
            return part;
        }
    }

    GeometryModel3D BinModel(Bin bin, Color color) => ViewportMeshes.Model(ViewportMeshes.Convert(meshes.Build(bin, Project)), color);

    // ---- Overlay

    void DrawOverlay()
    {
        if (!IsShown) return;
        DimensionOverlay.Children.Clear();
        OrbitCanvas.Children.Clear();
        AxisOverlay.Children.Clear();
        if (Viewport.ActualWidth < 5 || Viewport.ActualHeight < 5 || Projection.Of(Viewport) is not { } projection) return;
        sizes.Show(Sizes().ToArray());
        // Dividers are also picked in the panel and in the top view.
        if (Session.Active.SelectedPartitionIndex is var picked and >= 0 && items.Select(q => q.Item).FirstOrDefault(q => q.Id.Part == InsidePart.Divider && q.Id.Owner == Project.SelectedBin && q.Id.Index == picked) is { } divider) Session.Inside.Set(divider.Id);
        else if (Session.Inside.Id is { Part: InsidePart.Divider }) Session.Inside.Set(null);
        inside.Show(Move is not null ? Array.Empty<(InsideItem, Vector3D)>() : items.ToList());
        if (IsExploded)
        {
            DrawAxes(projection);
            return;
        }
        DrawClearances(projection);
        if (Move is { } move) DrawMove(projection, move);
        else DrawHandles(projection);
        if (Session.Gesture is BinResizeGesture resize)
        {
            foreach (var s in resize.DividerSegments())
                if (projection.ToScreen(s.X1, s.Y1, Project.Height + Lift) is { } from && projection.ToScreen(s.X2, s.Y2, Project.Height + Lift) is { } to) OrbitCanvas.DividerGuide(from, to);
            var bin = resize.Bin;
            DrawSnapLines(projection, resize.Guides, bin.Height + Lift);
            if (projection.ToScreen(bin.X + bin.Width / 2, bin.Y + bin.Depth / 2, bin.Height + Lift) is { } center) OrbitCanvas.Measurement($"{Units.Format(bin.Width)} × {Length(bin.Depth)}", center, MeasureBrush);
        }
        DrawAxes(projection);
    }

    /// <summary>The inside of the drawer, and the outside of the selected bin.</summary>
    IEnumerable<SizeMark> Sizes()
    {
        yield return new(new(0, 0, 0, Project.DrawerWidth, Project.DrawerDepth, Project.Height), "Drawer", Project.DrawerWidth, Project.DrawerDepth, Project.Height);
        int index = Project.SelectedBin;
        if (Move is not null || index < 0 || index >= Project.Bins.Count || !IsVisible(index)) yield break;
        var bin = Session.Gesture is BinResizeGesture resize ? resize.Bin : Project.Bins[index];
        var away = Spread(bin) + new Vector3D(0, 0, IsExploded && Project.BaseRing is not null ? 12 : 0);
        yield return new(new(bin.X + away.X, bin.Y + away.Y, away.Z, bin.Width, bin.Depth, bin.Height), "", bin.Width, bin.Depth, bin.Height);
    }

    /// <summary>Drags an edge of the selected bin by its size, or changes the drawer or the height of the bin when the size is let go.</summary>
    SizeDrag? BeginSize(SizeMark mark, SizeSide side, bool isLow)
    {
        // Moving the focus applies what was typed before.
        Focus();
        if (!mark.IsSelected) return new(size => Session.Execute(side == SizeSide.Width ? new Features.Drawer.ResizeDrawer(Width: size) : new Features.Drawer.ResizeDrawer(Depth: size)));
        if (side == SizeSide.Height) return new(size => Session.Execute(new SetBinBounds(Height: size)));
        bool isAcross = side == SizeSide.Width;
        Session.BeginResize(Project.SelectedBin, isAcross ? isLow ? BinEdge.Left : BinEdge.Right : isLow ? BinEdge.Front : BinEdge.Back);
        const double reach = 3;
        return new(_ => Session.CompleteGesture(), by => Session.ContinueResize(isAcross ? by : 0, isAcross ? 0 : by, Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 0 : reach), Session.CancelGesture);
    }

    void DrawSnapLines(Projection projection, IEnumerable<SnapGuide> guides, double height)
    {
        foreach (var g in guides)
            if (projection.ToScreen(g.X1, g.Y1, height) is { } from && projection.ToScreen(g.X2, g.Y2, height) is { } to) OrbitCanvas.SnapLine(from, to);
    }

    void DrawHandles(Projection projection)
    {
        int index = Project.SelectedBin;
        if (index < 0 || index >= Project.Bins.Count) return;
        var bin = Project.Bins[index];
        double rim = bin.Height + Lift;
        Point? ToScreen(double x, double y) => projection.ToScreen(x, y, rim);
        BinHandles.DrawEdges(OrbitCanvas, index, bin, ToScreen);
        BinHandles.DrawGrips(OrbitCanvas, index, bin, ToScreen);
        if (projection.ToScreen(bin.X + bin.Width * .18, bin.Y + bin.Depth * .82, rim) is { } at) BinHandles.DrawMove(OrbitCanvas, index, at);
    }

    void DrawMove(Projection projection, Features.MoveBins.BinMoveGesture move)
    {
        void Ghost(Bin bin, Brush fill, Brush edge)
        {
            var points = GhostOutline(bin).Select(q => projection.ToScreen(q.X, q.Y, bin.Height + Lift)).OfType<Point>().ToList();
            if (points.Count >= 3) OrbitCanvas.Shape(points, fill, edge, 2.5);
        }
        foreach (var (bin, spot) in move.Displaced) Ghost(bin.CloneAt(spot.X, spot.Y), Brush(135, 198, 225, 55), Brush(135, 198, 225, 220));
        var at = move.Landing ?? (move.X, move.Y);
        // The bin is shown where it will land, with a faint outline at the pointer.
        if (move.CanDrop) Ghost(move.Bin.CloneAt(move.X, move.Y), Brushes.Transparent, Brush(255, 255, 255, 90));
        Ghost(move.Bin.CloneAt(at.X, at.Y), move.CanDrop ? Brush(75, 218, 137, 76) : Brush(233, 87, 91, 86), move.CanDrop ? Brush(115, 255, 175) : Brush(255, 151, 151));
        DrawSnapLines(projection, move.Guides, move.Bin.Height + Lift);
        if (projection.ToScreen(at.X + move.Bin.Width / 2, at.Y + move.Bin.Depth / 2, move.Bin.Height + Lift) is { } center) OrbitCanvas.DropStatus(move, center);
    }

    void DrawClearances(Projection projection)
    {
        if (ClearanceMeasurements.Of(Project) is not { } m) return;
        const double z = .12;
        void Measure(double x0, double y0, double x1, double y1, string text)
        {
            if (projection.ToScreen(x0, y0, z) is not { } from || projection.ToScreen(x1, y1, z) is not { } to) return;
            var direction = to - from;
            if (direction.Length < .5) return;
            direction.Normalize();
            var middle = from + (to - from) / 2;
            // Marks and label go on the side away from the drawer.
            var outward = new Vector(-direction.Y, direction.X);
            if (projection.ToScreen(Project.DrawerWidth / 2, Project.DrawerDepth / 2, 0) is { } center && (center - middle) * outward > 0) outward = -outward;
            void Line(Point a, Point b, double thickness) => DimensionOverlay.Line(a, b, MeasureBrush, thickness, rounded: true);
            Line(from, to, 1.5);
            foreach (var (tip, inward) in new[] { (from, direction), (to, -direction) })
            {
                Line(tip, tip + inward * 7 + outward * 3, 1.3);
                Line(tip, tip + inward * 7 - outward * 3, 1.3);
                Line(tip, tip + outward * 7, 1);
            }
            DimensionOverlay.Measurement(text, middle + outward * 14, MeasureBrush);
        }
        double leftY = m.Left.Y + m.Left.Depth / 2, rightY = m.Right.Y + m.Right.Depth / 2, frontX = m.Front.X + m.Front.Width / 2, backX = m.Back.X + m.Back.Width / 2;
        Measure(m.LeftWall, leftY, m.Left.X, leftY, $"Left {Length(m.LeftGap)}");
        Measure(m.RightWall, rightY, m.Right.X + m.Right.Width, rightY, $"Right {Length(m.RightGap)}");
        Measure(frontX, m.FrontWall, frontX, m.Front.Y, $"Front {Length(m.FrontGap)}");
        Measure(backX, m.BackWall, backX, m.Back.Y + m.Back.Depth, $"Back {Length(m.BackGap)}");
    }

    /// <summary>Shows the directions, with Y up as in most modeling tools.</summary>
    void DrawAxes(Projection projection)
    {
        var origin = new Point(46, 48);
        void Axis(Vector3D direction, string label, Brush brush)
        {
            var end = origin + new Vector(Vector3D.DotProduct(direction, projection.Right), -Vector3D.DotProduct(direction, projection.Up)) * 34;
            AxisOverlay.Line(origin, end, brush, 3, rounded: true);
            AxisOverlay.Place(new TextBlock { Text = label, Foreground = brush, FontSize = 13, FontWeight = FontWeights.Bold }, end.X - 4, end.Y - 12);
        }
        Axis(new(1, 0, 0), "X", Themed("AxisX"));
        Axis(new(0, 0, 1), "Y", Themed("AxisY"));
        Axis(new(0, 1, 0), "Z", Themed("AxisZ"));
    }
}
