using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.Frames.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Holds neighboring frames together, with keys at their backs.</summary>
public sealed record JoinFrames(bool IsJoined) : ICommand;
/// <summary>Replaces the design of the selected frame.</summary>
public sealed record ChangeFrame(FrameDesign Frame) : ICommand;
/// <summary>Adds a copy of the selected frame after it.</summary>
public sealed record AddFrame : ICommand;
public sealed record DeleteFrame : ICommand;
/// <param name="Steps">Positive to go to the right.</param>
public sealed record MoveFrame(int Steps) : ICommand;

public sealed class FramesFeature : IFeature<FrameDocument>, ICommandHandler<ChangePrinter, FrameDocument>, ICommandHandler<JoinFrames, FrameDocument>,
    ICommandHandler<ChangeFrame, FrameDocument>, ICommandHandler<AddFrame, FrameDocument>, ICommandHandler<DeleteFrame, FrameDocument>, ICommandHandler<MoveFrame, FrameDocument>
{
    public void Register(CommandDispatcher<FrameDocument> commands) => commands.Handle<ChangePrinter>(this).Handle<JoinFrames>(this)
        .Handle<ChangeFrame>(this).Handle<AddFrame>(this).Handle<DeleteFrame>(this).Handle<MoveFrame>(this);

    public CommandResult Handle(ChangePrinter command, FrameDocument document) => Set(document, document.Project with { Printer = command.Printer });
    public CommandResult Handle(JoinFrames command, FrameDocument document) => Set(document, document.Project with { HasSideKeys = command.IsJoined });
    public CommandResult Handle(ChangeFrame command, FrameDocument document) => Edit(document, list => list[document.Selected] = command.Frame);

    public CommandResult Handle(AddFrame command, FrameDocument document)
    {
        Edit(document, list => list.Insert(document.Selected + 1, document.SelectedFrame));
        document.Selected++;
        return CommandResult.Applied("Frame added.");
    }

    public CommandResult Handle(DeleteFrame command, FrameDocument document)
    {
        if (document.Project.Frames.Count == 1) return CommandResult.Cancelled("There must be at least one frame.");
        Edit(document, list => list.RemoveAt(document.Selected));
        return CommandResult.Applied("Frame deleted.");
    }

    public CommandResult Handle(MoveFrame command, FrameDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Frames.Count) return CommandResult.Cancelled();
        Edit(document, list => (list[target], list[document.Selected]) = (list[document.Selected], list[target]));
        document.Selected = target;
        return CommandResult.Done;
    }

    static CommandResult Edit(FrameDocument document, Action<List<FrameDesign>> change)
    {
        var list = document.Project.Frames.ToList();
        change(list);
        return Set(document, document.Project with { Frames = list });
    }

    static CommandResult Set(FrameDocument document, FrameProject project)
    {
        document.Project = project;
        return CommandResult.Done;
    }
}
