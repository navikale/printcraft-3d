using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Shapes;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Replaces the settings of the selected thing.</summary>
/// <param name="IsAlone">True to leave what is merged with it where it is.</param>
public sealed record ChangeItem(TracedItem Item, bool IsAlone = false) : ICommand;
/// <summary>Gives all pockets the depth of the selected one.</summary>
public sealed record UseForAll : ICommand;
/// <summary>Pulls the edge of the selected thing.</summary>
/// <param name="From">In millimeters on the sheet, on the edge as it is cut.</param>
/// <param name="Reach">How far along the edge the pull can be felt.</param>
public sealed record PullEdge((double X, double Y) From, (double X, double Y) To, double Reach) : ICommand;
/// <summary>Gives the selected thing another edge, which was changed by hand.</summary>
/// <param name="Outline">In millimeters on the sheet, as it is cut.</param>
/// <param name="Holes">Null to keep them.</param>
public sealed record EditOutline(Outline Outline, IReadOnlyList<Outline>? Holes = null) : ICommand;
/// <summary>Takes small steps and bumps from all straight edges of the selected thing.</summary>
public sealed record EvenEdges : ICommand;
/// <summary>Picks the sides of the selected thing that go straight across.</summary>
/// <param name="Turn">In degrees. Null to keep it, or to take what suits the thing if no side was straight yet.</param>
public sealed record Straighten(StraightSides Sides, double? Turn = null) : ICommand;
/// <summary>Lets the edge of the selected thing follow a line between two places, in millimeters on the sheet.</summary>
/// <param name="IsFilled">For one of <see cref="StraightOptions"/>: only adds to the thing, with square corners.</param>
/// <param name="Reach">So close to a free end of another line, in millimeters, both meet in a corner.</param>
public sealed record DrawStraightLine((double X, double Y) From, (double X, double Y) To, bool IsFilled = false, double Reach = 2) : ICommand;
/// <summary>Deletes one of the drawn lines of the selected thing with those that it is joined to, or without a number all of them, and its straight sides.</summary>
public sealed record DeleteStraightLine(int? Index = null) : ICommand;
/// <summary>Adds room for fingers to the selected thing: across its middle, or at a place on the sheet.</summary>
public sealed record AddGrab(GrabKind Kind, (double X, double Y)? At = null) : ICommand;
/// <summary>Adds a pocket of a simple form that is not in the photo.</summary>
/// <param name="At">Where its middle goes. Null for a free place beside the others.</param>
public sealed record AddPocket(PocketForm Form, double Width, double Length, (double X, double Y)? At = null, AreaUse Use = AreaUse.Cutout) : ICommand;
/// <summary>Adds walls across cutouts, where the material stays.</summary>
/// <param name="Areas">In the plane of the block.</param>
public sealed record AddWalls(IReadOnlyList<Outline> Areas) : ICommand;
/// <summary>Adds the pockets of a finished inset, such as one from the library. Several are merged, so they keep their places to each other.</summary>
public sealed record AddShape(TracedInset Inset, (double X, double Y)? At = null) : ICommand;
/// <summary>Forgets what was decided where the selected cutout overlaps others.</summary>
public sealed record Separate : ICommand;
public sealed record DuplicateItem : ICommand;
/// <summary>Deletes a drawn or copied pocket, and leaves out a thing from the photo.</summary>
public sealed record DeleteItem : ICommand;
public sealed record ArrangeItems(bool IsAsOnPaper = false) : ICommand;
public sealed record ChangeBlock(TraceBlock Block) : ICommand;
/// <summary>Turns the bin by 90° with all cutouts and the caption.</summary>
public sealed record RotateLayout(bool IsLeft) : ICommand;
/// <summary>Drags the edges of the bin somewhere, while the cutouts stay in place.</summary>
public sealed record ResizeBin(Rect2 Area) : ICommand;

