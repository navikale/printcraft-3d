using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Shapes;

namespace PrintCraft3D.DrawerOrganizer.Features.BlockedAreas;

/// <summary>Adds a place that bins must keep free, in the back left corner of the drawer.</summary>
public sealed record AddBlockedArea(BlockedKind Kind) : ICommand;

/// <summary>Changes a blocked area. Values left out stay as they are.</summary>
public sealed record SetBlockedArea(int Index, double? X = null, double? Y = null, double? Width = null, double? Depth = null, double? Clearance = null) : ICommand;

public sealed record DeleteBlockedArea(int Index) : ICommand;

public sealed class BlockedAreasFeature : IFeature<OrganizerDocument>,
    ICommandHandler<AddBlockedArea, OrganizerDocument>, ICommandHandler<SetBlockedArea, OrganizerDocument>, ICommandHandler<DeleteBlockedArea, OrganizerDocument>
{
    const double Size = 12, Clearance = 1;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<AddBlockedArea>(this).Handle<SetBlockedArea>(this).Handle<DeleteBlockedArea>(this);

    public CommandResult Handle(AddBlockedArea command, OrganizerDocument document) =>
        DrawerShapesFeature.Change(document, p => p.BlockedAreas.Add(new(command.Kind, 0, p.DrawerDepth - Size, Size, Size, Clearance)));

    public CommandResult Handle(SetBlockedArea command, OrganizerDocument document)
    {
        if (command.Index < 0 || command.Index >= document.Project.BlockedAreas.Count) return CommandResult.Done;
        return DrawerShapesFeature.Change(document, p =>
        {
            var a = p.BlockedAreas[command.Index];
            p.BlockedAreas[command.Index] = a with { X = command.X ?? a.X, Y = command.Y ?? a.Y, Width = command.Width ?? a.Width, Depth = command.Depth ?? a.Depth, Clearance = command.Clearance ?? a.Clearance };
        });
    }

    public CommandResult Handle(DeleteBlockedArea command, OrganizerDocument document)
    {
        if (command.Index >= 0 && command.Index < document.Project.BlockedAreas.Count) document.Project.BlockedAreas.RemoveAt(command.Index);
        return CommandResult.Done;
    }
}
