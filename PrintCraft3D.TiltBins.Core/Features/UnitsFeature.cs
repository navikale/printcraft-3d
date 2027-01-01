using PrintCraft3D.TiltBins.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.TiltBins.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Changes what holds all units together.</summary>
public sealed record ChangeJoints(TiltJoints Joints) : ICommand;
/// <summary>Replaces the design of the selected unit.</summary>
public sealed record ChangeUnit(TiltUnit Unit) : ICommand;
/// <summary>Adds a copy of the selected unit after it.</summary>
public sealed record AddUnit : ICommand;
public sealed record DeleteUnit : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveUnit(int Steps) : ICommand;

public sealed class UnitsFeature : IFeature<TiltDocument>, ICommandHandler<ChangePrinter, TiltDocument>, ICommandHandler<ChangeJoints, TiltDocument>,
    ICommandHandler<ChangeUnit, TiltDocument>, ICommandHandler<AddUnit, TiltDocument>, ICommandHandler<DeleteUnit, TiltDocument>, ICommandHandler<MoveUnit, TiltDocument>
{
    public void Register(CommandDispatcher<TiltDocument> commands) => commands.Handle<ChangePrinter>(this).Handle<ChangeJoints>(this)
        .Handle<ChangeUnit>(this).Handle<AddUnit>(this).Handle<DeleteUnit>(this).Handle<MoveUnit>(this);

    public CommandResult Handle(ChangePrinter command, TiltDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeJoints command, TiltDocument document) => Set(document, document.Project with { Joints = command.Joints });
    public CommandResult Handle(ChangeUnit command, TiltDocument document) => Edit(document, list => list[document.Selected] = command.Unit);

    public CommandResult Handle(AddUnit command, TiltDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedUnit));
        document.Selected++;
        return CommandResult.Applied("Unit added.");
    }

    public CommandResult Handle(DeleteUnit command, TiltDocument document)
    {
        if (document.Project.Units.Count == 1) return CommandResult.Cancelled("There must be at least one unit.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Unit deleted.");
    }

    public CommandResult Handle(MoveUnit command, TiltDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Units.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(TiltDocument document, Action<List<TiltUnit>> change)
    {
        var list = document.Project.Units.ToList();
        change(list);
        return Set(document, document.Project with { Units = list });
    }

    static CommandResult Set(TiltDocument document, TiltProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
