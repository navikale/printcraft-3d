using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.ResizeBins;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.MoveBins;

/// <summary>Moves the selected bin a little towards a side, or moves only its edge on that side.</summary>
public sealed record NudgeBin(BinEdge Direction, double Amount, bool Resize) : ICommand;

public sealed class NudgeBinFeature : IFeature<OrganizerDocument>, ICommandHandler<NudgeBin, OrganizerDocument>
{
    readonly BinResizers resizers;
    public NudgeBinFeature(BinResizers resizers) => this.resizers = resizers;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(NudgeBin command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } bin) return CommandResult.Done;
        var project = document.Project;
        double distance = command.Direction.IsLow() ? -command.Amount : command.Amount;
        if (command.Resize)
        {
            var before = document.Snapshot();
            resizers.Resize(project, bin, ResizeStep.Start(bin, command.Direction), distance);
            ProportionLock.Follow(bin, command.Direction);
            project.Normalize();
            if (project.HasShapes && !LayoutRules.IsValid(project))
            {
                document.Project = ProjectJson.Restore(before);
                return CommandResult.Cancelled("The selected bin cannot be resized further in that direction.");
            }
            return CommandResult.Done;
        }

        bool sideways = command.Direction.Axis() == LayoutAxis.X;
        double x = bin.X + (sideways ? distance : 0), y = bin.Y + (sideways ? 0 : distance);
        if (!Footprints.IsInBounds(project, bin, x, y)) return CommandResult.Cancelled("The selected bin cannot move beyond the drawer edge.");
        var obstacles = Footprints.ObstaclesFor(project, bin);
        if (!Footprints.Conflicts(project, bin, x, y, obstacles))
        {
            bin.MoveTo(x, y);
            return CommandResult.Done;
        }
        if (DropPlanner.Find(project, bin, x, y, exact: true) is not { } plan)
            return CommandResult.Cancelled("No legal position is available in that direction while preserving the fixed gap.");
        foreach (var (moved, spot) in plan) moved.MoveTo(spot.X, spot.Y);
        return CommandResult.Done;
    }
}
