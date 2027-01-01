using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Moves an edge of a bin out to the nearest boundary.</summary>
public sealed record ExpandBin(int Index, BinEdge Edge) : ICommand;

public sealed class ExpandBinFeature : IFeature<OrganizerDocument>, ICommandHandler<ExpandBin, OrganizerDocument>
{
    const int SearchSteps = 30;
    readonly BinResizers resizers;
    public ExpandBinFeature(BinResizers resizers) => this.resizers = resizers;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(ExpandBin command, OrganizerDocument document)
    {
        double legal = 0, tooFar = command.Edge.Axis().DrawerSize(document.Project), tolerance = LayoutRules.SearchTolerance(document.Project);
        var best = document.Project;
        for (int i = 0; i < SearchSteps; i++)
        {
            double distance = (legal + tooFar) / 2;
            var attempt = document.Project.Copy();
            var bin = attempt.Bins[command.Index];
            resizers.Resize(attempt, bin, ResizeStep.Start(bin, command.Edge), command.Edge.IsLow() ? -distance : distance);
            ProportionLock.Follow(bin, command.Edge);
            attempt.Normalize();
            if (LayoutRules.IsValid(attempt, tolerance)) (legal, best) = (distance, attempt);
            else tooFar = distance;
        }
        if (legal < .05) return CommandResult.Cancelled("There is no available space on that side to expand this bin.");
        document.Project = best;
        return CommandResult.Applied($"{best.Bins[command.Index].Name} expanded to the nearest available boundary on that side.");
    }
}
