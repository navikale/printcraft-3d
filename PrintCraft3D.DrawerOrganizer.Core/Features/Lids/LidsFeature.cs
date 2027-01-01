using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Lids;

/// <summary>Changes the lid of the selected bins, or of all bins. Null for none.</summary>
public sealed record SetLid(BinLid? Lid, bool AllBins = false) : ICommand;

/// <summary>Changes the hooks at the back of the selected bins, or of all bins. Null for none.</summary>
public sealed record SetHooks(HookDesign? Hooks, bool AllBins = false) : ICommand;

public sealed class LidsFeature : IFeature<OrganizerDocument>, ICommandHandler<SetLid, OrganizerDocument>, ICommandHandler<SetHooks, OrganizerDocument>
{
    readonly BinLids lids;
    public LidsFeature(BinLids lids) => this.lids = lids;

    public void Register(CommandDispatcher<OrganizerDocument> commands)
    {
        commands.Handle<SetLid>(this);
        commands.Handle<SetHooks>(this);
    }

    static List<Bin> Targets(OrganizerDocument document, bool all)
    {
        var project = document.Project;
        var targets = all ? project.Bins.ToList() : document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).Select(i => project.Bins[i]).ToList();
        if (targets.Count == 0 && document.SelectedBin is { } selected) targets.Add(selected);
        return targets;
    }

    public CommandResult Handle(SetHooks command, OrganizerDocument document)
    {
        var targets = Targets(document, command.AllBins);
        foreach (var bin in targets) bin.Hooks = command.Hooks is not { Kind: not HookKind.None } hooks ? null : HookDesign.Limited(hooks);
        var notes = targets.Where(b => b.Hooks is not null).Select(b => (b.Name, Reason: Conflicts.Hooks(b, document.Project))).Where(q => q.Reason is not null).Select(q => $"{q.Name}: {command.Hooks!.Missing} {q.Reason}").ToList();
        return CommandResult.Applied(notes.Count > 0 ? string.Join(" ", notes.Take(3)) : $"Mounting {(command.Hooks is { Kind: not HookKind.None } ? "set for" : "removed from")} {targets.Count} bin(s).");
    }

    public CommandResult Handle(SetLid command, OrganizerDocument document)
    {
        var project = document.Project;
        var targets = Targets(document, command.AllBins);
        var notes = new List<string>();
        foreach (var bin in targets)
        {
            var own = new List<string>();
            bin.Lid = BinLid.Limited(command.Lid);
            lids.Build(bin, project, own);
            notes.AddRange(own.Select(n => $"{bin.Name}: {n}"));
        }
        if (command.Lid is null) return CommandResult.Applied("Lid removed.");
        if (project.Clips is { Kind: BinJointKind.Clips }) notes.Add("Clips are left out beside bins with a lid.");
        return CommandResult.Applied(notes.Count > 0 ? string.Join(" ", notes.Take(3)) : $"Lid set for {targets.Count} bin(s).");
    }
}
