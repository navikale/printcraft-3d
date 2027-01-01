using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Features;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Shapes;

namespace PrintCraft3D.ShapeTracer.Views;

enum StageMode { Photo, Trace, Layout, Solid }
enum TraceTool { Select, Add, Erase, Edit, Straighten, Measure }

/// <summary>
/// Shows the photo with the corners of the paper, the sheet from above with the traced shapes, or the pockets in their places. Things are
/// changed by dragging; a change is carried out when the mouse button is released.
/// </summary>
sealed class TraceCanvas : FrameworkElement
{
    /// <summary>Radius of what can be dragged, and how close the mouse has to come.</summary>
    const double Knob = 6.5, Near = 13;

    enum Drag { None, Pan, Place, Caption, Corner, Paint, Pull, EdgeMove, CornerMove, Item, Merge, Cut, Turn, Resize, Bin, Grab, GrabEnd, Straighten, Measure }

    readonly TraceSession session;
    readonly IUnitPreferences units;
    /// <summary>Looks at the finished block, over which the cutouts are dragged in 3D.</summary>
    readonly OrbitCamera camera;
    /// <summary>Middle and size of what is shown in each mode. The size is in pixels for each unit.</summary>
    readonly Dictionary<StageMode, (Point Middle, double Scale)> views = new();
    TraceScene? scene;
    StageMode mode;
    TraceTool tool;
    double brush = 6;

    Drag drag;
    Point last, start, mouse;
    bool hasMoved;
    int corner;
    /// <summary>The cut that is dragged, and where it is now.</summary>
    CutLine? cut;
    int mergeWith = -1;
    /// <summary>The pieces are shown apart, so nothing on the block can be changed.</summary>
    public bool IsApart { get => isApart; set { isApart = value; Cancel(); } }
    bool isApart;
    public event Action<int>? CutPicked;
    /// <summary>What a drag would make of the project. It stays until the new scene is there, so nothing jumps back.</summary>
    double[]? corners;
    TracedItem? draft;
    List<Point>? stroke;
    /// <summary>The place in the stroke from which it goes straight to the mouse, while Shift is held.</summary>
    int? straightFrom;
    (double X, double Y) pulled;
    /// <summary>The selected tool as it is changed by hand: as it will be cut, and as it is shown.</summary>
    Outline? edited;
    IReadOnlyList<Outline>? changedShape;
    /// <summary>What can be changed under the mouse with <see cref="TraceTool.Edit"/>.</summary>
    EditSpot? spot;
    /// <summary>The uneven place that a click makes even.</summary>
    (int Index, EvenOption Option)? nearEven;
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TracedPart, IReadOnlyList<EvenOption>> knownEven = new();
    /// <summary>Keeps the dragged cutout at a distance to others of any form.</summary>
    Spacing? spacing;
    /// <summary>The openings that are dragged, where they were before.</summary>
    IReadOnlyList<Outline> own = Array.Empty<Outline>();
    /// <summary>Where nothing else should be: the others with the usual wall around them.</summary>
    IReadOnlyList<Outline> zone = Array.Empty<Outline>();
    /// <summary>The thinnest wall beside what is dragged.</summary>
    Wall? wall;
    /// <summary>Where the middle of a new cutout goes with a click.</summary>
    Point? hover;
    TraceScene? prepared;
    /// <summary>The side that a click makes straight, or lets go again.</summary>
    (int Index, StraightSides Side)? nearSide;
    /// <summary>The drawn line under the mouse, which a click deletes.</summary>
    (int Index, int Line)? nearLine;
    /// <summary>The line that a click would let a part of an edge follow.</summary>
    (int Index, StraightOption Option)? nearOption;
    /// <summary>Finding them takes a moment, and outlines never change.</summary>
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TracedPart, IReadOnlyList<StraightOption>> knownOptions = new();
    /// <summary>The line that is being drawn, and how far it cuts into the tool.</summary>
    ((double X, double Y) From, (double X, double Y) To, double Cut)? drawnLine;
    /// <summary>A distance that was measured on the sheet.</summary>
    (Point From, Point To)? measure;
    bool showsPhoto;
    /// <summary>The tool that lies in its own picture if the photo is shown behind the layout.</summary>
    int anchor;
    /// <summary>The bin as it is dragged.</summary>
    Rect2? bin;
    /// <summary>The side or corner that is dragged, as in <see cref="PocketForms.Dragged"/>.</summary>
    (int Across, int Along) handle;
    /// <summary>What the dragged cutout can line up with: straight in its own direction, and then in that of the bin.</summary>
    List<(Snapping Others, IReadOnlyList<SnapLine> Own)> snaps = new();
    /// <summary>What is added next, where the user draws it.</summary>
    Placement? placing;
    /// <summary>Where it was drawn.</summary>
    Rect2? placed;
    /// <summary>A new cutout is where the user has put it, so the view stays as it is.</summary>
    bool keepsView;
    /// <summary>The block with its caption as it is dragged.</summary>
    TraceBlock? captioned;
    /// <summary>The camera circles with the left button, and moves with others.</summary>
    bool isOrbit;
    Point lastWorld;
    /// <summary>Lines square to the one that is being drawn, at both of its ends.</summary>
    readonly List<(Point From, Point To, bool IsMet)> squares = new();
    /// <summary>Lines that the cutout has met.</summary>
    readonly List<(Point From, Point To)> guides = new();

