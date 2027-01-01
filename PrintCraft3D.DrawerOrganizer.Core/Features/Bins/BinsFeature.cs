using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;

namespace PrintCraft3D.DrawerOrganizer.Features.Bins;

/// <summary>Deletes the selected bin. The last bin stays.</summary>
public sealed record DeleteBin : ICommand;

/// <summary>Changes the height of the selected bin.</summary>
public sealed record SetBinHeight(double? Height) : ICommand;

/// <summary>Changes the default height and applies it to every bin.</summary>
public sealed record SetAllBinHeights(double? Height) : ICommand;

public sealed class BinsFeature : IFeature<OrganizerDocument>,
    ICommandHandler<DeleteBin, OrganizerDocument>, ICommandHandler<SetBinHeight, OrganizerDocument>, ICommandHandler<SetAllBinHeights, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) =>
        commands.Handle<DeleteBin>(this).Handle<SetBinHeight>(this).Handle<SetAllBinHeights>(this);

    public CommandResult Handle(DeleteBin command, OrganizerDocument document)
    {
        var project = document.Project;
        if (project.Bins.Count <= 1) return CommandResult.Done;
        project.Bins.RemoveAt(project.SelectedBin);
        project.RenumberBins();
        document.SelectOnly(Math.Min(project.SelectedBin, project.Bins.Count - 1));
        return CommandResult.Done;
    }

    public CommandResult Handle(SetBinHeight command, OrganizerDocument document)
    {
        if (document.SelectedBin is { } bin) bin.ChangeHeight(command.Height ?? bin.Height);
        return CommandResult.Done;
    }

    public CommandResult Handle(SetAllBinHeights command, OrganizerDocument document)
    {
        var project = document.Project;
        project.Height = command.Height ?? project.Height;
        foreach (var bin in project.Bins) bin.ChangeHeight(project.Height);
        return CommandResult.Done;
    }
}
