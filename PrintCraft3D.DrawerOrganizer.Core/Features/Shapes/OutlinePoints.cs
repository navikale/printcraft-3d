using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Shapes;

/// <summary>Removes a point of the selected bin's or the drawer's custom outline.</summary>
public sealed record DeleteOutlinePoint(bool OfDrawer, int Point) : ICommand;

public sealed class OutlinePointsFeature : IFeature<OrganizerDocument>, ICommandHandler<DeleteOutlinePoint, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(DeleteOutlinePoint command, OrganizerDocument document)
    {
        var points = OutlinePoints.Of(document, command.OfDrawer);
        if (command.Point < 0 || command.Point >= points.Count) return CommandResult.Cancelled();
        if (points.Count <= 3) return CommandResult.Cancelled("An outline needs at least three points.");
        points.RemoveAt(command.Point);
        if (command.OfDrawer)
            return Outlines.IsSimple(points) ? DrawerShapesFeature.Change(document, p => OutlinePoints.SetDrawer(p, points)) : CommandResult.Cancelled("The outline would cross itself without this point.");
        var before = document.Snapshot();
        if (OutlinePoints.SetBin(document.Project, document.SelectedBin!, points)) return CommandResult.Done;
        document.Project = ProjectJson.Restore(before);
        return CommandResult.Cancelled("The bin would not fit without this point.");
    }
}

/// <summary>The points of custom outlines, in drawer coordinates.</summary>
public static class OutlinePoints
{
    /// <returns>The points, or an empty list if the outline is not a custom one.</returns>
    public static Outline Of(OrganizerDocument document, bool ofDrawer)
    {
        var project = document.Project;
        if (ofDrawer) return project.DrawerShape is { Kind: ShapeKind.Custom } drawer ? drawer.Outline(project.DrawerWidth, project.DrawerDepth) : new();
        return document.SelectedBin is { IsShaped: true, Shape: { Kind: ShapeKind.Custom } shape } bin ? Outlines.Translate(shape.Outline(bin.Width, bin.Depth), bin.X, bin.Y) : new();
    }

    internal static void SetDrawer(OrganizerProject project, Outline points) =>
        project.DrawerShape = FootprintShape.FromPoints(points, new(0, 0, project.DrawerWidth, project.DrawerDepth));

    /// <summary>Gives the bin the outline and the bounds that belong to it.</summary>
    /// <returns>False if the bin does not fit that way. It has to be restored then.</returns>
    internal static bool SetBin(OrganizerProject project, Bin bin, Outline points)
    {
        if (!Outlines.IsSimple(points)) return false;
        var bounds = Polygons.Bounds(points);
        if (Math.Min(bounds.Width, bounds.Height) < project.MinimumBinSize) return false;
        bin.Shape = FootprintShape.FromPoints(points, bounds);
        DrawerFitter.SetBounds(bin, bounds);
        PartitionJoins.Refit(project, bin);
        return DrawerFitter.Fits(project, bin);
    }
}

/// <summary>Dragging a point of a custom outline.</summary>
public sealed class OutlinePointGesture : IGesture
{
    const double SnapReach = 1.5;
    readonly OrganizerDocument document;
    readonly Outline points;
    readonly int point;
    readonly string before;

    /// <param name="insert">Add a new point after the given one and drag that.</param>
    public OutlinePointGesture(OrganizerDocument document, bool ofDrawer, int point, bool insert)
    {
        (this.document, OfDrawer, this.point, before) = (document, ofDrawer, point, document.Snapshot());
        points = OutlinePoints.Of(document, ofDrawer);
        if (!insert) return;
        var (a, b) = (points[point], points[(point + 1) % points.Count]);
        points.Insert(++this.point, ((a.X + b.X) / 2, (a.Y + b.Y) / 2));
    }

    public bool OfDrawer { get; }

    public void MoveTo(double x, double y)
    {
        var project = document.Project;
        if (project.Snap)
        {
            // Lining up with the neighbors makes right angles easy.
            var neighbors = new[] { points[(point + points.Count - 1) % points.Count], points[(point + 1) % points.Count] };
            x = neighbors.Select(q => q.X).Where(v => Math.Abs(v - x) < SnapReach).DefaultIfEmpty(Math.Round(x, 1)).First();
            y = neighbors.Select(q => q.Y).Where(v => Math.Abs(v - y) < SnapReach).DefaultIfEmpty(Math.Round(y, 1)).First();
        }
        if (OfDrawer) (x, y) = (Math.Clamp(x, 0, project.DrawerWidth), Math.Clamp(y, 0, project.DrawerDepth));
        var old = points[point];
        points[point] = (x, y);
        if (OfDrawer)
        {
            if (Outlines.IsSimple(points)) OutlinePoints.SetDrawer(project, points);
            else points[point] = old;
            return;
        }
        var last = document.Snapshot();
        if (OutlinePoints.SetBin(project, document.SelectedBin!, points)) return;
        document.Project = ProjectJson.Restore(last);
        points[point] = old;
    }

    public string? Complete()
    {
        string? message = null;
        if (OfDrawer)
        {
            var result = DrawerShapesFeature.Change(document, _ => { });
            if (result.Outcome != CommandOutcome.Applied) document.Project = ProjectJson.Restore(before);
            message = result.Message;
        }
        document.RecordIfChanged(before);
        return message;
    }

    public void Cancel() => document.Project = ProjectJson.Restore(before);
}
