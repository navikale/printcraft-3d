using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Spacing;

/// <summary>Changes the gap between bins and spreads them again.</summary>
public sealed record SetGap(double? Gap) : ICommand;

/// <summary>Corrects spacing, clearances and small alignment errors of all bins.</summary>
public sealed record RepairLayout : ICommand;

public sealed class SpacingFeature : IFeature<OrganizerDocument>, ICommandHandler<SetGap, OrganizerDocument>, ICommandHandler<RepairLayout, OrganizerDocument>
{
    const double RepairReach = 1.5;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<SetGap>(this).Handle<RepairLayout>(this);

    public CommandResult Handle(SetGap command, OrganizerDocument document)
    {
        var changed = document.Project.Copy();
        changed.Gap = Math.Max(0, command.Gap ?? changed.Gap);
        if (SpacingFitter.FitSpacing(changed) is not { } fitted) return CommandResult.Rejected("The gap cannot fit the current bins in this drawer.");
        document.Project = fitted;
        return CommandResult.Applied("Gap updated; aligned bins were resized and reflowed to fit the drawer.");
    }

    public CommandResult Handle(RepairLayout command, OrganizerDocument document)
    {
        document.Project = SpacingFitter.FitClearances(document.Project, WallInsets.Of(document.Project)) ?? document.Project;
        if (Repair(document.Project.Copy()) is not { } repaired)
            return CommandResult.Applied("Repair could not fit every bin with the current drawer size, gap, and clearances. Only the wall clearances were applied.");
        document.Project = repaired;
        return CommandResult.Applied("All bins were checked. Small spacing, clearance, and shared-edge errors were repaired.");
    }

    static OrganizerProject? Repair(OrganizerProject project)
    {
        if (!RepairMergedBins(project)) return null;
        // A second pass settles the perpendicular rows after the first
        // pass has corrected the side-by-side bands.
        for (int pass = 0; pass < 2; pass++)
        {
            RowAligner.Align(project);
            if (SpacingFitter.FitSpacing(project) is not { } fitted) return null;
            project = fitted;
        }
        return RepairMergedBins(project) && LayoutRules.IsValid(project, LayoutRules.ExactTolerance) ? project : null;
    }

    static bool RepairMergedBins(OrganizerProject project) => project.Bins.Where(b => b.IsComposite).All(b => BinSnapper.Repair(project, b, RepairReach));
}
