using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Drawer;

/// <summary>Changes the drawer's inside size. Values left out stay as they are.</summary>
public sealed record ResizeDrawer(double? Width = null, double? Depth = null) : ICommand;

/// <summary>Changes the walls, floor and corners of every bin. Values left out stay as they are.</summary>
public sealed record SetPrintGeometry(double? Wall = null, double? Floor = null, double? Radius = null) : ICommand;

public sealed class DrawerFeature : IFeature<OrganizerDocument>, ICommandHandler<ResizeDrawer, OrganizerDocument>, ICommandHandler<SetPrintGeometry, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<ResizeDrawer>(this).Handle<SetPrintGeometry>(this);

    public CommandResult Handle(ResizeDrawer command, OrganizerDocument document)
    {
        var project = document.Project;
        var resized = project.Copy();
        (resized.DrawerWidth, resized.DrawerDepth) = (Math.Clamp(command.Width ?? project.DrawerWidth, 25, 2000), Math.Clamp(command.Depth ?? project.DrawerDepth, 25, 2000));
        if ((resized.DrawerWidth, resized.DrawerDepth) == (project.DrawerWidth, project.DrawerDepth)) return CommandResult.Done;
        if (SpacingFitter.FitSize(resized, project, out bool isShared) is { } fitted)
        {
            document.Project = fitted;
            return CommandResult.Applied(isShared ? "Drawer resized. All bins were resized along with it, with the same gaps and clearances." : "Drawer resized. The bins along its walls were resized to fit.");
        }
        if (project.HasShapedDrawer || project.BlockedAreas.Count > 0 || project.Bins.Any(b => b.FollowsDrawer))
            return DrawerShapesFeature.Change(document, p => (p.DrawerWidth, p.DrawerDepth) = (command.Width ?? p.DrawerWidth, command.Depth ?? p.DrawerDepth));
        return CommandResult.Rejected("The bins do not fit into a drawer of that size, even if all get smaller. The previous size was kept.");
    }

    public CommandResult Handle(SetPrintGeometry command, OrganizerDocument document)
    {
        var project = document.Project;
        var before = document.Snapshot();
        project.Wall = command.Wall ?? project.Wall;
        project.Floor = command.Floor ?? project.Floor;
        project.Radius = command.Radius ?? project.Radius;
        if (project.Bins.All(b => BinOutlines.IsPrintable(b, project, b.X, b.Y))) return CommandResult.Done;
        document.Project = ProjectJson.Restore(before);
        return CommandResult.Rejected("A shaped bin is too narrow for walls of that thickness. The previous values were kept.");
    }
}