    public TraceCanvas(TraceSession session, IUnitPreferences units, OrbitCamera camera)
    {
        (this.session, this.units, this.camera) = (session, units, camera);
        camera.Changed += () => { if (mode == StageMode.Solid) InvalidateVisual(); };
        (Focusable, FocusVisualStyle, ClipToBounds) = (true, null, true);
        SizeChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Which finger grab of the selected tool is changed.</summary>
    public int Grab { get; private set; }
    public event Action? GrabChanged;
    public event Action? BrushChanged;

    public StageMode Mode
    {
        get => mode;
        set
        {
            // Selecting something shows the same mode again, which must not end a drag.
            if (value == mode) return;
            Cancel();
            mode = value;
            // Places on the paper are others than those in the block.
            (measure, nearSide, nearLine, nearOption, nearEven, spot) = (null, null, null, null, null, null);
            MeasureChanged?.Invoke();
            InvalidateVisual();
        }
    }
    /// <summary>The cutouts are seen in their places, flat or in 3D.</summary>
    bool IsPlan => mode is StageMode.Layout or StageMode.Solid;

    public bool IsPlacing => placing is not null;
    public event Action? PlacingChanged;

    /// <summary>Lets the user draw where something goes.</summary>
    public void Place(Placement next)
    {
        Cancel();
        placing = next;
        Focus();
        InvalidateVisual();
        PlacingChanged?.Invoke();
    }
    public TraceTool Tool { get => tool; set { Cancel(); (tool, nearSide, nearLine, nearOption, nearEven, spot) = (value, null, null, null, null, null); InvalidateVisual(); } }
    /// <summary>Width of the brush in millimeters.</summary>
    public double Brush { get => brush; set { brush = Math.Clamp(value, 1, 40); BrushChanged?.Invoke(); InvalidateVisual(); } }

    /// <summary>Shows the photo behind the layout, as large as it is taken to be.</summary>
    public bool ShowsPhoto
    {
        get => showsPhoto;
        set
        {
            Cancel();
            showsPhoto = value;
            views.Remove(StageMode.Layout);
            InvalidateVisual();
        }
    }

    public (Point From, Point To)? Measured => measure;
    public event Action? MeasureChanged;

    public void Show(TraceScene built)
    {
        sheetPlaces.Clear();
        (spot, nearEven) = (null, null);
        if (mode == StageMode.Trace && measure is { } old && scene is not null)
        {
            // It stays where it is in the photo.
            var (from, to) = (scene.Model.Project.Trace.Paper, built.Model.Project.Trace.Paper);
            Point Kept(Point q) => new(q.X * to.Width / from.Width, q.Y * to.Height / from.Height);
            measure = scene.Model.Project.Photo != built.Model.Project.Photo ? null : (Kept(old.From), Kept(old.To));
            MeasureChanged?.Invoke();
        }
        // Another photo or sheet begins with all of it in view.
        if (scene is null || scene.Model.Project.Photo != built.Model.Project.Photo) views.Clear();
        else if (scene.Model.Project.Trace.Paper != built.Model.Project.Trace.Paper) views.Remove(StageMode.Trace);
        if (!keepsView && scene?.Model.Project.Items.Count != built.Model.Project.Items.Count) views.Remove(StageMode.Layout);
        keepsView = false;
        scene = built;
        if (drag is Drag.None or Drag.Pan) cut = null;
        if (drag is Drag.None or Drag.Pan) (corners, draft, stroke, edited, changedShape, bin, placed, captioned) = (null, null, null, null, null, null, null, null);
        InvalidateVisual();
    }

    public void SelectGrab(int index)
    {
        if (index == Grab) return;
        Grab = Math.Max(0, index);
        GrabChanged?.Invoke();
        InvalidateVisual();
    }

    public void Fit()
    {
        views.Remove(mode);
        InvalidateVisual();
    }

    /// <summary>Shows all of the layout when it is seen next.</summary>
    public void FitLayout() => views.Remove(StageMode.Layout);

    public void Zoom(double factor, Point? around = null)
    {
        var at = around ?? new Point(ActualWidth / 2, ActualHeight / 2);
        var (fixedPoint, view) = (World(at), View());
        views[mode] = (view.Middle, Math.Clamp(view.Scale * factor, .02, 200));
        var moved = World(at) - fixedPoint;
        views[mode] = (views[mode].Middle - moved, views[mode].Scale);
        InvalidateVisual();
    }

    public void Cancel()
    {
        bool wasPlacing = placing is not null;
        cut = null;
        (drag, corners, draft, stroke, edited, changedShape, bin, drawnLine, placing, placed, captioned) = (Drag.None, null, null, null, null, null, null, null, null, null, null);
        (hover, wall, prepared) = (null, null, null);
        guides.Clear();
        squares.Clear();
        ReleaseMouseCapture();
        InvalidateVisual();
        if (wasPlacing) PlacingChanged?.Invoke();
    }

    // ---- Places

    /// <summary>All of what the mode shows.</summary>
    Rect World()
    {
        if (scene is null) return new(0, 0, 100, 100);
        var paper = scene.Model.Project.Trace.Paper;
        var area = scene.Model.Area;
        return mode switch
        {
            StageMode.Photo when scene.Photo is { } photo => new(0, 0, photo.PixelWidth, photo.PixelHeight),
            StageMode.Layout when PhotoPlace() is { } place => Rect.Union(place.IsIdentity ? Rect.Empty : new MatrixTransform(place).TransformBounds(new(0, 0, paper.Width, paper.Height)), area.Width > 0 ? new(area.X, area.Y, area.Width, area.Height) : Rect.Empty),
            StageMode.Layout when area.Width > 0 => new(area.X, area.Y, area.Width, area.Height),
            StageMode.Layout => new(-100, -70, 200, 140),
            _ => new(0, 0, paper.Width, paper.Height)
        };
    }

    (Point Middle, double Scale) View()
    {
        if (views.TryGetValue(mode, out var known)) return known;
        var world = World();
        // Leaves room for the tools above, and for the hint and the measures below.
        double beside = 40, above = mode == StageMode.Layout ? 92 : 62;
        double scale = Math.Min(Math.Max(20, ActualWidth - 2 * beside) / world.Width, Math.Max(20, ActualHeight - 2 * above - (mode == StageMode.Layout ? 30 : 0)) / world.Height);
        return (new(world.X + world.Width / 2, world.Y + world.Height / 2), scale);
    }

    /// <summary>Photos count from the top, everything else from below.</summary>
    double Up => mode == StageMode.Photo ? 1 : -1;

    /// <summary>The upper side of the block in 3D, which stands with its middle at the origin.</summary>
    (double X, double Y, double Z) Top => scene is { } s ? (s.Model.Area.X + s.Model.Area.Width / 2, s.Model.Area.Y + s.Model.Area.Height / 2, s.Model.Height) : default;

    Point Screen(Point q)
    {
        if (mode == StageMode.Solid) return camera.Project(new(q.X - Top.X, q.Y - Top.Y, Top.Z)) ?? new(-1e4, -1e4);
        var (middle, scale) = View();
        return new(ActualWidth / 2 + (q.X - middle.X) * scale, ActualHeight / 2 + (q.Y - middle.Y) * scale * Up);
    }

    Point World(Point q)
    {
        if (mode == StageMode.Solid)
        {
            // Towards the horizon, places get too far away to be of use.
            if (camera.OnPlane(q, Top.Z) is { } on && Math.Abs(on.X) < 1500 && Math.Abs(on.Y) < 1500) lastWorld = new(on.X + Top.X, on.Y + Top.Y);
            return lastWorld;
        }
        var (middle, scale) = View();
        return new(middle.X + (q.X - ActualWidth / 2) / scale, middle.Y + (q.Y - ActualHeight / 2) / scale * Up);
    }

    Matrix ToScreen()
    {
        var (origin, scale) = (Screen(new()), View().Scale);
        return new(scale, 0, 0, scale * Up, origin.X, origin.Y);
    }

    double Scale => mode == StageMode.Solid ? Math.Max(.05, camera.PixelsPerMillimeter(new(0, 0, Top.Z))) : View().Scale;

    /// <summary>Outlines as they are seen, also in 3D.</summary>
    System.Windows.Media.Geometry Seen(IEnumerable<Outline> outlines, Matrix place = default) => TraceScene.Area(outlines.Select(o => o.ConvertAll(q => { var p = Screen(place.Transform(new Point(q.X, q.Y))); return (p.X, p.Y); })));

    /// <summary>Where the sheet lies in the layout, counted from its upper left corner, if one of its tools lies in its pocket. Null if the photo is not shown.</summary>
    Matrix? PhotoPlace()
    {
        if (!showsPhoto || mode != StageMode.Layout || scene?.Sheet is null) return null;
        bool IsTraced(int i) => i >= 0 && i < scene.Parts.Count && scene.Parts[i].Part.Item is { IsDrawn: false, IsUsed: true };
        if (IsTraced(Selected)) anchor = Selected;
        else if (!IsTraced(anchor)) anchor = Enumerable.Range(0, scene.Parts.Count).FirstOrDefault(IsTraced, -1);
        if (anchor < 0) return null;
        var (middle, item) = (scene.Parts[anchor].Part.Shape.Middle, anchor == Selected && draft is not null ? draft : scene.Parts[anchor].Part.Item);
        var place = new Matrix(1, 0, 0, -1, -middle.X, scene.Model.Project.Trace.Paper.Height - middle.Y);
        if (item.IsMirrored) place.Scale(-1, 1);
        place.Rotate(item.Turn);
        place.Translate(item.X, item.Y);
        return place;
    }

    // ---- From the edges of tools to where they are shown

    /// <summary>From places in the block to those that the mode shows: the same, or on the photo beside a tool that lies there.</summary>
    readonly Dictionary<int, Matrix> sheetPlaces = new();

    /// <summary>From where the thing lies on the paper to its place in the block.</summary>
    static Matrix InBlock(TracedPart part)
    {
        var place = new Matrix(1, 0, 0, 1, -part.Shape.Middle.X, -part.Shape.Middle.Y);
        if (part.Item.IsMirrored) place.Scale(-1, 1);
        place.Rotate(part.Item.Turn);
        place.Translate(part.Item.X, part.Item.Y);
        return place;
    }

    Matrix InPhoto(TracedItem item)
    {
        var place = new Matrix();
        if (scene!.Camera is { } pose && !item.IsDrawn) place.ScaleAt(Larger(item), Larger(item), pose.Foot.X, pose.Foot.Y);
        return place;
    }

    static double Apart(Rect a, Rect b) => new Vector(Math.Max(0, Math.Max(b.X - a.Right, a.X - b.Right)), Math.Max(0, Math.Max(b.Y - a.Bottom, a.Y - b.Bottom))).Length;

    /// <summary>From the block to the paper, for one of the cutouts. Pockets that were drawn are shown beside the tool from the photo that is next to them in the block.</summary>
    Matrix SheetPlace(int index)
    {
        if (sheetPlaces.TryGetValue(index, out var known)) return known;
        var parts = scene!.Parts;
        bool IsAnchor(int i) => i >= 0 && i < parts.Count && parts[i] is { Part.Item: { IsDrawn: false, IsUsed: true }, Opening: not null };
        int nearest = IsAnchor(index) ? index : Enumerable.Range(0, parts.Count).Where(IsAnchor).DefaultIfEmpty(-1).MinBy(i => i < 0 || index < 0 || index >= parts.Count || parts[index].Opening is not { } own ? 0 : Apart(parts[i].Opening!.Bounds, own.Bounds));
        Matrix place;
        if (nearest < 0) place = new(1, 0, 0, 1, Project.Trace.Paper.Width / 2 - scene.Model.Area.X - scene.Model.Area.Width / 2, Project.Trace.Paper.Height / 2 - scene.Model.Area.Y - scene.Model.Area.Height / 2);
        else
        {
            place = InBlock(parts[nearest].Part);
            place.Invert();
            place.Append(InPhoto(parts[nearest].Part.Item));
        }
        return sheetPlaces[index] = place;
    }

    /// <summary>The same for what is dragged or added now.</summary>
    Matrix Frame
    {
        get
        {
            if (mode != StageMode.Trace) return Matrix.Identity;
            if (placing is null) return SheetPlace(Selected);
            // What is drawn beside a tool on the photo goes beside that tool in the block.
            var at = World(drag == Drag.Place ? start : mouse);
            return SheetPlace(Enumerable.Range(0, scene!.Parts.Count).Where(i => scene.Parts[i] is { Part.Item: { IsDrawn: false, IsUsed: true }, Opening: not null }).DefaultIfEmpty(-1).MinBy(i => i < 0 ? 0 : Apart(scene.Parts[i].Seen.Bounds, new(at, at))));
        }
    }
    Point PlanScreen(Point inBlock) => Screen(Frame.Transform(inBlock));
    Point ToPlan(Point world)
    {
        var back = Frame;
        back.Invert();
        return back.Transform(world);
    }

    /// <summary>From the edge of a tool as it is cut to where the mode shows it.</summary>
    Matrix ShapePlace(TracedPart part)
    {
        if (!IsPlan && !part.Item.IsDrawn) return InPhoto(part.Item);
        var place = InBlock(part);
        if (!IsPlan) place.Append(SheetPlace(part.Index));
        return place;
    }
    (double X, double Y) InShape(Point world, TracedPart part)
    {
        var back = ShapePlace(part);
        back.Invert();
        var q = back.Transform(world);
        return (q.X, q.Y);
    }
    Point OnScreen((double X, double Y) q, TracedPart part) => Screen(ShapePlace(part).Transform(new Point(q.X, q.Y)));
    List<Outline> Shown(IEnumerable<Outline> outlines, TracedPart part)
    {
        var place = ShapePlace(part);
        return outlines.Select(o => o.ConvertAll(q => { var p = place.Transform(new Point(q.X, q.Y)); return (p.X, p.Y); })).ToList();
    }
    /// <summary>All tools whose edges can be changed.</summary>
    IEnumerable<TracedPart> Editable => scene!.Parts.Select(p => p.Part).Where(p => p.Item.IsUsed);

    /// <summary>Finger grabs count in the photo, but those of a drawn pocket around its middle.</summary>
    Matrix GrabPlace(TracedItem item) => item.IsDrawn && Selected < scene!.Parts.Count ? ShapePlace(scene.Parts[Selected].Part) : Matrix.Identity;
    Point OnGrabs(Point world, TracedItem item)
    {
        var back = GrabPlace(item);
        back.Invert();
        return back.Transform(world);
    }

    /// <summary>The selected cutout can be moved and turned here.</summary>
    bool CanMove => IsPlan || mode == StageMode.Trace && Item is { IsDrawn: true };

    // ---- What is there

    TraceProject Project => scene!.Model.Project;
    int Selected => session.Document.Selected;
    /// <summary>The selected tool as it is shown, with the change that is being made.</summary>
    TracedItem? Item => draft ?? (Selected < (scene?.Parts.Count ?? 0) ? scene!.Parts[Selected].Part.Item : null);
    double Larger(TracedItem item) => ShapeFitter.Enlarged(item, scene!.Camera);

    IReadOnlyList<double> Corners => corners ?? Project.Trace.Corners;
    Point CornerAt(int i) => Screen(new(Corners[2 * i] * scene!.Photo!.PixelWidth, Corners[2 * i + 1] * scene.Photo.PixelHeight));

    /// <summary>The ends of the middle line of a finger grab on the sheet. Both are the same for round ones.</summary>
    (Point From, Point To) Line(FingerGrab grab, TracedItem item)
    {
        double a = grab.Angle * Math.PI / 180, half = grab.Kind == GrabKind.Bar ? Math.Max(0, grab.Length - grab.Width) / 2 * Larger(item) : 0;
        var along = new Vector(Math.Cos(a), Math.Sin(a)) * half;
        var place = GrabPlace(item);
        return (place.Transform(new Point(grab.X, grab.Y) - along), place.Transform(new Point(grab.X, grab.Y) + along));
    }

    static double Distance(Point q, Point a, Point b)
    {
        var (line, from) = (b - a, q - a);
        double t = line.LengthSquared < 1e-9 ? 0 : Math.Clamp(Vector.Multiply(from, line) / line.LengthSquared, 0, 1);
        return (q - (a + line * t)).Length;
    }

    /// <summary>The knob that turns the selected tool, above it.</summary>
    Point? TurnKnob()
    {
        if (!CanMove || tool != TraceTool.Select || Item is not { IsUsed: true } item || scene!.Parts[Selected].Opening is not { } opening) return null;
        double reach = (opening.IsEmpty() ? 10 : Math.Max(opening.Bounds.Width, opening.Bounds.Height) / 2) + 24 / Scale, a = (item.Turn + 90) * Math.PI / 180;
        return PlanScreen(new(item.X + reach * Math.Cos(a), item.Y + reach * Math.Sin(a)));
    }

    static readonly (int Across, int Along)[] Sides = { (-1, -1), (1, -1), (1, 1), (-1, 1), (0, -1), (1, 0), (0, 1), (-1, 0) };

    /// <summary>The squares that resize the selected pocket. Traced tools have none, since their size is real.</summary>
    IEnumerable<((int Across, int Along) Side, Point At)> Handles()
    {
        if (tool != TraceTool.Select || Item is not { IsUsed: true, IsDrawn: true } item || scene!.Parts[Selected].Opening is null) yield break;
        var size = PocketForms.SizeOf(item);
        foreach (var side in Sides)
        {
            // The middle ones would lie on the corners of a small pocket.
            if (side.Across == 0 && size.Width * Scale < 42 || side.Along == 0 && size.Height * Scale < 42) continue;
            var q = Snapping.Turned((side.Across * size.Width / 2, side.Along * size.Height / 2), item.Turn);
            yield return (side, PlanScreen(new(item.X + q.X, item.Y + q.Y)));
        }
    }

    Rect2 BinArea => bin ?? scene!.Model.Area;
    IEnumerable<((int Across, int Along) Side, Point At)> BinHandles()
    {
        var area = BinArea;
        if (area.Width <= 0 || !IsPlan || tool != TraceTool.Select) return Array.Empty<((int, int), Point)>();
        return Sides.Select(s => (s, Screen(new(area.X + area.Width * (s.Across + 1) / 2, area.Y + area.Height * (s.Along + 1) / 2))));
    }

    static T? Nearest<T>(IEnumerable<(T Side, Point At)> handles, Point to, double reach) where T : struct
    {
        var near = handles.Where(h => (h.At - to).Length < reach).OrderBy(h => (h.At - to).Length).ToList();
        return near.Count == 0 ? null : near[0].Side;
    }

    /// <summary>Looks up what a cutout can line up with, before it is dragged.</summary>
    /// <param name="isResized">Only the selected pocket changes, along its own sides.</param>
    void FindSnaps(TracedItem item, bool isResized)
    {
        var project = Project;
        var unit = isResized ? new[] { Selected } : Together.Moving(project, Selected);
        var others = scene!.Parts.Where((p, i) => !unit.Contains(i)).SelectMany(p => p.Edges).ToList();
        own = unit.SelectMany(i => scene.Parts[i].Edges).ToList();
        // Filled areas go over cutouts, so there is no wall to keep.
        KeepFrom(item.IsFilled ? Array.Empty<Outline>() : Cutouts(i => !unit.Contains(i)));
        var usable = Room;
        var angles = isResized ? new List<double> { item.Turn } : new[] { Snapping.Direction(own), 0 }.Distinct().ToList();
        snaps = angles.ConvertAll(a =>
        {
            var lines = Snapping.LinesOf(own, a);
            // A side that is resized is where the opening ends there.
            if (isResized)
            {
                var (size, middle) = (PocketForms.SizeOf(item), Snapping.Turned((item.X, item.Y), -a));
                double w = size.Width / 2 + item.Room, l = size.Height / 2 + item.Room;
                lines = new[] { -1, 1 }.SelectMany(s => new[] { new SnapLine(true, middle.X + s * w, s, middle.Y - l, middle.Y + l), new SnapLine(false, middle.Y + s * l, s, middle.X - w, middle.X + w) }).ToList();
            }
            return (new Snapping(others, usable, a, project.Block.Wall), lines);
        });
    }

    /// <summary>Where cutouts keep the usual margin to the edge of a box whose size was set.</summary>
    Outline? Room => !Bin.IsSet(Project.Block) ? null : Bin.Room(Project.Block, scene!.Model.Area) ?? Bin.Usable(Project.Block);

    List<Outline> Cutouts(Func<int, bool> which) => scene!.Parts.Where((p, i) => !p.Part.Item.IsFilled && which(i)).SelectMany(p => p.Edges).ToList();

    void KeepFrom(IReadOnlyList<Outline> others)
    {
        double gap = Project.Block.Wall;
        (spacing, zone) = (new(others.Select(o => Outlines.Simplify(o, .03)), gap), others.Count == 0 ? Array.Empty<Outline>() : DistanceField.Grown(others, gap).Concat(others).ToList());
    }

    /// <summary>What a new cutout can line up with.</summary>
    void PreparePlacing()
    {
        if (prepared == scene) return;
        prepared = scene;
        var others = scene!.Parts.SelectMany(p => p.Edges).ToList();
        snaps = new() { (new Snapping(others, Room, 0, Project.Block.Wall), Array.Empty<SnapLine>()) };
        KeepFrom(placing!.IsFilled ? Array.Empty<Outline>() : Cutouts(_ => true));
    }

    /// <summary>How near something has to come to be drawn to its place, in millimeters.</summary>
    double SnapReach => Math.Min(12 / Scale, 8);
    static bool IsFree => Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

    /// <summary>The thinnest wall that a cutout would have, if others are near.</summary>
    void Measure(IReadOnlyList<Outline> cutout) => wall = spacing?.Thinnest(cutout, Math.Max(12, 3 * Project.Block.Wall));

    /// <summary>How far to go on so that a cutout lines up with others, or keeps the usual wall to them. Null if nothing is near.</summary>
    Vector? Lined(IReadOnlyList<Outline> cutout, Vector moved)
    {
        guides.Clear();
        if (IsFree) return null;
        foreach (var (others, lines) in snaps)
        {
            guides.Clear();
            var way = Snapping.Turned((moved.X, moved.Y), -others.Angle);
            double x = Snapped(others, lines, true, way.X);
            bool isUprightMet = guides.Count > 0;
            double y = Snapped(others, lines, false, way.Y);
            if (guides.Count == 0) continue;
            bool isLevelMet = guides.Count > (isUprightMet ? 1 : 0);
            var to = Snapping.Turned((way.X + x, way.Y + y), others.Angle);
            // The way that is still free can go on to the usual wall.
            if (others.Angle == 0 && !(isUprightMet && isLevelMet) && spacing?.Settled(At(to.X, to.Y), SnapReach, !isUprightMet, !isLevelMet) is { } more) to = (to.X + more.X, to.Y + more.Y);
            // A wall that is thick enough counts more than being in line.
            if (spacing?.Thinnest(At(to.X, to.Y), Project.Block.Wall - .02) is not null && spacing.Settled(At(to.X, to.Y), SnapReach) is { } off)
            {
                to = (to.X + off.X, to.Y + off.Y);
                var along = Snapping.Turned(off, -others.Angle);
                if (isLevelMet && Math.Abs(along.Y) > .01) guides.RemoveAt(guides.Count - 1);
                if (isUprightMet && Math.Abs(along.X) > .01) guides.RemoveAt(0);
            }
            return new(to.X, to.Y);
        }
        return spacing?.Settled(At(moved.X, moved.Y), SnapReach) is { } by ? moved + new Vector(by.X, by.Y) : null;

        List<Outline> At(double x, double y) => cutout.Select(o => Outlines.Translate(o, x, y)).ToList();
    }

    /// <summary>How far to go on in a turned view to line up with something, and shows the line.</summary>
    double Snapped(Snapping others, IEnumerable<SnapLine> own, bool isUpright, double moved)
    {
        if (IsFree || others.Nearest(isUpright, own, moved, SnapReach) is not { } met) return 0;
        var line = met.Line;
        double from = Math.Min(line.From, own.Min(l => l.IsUpright == isUpright ? l.From : line.From)) - 6 / Scale, to = Math.Max(line.To, own.Max(l => l.IsUpright == isUpright ? l.To : line.To)) + 6 / Scale;
        Point At(double along) { var q = Snapping.Turned(isUpright ? (met.At, along) : (along, met.At), others.Angle); return Frame.Transform(new Point(q.X, q.Y)); }
        guides.Add((At(from), At(to)));
        return met.By;
    }

    static double Half(double value) => Math.Round(value * 2) / 2;

    TracedItem Moved(TracedItem item, Vector moved) => Lined(own, moved) is { } to ? item with { X = Math.Round(item.X + to.X, 3), Y = Math.Round(item.Y + to.Y, 3) } : item with { X = Half(item.X + moved.X), Y = Half(item.Y + moved.Y) };

    TracedItem Resized(TracedItem own, Vector moved)
    {
        guides.Clear();
        var (others, lines) = snaps[0];
        var (size, way) = (PocketForms.SizeOf(own), Snapping.Turned((moved.X, moved.Y), -others.Angle));
        double Side(double length, int side, double by, bool isUpright)
        {
            if (side == 0) return length;
            var line = lines.Where(l => l.IsUpright == isUpright && l.Side == side).ToList();
            int before = guides.Count;
            double snapped = by + Snapped(others, line, isUpright, by), result = guides.Count > before ? length + side * snapped : Half(length + side * by);
            return Math.Max(PocketForms.LeastSize, Math.Round(result, 2));
        }
        double width = Side(size.Width, handle.Across, way.X, true), length = Side(size.Height, handle.Along, way.Y, false);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            guides.Clear();
            double larger = handle.Across == 0 ? length / size.Height : handle.Along == 0 ? width / size.Width : Math.Max(width / size.Width, length / size.Height);
            (width, length) = (Half(size.Width * larger), Half(size.Height * larger));
        }
        return PocketForms.Dragged(own, handle.Across, handle.Along, width, length);
    }

