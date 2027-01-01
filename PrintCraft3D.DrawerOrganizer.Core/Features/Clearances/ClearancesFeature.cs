using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Clearances;

/// <summary>Sets the free space along one drawer wall, or along all of them.</summary>
public sealed record SetClearance(BinEdge Side, double? Value, bool SameForAllSides) : ICommand;

/// <summary>Lets each drawer wall have its own clearance, starting from the current ones.</summary>
public sealed record SeparateClearances : ICommand;

public sealed class ClearancesFeature : IFeature<OrganizerDocument>, ICommandHandler<SetClearance, OrganizerDocument>, ICommandHandler<SeparateClearances, OrganizerDocument>
{
    readonly IUnitPreferences units;
    public ClearancesFeature(IUnitPreferences units) => this.units = units;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<SetClearance>(this).Handle<SeparateClearances>(this);

    public CommandResult Handle(SetClearance command, OrganizerDocument document)
    {
        double value = Math.Max(0, command.Value ?? Clearance.Of(document.Project, command.Side));
        var changed = document.Project.Copy();
        if (command.SameForAllSides)
        {
            foreach (var side in Enum.GetValues<BinEdge>()) Clearance.Set(changed, side, value);
            (changed.Clearance, changed.SameClearanceForAllSides) = (0, true);
        }
        else
        {
            Separate(changed);
            Clearance.Set(changed, command.Side, value);
        }
        if (SpacingFitter.FitClearances(changed, WallInsets.Of(document.Project)) is not { } fitted)
            return CommandResult.Cancelled(alert: new("Clearance does not fit",
                $"A clearance of {units.Format(value)} {units.Label()} leaves too little room for the bins along the drawer walls. The previous clearance was kept."));
        document.Project = fitted;
        return CommandResult.Applied("Clearance updated; the bins along the drawer walls were resized to fit.");
    }

    public CommandResult Handle(SeparateClearances command, OrganizerDocument document)
    {
        var previous = WallInsets.Of(document.Project);
        Separate(document.Project);
        document.Project = SpacingFitter.FitClearances(document.Project, previous) ?? document.Project;
        return CommandResult.Done;
    }

    static void Separate(OrganizerProject project)
    {
        foreach (var side in Enum.GetValues<BinEdge>()) Clearance.Set(project, side, Clearance.Displayed(project, side));
        (project.Clearance, project.SameClearanceForAllSides) = (0, false);
    }
}

public static class Clearance
{
    static double? Stored(OrganizerProject project, BinEdge side) => side switch
    {
        BinEdge.Left => project.ClearanceLeft,
        BinEdge.Right => project.ClearanceRight,
        BinEdge.Front => project.ClearanceFront,
        _ => project.ClearanceBack
    };

    /// <summary>The clearance the layout keeps.</summary>
    public static double Of(OrganizerProject project, BinEdge side) => Stored(project, side) ?? 0;

    /// <summary>The clearance to show: older files have a single value that was never applied to the layout.</summary>
    public static double Displayed(OrganizerProject project, BinEdge side) => Stored(project, side) ?? project.Clearance;

    public static void Set(OrganizerProject project, BinEdge side, double value)
    {
        switch (side)
        {
            case BinEdge.Left: project.ClearanceLeft = value; break;
            case BinEdge.Right: project.ClearanceRight = value; break;
            case BinEdge.Front: project.ClearanceFront = value; break;
            default: project.ClearanceBack = value; break;
        }
    }
}
