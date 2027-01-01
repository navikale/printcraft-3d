using PrintCraft3D.Brackets.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.Brackets.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Replaces the design of the selected bracket.</summary>
public sealed record ChangeBracket(Bracket Design) : ICommand;
/// <summary>Adds a copy of the selected bracket after it.</summary>
public sealed record AddBracket : ICommand;
public sealed record DeleteBracket : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveBracket(int Steps) : ICommand;

public sealed class DesignsFeature : IFeature<BracketDocument>, ICommandHandler<ChangePrinter, BracketDocument>,
    ICommandHandler<ChangeBracket, BracketDocument>, ICommandHandler<AddBracket, BracketDocument>, ICommandHandler<DeleteBracket, BracketDocument>, ICommandHandler<MoveBracket, BracketDocument>
{
    public void Register(CommandDispatcher<BracketDocument> commands) => commands.Handle<ChangePrinter>(this)
        .Handle<ChangeBracket>(this).Handle<AddBracket>(this).Handle<DeleteBracket>(this).Handle<MoveBracket>(this);

    public CommandResult Handle(ChangePrinter command, BracketDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeBracket command, BracketDocument document) => Edit(document, list => list[document.Selected] = command.Design);

    public CommandResult Handle(AddBracket command, BracketDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedBracket));
        document.Selected++;
        return CommandResult.Applied("Bracket added.");
    }

    public CommandResult Handle(DeleteBracket command, BracketDocument document)
    {
        if (document.Project.Brackets.Count == 1) return CommandResult.Cancelled("There must be at least one bracket.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Bracket deleted.");
    }

    public CommandResult Handle(MoveBracket command, BracketDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Brackets.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(BracketDocument document, Action<List<Bracket>> change)
    {
        var list = document.Project.Brackets.ToList();
        change(list);
        return Set(document, document.Project with { Brackets = list });
    }

    static CommandResult Set(BracketDocument document, BracketProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
