using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.ElectronicsCases.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Replaces the design of the selected case.</summary>
public sealed record ChangeEnclosure(Enclosure Design) : ICommand;
/// <summary>Adds a copy of the selected case after it.</summary>
public sealed record AddEnclosure : ICommand;
public sealed record DeleteEnclosure : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveEnclosure(int Steps) : ICommand;

public sealed class DesignsFeature : IFeature<EnclosureDocument>, ICommandHandler<ChangePrinter, EnclosureDocument>,
    ICommandHandler<ChangeEnclosure, EnclosureDocument>, ICommandHandler<AddEnclosure, EnclosureDocument>, ICommandHandler<DeleteEnclosure, EnclosureDocument>, ICommandHandler<MoveEnclosure, EnclosureDocument>
{
    public void Register(CommandDispatcher<EnclosureDocument> commands) => commands.Handle<ChangePrinter>(this)
        .Handle<ChangeEnclosure>(this).Handle<AddEnclosure>(this).Handle<DeleteEnclosure>(this).Handle<MoveEnclosure>(this);

    public CommandResult Handle(ChangePrinter command, EnclosureDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeEnclosure command, EnclosureDocument document) => Edit(document, list => list[document.Selected] = command.Design);

    public CommandResult Handle(AddEnclosure command, EnclosureDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedEnclosure));
        document.Selected++;
        return CommandResult.Applied("Case added.");
    }

    public CommandResult Handle(DeleteEnclosure command, EnclosureDocument document)
    {
        if (document.Project.Enclosures.Count == 1) return CommandResult.Cancelled("There must be at least one case.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Case deleted.");
    }

    public CommandResult Handle(MoveEnclosure command, EnclosureDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Enclosures.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(EnclosureDocument document, Action<List<Enclosure>> change)
    {
        var list = document.Project.Enclosures.ToList();
        change(list);
        return Set(document, document.Project with { Enclosures = list });
    }

    static CommandResult Set(EnclosureDocument document, EnclosureProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