    Rect2 ResizedBin(Vector moved)
    {
        guides.Clear();
        var (area, block) = (scene!.Model.Area, Project.Block);
        var ends = Cutouts(_ => true).SelectMany(o => o).ToList();
        double wall = Bin.Wall(block) + .1;
        double Edge(double at, double by, double other, int side, bool isUpright)
        {
            if (side == 0) return at;
            // Whole millimeters, or just as far as the cutouts need.
            double to = other + side * Math.Max(15, Math.Round(side * (at + by - other)));
            // Over the photo, it goes to what is seen there.
            if (ends.Count == 0 || PhotoPlace() is not null || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return to;
            double needed = (side > 0 ? ends.Max(q => isUpright ? q.X : q.Y) : ends.Min(q => isUpright ? q.X : q.Y)) + side * (wall + Bin.Strip(block, isUpright ? side > 0 ? CaptionSide.Right : CaptionSide.Left : side > 0 ? CaptionSide.Back : CaptionSide.Front));
            return Math.Abs(at + by - needed) < 8 / Scale && side * (needed - other) > 15 ? Math.Round(needed, 2) : to;
        }
        double left = Edge(area.X, moved.X, area.Right, Math.Min(0, handle.Across), true), right = Edge(area.Right, moved.X, area.X, Math.Max(0, handle.Across), true);
        double front = Edge(area.Y, moved.Y, area.Bottom, Math.Min(0, handle.Along), false), back = Edge(area.Bottom, moved.Y, area.Y, Math.Max(0, handle.Along), false);
        return new(left, front, right - left, back - front);
    }

    int PartAt(Point world)
    {
        // The smallest one, so a thing within another can be reached.
        var found = scene!.Parts.Select((p, i) => (Shape: IsPlan || p.Part.Item.IsDrawn ? p.Opening : p.Seen, Index: i)).Where(p =>
        {
            if (p.Shape is null) return false;
            var at = world;
            if (!IsPlan && scene.Parts[p.Index].Part.Item.IsDrawn)
            {
                var back = SheetPlace(p.Index);
                back.Invert();
                at = back.Transform(world);
            }
            return p.Shape.FillContains(at);
        }).ToList();
        return found.Count == 0 ? -1 : found.MinBy(p => p.Shape!.Bounds.Width * p.Shape.Bounds.Height).Index;
    }

    // ---- Mouse and keys

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        // Taking the focus applies what was typed before.
        Focus();
        if (scene is null || drag != Drag.None) return;
        e.Handled = true;
        if (e.ClickCount == 2 && e.ChangedButton == MouseButton.Left && Fill(e.GetPosition(this))) return;
        Press(e.GetPosition(this), e.ChangedButton == MouseButton.Left);
        CaptureMouse();
    }

    /// <summary>Moves the edge under the mouse outwards, up to the next cutout or the edge of the box.</summary>
    /// <returns>False if no edge is there.</returns>
    bool Fill(Point at)
    {
        if (mode == StageMode.Photo || placing is not null || tool is not (TraceTool.Select or TraceTool.Edit)) return false;
        mouse = at;
        if (EdgeAt(World(at)) is not { } found) return false;
        if (found.Part.Index != Selected)
        {
            SelectGrab(0);
            session.Select(found.Part.Index);
        }
        spot = null;
        Run(new FillEdge(found.At));
        InvalidateVisual();
        return true;
    }

    void Press(Point at, bool isLeft)
    {
        (start, last, mouse, hasMoved, isOrbit) = (at, at, at, false, isLeft);
        drag = isLeft ? Begin(World(start)) : Drag.Pan;
        InvalidateVisual();
    }

    Drag Begin(Point at)
    {
        if (isApart && mode == StageMode.Solid) return Drag.Pan;
        if (mode == StageMode.Photo)
        {
            if (scene!.Photo is null) return Drag.Pan;
            corner = Enumerable.Range(0, 4).MinBy(i => (CornerAt(i) - start).Length);
            if ((CornerAt(corner) - start).Length > 2 * Near) return Drag.Pan;
            corners = Corners.ToArray();
            return Drag.Corner;
        }
        if (placing is not null)
        {
            placed = null;
            PreparePlacing();
            return Drag.Place;
        }
        if (tool is TraceTool.Add or TraceTool.Erase)
        {
            (stroke, straightFrom) = (new() { at }, null);
            return Drag.Paint;
        }
        if (tool == TraceTool.Edit) return BeginEdit(at);
        if (tool == TraceTool.Measure)
        {
            measure = null;
            return Drag.Measure;
        }
        if (tool == TraceTool.Straighten)
        {
            FindLines(at);
            return nearSide is null && nearOption is null && nearEven is null && nearLine is null ? Drag.Pan : Drag.Straighten;
        }
        if (mode == StageMode.Trace && Item is { IsUsed: true } item)
        {
            // Those on top of others come first, and the ends of the selected one before all.
            for (int i = -1; i < item.Grabs.Count; i++)
            {
                int index = i < 0 ? Grab : item.Grabs.Count - 1 - i;
                if (index >= item.Grabs.Count) continue;
                var grab = item.Grabs[index];
                var (from, to) = Line(grab, item);
                bool isEnd = i < 0 && grab.Kind == GrabKind.Bar && Math.Min((Screen(from) - start).Length, (Screen(to) - start).Length) < Near;
                if (!isEnd && Distance(at, from, to) > grab.Width / 2 * Larger(item)) continue;
                SelectGrab(index);
                draft = item;
                return isEnd ? Drag.GrabEnd : Drag.Grab;
            }
        }
        if (TurnKnob() is { } knob && (knob - start).Length < Near)
        {
            draft = Item;
            FindSnaps(draft!, isResized: false);
            return Drag.Turn;
        }
        if (Nearest(Handles(), start, Near) is { } side)
        {
            (handle, draft) = (side, Item);
            FindSnaps(draft!, isResized: true);
            return Drag.Resize;
        }
        if (IsPlan && Nearest(BinHandles(), start, 10) is { } edge)
        {
            (handle, bin) = (edge, scene!.Model.Area);
            return Drag.Bin;
        }
        if (IsPlan && IsOnCaption(at)) return Drag.Caption;
        int hit = PartAt(at);
        if (IsPlan && hit >= 0 && hit != Selected && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && Item is { IsFilled: false } && !scene!.Parts[hit].Part.Item.IsFilled)
        {
            mergeWith = hit;
            return Drag.Merge;
        }
        if (CutNear(at) is { } line)
        {
            cut = line;
            CutPicked?.Invoke(line.Cut);
            return Drag.Cut;
        }
        if (hit < 0) return Drag.Pan;
        if (hit != Selected)
        {
            SelectGrab(0);
            session.Select(hit);
        }
        if (!CanMove) return Drag.Pan;
        draft = scene!.Parts[hit].Part.Item;
        FindSnaps(draft, isResized: false);
        return Drag.Item;
    }

    // ---- Cuts for the printer

    /// <summary>The cut under the mouse.</summary>
    CutLine? CutNear(Point at)
    {
        if (!IsPlan || scene?.Model.Split is not { } split) return null;
        var here = Screen(at);
        return split.Lines.Select(l => (Line: l, Distance: Distance(here, CutEnds(l).From, CutEnds(l).To))).Where(l => l.Distance < 6).OrderBy(l => l.Distance).Select(l => l.Line).FirstOrDefault();
    }

    (Point From, Point To) CutEnds(CutLine l) => l.IsUpright ? (Screen(new(l.At, l.From)), Screen(new(l.At, l.To))) : (Screen(new(l.From, l.At)), Screen(new(l.To, l.At)));

    /// <summary>The dragged cut at another place. It stops in the middle of the wall between cutouts, and where the usual wall is left.</summary>
    CutLine MovedCut(Vector by)
    {
        var (split, old) = (scene!.Model.Split!, cut!);
        var before = split.Lines.First(l => l.Cut == old.Cut && l.Piece == old.Piece);
        var (low, high) = old.IsUpright ? (old.Piece.X, old.Piece.Right) : (old.Piece.Y, old.Piece.Bottom);
        double at = Math.Round(Math.Clamp(before.At + (old.IsUpright ? by.X : by.Y), low + 10, Math.Max(low + 10, high - 10)), 1), reach = 8 / Scale;
        var line = split.Measured(old.Piece, old.IsUpright, at, old.Cut);
        if (IsFree) return line;
        if (split.IsThin(line) || line.Crossed > 0)
        {
            var near = Enumerable.Range(-20, 41).Select(k => split.Measured(old.Piece, old.IsUpright, Math.Round(at + k * reach / 20, 2), old.Cut)).Where(l => l.Crossed <= 0 && l.At > low + 10 && l.At < high - 10).ToList();
            if (near.Count > 0) line = near.OrderByDescending(l => Math.Round(Math.Min(split.Wall, Math.Min(l.LowWall, l.HighWall)), 1)).ThenBy(l => Math.Abs(l.At - at)).First();
        }
        return line;
    }

    void DrawCuts(DrawingContext d)
    {
        if (scene?.Model.Split is not { Lines.Count: > 0 } split) return;
        var orange = new SolidColorBrush(GrabColor);
        // Joints are seen from below only, so their places are marked.
        if (cut is null || !hasMoved)
            foreach (var joint in scene.Model.Joints) d.DrawGeometry(Clear(orange, .22), new(Clear(orange, .8), 1), Seen(new[] { Outlines.Rectangle(joint) }));
        var near = drag == Drag.None && IsMouseOver && tool == TraceTool.Select && placing is null ? CutNear(World(mouse)) : null;
        foreach (var line in split.Lines)
        {
            bool isHeld = cut is not null && cut.Cut == line.Cut && cut.Piece == line.Piece, isNear = near is not null && near.Cut == line.Cut;
            // Others that the same cut made go along.
            var shown = isHeld ? cut! : cut is not null && cut.Cut == line.Cut ? line with { At = cut.At } : line;
            bool isBad = split.IsThin(shown);
            var (from, to) = CutEnds(shown);
            d.DrawLine(new(isBad ? Color("DangerText") : orange, isHeld || isNear ? 3.5 : 2) { DashStyle = new(new double[] { 5, 3 }, 0) }, from, to);
        }
        if (cut is null || !hasMoved) return;
        var (low, high) = cut.IsUpright ? (cut.Piece.X, cut.Piece.Right) : (cut.Piece.Y, cut.Piece.Bottom);
        string state = cut.Crossed > 0 ? "through " + string.Join(", ", cut.Through.Select(i => scene.Parts[i].Part.Item.Name)) : Math.Min(cut.LowWall, cut.HighWall) is var wall && double.IsFinite(wall) ? $"wall {units.Format(Math.Round(wall, 1))} {units.Label()}" : "";
        Label(d, $"{units.Format(Math.Round(cut.At - low, 1))} | {units.Format(Math.Round(high - cut.At, 1))} {units.Label()}{(state.Length > 0 ? "  ·  " + state : "")}", mouse + new Vector(0, 28), true);
    }

    bool IsOnCaption(Point at) => scene!.Model.Caption is { } caption && Polygons.Bounds(caption.Frame).Inflate(5 / Scale).Contains((at.X, at.Y));

