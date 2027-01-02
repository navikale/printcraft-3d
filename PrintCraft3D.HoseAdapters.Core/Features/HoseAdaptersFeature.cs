using PrintCraft3D.HoseAdapters.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.HoseAdapters.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Replaces the design of the selected adapter.</summary>
public sealed record ChangeAdapter(Adapter Design) : ICommand;
/// <summary>Adds a copy of the selected adapter after it.</summary>
public sealed record AddAdapter : ICommand;
public sealed record DeleteAdapter : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveAdapter(int Steps) : ICommand;

public sealed class DesignsFeature : IFeature<AdapterDocument>, ICommandHandler<ChangePrinter, AdapterDocument>,
    ICommandHandler<ChangeAdapter, AdapterDocument>, ICommandHandler<AddAdapter, AdapterDocument>, ICommandHandler<DeleteAdapter, AdapterDocument>, ICommandHandler<MoveAdapter, AdapterDocument>
{
    public void Register(CommandDispatcher<AdapterDocument> commands) => commands.Handle<ChangePrinter>(this)
        .Handle<ChangeAdapter>(this).Handle<AddAdapter>(this).Handle<DeleteAdapter>(this).Handle<MoveAdapter>(this);

    public CommandResult Handle(ChangePrinter command, AdapterDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeAdapter command, AdapterDocument document) => Edit(document, list => list[document.Selected] = command.Design);

    public CommandResult Handle(AddAdapter command, AdapterDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedAdapter));
        document.Selected++;
        return CommandResult.Applied("Adapter added.");
    }

    public CommandResult Handle(DeleteAdapter command, AdapterDocument document)
    {
        if (document.Project.Adapters.Count == 1) return CommandResult.Cancelled("There must be at least one adapter.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Adapter deleted.");
    }

    public CommandResult Handle(MoveAdapter command, AdapterDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Adapters.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(AdapterDocument document, Action<List<Adapter>> change)
    {
        var list = document.Project.Adapters.ToList();
        change(list);
        return Set(document, document.Project with { Adapters = list });
    }

    static CommandResult Set(AdapterDocument document, AdapterProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
