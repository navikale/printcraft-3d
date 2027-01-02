using PrintCraft3D.WoodworkingJigs.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.WoodworkingJigs.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Replaces the design of the selected jig.</summary>
public sealed record ChangeJig(Jig Design) : ICommand;
/// <summary>Adds a copy of the selected jig after it.</summary>
public sealed record AddJig : ICommand;
public sealed record DeleteJig : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveJig(int Steps) : ICommand;

public sealed class DesignsFeature : IFeature<JigDocument>, ICommandHandler<ChangePrinter, JigDocument>,
    ICommandHandler<ChangeJig, JigDocument>, ICommandHandler<AddJig, JigDocument>, ICommandHandler<DeleteJig, JigDocument>, ICommandHandler<MoveJig, JigDocument>
{
    public void Register(CommandDispatcher<JigDocument> commands) => commands.Handle<ChangePrinter>(this)
        .Handle<ChangeJig>(this).Handle<AddJig>(this).Handle<DeleteJig>(this).Handle<MoveJig>(this);

    public CommandResult Handle(ChangePrinter command, JigDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeJig command, JigDocument document) => Edit(document, list => list[document.Selected] = command.Design);

    public CommandResult Handle(AddJig command, JigDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedJig));
        document.Selected++;
        return CommandResult.Applied("Jig added.");
    }

    public CommandResult Handle(DeleteJig command, JigDocument document)
    {
        if (document.Project.Jigs.Count == 1) return CommandResult.Cancelled("There must be at least one jig.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Jig deleted.");
    }

    public CommandResult Handle(MoveJig command, JigDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Jigs.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(JigDocument document, Action<List<Jig>> change)
    {
        var list = document.Project.Jigs.ToList();
        change(list);
        return Set(document, document.Project with { Jigs = list });
    }

    static CommandResult Set(JigDocument document, JigProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
