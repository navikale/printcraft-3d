using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Labels;

/// <summary>Changes the label of the selected bins, or of all bins. All bins keep their own texts.</summary>
public sealed record SetLabel(BinLabel Label, bool AllBins = false) : ICommand;

public sealed class LabelsFeature : IFeature<OrganizerDocument>, ICommandHandler<SetLabel, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(SetLabel command, OrganizerDocument document)
    {
        var project = document.Project;
        var targets = command.AllBins ? project.Bins.ToList() : document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).Select(i => project.Bins[i]).ToList();
        if (targets.Count == 0 && document.SelectedBin is { } selected) targets.Add(selected);
        // One text for several bins would be of no use.
        foreach (var bin in targets)
            bin.Label = BinLabel.Limited(targets.Count > 1 ? command.Label with { Text = bin.Label?.Text ?? "" } : command.Label);
        var without = targets.Where(b => b.Label is not null && LabelShelves.Find(b, project) is null).Select(b => b.Name).ToList();
        if (without.Count > 0) return CommandResult.Applied($"No room for the label in {string.Join(", ", without)}. Make it smaller, choose another wall, or make the bin larger.");
        return CommandResult.Applied(command.Label.Style == LabelStyle.None ? "Label removed." : $"Label set for {targets.Count} bin(s).");
    }
}
