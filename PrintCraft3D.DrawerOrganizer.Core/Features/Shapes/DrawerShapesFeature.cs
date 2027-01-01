using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Shapes;

/// <summary>Gives the drawer another shape within its width and depth.</summary>
public sealed record SetDrawerShape(ShapeKind Kind) : ICommand;
/// <summary>Changes the sizes of the drawer's shape.</summary>
public sealed record EditDrawerShape(ShapeEdit Edit) : ICommand;
/// <summary>Turns the shape counter-clockwise by 90°. Width and depth of the drawer stay.</summary>
public sealed record TurnDrawerShape : ICommand;
/// <summary>Mirrors the shape left to right, or front to back.</summary>
public sealed record FlipDrawerShape(bool Sideways) : ICommand;
/// <summary>Uses an outline, in millimeters, for the drawer.</summary>
public sealed record ImportDrawerOutline(IReadOnlyList<(double X, double Y)> Outline) : ICommand;
/// <summary>Chooses whether a new grid cuts bins to the drawer's outline or leaves them out.</summary>
public sealed record SetGridTrimming(bool Trim) : ICommand;

public sealed class DrawerShapesFeature : IFeature<OrganizerDocument>,
    ICommandHandler<SetDrawerShape, OrganizerDocument>, ICommandHandler<EditDrawerShape, OrganizerDocument>, ICommandHandler<TurnDrawerShape, OrganizerDocument>,
    ICommandHandler<FlipDrawerShape, OrganizerDocument>, ICommandHandler<ImportDrawerOutline, OrganizerDocument>, ICommandHandler<SetGridTrimming, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<SetDrawerShape>(this).Handle<EditDrawerShape>(this)
        .Handle<TurnDrawerShape>(this).Handle<FlipDrawerShape>(this).Handle<ImportDrawerOutline>(this).Handle<SetGridTrimming>(this);

    /// <summary>Changes the drawer and fits the bins to it, or takes the change back if none would be left.</summary>
    public static CommandResult Change(OrganizerDocument document, Action<OrganizerProject> change)
    {
        var before = document.Snapshot();
        var project = document.Project;
        var outlines = project.Bins.ToDictionary(b => b, b => BinOutlines.Sharp(b, project));
        change(project);
        project.Normalize();
        if (DrawerArea.Of(project).Usable.Count >= 3)
        {
            var result = DrawerFitter.Refit(project, outlines);
            if (project.Bins.Count > 0) return CommandResult.Applied($"Drawer updated. {result}");
        }
        document.Project = ProjectJson.Restore(before);
        return CommandResult.Rejected("No bin would fit in that drawer with the current clearances. The previous drawer was kept.");
    }

    public CommandResult Handle(SetDrawerShape command, OrganizerDocument document) => Change(document, p => p.DrawerShape = command.Kind switch
    {
        ShapeKind.Rectangle or ShapeKind.Drawer => null,
        ShapeKind.Custom => CustomOutline.OfDrawer(p),
        _ => FootprintShape.Preset(command.Kind, p.DrawerWidth, p.DrawerDepth)
    });

    public CommandResult Handle(EditDrawerShape command, OrganizerDocument document) => Change(document, p => p.DrawerShape = p.DrawerShape is { } shape ? command.Edit.ApplyTo(shape) : null);
    public CommandResult Handle(TurnDrawerShape command, OrganizerDocument document) => Change(document, p => p.DrawerShape = p.DrawerShape?.Turned());
    public CommandResult Handle(FlipDrawerShape command, OrganizerDocument document) => Change(document, p => p.DrawerShape = p.DrawerShape?.Flipped(command.Sideways));

    public CommandResult Handle(ImportDrawerOutline command, OrganizerDocument document)
    {
        var outline = Outlines.Clean(command.Outline, .005);
        if (!Outlines.IsSimple(outline)) return CommandResult.Rejected("The outline in that file crosses itself, so it cannot be a drawer.");
        var bounds = Polygons.Bounds(outline);
        return Change(document, p => (p.DrawerWidth, p.DrawerDepth, p.DrawerShape) = (bounds.Width, bounds.Height, FootprintShape.FromPoints(outline, bounds)));
    }

    public CommandResult Handle(SetGridTrimming command, OrganizerDocument document)
    {
        document.Project.TrimGrid = command.Trim;
        return CommandResult.Done;
    }
}
