using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.Canisters.Features;

/// <summary>Replaces what all canisters share.</summary>
public sealed record ChangeFrame(CanisterFrame Frame) : ICommand;
/// <summary>Changes the lid of a stack, or that of the selected jar.</summary>
/// <param name="AllCanisters">Gives all jars this lid.</param>
public sealed record ChangeLid(LidDesign Lid, bool AllCanisters = false) : ICommand;
public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Replaces the design of the selected canister.</summary>
public sealed record ChangeCanister(CanisterDesign Canister) : ICommand;
/// <summary>Adds a copy of the selected canister above it.</summary>
public sealed record AddCanister : ICommand;
public sealed record DeleteCanister : ICommand;
/// <param name="Steps">Positive to go up.</param>
public sealed record MoveCanister(int Steps) : ICommand;
/// <summary>Gives all canisters the wall pattern of the selected one.</summary>
public sealed record SharePattern : ICommand;

public sealed class CanistersFeature : IFeature<CanisterDocument>, ICommandHandler<ChangeFrame, CanisterDocument>, ICommandHandler<ChangeLid, CanisterDocument>, ICommandHandler<ChangePrinter, CanisterDocument>,
    ICommandHandler<ChangeCanister, CanisterDocument>, ICommandHandler<AddCanister, CanisterDocument>, ICommandHandler<DeleteCanister, CanisterDocument>, ICommandHandler<MoveCanister, CanisterDocument>, ICommandHandler<SharePattern, CanisterDocument>
{
    public void Register(CommandDispatcher<CanisterDocument> commands) => commands.Handle<ChangeFrame>(this).Handle<ChangeLid>(this).Handle<ChangePrinter>(this)
        .Handle<ChangeCanister>(this).Handle<AddCanister>(this).Handle<DeleteCanister>(this).Handle<MoveCanister>(this).Handle<SharePattern>(this);

    public CommandResult Handle(ChangeFrame command, CanisterDocument document) => Set(document, document.Project with { Frame = command.Frame });
    public CommandResult Handle(ChangeLid command, CanisterDocument document)
    {
        var project = document.Project;
        if (command.AllCanisters || project.Canisters.Count == 1) return Set(document, project with { Lid = command.Lid, Canisters = project.Canisters.Select(c => c with { Lid = null }).ToArray() });
        return project.Frame.Stacks ? Set(document, project with { Lid = command.Lid }) : Edit(document, list => list[document.Selected] = document.SelectedCanister with { Lid = command.Lid });
    }
    public CommandResult Handle(ChangePrinter command, CanisterDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeCanister command, CanisterDocument document) => Edit(document, list => list[document.Selected] = command.Canister);

    public CommandResult Handle(AddCanister command, CanisterDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedCanister));
        document.Selected++;
        return CommandResult.Applied("Canister added.");
    }

    public CommandResult Handle(DeleteCanister command, CanisterDocument document)
    {
        if (document.Project.Canisters.Count == 1) return CommandResult.Cancelled("There must be at least one canister.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Canister deleted.");
    }

    public CommandResult Handle(MoveCanister command, CanisterDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Canisters.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    public CommandResult Handle(SharePattern command, CanisterDocument document)
    {
        var pattern = document.SelectedCanister.Pattern;
        Set(document, document.Project with { Canisters = document.Project.Canisters.Select(c => c with { Pattern = pattern }).ToArray() });
        return CommandResult.Applied("All canisters have this pattern.");
    }

    static CommandResult Edit(CanisterDocument document, Action<List<CanisterDesign>> change)
    {
        var list = document.Project.Canisters.ToList();
        change(list);
        return Set(document, document.Project with { Canisters = list });
    }

    static CommandResult Set(CanisterDocument document, CanisterProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
