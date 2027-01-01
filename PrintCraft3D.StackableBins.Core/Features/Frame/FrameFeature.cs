using PrintCraft3D.Commands;
using PrintCraft3D.StackableBins.Editing;
using PrintCraft3D.StackableBins.Geometry;

namespace PrintCraft3D.StackableBins.Features.Frame;

/// <summary>Replaces what all bins share.</summary>
public sealed record ChangeFrame(StackFrame Frame) : ICommand;
public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Makes the bins deeper from the top down, or all equally deep.</summary>
/// <param name="Step">Zero to fit the lid or opening of each bin.</param>
public sealed record StepStack(bool IsStepped, double Step) : ICommand;

/// <summary>Changes between bins and drawers in sleeves, and what the drawers are like.</summary>
public sealed record ChangeDrawers(DrawerStyle Drawers) : ICommand;
/// <summary>Changes between bins, drawers and a toolbox. A toolbox gets the trays it lacks.</summary>
public sealed record ArrangeStack(StackKind Kind) : ICommand;
public sealed record ChangeFoldOut(FoldOutStyle FoldOut) : ICommand;
/// <summary>Changes what holds bins or drawers on each other.</summary>
public sealed record JoinStack(StackJoint Joint) : ICommand;
/// <summary>Gives the same knob to every bin whose front has room for it.</summary>
public sealed record UseKnob(BinKnob Knob) : ICommand;

public sealed class FrameFeature : IFeature<StackDocument>, ICommandHandler<ChangeFrame, StackDocument>, ICommandHandler<ChangePrinter, StackDocument>, ICommandHandler<StepStack, StackDocument>, ICommandHandler<ChangeDrawers, StackDocument>, ICommandHandler<ArrangeStack, StackDocument>, ICommandHandler<ChangeFoldOut, StackDocument>, ICommandHandler<JoinStack, StackDocument>, ICommandHandler<UseKnob, StackDocument>
{
    public void Register(CommandDispatcher<StackDocument> commands) => commands.Handle<ChangeFrame>(this).Handle<ChangePrinter>(this).Handle<StepStack>(this).Handle<ChangeDrawers>(this).Handle<ArrangeStack>(this).Handle<ChangeFoldOut>(this).Handle<JoinStack>(this).Handle<UseKnob>(this);

    public CommandResult Handle(UseKnob command, StackDocument document)
    {
        var project = document.Project;
        document.Project = project with { Bins = project.Bins.Select((b, i) => Conflicts.Knob(project, i, command.Knob.Kind) is null ? b with { Knob = command.Knob } : b).ToArray() };
        int left = Enumerable.Range(0, project.Bins.Count).Count(i => Conflicts.Knob(project, i, command.Knob.Kind) is not null);
        return CommandResult.Applied(left == 0 ? "All bins have this knob." : $"{left} bin(s) have no room for this knob on their front.");
    }

    public CommandResult Handle(JoinStack command, StackDocument document)
    {
        var project = document.Project;
        if (Conflicts.Stacked(project, command.Joint) is { } reason) return CommandResult.Rejected(reason);
        var frame = project.Frame;
        document.Project = project.Kind == StackKind.Drawers ? project with { Drawers = project.Drawers with { Joint = command.Joint } }
            : project with { Frame = command.Joint == StackJoint.Loose ? frame with { Latches = LatchSides.None } : frame with
            {
                Latches = frame.Latches == LatchSides.None ? LatchSides.LeftAndRight : frame.Latches,
                LatchKind = command.Joint switch { StackJoint.Snap => LatchKind.Snap, StackJoint.SwingLever => LatchKind.SwingLever, StackJoint.Pin => LatchKind.Pin, _ => LatchKind.SpringArm }
            } };
        return CommandResult.Done;
    }

    public CommandResult Handle(ArrangeStack command, StackDocument document)
    {
        var project = document.Project;
        var bins = project.Bins.ToList();
        for (int i = bins.Count; command.Kind == StackKind.FoldOut && i is > 0 and < 3; i++) bins.Add(new() { Name = i == 1 ? "Front tray" : "Back tray", Height = 40 });
        document.Project = project with { Bins = bins, Drawers = project.Drawers with { IsUsed = command.Kind == StackKind.Drawers }, FoldOut = project.FoldOut with { IsUsed = command.Kind == StackKind.FoldOut } };
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeFoldOut command, StackDocument document)
    {
        document.Project = document.Project with { FoldOut = command.FoldOut };
        return CommandResult.Done;
    }

    public CommandResult Handle(StepStack command, StackDocument document)
    {
        document.Project = SteppedStack.Resized(document.Project, document.Project with { IsStepped = command.IsStepped, Step = command.Step });
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeDrawers command, StackDocument document)
    {
        document.Project = document.Project with { Drawers = command.Drawers };
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeFrame command, StackDocument document)
    {
        document.Project = SteppedStack.Resized(document.Project, document.Project with { Frame = command.Frame });
        return CommandResult.Applied("The size of all bins was updated.");
    }

    public CommandResult Handle(ChangePrinter command, StackDocument document)
    {
        document.Project = document.Project with { Printer = command.Printer };
        return CommandResult.Done;
    }
}
