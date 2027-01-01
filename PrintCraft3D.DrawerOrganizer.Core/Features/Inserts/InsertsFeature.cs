using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Inserts;

/// <summary>Changes the insert of the selected bins, or of all bins.</summary>
public sealed record SetInsert(InsertDesign Insert, bool AllBins = false) : ICommand;

public sealed class InsertsFeature : IFeature<OrganizerDocument>, ICommandHandler<SetInsert, OrganizerDocument>
{
    readonly BinInserts inserts;
    public InsertsFeature(BinInserts inserts) => this.inserts = inserts;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(SetInsert command, OrganizerDocument document)
    {
        var project = document.Project;
        var targets = command.AllBins ? project.Bins.ToList() : document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).Select(i => project.Bins[i]).ToList();
        if (targets.Count == 0 && document.SelectedBin is { } selected) targets.Add(selected);
        var limited = InsertDesign.Limited(command.Insert);
        foreach (var bin in targets) bin.Insert = !limited.IsUsed && limited.Sections.Count == 0 ? null : limited;
        if (!limited.IsUsed) return CommandResult.Applied("Insert removed.");
        var notes = new List<string>();
        foreach (var bin in targets)
        {
            var own = new List<string>();
            inserts.Build(bin, project, own);
            notes.AddRange(own.Select(n => $"{bin.Name}: {n}"));
        }
        return CommandResult.Applied(notes.Count > 0 ? string.Join(" ", notes.Take(3)) : $"Insert set for {targets.Count} bin(s).");
    }
}