public sealed class ItemsFeature : IFeature<TraceDocument>, ICommandHandler<ChangeItem, TraceDocument>, ICommandHandler<UseForAll, TraceDocument>, ICommandHandler<PullEdge, TraceDocument>, ICommandHandler<EditOutline, TraceDocument>, ICommandHandler<EvenEdges, TraceDocument>, ICommandHandler<Straighten, TraceDocument>, ICommandHandler<DrawStraightLine, TraceDocument>, ICommandHandler<DeleteStraightLine, TraceDocument>, ICommandHandler<AddGrab, TraceDocument>,
    ICommandHandler<AddPocket, TraceDocument>, ICommandHandler<AddWalls, TraceDocument>, ICommandHandler<AddShape, TraceDocument>, ICommandHandler<Separate, TraceDocument>, ICommandHandler<DuplicateItem, TraceDocument>, ICommandHandler<DeleteItem, TraceDocument>, ICommandHandler<ArrangeItems, TraceDocument>, ICommandHandler<ChangeBlock, TraceDocument>, ICommandHandler<ResizeBin, TraceDocument>, ICommandHandler<RotateLayout, TraceDocument>
{
    readonly TraceModelBuilder models;
    readonly Arranger arranger;
    public ItemsFeature(TraceModelBuilder models, Arranger arranger) => (this.models, this.arranger) = (models, arranger);

    public void Register(CommandDispatcher<TraceDocument> commands) => commands.Handle<ChangeItem>(this).Handle<UseForAll>(this).Handle<PullEdge>(this).Handle<EditOutline>(this).Handle<EvenEdges>(this).Handle<Straighten>(this).Handle<DrawStraightLine>(this).Handle<DeleteStraightLine>(this).Handle<AddGrab>(this)
        .Handle<AddPocket>(this).Handle<AddWalls>(this).Handle<AddShape>(this).Handle<Separate>(this).Handle<DuplicateItem>(this).Handle<DeleteItem>(this).Handle<ArrangeItems>(this).Handle<ChangeBlock>(this).Handle<ResizeBin>(this).Handle<RotateLayout>(this);

    static readonly CommandResult Nothing = CommandResult.Cancelled("Select a tool first.");

    static CommandResult Set(TraceDocument document, Func<TracedItem, TracedItem> change)
    {
        if (document.SelectedItem is null) return Nothing;
        document.Project = document.Project with { Items = document.Project.Items.Select((item, i) => i == document.Selected ? change(item) : item).ToArray() };
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeItem command, TraceDocument document)
    {
        if (document.SelectedItem is null) return Nothing;
        var item = command.Item;
        // What was filled and is cut out now is a cutout of its own, until it is decided what happens where it overlaps others.
        if (document.SelectedItem.IsFilled && !item.IsFilled) item = item with { Group = 0, YieldsTo = Array.Empty<int>() };
        document.Project = command.IsAlone ? document.Project with { Items = document.Project.Items.Select((t, i) => i == document.Selected ? item : t).ToArray() } : Together.Changed(document.Project, document.Selected, item);
        return CommandResult.Done;
    }

    public CommandResult Handle(RotateLayout command, TraceDocument document)
    {
        if (document.Project.Items.Count == 0) return CommandResult.Cancelled("There is nothing in the layout yet.");
        for (int i = 0; i < (command.IsLeft ? 1 : 3); i++) document.Project = TurnedLeft(document.Project);
        return CommandResult.Applied($"Turned the box with everything in it to the {(command.IsLeft ? "left" : "right")}.");
    }

    static TraceProject TurnedLeft(TraceProject project)
    {
        var block = project.Block;
        // Places along the edges count to the right and up, which is the other way around where an edge comes from the left or the right.
        var (side, at) = block.CaptionSide switch
        {
            CaptionSide.Back => (CaptionSide.Left, block.CaptionAt), CaptionSide.Left => (CaptionSide.Front, -block.CaptionAt), CaptionSide.Front => (CaptionSide.Right, block.CaptionAt), _ => (CaptionSide.Back, -block.CaptionAt)
        };
        return project with
        {
            Block = block with { Width = block.Depth, Depth = block.Width, CaptionSide = side, CaptionAt = at },
            Items = project.Items.Select(i => i with { X = -i.Y, Y = i.X, Turn = i.Turn + 90 }).ToArray(),
            Split = project.Split with { Cuts = project.Split.Cuts.Select(c => c.IsUpright ? new BoxCut(false, c.At, -c.Beside) : new BoxCut(true, -c.At, c.Beside)).ToArray() }
        };
    }

    public CommandResult Handle(Separate command, TraceDocument document)
    {
        if (document.SelectedItem is null) return Nothing;
        document.Project = Together.Separated(document.Project, document.Selected);
        return CommandResult.Done;
    }

    public CommandResult Handle(UseForAll command, TraceDocument document)
    {
        if (document.SelectedItem is not { } own) return Nothing;
        document.Project = document.Project with { Items = document.Project.Items.Select(i => i with { Depth = own.Depth }).ToArray() };
        return CommandResult.Applied("All pockets have the same depth now.");
    }

    public CommandResult Handle(PullEdge command, TraceDocument document) => Reshape(document, (item, old, camera) => ShapeFitter.Edited(item, OutlineEdits.Pulled(old.Outline, command.From, command.To, command.Reach), old.Holes, camera));

    public CommandResult Handle(EditOutline command, TraceDocument document)
    {
        if (document.SelectedItem is null) return Nothing;
        if (command.Outline.Count == 0) return CommandResult.Cancelled("Paint over a cutout or its edge to change it.");
        if (command.Outline.Count < 3 || Polygons.Area(command.Outline) < 4) return CommandResult.Cancelled("Nothing would be left of this cutout.");
        return Reshape(document, (item, old, camera) => ShapeFitter.Edited(item, command.Outline, command.Holes ?? old.Holes, camera));
    }

    public CommandResult Handle(EvenEdges command, TraceDocument document)
    {
        if (document.SelectedItem is not { } item) return Nothing;
        var outline = ShapeFitter.Fit(item, models.Camera(document.Project, document.Photo)).Outline;
        var even = OutlineEdits.Evened(outline, item.Straight != 0 ? item.StraightTurn : item.IsDrawn ? 0 : ShapeFitter.StraightTurn(outline), out int count);
        if (count == 0) return CommandResult.Cancelled("All straight edges are even already. Pick Straighten to choose other lines.");
        Handle(new EditOutline(even), document);
        return CommandResult.Applied(count == 1 ? "Straightened 1 uneven edge." : $"Straightened {count} uneven edges.");
    }

    public CommandResult Handle(Straighten command, TraceDocument document) => Reshape(document, (item, old, _) => item with { Straight = command.Sides, StraightTurn = command.Turn ?? (item.Straight != 0 ? item.StraightTurn : item.IsDrawn ? 0 : ShapeFitter.StraightTurn(old.Outline)) });

    public CommandResult Handle(DrawStraightLine command, TraceDocument document)
    {
        var camera = models.Camera(document.Project, document.Photo);
        if (document.SelectedItem is not { } selected) return Nothing;
        if (StraightPaths.With(ShapeFitter.WithoutLines(selected, camera), selected, command.From, command.To, command.Reach, command.IsFilled, camera) is not { } drawn) return CommandResult.Cancelled("Draw the line from one place at the edge of the tool to another.");
        return Reshape(document, (_, _, _) => drawn.Item);
    }

    public CommandResult Handle(DeleteStraightLine command, TraceDocument document) => Reshape(document, (item, _, _) => command.Index is { } index ? item with { StraightLines = StraightPaths.Without(item.StraightLines, index) } : item with { StraightLines = Array.Empty<StraightLine>(), Straight = StraightSides.None });

    /// <summary>Changes the shape of the selected thing.</summary>
    CommandResult Reshape(TraceDocument document, Func<TracedItem, FittedShape, Imaging.CameraPose?, TracedItem> change)
    {
        var camera = models.Camera(document.Project, document.Photo);
        return Set(document, item =>
        {
            var old = ShapeFitter.Fit(item, camera);
            var changed = change(item, old, camera);
            // New corners can move the middle, but what was there stays where it is.
            var middle = ShapeFitter.Fit(changed, camera).Middle;
            var by = Snapping.Turned(((middle.X - old.Middle.X) * (item.IsMirrored ? -1 : 1), middle.Y - old.Middle.Y), item.Turn);
            return changed with { X = item.X + by.X, Y = item.Y + by.Y };
        });
    }

    public CommandResult Handle(AddGrab command, TraceDocument document)
    {
        if (document.SelectedItem is not { } item) return Nothing;
        if (item.Grabs.Count >= TracedInset.MostGrabs) return CommandResult.Cancelled("There are too many finger grabs already.");
        var camera = models.Camera(document.Project, document.Photo);
        var outline = ShapeFitter.Fit(item, camera).Outline;
        var grab = FingerGrabs.Across(outline) with { Kind = command.Kind };
        if (command.Kind != GrabKind.Bar) grab = grab with { Width = 22, X = Side(grab, 1).X, Y = Side(grab, 1).Y };
        // A second one goes to the other side, or further along.
        if (command.At is null && item.Grabs.Any(g => Outlines.Length(ShapeFitter.Corrected((g.X, g.Y), item, camera), (grab.X, grab.Y)) < 5))
        {
            double a = (grab.Angle - 90) * Math.PI / 180;
            grab = command.Kind != GrabKind.Bar ? grab with { X = Side(FingerGrabs.Across(outline), -1).X, Y = Side(FingerGrabs.Across(outline), -1).Y } : grab with { X = grab.X + 1.4 * grab.Width * Math.Cos(a), Y = grab.Y + 1.4 * grab.Width * Math.Sin(a) };
        }
        if (command.At is { } at) grab = grab with { X = at.X, Y = at.Y };
        grab = TraceModelBuilder.Moved(grab, ShapeFitter.Seen((grab.X, grab.Y), item, camera));
        return Set(document, i => i with { Grabs = i.Grabs.Append(grab).ToArray() });

        // Where the edge of the thing is, at one end of a bar across it.
        static (double X, double Y) Side(FingerGrab bar, int side)
        {
            double a = bar.Angle * Math.PI / 180, way = side * (bar.Length / 2 - 13);
            return (Math.Round(bar.X + way * Math.Cos(a), 2), Math.Round(bar.Y + way * Math.Sin(a), 2));
        }
    }

    public CommandResult Handle(AddPocket command, TraceDocument document)
    {
        return Add(document, new[] { Drawn(command.Use == AreaUse.Cutout ? "Pocket" : "Filled area", TracedInset.ToPoints(PocketForms.Outline(command.Form, command.Width, command.Length))) with { Form = command.Form, Use = command.Use, X = command.At?.X ?? 0, Y = command.At?.Y ?? 0 } }, command.Use == AreaUse.Cutout ? "Pocket added." : "Filled area added. The material stays there.", command.At is not null);
    }

    public CommandResult Handle(AddWalls command, TraceDocument document)
    {
        if (command.Areas.Count == 0) return CommandResult.Cancelled("Nothing would be filled there.");
        return Add(document, command.Areas.Select(o =>
        {
            var area = Polygons.Bounds(o);
            return Drawn("Wall", TracedInset.ToPoints(o)) with { Use = AreaUse.FilledShape, X = Math.Round(area.X + area.Width / 2, 3), Y = Math.Round(area.Y + area.Height / 2, 3) };
        }).ToList(), "Wall added. Move it with Select, or delete it under Tool.", true);
    }

    static TracedItem Drawn(string name, IReadOnlyList<double> edge) => new() { Name = name, IsDrawn = true, Edge = edge, Style = ShapeStyle.Traced, IsExact = true, Smoothing = 0, GapWidth = 0 };

    public CommandResult Handle(AddShape command, TraceDocument document)
    {
        if (TracedInset.Limited(command.Inset) is not { } inset) return CommandResult.Cancelled("There is no usable shape in it.");
        int group = inset.Pockets.Count > 1 ? document.Project.Items.Select(i => i.Group).Append(0).Max() + 1 : 0;
        var all = Polygons.Bounds(inset.Pockets.SelectMany(p => p.Outline).ToList());
        var (byX, byY) = command.At is { } at ? (at.X - all.X - all.Width / 2, at.Y - all.Y - all.Height / 2) : (0, 0);
        return Add(document, inset.Pockets.Select(p =>
        {
            var area = Polygons.Bounds(p.Outline);
            var item = Drawn(p.Name.Length > 0 ? p.Name : inset.Name, p.Points);
            return item with { Holes = p.Holes, Kept = p.Kept, Grabs = p.Grabs, IsExact = p.Clearance == 0, Depth = p.Depth > 0 ? p.Depth : item.Depth, X = area.X + area.Width / 2 + byX, Y = area.Y + area.Height / 2 + byY, Group = group };
        }).ToList(), $"{inset.Name} added.", command.At is not null);
    }

    public CommandResult Handle(DuplicateItem command, TraceDocument document)
    {
        if (document.SelectedItem is not { } item) return Nothing;
        // The copy keeps the shape as it is now, and does not follow the photo.
        var part = TraceModelBuilder.Part(document.Project, document.Selected, models.Camera(document.Project, document.Photo));
        return Add(document, new[] { item with { Id = 0, Group = 0, YieldsTo = Array.Empty<int>(), IsDrawn = true, IsUsed = true, Style = ShapeStyle.Traced, IsSymmetric = false, Edge = TracedInset.ToPoints(part.Shape.Outline), Holes = part.Shape.Holes.Select(TracedInset.ToPoints).ToArray(), Grabs = part.OnSheet.Grabs, Smoothing = 0, GapWidth = 0 } }, "Copy added.");
    }

    CommandResult Add(TraceDocument document, IReadOnlyList<TracedItem> added, string message, bool isPlaced = false)
    {
        int first = document.Project.Items.Count;
        if (first + added.Count > TracedInset.MostPockets) return CommandResult.Cancelled($"There can be no more than {TracedInset.MostPockets} pockets.");
        document.Project = document.Project with { Items = document.Project.Items.Concat(added).ToArray() };
        document.Selected = first;
        document.Settle();
        if (!isPlaced) document.Project = arranger.Beside(document.Project, document.Photo, Enumerable.Range(first, added.Count).ToList());
        return CommandResult.Applied(message);
    }

    public CommandResult Handle(DeleteItem command, TraceDocument document)
    {
        if (document.SelectedItem is not { } item) return Nothing;
        // Tracing would find it again.
        if (!item.IsDrawn) return Set(document, i => i with { IsUsed = !i.IsUsed });
        document.Project = document.Project with { Items = document.Project.Items.Where((_, i) => i != document.Selected).ToArray() };
        return CommandResult.Applied("Pocket deleted.");
    }

    public CommandResult Handle(ArrangeItems command, TraceDocument document)
    {
        document.Project = command.IsAsOnPaper ? arranger.AsOnPaper(document.Project, document.Photo) : arranger.Arranged(document.Project, document.Photo);
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeBlock command, TraceDocument document)
    {
        var (before, camera) = (document.Project.Block, models.Camera(document.Project, document.Photo));
        document.Project = Bin.Changed(document.Project, command.Block, camera);
        // A side that followed the cutouts has nothing to follow.
        Rect2 old = new(-Old(before.Width, command.Block.Width) / 2, -Old(before.Depth, command.Block.Depth) / 2, Old(before.Width, command.Block.Width), Old(before.Depth, command.Block.Depth));
        document.Project = Bin.Followed(document.Project, old, camera);
        return CommandResult.Done;
    }

    public CommandResult Handle(ResizeBin command, TraceDocument document)
    {
        var (before, area) = (document.Project.Block, command.Area);
        double x = area.X + area.Width / 2, y = area.Y + area.Height / 2, width = Old(before.Width, area.Width), depth = Old(before.Depth, area.Height);
        document.Project = Bin.Sized(document.Project, area);
        Rect2 old = new(before.Width > 0 ? -width / 2 - x : -width / 2, before.Depth > 0 ? -depth / 2 - y : -depth / 2, width, depth);
        document.Project = Bin.Followed(document.Project, old, models.Camera(document.Project, document.Photo));
        return CommandResult.Done;
    }

    static double Old(double before, double now) => before > 0 ? before : now;
}
