using PrintCraft3D.HingedBoxes.Editing;
using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Changes how neighboring boxes are joined.</summary>
public sealed record ChangeSideJoint(SideJoint Joint, SideLink Link) : ICommand;
/// <summary>Replaces the design of the selected box.</summary>
public sealed record ChangeBox(HingedBox Box) : ICommand;
/// <summary>Adds a copy of the selected box after it.</summary>
public sealed record AddBox : ICommand;
public sealed record DeleteBox : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveBox(int Steps) : ICommand;

public sealed class BoxesFeature : IFeature<HingedDocument>, ICommandHandler<ChangePrinter, HingedDocument>, ICommandHandler<ChangeSideJoint, HingedDocument>,
    ICommandHandler<ChangeBox, HingedDocument>, ICommandHandler<AddBox, HingedDocument>, ICommandHandler<DeleteBox, HingedDocument>, ICommandHandler<MoveBox, HingedDocument>
{
    public void Register(CommandDispatcher<HingedDocument> commands) => commands.Handle<ChangePrinter>(this).Handle<ChangeSideJoint>(this)
        .Handle<ChangeBox>(this).Handle<AddBox>(this).Handle<DeleteBox>(this).Handle<MoveBox>(this);

    public CommandResult Handle(ChangePrinter command, HingedDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(ChangeSideJoint command, HingedDocument document) => Set(document, document.Project with { SideJoint = command.Joint, SideLink = command.Link });
    public CommandResult Handle(ChangeBox command, HingedDocument document) => Edit(document, list => list[document.Selected] = command.Box);

    public CommandResult Handle(AddBox command, HingedDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedBox));
        document.Selected++;
        return CommandResult.Applied("Box added.");
    }

    public CommandResult Handle(DeleteBox command, HingedDocument document)
    {
        if (document.Project.Boxes.Count == 1) return CommandResult.Cancelled("There must be at least one box.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Box deleted.");
    }

    public CommandResult Handle(MoveBox command, HingedDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Boxes.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(HingedDocument document, Action<List<HingedBox>> change)
    {
        var list = document.Project.Boxes.ToList();
        change(list);
        return Set(document, document.Project with { Boxes = list });
    }

    static CommandResult Set(HingedDocument document, HingedProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
