using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Clips;

/// <summary>Changes the joints between neighboring bins. Null for none.</summary>
public sealed record SetClips(WallClips? Clips) : ICommand;

/// <summary>Puts a ring around the bottom of every bin. Null for none.</summary>
public sealed record SetBaseRing(double? Height) : ICommand;

public sealed class ClipsFeature : IFeature<OrganizerDocument>, ICommandHandler<SetClips, OrganizerDocument>, ICommandHandler<SetBaseRing, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<SetClips>(this).Handle<SetBaseRing>(this);

    public CommandResult Handle(SetBaseRing command, OrganizerDocument document)
    {
        var project = document.Project;
        // The floor goes back to what it was, unless it was changed since.
        double before = project.BaseRing is { } old && Math.Abs(project.Floor - old.LeastFloor) < 1e-6 ? old.FloorBefore : project.Floor;
        project.Floor = before;
        project.BaseRing = command.Height is { } height ? BinRing.Limited(new(height, before)) : null;
        if (project.BaseRing is not { } ring) return CommandResult.Applied("Base rings removed.");
        project.Floor = Math.Max(before, ring.LeastFloor);
        return CommandResult.Applied("Every bin has a base ring, which is a separate part.");
    }

    public CommandResult Handle(SetClips command, OrganizerDocument document)
    {
        var project = document.Project;
        project.Clips = WallClips.Limited(command.Clips);
        if (project.Clips is null) return CommandResult.Applied("Joints removed.");
        int count = ClipPlaces.Find(project).Count, magnets = BinJoints.Magnets(project);
        if (magnets > 0) return CommandResult.Applied($"The bins have pockets for {magnets} magnets.");
        return CommandResult.Applied(count > 0 ? $"{count} joint(s) hold neighboring bins together." : $"No place for a joint: neighbors need a free, straight stretch of wall{(project.Clips.Kind == BinJointKind.Clips ? " and equal heights" : "")}.");
    }
}