    /// <summary>The area that is drawn for a new cutout. Its sides line up with others.</summary>
    Rect2 Drawn(Point to)
    {
        guides.Clear();
        var from = ToPlan(World(start));
        int right = to.X >= from.X ? 1 : -1, up = to.Y >= from.Y ? 1 : -1;
        double Side(double at, int side, bool isUpright)
        {
            var (low, high) = isUpright ? (Math.Min(from.Y, to.Y), Math.Max(from.Y, to.Y)) : (Math.Min(from.X, to.X), Math.Max(from.X, to.X));
            int before = guides.Count;
            double by = Snapped(snaps[0].Others, new[] { new SnapLine(isUpright, at, side, low, high) }, isUpright, 0);
            return guides.Count > before ? at + by : Half(at);
        }
        double x = Side(from.X, -right, true), y = Side(from.Y, -up, false);
        int before = guides.Count;
        double endX = Side(to.X, right, true);
        bool isMetX = guides.Count > before, isMetY;
        before = guides.Count;
        double endY = Side(to.Y, up, false);
        isMetY = guides.Count > before;
        // The sides that are dragged also stop at the usual wall to others that have no straight edge there.
        for (int i = 0; i < 4 && !IsFree && Math.Min(Math.Abs(endX - x), Math.Abs(endY - y)) > 1; i++)
        {
            var area = Rect2.Between((x, y), (endX, endY));
            if (spacing?.Thinnest(new[] { Outlines.Translate(PocketForms.Outline(placing!.Form, area.Width, area.Height, Project.Block.PocketRadius), area.X + area.Width / 2, area.Y + area.Height / 2) }, Project.Block.Wall + SnapReach) is not { } near) break;
            double off = Project.Block.Wall - near.Width, dx = Math.Abs(near.From.X - near.To.X), dy = Math.Abs(near.From.Y - near.To.Y);
            if (Math.Abs(off) < .01 || off > Project.Block.Wall + SnapReach) break;
            if (dx >= dy && !isMetX && Math.Abs(near.From.X - endX) < 2) endX -= right * off;
            else if (dy > dx && !isMetY && Math.Abs(near.From.Y - endY) < 2) endY -= up * off;
            else break;
        }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            double size = Math.Max(Math.Abs(endX - x), Math.Abs(endY - y));
            (endX, endY) = (x + right * size, y + up * size);
        }
        return Rect2.Between((x, y), (endX, endY));
    }

    /// <summary>Lets a new cutout of the usual size line up with others before it is there.</summary>
    void Hover()
    {
        PreparePlacing();
        (hover, placed) = (null, null);
        var at = ToPlan(World(mouse));
        var lines = Coming().Select(o => Outlines.Simplify(o, .03)).ToList();
        if (lines.Count == 0) return;
        snaps[0] = (snaps[0].Others, Snapping.LinesOf(lines, 0));
        var by = Lined(lines, new()) ?? new Vector();
        hover = at + by;
        Measure(lines.ConvertAll(o => Outlines.Translate(o, by.X, by.Y)));
    }

    /// <summary>What is about to be added, where it would go now.</summary>
    IReadOnlyList<Outline> Coming()
    {
        if (placing is not { } next) return Array.Empty<Outline>();
        var at = placed is { } area ? new Point(area.X + area.Width / 2, area.Y + area.Height / 2) : hover ?? ToPlan(World(mouse));
        if (next.Inset is { } inset)
        {
            var shape = InsetShape.Of(inset);
            return shape.Openings.Select(o => Outlines.Translate(o.Lower, at.X - shape.Middle.X, at.Y - shape.Middle.Y)).ToList();
        }
        var (width, length) = placed is { } drawn ? (drawn.Width, drawn.Height) : (next.Width, next.Length);
        return width < 1 || length < 1 ? Array.Empty<Outline>() : new[] { Outlines.Translate(PocketForms.Outline(next.Form, width, length, Project.Block.PocketRadius), at.X, at.Y) };
    }

    /// <summary>The side of a tool that is closest, if the place is over the tool or beside it.</summary>
    (int Index, StraightSides Side)? SideNear(Point at)
    {
        (int, StraightSides)? best = null;
        double least = double.MaxValue;
        foreach (var part in Editable.Where(p => !p.Item.IsDrawn))
        {
            double turn = TurnOf(part);
            var here = Snapping.Turned(InShape(at, part), -turn);
            var box = Polygons.Bounds(part.Shape.Outline.ConvertAll(q => Snapping.Turned(q, -turn)));
            double beside = Math.Max(0, Math.Max(box.X - here.X, here.X - box.Right)), above = Math.Max(0, Math.Max(box.Y - here.Y, here.Y - box.Bottom)), off = Math.Sqrt(beside * beside + above * above);
            if (off * Scale > 40) continue;
            var (side, distance) = new[] { (StraightSides.Right, box.Right - here.X), (StraightSides.Top, box.Bottom - here.Y), (StraightSides.Left, here.X - box.X), (StraightSides.Bottom, here.Y - box.Y) }.MinBy(s => s.Item2);
            // Beside a tool counts more than over a large one around it.
            double cost = off * 4 + Math.Abs(distance);
            if (cost < least) (least, best) = (cost, (part.Index, side));
        }
        return best;
    }

    (Point From, Point To) LineOnScreen(TracedPart part, int index)
    {
        var line = part.Item.StraightLines[index];
        return (OnScreen(ShapeFitter.Corrected((line.FromX, line.FromY), part.Item, scene!.Camera), part), OnScreen(ShapeFitter.Corrected((line.ToX, line.ToY), part.Item, scene.Camera), part));
    }

    /// <summary>What a click with <see cref="TraceTool.Straighten"/> would do here.</summary>
    void FindLines(Point at)
    {
        (nearSide, nearLine, nearOption, nearEven) = (SideNear(at), LineNear(at), null, null);
        // Dots can always be reached, also over lines.
        var even = EvenNear(at);
        if (even is { } dot && (EvenMark(dot.Option, scene!.Parts[dot.Index].Part) - Screen(at)).Length < Near)
        {
            (nearLine, nearEven) = (null, (dot.Index, dot.Option));
            return;
        }
        if (nearLine is not null) return;
        var option = OptionNear(at);
        // Small things are harder to reach, so they go first.
        if (even is { } small && (option is not { } large || small.Distance <= large.Distance + 2)) nearEven = (small.Index, small.Option);
        else if (option is { } line) nearOption = (line.Index, line.Option);
    }

    /// <summary>The drawn line that is under the mouse.</summary>
    (int Index, int Line)? LineNear(Point at)
    {
        (int, int)? best = null;
        double least = Near;
        foreach (var part in Editable.Where(p => !p.Item.IsDrawn))
            for (int i = 0; i < part.Item.StraightLines.Count; i++)
            {
                var (from, to) = LineOnScreen(part, i);
                double distance = Distance(Screen(at), from, to);
                if (distance < least) (least, best) = (distance, (part.Index, i));
            }
        return best;
    }

    IReadOnlyList<StraightOption> OptionsOf(TracedPart part) => knownOptions.GetValue(part, p => p.Item is { IsDrawn: true, IsEdited: false } ? Array.Empty<StraightOption>() : StraightOptions.Of(p.Shape.Outline, TurnOf(p)));
    IReadOnlyList<EvenOption> EvenOf(TracedPart part) => knownEven.GetValue(part, p => p.Item is { IsDrawn: true, IsEdited: false } ? Array.Empty<EvenOption>() : OutlineEdits.Options(p.Shape.Outline, TurnOf(p)));

    /// <summary>The possible straight line that is under the mouse.</summary>
    (int Index, StraightOption Option, double Distance)? OptionNear(Point at)
    {
        (int, StraightOption, double)? best = null;
        var (here, least) = (Screen(at), 9.0);
        foreach (var part in Editable)
            foreach (var option in OptionsOf(part))
            {
                double distance = Distance(here, OnScreen(option.From, part), OnScreen(option.To, part));
                if (distance < least) (least, best) = (distance, (part.Index, option, distance));
            }
        return best;
    }

    (int Index, EvenOption Option, double Distance)? EvenNear(Point at)
    {
        (int, EvenOption, double)? best = null;
        var (here, least) = (Screen(at), 9.0);
        foreach (var part in Editable)
            foreach (var option in EvenOf(part))
            {
                var line = option.Line.Select(q => OnScreen(q, part)).ToList();
                double distance = Math.Min((EvenMark(option, part) - here).Length - Near + 9, Enumerable.Range(0, line.Count - 1).Min(i => Distance(here, line[i], line[i + 1])));
                if (distance < least) (least, best) = (distance, (part.Index, option, distance));
            }
        return best;
    }

    /// <summary>All straight lines that a click can choose, so they need not be searched for.</summary>
    void DrawOptions(DrawingContext d)
    {
        var color = new SolidColorBrush(OptionColor);
        var pen = new Pen(color, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        foreach (var part in Editable)
        {
            var outline = part.Shape.Outline;
            foreach (var side in ShapeFitter.Sides.Where(s => !part.Item.IsDrawn && !part.Item.Straight.HasFlag(s)))
            {
                if (Polygons.Area(ShapeFitter.Straightened(outline, side, TurnOf(part))) < Polygons.Area(outline) + 8) continue;
                Along(ShapeFitter.StraightSide(outline, side, TurnOf(part)));
            }
            foreach (var option in OptionsOf(part)) d.DrawLine(pen, OnScreen(option.From, part), OnScreen(option.To, part));
            foreach (var option in EvenOf(part))
            {
                Along(option.Line);
                // A line that is so close to the edge can hardly be told from it.
                DrawKnob(d, EvenMark(option, part), color, 4);
            }
            void Along(IReadOnlyList<(double X, double Y)> line)
            {
                for (int i = 0; i + 1 < line.Count; i++) d.DrawLine(pen, OnScreen(line[i], part), OnScreen(line[i + 1], part));
            }
        }
    }

    Point EvenMark(EvenOption option, TracedPart part) => option.IsCorner ? OnScreen(option.Line[1], part) : OnScreen(((option.Line[0].X + option.Line[1].X) / 2, (option.Line[0].Y + option.Line[1].Y) / 2), part);

    static double ToEdge(Outline outline, Point q) => Enumerable.Range(0, outline.Count).Min(i => Distance(q, new(outline[i].X, outline[i].Y), new(outline[(i + 1) % outline.Count].X, outline[(i + 1) % outline.Count].Y)));

    /// <summary>The tool whose edge is closest to where a line begins.</summary>
    int EdgeNear(Point at) => Editable.MinBy(p =>
    {
        var here = InShape(at, p);
        return ToEdge(p.Shape.Outline, new(here.X, here.Y));
    })!.Index;

    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TracedPart, PlainShape> knownPlain = new();
    /// <param name="Ends">Where another line can go on.</param>
    sealed record PlainShape(Outline Outline, IReadOnlyList<(double X, double Y)> Ends);
    PlainShape PlainOf(TracedPart part) => knownPlain.GetValue(part, p =>
    {
        var plain = ShapeFitter.WithoutLines(p.Item, scene!.Camera);
        return new(plain, StraightPaths.FreeEnds(plain, p.Item, scene.Camera));
    });
    /// <summary>So close to the free end of a line, the next one goes on from it. In millimeters.</summary>
    double LineReach => 14 / Scale;

    /// <summary>Shows how the edge follows the line from where the mouse was pressed.</summary>
    void DrawLine(Point to)
    {
        var part = scene!.Parts[Selected].Part;
        var outline = part.Shape.Outline;
        var (a, b) = (InShape(World(start), part), InShape(to, part));
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) (a, b) = ShapeFitter.Snapped(outline, a, b, TurnOf(part), 9 / Scale);
        var (first, last, isFirstMet, isLastMet) = ShapeFitter.Squared(outline, a, b, Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ? 0 : 9 / Scale);
        double cut(Outline next) => outline.Where(q => !Outlines.Contains(next, q)).Select(q => ToEdge(next, new(q.X, q.Y))).DefaultIfEmpty().Max();
        if (!part.Item.IsDrawn)
        {
            // Lines go on from the free ends of others, so corners can be beside the tool.
            var plain = PlainOf(part).Outline;
            var path = StraightPaths.With(plain, part.Item, first, last, LineReach, false, scene.Camera);
            if (path is null)
            {
                (isFirstMet, isLastMet) = (false, false);
                path = StraightPaths.With(plain, part.Item, a, b, LineReach, false, scene.Camera);
            }
            if (path is not null) (a, b) = (path.From, path.To);
            ShowSquares(part, a, b, isFirstMet, isLastMet);
            (drawnLine, changedShape) = path is null ? ((a, b, -1), null) : ((a, b, cut(path.Outline)), Shown(part.Shape.Holes.Prepend(path.Outline), part));
            return;
        }
        // Without an edge to follow there, the ends stay where they were drawn.
        if (ReferenceEquals(ShapeFitter.WithLine(outline, first, last), outline)) (isFirstMet, isLastMet) = (false, false);
        else (a, b) = (first, last);
        ShowSquares(part, a, b, isFirstMet, isLastMet);
        var changed = ShapeFitter.WithLine(outline, a, b);
        if (ReferenceEquals(changed, outline)) (drawnLine, changedShape) = ((a, b, -1), null);
        else
        {
            // How far the tool reaches beyond its new edge.
            drawnLine = (a, b, cut(changed));
            changedShape = Shown(part.Shape.Holes.Prepend(changed), part);
        }
    }

    /// <summary>Lines square to the drawn one, across the whole tool, so it can be seen what its ends are level with.</summary>
    void ShowSquares(TracedPart part, (double X, double Y) a, (double X, double Y) b, bool isFirstMet, bool isLastMet)
    {
        squares.Clear();
        double length = Outlines.Length(a, b);
        if (length < 1) return;
        var up = (X: -(b.Y - a.Y) / length, Y: (b.X - a.X) / length);
        var heights = part.Shape.Outline.ConvertAll(q => (q.X - a.X) * up.X + (q.Y - a.Y) * up.Y);
        double low = Math.Min(0, heights.Min()) - 8, high = Math.Max(0, heights.Max()) + 8;
        foreach (var (end, isMet) in new[] { (a, isFirstMet), (b, isLastMet) })
        {
            Point At(double along) => ShapePlace(part).Transform(new Point(end.X + up.X * along, end.Y + up.Y * along));
            squares.Add((At(low), At(high), isMet));
        }
    }

    static double TurnOf(TracedPart part) => part.Item.IsDrawn ? 0 : part.Item.Straight != 0 ? part.Item.StraightTurn : ShapeFitter.StraightTurn(part.Shape.Outline);

    // ---- Changing an edge by hand

    /// <summary>A corner, a straight edge, or any place of a curve.</summary>
    /// <param name="Corner">Its number, or -1.</param>
    /// <param name="Even">A round corner that a click makes sharp.</param>
    /// <param name="At">On the edge as it is cut.</param>
    sealed record EditSpot(TracedPart Part, int Corner, StraightEdge? Edge, EvenOption? Even, (double X, double Y) At);

    EditSpot? SpotAt(Point world)
    {
        var here = Screen(world);
        EditSpot? best = null;
        double least = Near;
        foreach (var part in Editable)
        {
            var outline = part.Shape.Outline;
            // The selected tool goes before others at the same place.
            double more = part.Index == Selected ? 0 : 3;
            foreach (int corner in OutlineEdits.CornersOf(outline).Where(c => IsSeen(part, outline[c]))) Check((OnScreen(outline[corner], part) - here).Length + more, () => new(part, corner, null, null, outline[corner]));
            foreach (var even in EvenOf(part).Where(e => e.IsCorner)) Check((EvenMark(even, part) - here).Length + more, () => new(part, -1, null, even, even.Line[1]));
        }
        return best ?? EdgeAt(world);

        void Check(double distance, Func<EditSpot> found)
        {
            if (distance < least) (least, best) = (distance, found());
        }
    }

    /// <summary>Of a pocket that is cut back, the rest can only be changed while it is selected.</summary>
    bool IsSeen(TracedPart part, (double X, double Y) q)
    {
        if (part.Index == Selected || part.Item.YieldsTo.Count == 0) return true;
        var p = InBlock(part).Transform(new Point(q.X, q.Y));
        return scene!.Parts[part.Index].Edges.Any(o => ToEdge(o, p) < part.Item.Clearance + 1);
    }

    /// <summary>The closest edge or curve.</summary>
    EditSpot? EdgeAt(Point world)
    {
        var here = Screen(world);
        EditSpot? best = null;
        double least = 2 * Near;
        foreach (var part in Editable)
        {
            var outline = part.Shape.Outline;
            var at = OutlineEdits.Nearest(outline, InShape(world, part)).At;
            if (!IsSeen(part, at)) continue;
            double distance = (OnScreen(at, part) - here).Length + (part.Index == Selected ? 0 : 3);
            if (distance >= least) continue;
            var edge = OutlineEdits.EdgesOf(outline).Where(e => Outlines.DistanceToSegment(at, e.From, e.To) < .06).Select(e => (StraightEdge?)e).FirstOrDefault();
            (least, best) = (distance, new(part, -1, edge, null, at));
        }
        return best;
    }

    Drag BeginEdit(Point at)
    {
        if ((spot = SpotAt(at)) is not { } found) return Drag.Pan;
        if (found.Part.Index != Selected)
        {
            SelectGrab(0);
            session.Select(found.Part.Index);
        }
        pulled = found.At;
        return found.Corner >= 0 || found.Even is not null || found.Edge is not null && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? Drag.CornerMove : found.Edge is not null ? Drag.EdgeMove : Drag.Pull;
    }

    /// <summary>Shows the edge as it would be after the drag.</summary>
    void DrawEdit(Point at)
    {
        if (spot is not { } held) return;
        var (part, outline) = (held.Part, held.Part.Shape.Outline);
        guides.Clear();
        double turn = TurnOf(part), reach = 9 / Scale;
        var (from, to) = (InShape(World(start), part), InShape(at, part));
        (double X, double Y) by = (to.X - from.X, to.Y - from.Y);
        void Guide((double X, double Y) a, (double X, double Y) b) => guides.Add((ShapePlace(part).Transform(new Point(a.X, a.Y)), ShapePlace(part).Transform(new Point(b.X, b.Y))));
        Outline changed;
        if (drag == Drag.EdgeMove && held.Edge is { } edge)
        {
            var (along, normal) = (edge.Along, (X: -edge.Along.Y, Y: edge.Along.X));
            double moved = by.X * normal.X + by.Y * normal.Y, to2 = Math.Round(moved * 5) / 5;
            if (!IsFree)
            {
                // In line with other edges and corners of the tool.
                var levels = OutlineEdits.CornersOf(outline).Where(i => i != edge.First && i != edge.Last).Select(i => (Corner: outline[i], Off: (outline[i].X - edge.From.X) * normal.X + (outline[i].Y - edge.From.Y) * normal.Y)).Where(l => Math.Abs(l.Off) > .02 && Math.Abs(l.Off - moved) < reach).ToList();
                if (levels.Count > 0)
                {
                    var level = levels.MinBy(l => Math.Abs(l.Off - moved));
                    to2 = level.Off;
                    double middle = edge.Length / 2;
                    Guide(level.Corner, (edge.From.X + along.X * middle + normal.X * to2, edge.From.Y + along.Y * middle + normal.Y * to2));
                }
            }
            changed = OutlineEdits.EdgeMoved(outline, edge, to2);
            editBy = to2 * (Polygons.SignedArea(outline) > 0 ? -1 : 1);
        }
        else if (drag == Drag.CornerMove)
        {
            (double X, double Y) goal = (pulled.X + by.X, pulled.Y + by.Y);
            if (!IsFree)
            {
                // Level with and above other corners, those beside it first.
                var q = Snapping.Turned(goal, -turn);
                var others = Enumerable.Range(0, outline.Count).Where(i => i != held.Corner).Select(i => Snapping.Turned(outline[i], -turn)).ToList();
                var (across, up) = (others.MinBy(o => Math.Abs(o.X - q.X)), others.MinBy(o => Math.Abs(o.Y - q.Y)));
                bool isAcross = Math.Abs(across.X - q.X) < reach, isUp = Math.Abs(up.Y - q.Y) < reach;
                q = (isAcross ? across.X : q.X, isUp ? up.Y : q.Y);
                goal = Snapping.Turned(q, turn);
                if (isAcross) Guide(Snapping.Turned(across, turn), goal);
                if (isUp) Guide(Snapping.Turned(up, turn), goal);
            }
            changed = held.Even is { } round ? OutlineEdits.CornerMoved(round.Changed, OutlineEdits.Nearest(round.Changed, round.Line[1]) is var n && n.Part > .5 ? (n.Edge + 1) % round.Changed.Count : n.Edge, goal)
                : held.Corner >= 0 ? OutlineEdits.CornerMoved(outline, held.Corner, goal) : OutlineEdits.CornerAdded(outline, OutlineEdits.Nearest(outline, pulled).Edge, goal);
            editBy = Outlines.Length(pulled, goal);
        }
        else
        {
            changed = OutlineEdits.Pulled(outline, pulled, (pulled.X + by.X, pulled.Y + by.Y), Reach);
            editBy = Math.Sqrt(by.X * by.X + by.Y * by.Y);
        }
        edited = ReferenceEquals(changed, outline) ? null : changed;
        changedShape = edited is null ? null : Shown(part.Shape.Holes.Prepend(changed), part);
    }
    double editBy;

    void Edit(int index, Outline outline, IReadOnlyList<Outline>? holes = null)
    {
        if (index != Selected)
        {
            SelectGrab(0);
            session.Select(index);
        }
        Run(new EditOutline(outline, holes));
    }

    /// <summary>Adds what was painted to a cutout, or takes it away. On the photo, it is looked at again instead if none was drawn or changed by hand there.</summary>
    void Paint(IReadOnlyList<Point> points)
    {
        bool isAdded = tool == TraceTool.Add;
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(points[0], false, false);
            c.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        System.Windows.Media.Geometry Stroke(double width) => path.GetWidenedPathGeometry(new(Brushes.Black, Math.Max(.4, width)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, .01, ToleranceType.Absolute).GetOutlinedPathGeometry(.01, ToleranceType.Absolute);
        System.Windows.Media.Geometry Within(TracedPart part) => TraceScene.Area(Shown(part.Shape.Holes.Prepend(part.Shape.Outline), part));
        var whole = Stroke(brush);
        // What can be seen counts, not what was cut back for others.
        var hit = Editable.Where(p => IsPlan || p.Item.IsDrawn || p.Item.IsEdited).Select(p => (Part: p, Area: p.Item.IsDrawn || IsPlan ? Seen(p.Index) : Within(p)))
            .Where(p => p.Area.FillContainsWithDetail(whole) is not (IntersectionDetail.Empty or IntersectionDetail.NotCalculated)).OrderByDescending(p => p.Area.FillContains(points[0])).ThenByDescending(p => p.Part.Index == Selected).Select(p => p.Part).FirstOrDefault();
        System.Windows.Media.Geometry Seen(int i)
        {
            var place = IsPlan ? Matrix.Identity : SheetPlace(i);
            return TraceScene.Area(scene!.Parts[i].Edges.Select(o => o.ConvertAll(q => { var p = place.Transform(new Point(q.X, q.Y)); return (p.X, p.Y); })));
        }
        if (hit is null)
        {
            if (mode == StageMode.Trace && scene!.Sheet is not null) Run(new AddStroke(new() { IsAdded = isAdded, Width = brush, Points = points.SelectMany(q => new[] { Math.Round(q.X, 2), Math.Round(q.Y, 2) }).ToArray() }));
            else Run(new EditOutline(new()));
            return;
        }
        // In the block, it is the opening that ends where the brush was.
        double room = IsPlan ? 2 * hit.Item.Room : 0;
        if (!isAdded && !hit.Item.IsFilled && WallsAcross() is { Count: > 0 } walls)
        {
            Run(new AddWalls(walls));
            return;
        }
        var result = System.Windows.Media.Geometry.Combine(Within(hit), Stroke(brush + (isAdded ? -room : room)), isAdded ? GeometryCombineMode.Union : GeometryCombineMode.Exclude, null, .005, ToleranceType.Absolute).GetFlattenedPathGeometry(.005, ToleranceType.Absolute);
        var loops = result.Figures.Select(f => Outlines.Simplify(f.Segments.SelectMany(s => s switch { PolyLineSegment many => many.Points.AsEnumerable(), LineSegment one => new[] { one.Point }, _ => Array.Empty<Point>() }).Prepend(f.StartPoint).Select(q => InShape(q, hit)).ToList(), .015)).Where(o => o.Count >= 3 && Polygons.Area(o) >= 4).ToList();
        foreach (var loop in loops) if (Polygons.SignedArea(loop) < 0) loop.Reverse();
        var outline = loops.MaxBy(Polygons.Area);
        Edit(hit.Index, outline ?? new() { (0, 0), (0, 0), (0, 0) }, outline is null ? null : loops.Where(o => o != outline && Outlines.Surrounds(outline, o)).ToList());

        // Erasing across a cutout leaves two. A wall keeps both, where the edge could only follow one of them.
        List<Outline> WallsAcross()
        {
            const double least = 30, beyond = 1;
            var area = Seen(hit.Index);
            var left = Flat(System.Windows.Media.Geometry.Combine(area, whole, GeometryCombineMode.Exclude, null, .005, ToleranceType.Absolute)).Where(o => Polygons.Area(o) >= least).ToList();
            int before = Flat(area).Count(o => Polygons.Area(o) >= least);
            if (left.Count(o => !left.Any(other => other != o && Outlines.Surrounds(other, o))) <= before) return new();
            // It ends in the material around the cutout, and does not reach others.
            var around = System.Windows.Media.Geometry.Combine(area, area.GetWidenedPathGeometry(new(Brushes.Black, 2 * beyond), .005, ToleranceType.Absolute), GeometryCombineMode.Union, null, .005, ToleranceType.Absolute);
            var place = InBlock(hit);
            return Flat(System.Windows.Media.Geometry.Combine(whole, around, GeometryCombineMode.Intersect, null, .005, ToleranceType.Absolute))
                .Select(o => o.ConvertAll(q => { var s = InShape(new(q.X, q.Y), hit); var b = place.Transform(new Point(s.X, s.Y)); return (b.X, b.Y); })).Where(o => Polygons.Area(o) >= 4).ToList();
        }
        static List<Outline> Flat(System.Windows.Media.Geometry shape) => shape.GetFlattenedPathGeometry(.005, ToleranceType.Absolute).Figures
            .Select(f => Outlines.Simplify(f.Segments.SelectMany(s => s switch { PolyLineSegment many => many.Points.AsEnumerable(), LineSegment one => new[] { one.Point }, _ => Array.Empty<Point>() }).Prepend(f.StartPoint).Select(q => (q.X, q.Y)).ToList(), .015)).Where(o => o.Count >= 3).ToList();
    }

    protected override void OnMouseMove(MouseEventArgs e) => Track(e.GetPosition(this));

    void Track(Point to)
    {
        mouse = to;
        if (scene is null) return;
        if (drag == Drag.None)
        {
            if (mode == StageMode.Photo) { Cursor = null; return; }
            if (placing is not null)
            {
                Hover();
                Cursor = Cursors.Cross;
                InvalidateVisual();
                return;
            }
            switch (tool)
            {
                case TraceTool.Select:
                    Cursor = IsPlan || Item is { IsDrawn: true } ? CursorAt(mouse) : null;
                    return;
                case TraceTool.Straighten:
                    FindLines(World(mouse));
                    Cursor = nearLine is not null || nearOption is not null || nearEven is not null ? Cursors.Hand : nearSide is not null ? Cursors.Cross : null;
                    break;
                case TraceTool.Edit:
                    spot = SpotAt(World(mouse));
                    Cursor = spot is null ? null : spot.Even is not null ? Cursors.Hand : spot.Corner >= 0 || spot.Edge is null ? Cursors.SizeAll : EdgeCursor(spot);
                    break;
                default:
                    Cursor = Cursors.Cross;
                    break;
            }
            InvalidateVisual();
            return;
        }
        if (!hasMoved && (mouse - start).Length < 3) return;
        if (drag == Drag.Straighten && !hasMoved && EdgeNear(World(start)) is int nearest && nearest != Selected)
        {
            SelectGrab(0);
            session.Select(nearest);
        }
        hasMoved = true;
        var (at, moved) = (World(mouse), World(mouse) - World(start));
        // The same in the block, which is another place than that on the photo.
        var (there, by) = mode == StageMode.Photo ? (at, moved) : (ToPlan(at), ToPlan(at) - ToPlan(World(start)));
        switch (drag)
        {
            case Drag.Pan when mode == StageMode.Solid:
                if (isOrbit) camera.Orbit(mouse - last);
                else camera.Pan(mouse - last);
                break;
            case Drag.Place:
                if (placing?.Inset is null) placed = Drawn(there);
                else Hover();
                if (placing?.Inset is null) Measure(Coming());
                break;
            case Drag.Caption:
                guides.Clear();
                captioned = Captions.Dragged(Project.Block, scene.Model.Area, (at.X, at.Y));
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Math.Abs(captioned.CaptionAt) < 8 / Scale)
                {
                    captioned = captioned with { CaptionAt = 0 };
                    var area = scene.Model.Area;
                    var (cx, cy) = (area.X + area.Width / 2, area.Y + area.Height / 2);
                    guides.Add(captioned.CaptionSide is CaptionSide.Back or CaptionSide.Front ? (new(cx, area.Y), new(cx, area.Bottom)) : (new(area.X, cy), new(area.Right, cy)));
                }
                break;
            case Drag.Pan:
                var view = View();
                views[mode] = (view.Middle - (World(mouse) - World(last)), view.Scale);
                break;
            case Drag.Corner:
                (corners![2 * corner], corners[2 * corner + 1]) = (at.X / scene.Photo!.PixelWidth, at.Y / scene.Photo.PixelHeight);
                break;
            case Drag.Paint:
                Draw(at);
                break;
            case Drag.Pull or Drag.EdgeMove or Drag.CornerMove:
                DrawEdit(at);
                break;
            case Drag.Measure:
                measure = (World(start), at);
                break;
            case Drag.Straighten:
                DrawLine(at);
                break;
            case Drag.Item:
                draft = Moved(scene.Parts[Selected].Part.Item, by);
                Measure(Placed());
                break;
            case Drag.Resize:
                draft = Resized(scene.Parts[Selected].Part.Item, by);
                Measure(Placed());
                break;
            case Drag.Cut:
                cut = MovedCut(by);
                break;
            case Drag.Bin:
                bin = ResizedBin(moved);
                break;
            case Drag.Turn:
                double turn = Math.Atan2(there.Y - draft!.Y, there.X - draft.X) * 180 / Math.PI - 90, even = Math.Round(turn / 15) * 15;
                draft = draft with { Turn = Math.Abs(turn - even) < 3 ? even : Parallel(turn) ?? Math.Round(turn) };
                Measure(Placed());
                break;
            case Drag.Grab:
                var old = scene.Parts[Selected].Part.Item.Grabs[Grab];
                var along = OnGrabs(at, draft!) - OnGrabs(World(start), draft!);
                Change(old with { X = Math.Round(old.X + along.X, 1), Y = Math.Round(old.Y + along.Y, 1) });
                break;
            case Drag.GrabEnd:
                var bar = scene.Parts[Selected].Part.Item.Grabs[Grab];
                var ray = OnGrabs(at, draft!) - new Point(bar.X, bar.Y);
                double angle = Math.Atan2(ray.Y, ray.X) * 180 / Math.PI;
                // The end that was taken stays at the mouse.
                if (Vector.Multiply(OnGrabs(World(start), draft!) - new Point(bar.X, bar.Y), new Vector(Math.Cos(bar.Angle * Math.PI / 180), Math.Sin(bar.Angle * Math.PI / 180))) < 0) angle += 180;
                Change(bar with { Angle = Math.Round(angle), Length = Math.Round(Math.Max(bar.Width, 2 * ray.Length / Larger(draft!) + bar.Width)) });
                break;
        }
        last = mouse;
        InvalidateVisual();
    }

    /// <summary>Lets the brush follow the mouse, or go straight to it while Shift is held.</summary>
    void Draw(Point at)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            int from = straightFrom ??= stroke!.Count - 1;
            stroke!.RemoveRange(from + 1, stroke.Count - from - 1);
            var begin = stroke[from];
            var end = IsFree ? (at.X, at.Y) : Snapping.Straight((begin.X, begin.Y), (at.X, at.Y), Directions());
            stroke.Add(new(end.X, end.Y));
            return;
        }
        straightFrom = null;
        if ((Screen(stroke![^1]) - mouse).Length > 2) stroke.Add(at);

        // Level and upright, and along the selected tool as it is seen.
        IEnumerable<double> Directions()
        {
            yield return 0;
            if (Editable.FirstOrDefault(p => p.Index == Selected) is not { } part) yield break;
            double turn = TurnOf(part) * Math.PI / 180;
            var along = ShapePlace(part).Transform(new Vector(Math.Cos(turn), Math.Sin(turn)));
            yield return Math.Atan2(along.Y, along.X) * 180 / Math.PI;
        }
    }

    /// <summary>What is dragged, where it is now.</summary>
    List<Outline> Placed() => Together.Moving(Project, Selected).Where(i => scene!.Parts[i].Edges.Count > 0).SelectMany(i =>
    {
        var place = Dragged(i);
        return scene!.Parts[i].Edges.Select(o => o.ConvertAll(q => { var p = place.Transform(new Point(q.X, q.Y)); return (p.X, p.Y); }));
    }).ToList();

    /// <summary>A turn near another at which the selected tool is parallel to one of the others.</summary>
    double? Parallel(double turn)
    {
        var own = scene!.Parts[Selected];
        double at = Snapping.Direction(own.Edges) - own.Part.Item.Turn;
        foreach (var other in scene.Parts.Where((p, i) => i != Selected && p.Edges.Count > 0))
        {
            double off = Math.IEEERemainder(Snapping.Direction(other.Edges) - at - turn, 90);
            if (Math.Abs(off) < 2.5) return Math.Round(turn + off, 2);
        }
        return null;
    }

    Cursor? CursorAt(Point at)
    {
        if (TurnKnob() is { } knob && (knob - at).Length < Near) return Cursors.Hand;
        if (IsPlan && IsOnCaption(World(at)) && Nearest(BinHandles(), at, 10) is null) return Cursors.SizeAll;
        double turn = 0;
        if (Nearest(Handles(), at, Near) is { } side) turn = Item!.Turn;
        else if (Nearest(BinHandles(), at, 10) is { } edge) side = edge;
        else if (CutNear(World(at)) is { } line) return line.IsUpright ? Cursors.SizeWE : Cursors.SizeNS;
        else return PartAt(World(at)) is >= 0 and var over && (IsPlan || scene!.Parts[over].Part.Item.IsDrawn) ? Cursors.SizeAll : null;
        if (mode == StageMode.Solid) return Cursors.Hand;
        // The direction on the screen, where up is less.
        double a = Math.Atan2(side.Along, side.Across) * 180 / Math.PI + turn;
        return (((int)Math.Round(a / 45) % 4 + 4) % 4) switch { 0 => Cursors.SizeWE, 1 => Cursors.SizeNESW, 2 => Cursors.SizeNS, _ => Cursors.SizeNWSE };
    }

    /// <summary>Across an edge, as it is seen.</summary>
    Cursor EdgeCursor(EditSpot at)
    {
        var line = OnScreen(at.Edge!.Value.To, at.Part) - OnScreen(at.Edge.Value.From, at.Part);
        double a = Math.Atan2(-line.Y, line.X) * 180 / Math.PI + 90;
        return (((int)Math.Round(a / 45) % 4 + 4) % 4) switch { 0 => Cursors.SizeWE, 1 => Cursors.SizeNESW, 2 => Cursors.SizeNS, _ => Cursors.SizeNWSE };
    }

    void Change(FingerGrab grab) => draft = draft! with { Grabs = draft.Grabs.Select((g, i) => i == Grab ? grab : g).ToArray() };

    /// <summary>How far along the edge a pull can be felt.</summary>
    double Reach => 2 * brush;

    public bool HasBrush => tool is TraceTool.Add or TraceTool.Erase or TraceTool.Edit;

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (drag == Drag.None) return;
        ReleaseMouseCapture();
        Release();
        e.Handled = true;
    }

    void Release()
    {
        var (ended, moved) = (drag, hasMoved);
        drag = Drag.None;
        guides.Clear();
        squares.Clear();
        wall = null;
        if (ended == Drag.Place && placing is { } next)
        {
            // A click takes the usual size.
            if (!moved || next.Inset is not null) Hover();
            var at = hover ?? ToPlan(World(mouse));
            var area = moved && placed is { } drawn && Math.Max(drawn.Width, drawn.Height) >= PocketForms.LeastSize ? drawn : new Rect2(at.X - next.Width / 2, at.Y - next.Length / 2, next.Width, next.Length);
            var middle = (Math.Round(area.X + area.Width / 2, 3), Math.Round(area.Y + area.Height / 2, 3));
            (placed, keepsView) = (area, true);
            Run(next.Inset is { } inset ? new AddShape(inset, (Math.Round(at.X, 3), Math.Round(at.Y, 3))) : new AddPocket(next.Form, Math.Max(PocketForms.LeastSize, area.Width), Math.Max(PocketForms.LeastSize, area.Height), middle, next.IsFilled ? AreaUse.FilledShape : AreaUse.Cutout));
            (placing, placed, hover, prepared) = (null, null, null, null);
            guides.Clear();
            PlacingChanged?.Invoke();
        }
        // Dabs with the brush count without a move.
        if (ended == Drag.Paint)
        {
            var points = stroke!.Count == 1 ? stroke.Append(stroke[0] + new Vector(.01, 0)) : stroke;
            Paint(points.ToList());
        }
        else if (ended == Drag.Measure) MeasureChanged?.Invoke();
        else if (ended == Drag.Straighten && !moved && nearEven is { } uneven && uneven.Index < scene!.Parts.Count)
        {
            nearEven = null;
            Edit(uneven.Index, uneven.Option.Changed);
        }
        else if (ended == Drag.Straighten && !moved && nearOption is { } chosen && chosen.Index < scene!.Parts.Count)
        {
            if (chosen.Index != Selected)
            {
                SelectGrab(0);
                session.Select(chosen.Index);
            }
            nearOption = null;
            var chosenPart = scene.Parts[chosen.Index].Part;
            Run(chosenPart.Item.IsDrawn ? new EditOutline(ShapeFitter.WithLine(chosenPart.Shape.Outline, chosen.Option.From, chosen.Option.To, isFilled: true)) : new DrawStraightLine(chosen.Option.From, chosen.Option.To, IsFilled: true));
        }
        else if (ended == Drag.Straighten && !moved && nearSide is { } near && near.Index < scene!.Parts.Count)
        {
            if (near.Index != Selected)
            {
                SelectGrab(0);
                session.Select(near.Index);
            }
            Run(nearLine is { } line && line.Index == near.Index ? new DeleteStraightLine(line.Line) : new Straighten(session.Project.Items[near.Index].Straight ^ near.Side));
        }
        else if (ended == Drag.Straighten)
        {
            (nearSide, nearOption, nearEven) = (null, null, null);
            // The size of a pocket is that of its edge, so lines become a part of it.
            if (drawnLine is { } drawn) Run(scene!.Parts[Selected].Part is { Item.IsDrawn: true } pocket && drawn.Cut >= 0 ? new EditOutline(ShapeFitter.WithLine(pocket.Shape.Outline, drawn.From, drawn.To)) : new DrawStraightLine(drawn.From, drawn.To, Reach: LineReach));
            drawnLine = null;
        }
        else if (ended is Drag.CornerMove && !moved && spot?.Even is { } sharp) Edit(spot.Part.Index, sharp.Changed);
        else if (ended == Drag.Merge)
        {
            if (!moved) session.Merge(mergeWith);
        }
        else if (!moved) (corners, draft, bin, captioned, cut) = (null, null, null, null, null);
        else if (ended == Drag.Cut && scene!.Model.Split is { } split && cut is { } held)
            Run(new ChangeSplit(Project.Split with { Mode = SplitMode.Own, Cuts = split.Cuts.Select((c, i) => i == held.Cut ? c with { At = held.At } : c).ToArray() }));
        else if (ended == Drag.Caption) Run(new ChangeBlock(captioned!));
        else if (ended == Drag.Bin) Run(new ResizeBin(bin!.Value));
        else if (ended == Drag.Resize) Run(new ChangeItem(draft!, IsAlone: true));
        else if (ended == Drag.Corner) Run(new ChangeTrace(session.Project.Trace with { Corners = corners! }));
        else if (ended is Drag.Pull or Drag.EdgeMove or Drag.CornerMove)
        {
            if (edited is { } changed) Run(new EditOutline(changed));
            spot = null;
        }
        else if (ended is Drag.Item or Drag.Turn or Drag.Grab or Drag.GrabEnd && draft is not null) Run(new ChangeItem(draft!));
        InvalidateVisual();
    }

    void Run(PrintCraft3D.Commands.ICommand command) => Waiting.For(() =>
    {
        // Without a change, no new scene comes that would take the place of the draft.
        if (session.Execute(command).Outcome == PrintCraft3D.Commands.CommandOutcome.Cancelled) (corners, draft, stroke, bin, edited, changedShape, captioned, cut, keepsView) = (null, null, null, null, null, null, null, null, false);
    });

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (drag == Drag.None) (nearSide, nearLine, nearOption, nearEven, spot, hover, wall) = (null, null, null, null, null, null, null);
        if (drag == Drag.None) guides.Clear();
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control && mode != StageMode.Photo && HasBrush) Brush += e.Delta > 0 ? 1 : -1;
        else if (mode == StageMode.Solid) camera.Zoom(e.Delta > 0 ? 1.12 : 1 / 1.12);
        else Zoom(e.Delta > 0 ? 1.15 : 1 / 1.15, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
        var by = e.Key switch { Key.Left => new Vector(-step, 0), Key.Right => new Vector(step, 0), Key.Up => new Vector(0, step), Key.Down => new Vector(0, -step), _ => new Vector() };
        if (e.Key == Key.Escape && (drag != Drag.None || placing is not null)) Cancel();
        else if (e.Key == Key.Delete && drag == Drag.None && tool == TraceTool.Edit)
        {
            // Only the corner, never the whole tool.
            if (spot is { Corner: >= 0 } over && OutlineEdits.CornerRemoved(over.Part.Shape.Outline, over.Corner) is var without && !ReferenceEquals(without, over.Part.Shape.Outline)) Edit(over.Part.Index, without);
        }
        else if (e.Key == Key.Delete && drag == Drag.None) session.Execute(new DeleteItem());
        else if (by.Length > 0 && CanMove && drag == Drag.None && session.Document.SelectedItem is { } item) session.Execute(new ChangeItem(item with { X = item.X + by.X, Y = item.Y + by.Y }));
        else return;
        e.Handled = true;
    }

    // ---- Drawing

    Brush Color(string key) => (Brush)FindResource(key);
    static Brush Clear(Brush brush, double opacity)
    {
        var clear = brush.CloneCurrentValue();
        clear.Opacity = opacity;
        return clear;
    }

    /// <summary>Slanted lines, for material that stays.</summary>
    static Brush Hatch(Brush color, bool isStrong)
    {
        const double step = 7;
        var line = new GeometryDrawing(null, new(Clear(color, isStrong ? .85 : .55), 1.4), new LineGeometry(new(0, 0), new(0, step)));
        var ground = new GeometryDrawing(Clear(color, isStrong ? .3 : .14), null, new RectangleGeometry(new(0, 0, step, step)));
        return new DrawingBrush(new DrawingGroup { Children = { ground, line } })
        {
            TileMode = TileMode.Tile, Viewport = new(0, 0, step, step), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new(0, 0, step, step), ViewboxUnits = BrushMappingMode.Absolute, Transform = new RotateTransform(45)
        };
    }

    protected override void OnRender(DrawingContext d)
    {
        // In 3D, the block is seen through it.
        d.DrawRectangle(mode == StageMode.Solid ? Brushes.Transparent : Color("CanvasSurface"), null, new(0, 0, ActualWidth, ActualHeight));
        if (scene is null || ActualWidth < 1) return;
        if (mode == StageMode.Photo) DrawPhoto(d);
        else if (mode == StageMode.Trace) DrawSheet(d);
        else if (mode == StageMode.Layout) DrawLayout(d);
        else DrawOverSolid(d);
    }

    void DrawPhoto(DrawingContext d)
    {
        if (scene!.Photo is not { } photo) return;
        var frame = new Rect(Screen(new()), Screen(new(photo.PixelWidth, photo.PixelHeight)));
        d.DrawImage(photo, frame);
        var (accent, places) = (Color("Accent"), Enumerable.Range(0, 4).Select(CornerAt).ToArray());
        var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(frame), TraceScene.Area(new[] { places.Select(p => (p.X, p.Y)).ToList() }));
        d.DrawGeometry(new SolidColorBrush(System.Windows.Media.Color.FromArgb(110, 0, 0, 0)), null, outside);
        for (int i = 0; i < 4; i++) d.DrawLine(new(accent, 2), places[i], places[(i + 1) % 4]);
        foreach (var place in places) DrawKnob(d, place, accent);
        if (drag != Drag.Corner) return;
        // The place under the mouse, enlarged, beside it.
        const double radius = 74, larger = 5;
        var at = places[corner];
        var middle = new Point(at.X + (at.X < ActualWidth / 2 ? 1 : -1) * (radius + 26), at.Y + (at.Y < ActualHeight / 2 ? 1 : -1) * (radius + 26));
        d.PushClip(new EllipseGeometry(middle, radius, radius));
        d.DrawRectangle(Color("CanvasSurface"), null, new(middle.X - radius, middle.Y - radius, 2 * radius, 2 * radius));
        d.DrawImage(photo, new(middle.X + (frame.X - at.X) * larger, middle.Y + (frame.Y - at.Y) * larger, frame.Width * larger, frame.Height * larger));
        foreach (int other in new[] { (corner + 1) % 4, (corner + 3) % 4 }) d.DrawLine(new(accent, 1.5), middle, middle + (places[other] - at) * larger);
        d.Pop();
        d.DrawEllipse(null, new(accent, 2), middle, radius, radius);
    }

    void DrawSheet(DrawingContext d)
    {
        var paper = Project.Trace.Paper;
        var frame = new Rect(Screen(new(0, paper.Height)), Screen(new(paper.Width, 0)));
        if (scene!.Sheet is { } sheet) d.DrawImage(sheet, frame);
        else d.DrawRectangle(Color("GroundSurface"), new(Color("Edge"), 1), frame);
        var (accent, matrix) = (Color("Accent"), new MatrixTransform(ToScreen()));
        for (int i = 0; i < scene.Parts.Count; i++)
        {
            var (part, isSelected) = (scene.Parts[i], i == Selected);
            // Pockets that were drawn are where they are beside the next tool in the block.
            if (part.Part.Item.IsDrawn)
            {
                if (part.Opening is null) continue;
                var place = isSelected || draft is not null && Together.Moving(Project, Selected).Contains(i) ? Dragged(i) : new();
                place.Append(SheetPlace(i));
                d.DrawGeometry(part.Part.Item.IsFilled ? Hatch(accent, isSelected) : Clear(accent, isSelected ? .3 : .1), new(accent, isSelected ? 2.2 : 1.3), Seen(part.Edges, place));
                if (isSelected && tool == TraceTool.Select && !part.Part.Item.IsFilled) for (int k = 0; k < Item!.Grabs.Count; k++) DrawGrab(d, Item, Item.Grabs[k], k == Grab);
                var middle = place.Transform(new Point(part.Opening.Bounds.X + part.Opening.Bounds.Width / 2, part.Opening.Bounds.Y + part.Opening.Bounds.Height / 2));
                if (!part.Opening.IsEmpty()) Label(d, part.Part.Item.Name, Screen(middle), isSelected);
                continue;
            }
            var item = isSelected ? Item! : part.Part.Item;
            var shape = part.Seen.Clone();
            shape.Transform = matrix;
            var line = new Pen(item.IsUsed ? accent : Brushes.Gray, isSelected ? 2.5 : 1.6);
            if (item.IsUsed && part.Room is not null && !(isSelected && changedShape is not null))
            {
                var room = part.Room.Clone();
                room.Transform = matrix;
                d.DrawGeometry(null, new(new SolidColorBrush(GrabColor), 1.2) { DashStyle = DashStyles.Dash }, room);
            }
            if (!item.IsUsed) line.DashStyle = DashStyles.Dash;
            d.DrawGeometry(!item.IsUsed ? null : item.IsFilled ? Hatch(accent, isSelected) : Clear(accent, isSelected && changedShape is null ? .3 : .13), line, shape);
            if (item is { IsUsed: true, IsFilled: false })
                for (int k = 0; k < item.Grabs.Count; k++) DrawGrab(d, item, item.Grabs[k], isSelected && k == Grab && tool == TraceTool.Select);
            Label(d, item.Name, Screen(new(part.Seen.Bounds.X + part.Seen.Bounds.Width / 2, part.Seen.Bounds.Y)) + new Vector(0, 13), isSelected);
        }
        DrawTool(d);
        if (placing is not null || Item is { IsDrawn: true }) DrawControls(d, default);
    }

    /// <summary>What the tools for changing edges show. It is the same on the photo, in the layout and in 3D.</summary>
    void DrawTool(DrawingContext d)
    {
        if (placing is not null) return;
        var (accent, orange) = (Color("Accent"), new SolidColorBrush(GrabColor));
        if (changedShape is not null) d.DrawGeometry(Clear(orange, .28), new(orange, 2.5), Seen(changedShape));
        if (stroke is not null)
        {
            var pen = new Pen(Clear(tool == TraceTool.Add ? accent : Color("DangerText"), .55), brush * Scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var path = new StreamGeometry();
            using (var c = path.Open())
            {
                c.BeginFigure(Screen(stroke[0]), false, false);
                c.PolyLineTo(stroke.Select(Screen).ToList(), true, true);
            }
            d.DrawGeometry(null, pen, path);
            if (straightFrom is { } from && from < stroke.Count - 1) Label(d, $"{units.Format(Math.Round((stroke[^1] - stroke[from]).Length, 1))} {units.Label()} straight, {units.Format(brush)} {units.Label()} wide", mouse + new Vector(0, 28 + brush / 2 * Scale), true);
        }
        if (tool == TraceTool.Edit) DrawSpots(d);
        if (tool == TraceTool.Straighten && drawnLine is null) DrawOptions(d);
        if (tool == TraceTool.Straighten)
            foreach (var part in Editable.Where(p => p.Item.StraightLines.Count > 0))
                foreach (var end in PlainOf(part).Ends) DrawKnob(d, OnScreen(end, part), orange, 5);
        if (drawnLine is { } drawn)
        {
            var part = scene!.Parts[Selected].Part;
            bool isGood = drawn.Cut >= 0;
            foreach (var (from, to, isMet) in squares)
            {
                d.DrawLine(new(isMet ? orange : accent, isMet ? 2.2 : 1.5) { DashStyle = DashStyles.Dash }, Screen(from), Screen(to));
                if (isMet) Label(d, "In line with an edge", Screen(to) + new Vector(0, -10), false);
            }
            var line = new Pen(isGood ? orange : Color("DangerText"), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawLine(line, OnScreen(drawn.From, part), OnScreen(drawn.To, part));
            string size = $"{units.Format(Outlines.Length(drawn.From, drawn.To))} {units.Label()}";
            Label(d, !isGood ? "Draw from one place at the edge to another" : drawn.Cut < .3 ? size : $"{size}  ·  cuts {units.Format(drawn.Cut)} {units.Label()} into the tool", mouse + new Vector(0, 28), true);
        }
        else if (tool == TraceTool.Straighten && nearLine is { } over && over.Index < scene!.Parts.Count && over.Line < scene.Parts[over.Index].Part.Item.StraightLines.Count)
        {
            var part = scene.Parts[over.Index].Part;
            var path = StraightPaths.Of(part.Item.StraightLines).First(p => over.Line < p.First + p.Count);
            for (int i = path.First; i < path.First + path.Count; i++)
            {
                var (from, to) = LineOnScreen(part, i);
                d.DrawLine(new(orange, 3) { DashStyle = DashStyles.Dot }, from, to);
            }
            Label(d, path.Count > 1 ? "Click to delete these lines, or drag from an end to go on" : "Click to delete this line, or drag from an end to go on", mouse + new Vector(0, 28), true);
        }
        else if (tool == TraceTool.Straighten && nearEven is { } even && even.Index < scene!.Parts.Count)
        {
            var part = scene.Parts[even.Index].Part;
            DrawChange(part, even.Option.Changed, even.Option.Line);
            Label(d, even.Option.IsCorner ? "Click for a sharp corner" : $"Click to make this edge even  ·  up to {units.Format(even.Option.Off)} {units.Label()} off", mouse + new Vector(0, 28), true);
        }
        else if (tool == TraceTool.Straighten && nearOption is { } choice && choice.Index < scene!.Parts.Count)
        {
            var (part, option) = (scene.Parts[choice.Index].Part, choice.Option);
            DrawChange(part, ShapeFitter.WithLine(part.Shape.Outline, option.From, option.To, isFilled: true), new[] { option.From, option.To });
            Label(d, $"Click to go straight here  ·  {units.Format(Outlines.Length(option.From, option.To))} {units.Label()}", mouse + new Vector(0, 28), true);
        }
        else if (tool == TraceTool.Straighten && nearSide is { } near && near.Index < scene!.Parts.Count)
        {
            var part = scene.Parts[near.Index].Part;
            bool isStraight = part.Item.Straight.HasFlag(near.Side);
            var line = ShapeFitter.StraightSide(part.Shape.Outline, near.Side, TurnOf(part)).ConvertAll(q => OnScreen(q, part));
            var pen = new Pen(orange, 3) { DashStyle = isStraight ? DashStyles.Dot : DashStyles.Solid, LineJoin = PenLineJoin.Round };
            for (int i = 0; i + 1 < line.Count; i++) d.DrawLine(pen, line[i], line[i + 1]);
            Label(d, isStraight ? "Click to follow the tool again" : "Click for all of this side, or drag a line", mouse + new Vector(0, 28), true);
        }
        if (tool == TraceTool.Measure && measure is { } known)
        {
            var (from, to) = (Screen(known.From), Screen(known.To));
            DrawTicks(d, from, to, orange);
            Label(d, $"{units.Format((known.To - known.From).Length)} {units.Label()}", from + (to - from) / 2 + new Vector(0, 18), true);
        }
        if (IsMouseOver && tool is TraceTool.Add or TraceTool.Erase)
        {
            double radius = brush / 2 * Scale;
            d.DrawEllipse(null, new(tool == TraceTool.Erase ? Color("DangerText") : accent, 1.5), mouse, radius, radius);
        }

        // The edge as it would be, and what is added or taken away.
        void DrawChange(TracedPart part, Outline changed, IReadOnlyList<(double X, double Y)> line)
        {
            d.DrawGeometry(Clear(orange, .35), null, Seen(Shown(new[] { part.Shape.Outline, changed }, part)));
            for (int i = 0; i + 1 < line.Count; i++) d.DrawLine(new(orange, 3.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, OnScreen(line[i], part), OnScreen(line[i + 1], part));
        }
    }

    static void DrawTicks(DrawingContext d, Point from, Point to, Brush color)
    {
        var pen = new Pen(color, 2);
        var across = to - from;
        across = across.Length < 1 ? new(0, 7) : new Vector(-across.Y, across.X) / across.Length * 7;
        d.DrawLine(pen, from, to);
        foreach (var end in new[] { from, to }) d.DrawLine(pen, end - across, end + across);
    }

    /// <summary>The corners of the selected tool and of the one under the mouse, and what a drag would move.</summary>
    void DrawSpots(DrawingContext d)
    {
        var (accent, orange, choice) = (Color("Accent"), new SolidColorBrush(GrabColor), new SolidColorBrush(OptionColor));
        bool isEditing = drag is Drag.EdgeMove or Drag.CornerMove or Drag.Pull;
        if (!isEditing)
            foreach (var part in Editable.Where(p => p.Index == Selected || p.Index == spot?.Part.Index))
            {
                var outline = part.Shape.Outline;
                d.DrawGeometry(null, new(accent, 1.6), Seen(Shown(new[] { outline }, part)));
                foreach (int corner in OutlineEdits.CornersOf(outline)) DrawSquare(d, OnScreen(outline[corner], part), accent, 3.5);
                foreach (var even in EvenOf(part).Where(e => e.IsCorner)) DrawKnob(d, EvenMark(even, part), choice, 4);
            }
        foreach (var (from, to) in guides) d.DrawLine(new(orange, 1.6) { DashStyle = DashStyles.Dash }, Screen(from), Screen(to));
        if (isEditing)
        {
            if (hasMoved) Label(d, edited is null ? "The edge cannot go there" : drag == Drag.EdgeMove ? $"{(editBy > 0 ? "+" : "")}{units.Format(editBy)} {units.Label()}" : $"{units.Format(editBy)} {units.Label()}", mouse + new Vector(0, 28), true);
            return;
        }
        if (spot is not { } held || !IsMouseOver) return;
        string text;
        if (held.Corner >= 0)
        {
            DrawSquare(d, OnScreen(held.Part.Shape.Outline[held.Corner], held.Part), orange, 5.5);
            text = "Drag this corner  ·  Delete takes it away";
        }
        else if (held.Even is { } even)
        {
            var line = even.Line.Select(q => OnScreen(q, held.Part)).ToList();
            for (int i = 0; i + 1 < line.Count; i++) d.DrawLine(new(orange, 3), line[i], line[i + 1]);
            text = "Click for a sharp corner, or drag it";
        }
        else if (held.Edge is { } edge)
        {
            d.DrawLine(new(orange, 4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, OnScreen(edge.From, held.Part), OnScreen(edge.To, held.Part));
            text = "Drag this edge  ·  with Shift for a new corner";
        }
        else
        {
            d.DrawEllipse(null, new(orange, 1.5), OnScreen(held.At, held.Part), Reach * Scale, Reach * Scale);
            text = "Drag this curve";
        }
        Label(d, text, mouse + new Vector(0, 28), true);
    }

    /// <summary>The room that others keep free around them, while something is moved or added there, and the thinnest wall.</summary>
    void DrawWalls(DrawingContext d)
    {
        bool isShown = placing is not null && (drag == Drag.Place || IsMouseOver) || drag is Drag.Item or Drag.Resize or Drag.Turn && hasMoved;
        if (!isShown || zone.Count == 0) return;
        var (orange, gap) = (new SolidColorBrush(GrabColor), Project.Block.Wall);
        d.DrawGeometry(Clear(orange, .16), new(Clear(orange, .7), 1), Seen(zone, Frame));
        if (wall is not { Width: > .02 } thinnest) return;
        bool isMet = Math.Abs(thinnest.Width - gap) < .03;
        var color = isMet ? orange : thinnest.Width < Math.Min(1, gap) - .01 ? Color("DangerText") : Color("MutedText");
        var (from, to) = (PlanScreen(new(thinnest.From.X, thinnest.From.Y)), PlanScreen(new(thinnest.To.X, thinnest.To.Y)));
        DrawTicks(d, from, to, color);
        var across = to - from;
        across = across.Length < 1 ? new(0, 1) : new Vector(-across.Y, across.X) / across.Length;
        Label(d, $"{units.Format(Math.Round(thinnest.Width, 2))} {units.Label()} wall{(isMet ? "" : thinnest.Width < Math.Min(1, gap) - .01 ? ", too thin" : "")}", from + (to - from) / 2 + across * (Math.Abs(across.X) > .7 ? 52 : 22), isMet);
    }

    static readonly Color GrabColor = System.Windows.Media.Color.FromRgb(232, 140, 40);
    /// <summary>Of lines that can be chosen.</summary>
    static readonly Color OptionColor = System.Windows.Media.Color.FromRgb(200, 30, 95);

    void DrawGrab(DrawingContext d, TracedItem item, FingerGrab grab, bool isSelected)
    {
        var (from, to) = Line(grab, item);
        double width = grab.Width * Larger(item) * Scale;
        var shape = new LineGeometry(Screen(from), Screen(to) + new Vector(.01, 0)).GetWidenedPathGeometry(new(Brushes.Black, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        var line = new Pen(new SolidColorBrush(GrabColor), isSelected ? 2.2 : 1.2);
        // Shallow at the edge.
        if (grab.Kind == GrabKind.Scoop) line.DashStyle = DashStyles.Dot;
        d.DrawGeometry(new SolidColorBrush(GrabColor) { Opacity = isSelected ? .42 : .24 }, line, shape.GetOutlinedPathGeometry());
        if (!isSelected || grab.Kind != GrabKind.Bar) return;
        DrawKnob(d, Screen(from), line.Brush);
        DrawKnob(d, Screen(to), line.Brush);
    }

    /// <summary>How far a cutout that belongs to the selected one is from where it was before the drag.</summary>
    Matrix Dragged(int i)
    {
        var place = new Matrix();
        if (draft is null || Selected >= scene!.Parts.Count) return place;
        var selected = scene.Parts[Selected].Part.Item;
        var (old, now) = (PocketForms.SizeOf(selected), PocketForms.SizeOf(draft));
        if (selected.IsDrawn && (old.Width != now.Width || old.Height != now.Height))
        {
            // Others stay while one pocket of them is resized.
            if (i != Selected) return place;
            place.Translate(-selected.X, -selected.Y);
            place.Rotate(-selected.Turn);
            place.Scale(now.Width / old.Width, now.Height / old.Height);
            place.Rotate(selected.Turn);
            place.Translate(draft.X, draft.Y);
            return place;
        }
        place.RotateAt(draft.Turn - selected.Turn, selected.X, selected.Y);
        place.Translate(draft.X - selected.X, draft.Y - selected.Y);
        return place;
    }

    /// <summary>What can be dragged on the upper side of the finished block, and what is dragged now.</summary>
    void DrawOverSolid(DrawingContext d)
    {
        if (isApart || BinArea is not { Width: > 0 } area) return;
        DrawCuts(d);
        var accent = Color("Accent");
        if (Selected < scene!.Parts.Count)
            foreach (int i in Together.Moving(Project, Selected).Where(i => scene.Parts[i].Edges.Count > 0))
                d.DrawGeometry(scene.Parts[i].Part.Item.IsFilled ? Hatch(accent, true) : draft is null ? null : Clear(accent, .35), new(accent, 2.2), Seen(scene.Parts[i].Edges, Dragged(i)));
        if (drag == Drag.Bin)
        {
            d.DrawGeometry(null, new(new SolidColorBrush(GrabColor), 2.5), Seen(new[] { Bin.Outline(Project.Block, area) }));
            Label(d, $"{units.Format(area.Width)} × {units.Format(area.Height)} {units.Label()}", mouse + new Vector(0, 26), true);
        }
        DrawCaption(d);
        DrawTool(d);
        DrawControls(d, area);
    }

    /// <summary>The caption where it is dragged. In 3D it is seen on the block otherwise.</summary>
    void DrawCaption(DrawingContext d)
    {
        var caption = captioned is { } block ? session.Models.Caption(block, scene!.Model.Area) : scene!.Model.Caption;
        if (caption is null || mode == StageMode.Solid && captioned is null) return;
        d.DrawGeometry(captioned is null ? Color("Text") : new SolidColorBrush(GrabColor), null, Seen(caption.Letters));
        if (captioned is not null || IsMouseOver && drag == Drag.None && IsOnCaption(World(mouse))) d.DrawGeometry(null, new(Color("Accent"), 1.2) { DashStyle = DashStyles.Dash }, Seen(new[] { caption.Frame }));
        if (captioned is not null) Label(d, caption.At == 0 ? $"{caption.Side} edge, in the middle" : $"{caption.Side} edge, {units.Format(Math.Abs(caption.At))} {units.Label()} from the middle", mouse + new Vector(0, 28), true);
    }

    /// <summary>Handles, guides, and what is about to be added.</summary>
    void DrawControls(DrawingContext d, Rect2 area)
    {
        var (accent, muted) = (Color("Accent"), Color("MutedText"));
        if (placing is null && tool != TraceTool.Select) return;
        DrawWalls(d);
        if (area.Width > 0) foreach (var (_, at) in BinHandles()) DrawSquare(d, at, muted, 3.5);
        foreach (var (from, to) in guides) d.DrawLine(new(new SolidColorBrush(GrabColor), 2) { DashStyle = DashStyles.Dash }, Screen(from), Screen(to));
        if (placing is not null)
        {
            if (!IsMouseOver && drag != Drag.Place) return;
            d.DrawGeometry(Clear(accent, drag == Drag.Place ? .35 : .15), new(accent, 2) { DashStyle = drag == Drag.Place ? DashStyles.Solid : DashStyles.Dash }, Seen(Coming(), Frame));
            Label(d, placed is { } drawn ? $"{units.Format(drawn.Width)} × {units.Format(drawn.Height)} {units.Label()}" : placing.Inset is not null ? "Click where it goes" : "Drag from corner to corner, or click for this size", mouse + new Vector(0, 28), true);
            return;
        }
        foreach (var (_, at) in Handles()) DrawSquare(d, at, accent, 4.5);
        if (drag == Drag.Resize && draft is not null)
        {
            var size = PocketForms.SizeOf(draft);
            Label(d, $"{units.Format(size.Width)} × {units.Format(size.Height)} {units.Label()}", mouse + new Vector(0, 26), true);
        }
        if (TurnKnob() is not { } knob || Item is not { } turned) return;
        d.DrawLine(new(Clear(accent, .6), 1) { DashStyle = DashStyles.Dash }, PlanScreen(new(turned.X, turned.Y)), knob);
        DrawKnob(d, knob, accent);
        if (drag == Drag.Turn) Label(d, $"{turned.Turn:0}°", knob + new Vector(0, -20), true);
    }

    void DrawLayout(DrawingContext d)
    {
        var (area, block) = (BinArea, Project.Block);
        var (accent, muted) = (Color("Accent"), Color("MutedText"));
        bool isOnPhoto = false;
        if (PhotoPlace() is { } photo)
        {
            isOnPhoto = true;
            photo.Append(ToScreen());
            d.PushTransform(new MatrixTransform(photo));
            d.DrawImage(scene!.Sheet!, new(0, 0, Project.Trace.Paper.Width, Project.Trace.Paper.Height));
            d.Pop();
        }
        if (area.Width > 0)
        {
            var frame = new Rect(Screen(new(area.X, area.Bottom)), Screen(new(area.Right, area.Y)));
            double radius = Math.Min(block.CornerRadius, Math.Min(area.Width, area.Height) * .45) * Scale;
            d.DrawRoundedRectangle(isOnPhoto ? null : Color("PanelSurface"), isOnPhoto ? new(new SolidColorBrush(GrabColor), 2.5) : new(Color("StrongEdge"), 1.5), frame, radius, radius);
            Label(d, $"{units.Format(area.Width)} × {units.Format(area.Height)} × {units.Format(scene!.Model.Height)} {units.Label()}", new(frame.X + frame.Width / 2, frame.Bottom + 16), false);
        }
        // Merged things are drawn as the one cutout that they are, and the selected one last, so it can be seen over others.
        foreach (var unit in Together.Units(scene!.Model.Project, Enumerable.Range(0, scene!.Parts.Count).Where(i => scene.Parts[i] is { Opening: not null, Part.Item.IsFilled: false })).OrderBy(u => u.Contains(Selected)))
        {
            // A filled area that is dragged leaves its cutout where it is.
            bool isSelected = unit.Contains(Selected);
            Matrix Move(int i) => isSelected ? Dragged(i) : new();
            System.Windows.Media.Geometry Shape(int i)
            {
                var place = Move(i);
                place.Append(ToScreen());
                var own = scene.Parts[i].Opening!.Clone();
                own.Transform = new MatrixTransform(place);
                return own;
            }
            var shape = unit.Select(Shape).Aggregate((a, b) => new CombinedGeometry(GeometryCombineMode.Union, a, b));
            d.DrawGeometry(isSelected ? Clear(accent, .3) : isOnPhoto ? Clear(Color("CanvasSurface"), .3) : Color("CanvasSurface"), new(isSelected ? accent : isOnPhoto ? Color("CanvasSurface") : muted, isSelected ? 2.2 : 1.3), shape);
            // The tool itself, so its clearance can be seen.
            foreach (int i in unit.Where(i => scene.Parts[i].Part.Item is { IsDrawn: false, Clearance: > 0 } && !(i == Selected && changedShape is not null)))
            {
                var place = InBlock(scene.Parts[i].Part);
                place.Append(Move(i));
                d.DrawGeometry(null, new(Clear(isSelected ? accent : isOnPhoto ? Color("CanvasSurface") : muted, .75), 1), Seen(new[] { scene.Parts[i].Part.Shape.Outline }, place));
            }
            foreach (int i in unit.Where(i => scene.Parts[i].Part.Item.Joins is null)) Label(d, scene.Parts[i].Part.Item.Name, Screen(Move(i).Transform(new Point(scene.Parts[i].Part.Item.X, scene.Parts[i].Part.Item.Y))), i == Selected);
        }
        // The material that stays is drawn over the cutouts that it fills.
        var moving = Selected < scene.Parts.Count ? Together.Moving(scene.Model.Project, Selected) : Array.Empty<int>();
        foreach (int i in Enumerable.Range(0, scene.Parts.Count).Where(i => scene.Parts[i] is { Opening: not null, Part.Item.IsFilled: true }).OrderBy(i => i == Selected))
        {
            var (part, place) = (scene.Parts[i], moving.Contains(i) ? Dragged(i) : new());
            d.DrawGeometry(Hatch(i == Selected ? accent : muted, i == Selected), new(i == Selected ? accent : muted, i == Selected ? 2.2 : 1.3), Seen(part.Edges, place));
            Label(d, part.Part.Item.Name, Screen(place.Transform(new Point(part.Part.Item.X, part.Part.Item.Y))), i == Selected);
        }
        DrawCuts(d);
        DrawCaption(d);
        DrawTool(d);
        DrawControls(d, area);
    }

    static void DrawSquare(DrawingContext d, Point at, Brush color, double half) => d.DrawRectangle(Brushes.White, new(color, 1.8), new(at.X - half, at.Y - half, 2 * half, 2 * half));
    static void DrawKnob(DrawingContext d, Point at, Brush color, double radius = Knob) => d.DrawEllipse(Brushes.White, new(color, radius < Knob ? 1.8 : 2.5), at, radius, radius);

    void Label(DrawingContext d, string text, Point at, bool isStrong)
    {
        var letters = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new("Segoe UI"), FontStyles.Normal, isStrong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), 12, Color("Text"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var frame = new Rect(at.X - letters.Width / 2 - 6, at.Y - letters.Height / 2 - 2, letters.Width + 12, letters.Height + 4);
        // What goes with the mouse stays readable at the edges of the view.
        if (isStrong) (frame.X, frame.Y) = (Math.Clamp(frame.X, 2, Math.Max(2, ActualWidth - frame.Width - 2)), Math.Clamp(frame.Y, 2, Math.Max(2, ActualHeight - frame.Height - 2)));
        d.DrawRoundedRectangle(Clear(Color("PanelSurface"), .85), null, frame, 4, 4);
        d.DrawText(letters, new(frame.X + 6, frame.Y + 2));
    }
}

/// <summary>Something to add where the user draws it: a simple form in any size, or a finished shape.</summary>
/// <param name="Width">The size for a click without a drag.</param>
/// <param name="IsFilled">The material stays there, instead of being cut out.</param>
sealed record Placement(PocketForm Form, double Width, double Length, TracedInset? Inset = null, bool IsFilled = false);

/// <summary>Shows a waiting mouse pointer while something takes a moment.</summary>
static class Waiting
{
    public static void For(Action work)
    {
        Mouse.OverrideCursor = Cursors.Wait;
        try { work(); }
        finally { Mouse.OverrideCursor = null; }
    }
}
