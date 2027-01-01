using PrintCraft3D.Geometry;
using PrintCraft3D.Commands;
using PrintCraft3D.StackableBins.Editing;

namespace PrintCraft3D.StackableBins.Features.Bins;

/// <summary>Replaces the design of the selected bin.</summary>
public sealed record ChangeBin(BinDesign Bin) : ICommand;
/// <summary>Puts a copy of the selected bin on top of it.</summary>
public sealed record DuplicateBin : ICommand;
public sealed record DeleteBin : ICommand;
/// <summary>Moves the selected bin within the stack.</summary>
/// <param name="Steps">Positive to go up.</param>
public sealed record MoveBin(int Steps) : ICommand;
/// <summary>Spreads partitions evenly over the selected bin, in place of the ones it has.</summary>
public sealed record DividePartitions(int Columns, int Rows) : ICommand;
/// <summary>Changes what is inside of the selected bin. What was there before is taken out.</summary>
public sealed record SetInside(InsideKind Kind) : ICommand
{
    public static InsideKind Of(StackProject p, BinDesign bin) =>
        bin.Insert.IsUsed ? InsideKind.Block : p.Kind == StackKind.Bins && bin.Slots.Layout != SlotLayout.None ? InsideKind.Adjustable : bin.Partitions.Count > 0 ? InsideKind.Fixed : InsideKind.Empty;
}
/// <summary>Adds a hinged lid to the selected bin or to all, or takes it away. Bins without an extended front get one for it.</summary>
public sealed record HingeLids(bool IsHinged, bool AllBins) : ICommand;
/// <summary>Closes the front of one bin, opens it, or gives it a hinged lid.</summary>
/// <param name="Bin">Index from the bottom up.</param>
public sealed record SetFront(int Bin, FrontKind Kind) : ICommand;

public sealed class BinsFeature : IFeature<StackDocument>, ICommandHandler<ChangeBin, StackDocument>, ICommandHandler<DuplicateBin, StackDocument>,
    ICommandHandler<DeleteBin, StackDocument>, ICommandHandler<MoveBin, StackDocument>, ICommandHandler<DividePartitions, StackDocument>, ICommandHandler<SetInside, StackDocument>, ICommandHandler<HingeLids, StackDocument>, ICommandHandler<SetFront, StackDocument>
{
    const int MostCells = 20;

    public void Register(CommandDispatcher<StackDocument> commands) =>
        commands.Handle<ChangeBin>(this).Handle<DuplicateBin>(this).Handle<DeleteBin>(this).Handle<MoveBin>(this).Handle<DividePartitions>(this).Handle<SetInside>(this).Handle<HingeLids>(this).Handle<SetFront>(this);

    public CommandResult Handle(ChangeBin command, StackDocument document)
    {
        Replace(document, command.Bin);
        return CommandResult.Done;
    }

    public CommandResult Handle(DuplicateBin command, StackDocument document)
    {
        if (Conflicts.Add(document.Project) is { } reason) return CommandResult.Cancelled(reason);
        var bins = document.Project.Bins.ToList();
        bins.Insert(document.Selected + 1, document.SelectedBin);
        document.Project = document.Project with { Bins = bins };
        document.Selected++;
        return CommandResult.Applied("Bin duplicated.");
    }

    public CommandResult Handle(DeleteBin command, StackDocument document)
    {
        if (Conflicts.Delete(document.Project) is { } reason) return CommandResult.Cancelled(reason);
        var bins = document.Project.Bins.ToList();
        bins.RemoveAt(document.Selected);
        document.Project = document.Project with { Bins = bins };
        return CommandResult.Applied("Bin deleted.");
    }

    public CommandResult Handle(MoveBin command, StackDocument document)
    {
        int target = document.Selected + command.Steps;
        if (target < 0 || target >= document.Project.Bins.Count) return CommandResult.Cancelled();
        var bins = document.Project.Bins.ToList();
        var bin = document.SelectedBin;
        bins.RemoveAt(document.Selected);
        bins.Insert(target, bin);
        document.Project = document.Project with { Bins = bins };
        document.Selected = target;
        return CommandResult.Done;
    }

    public CommandResult Handle(DividePartitions command, StackDocument document)
    {
        var frame = Geometry.SteppedStack.FrameOf(document.Project, document.Selected);
        var first = document.SelectedBin.Partitions.FirstOrDefault() ?? new() { Thickness = frame.Wall };
        IEnumerable<Partition> Spread(Run run, int cells, double length) => Enumerable.Range(1, Math.Clamp(cells, 1, MostCells) - 1).Select(i =>
            new Partition { Run = run, Thickness = first.Thickness, Height = first.Height, Position = length * i / Math.Clamp(cells, 1, MostCells) });
        Replace(document, document.SelectedBin with
        {
            Partitions = Spread(Run.FrontToBack, command.Columns, frame.Width - 2 * frame.Wall).Concat(Spread(Run.LeftToRight, command.Rows, frame.Depth - 2 * frame.Wall)).ToArray()
        });
        return CommandResult.Done;
    }

    public CommandResult Handle(SetInside command, StackDocument document)
    {
        var bin = document.SelectedBin;
        if (command.Kind == SetInside.Of(document.Project, bin)) return CommandResult.Done;
        if (Conflicts.Inside(document.Project, bin, command.Kind) is { } reason) return CommandResult.Cancelled(reason);
        Replace(document, bin with
        {
            Partitions = command.Kind == InsideKind.Fixed ? bin.Partitions : Array.Empty<Partition>(),
            Slots = bin.Slots with { Layout = command.Kind == InsideKind.Adjustable ? SlotLayout.LeftToRight : SlotLayout.None },
            Insert = InsertDesign.Limited(bin.Insert with { IsUsed = command.Kind == InsideKind.Block })
        });
        return command.Kind == InsideKind.Fixed && document.SelectedBin.Partitions.Count == 0 ? Handle(new DividePartitions(2, 1), document) : CommandResult.Done;
    }

    public CommandResult Handle(HingeLids command, StackDocument document)
    {
        BinDesign Change(BinDesign bin) => WithFront(bin, command.IsHinged ? FrontKind.Hinged : bin.Front.IsUsed ? FrontKind.Open : FrontKind.Closed, document.Project.Frame);
        document.Project = document.Project with { Bins = document.Project.Bins.Select((b, i) => command.AllBins || i == document.Selected ? Change(b) : b).ToArray() };
        return command.AllBins ? CommandResult.Applied(command.IsHinged ? "All bins have a hinged lid." : "The hinged lids were removed.") : CommandResult.Done;
    }

    public CommandResult Handle(SetFront command, StackDocument document)
    {
        document.Project = document.Project with { Bins = document.Project.Bins.Select((b, i) => i == command.Bin ? WithFront(b, command.Kind, document.Project.Frame) : b).ToArray() };
        return CommandResult.Done;
    }

    /// <summary>Changes the kind of a front. One that was never set gets a size that suits the bin.</summary>
    static BinDesign WithFront(BinDesign bin, FrontKind kind, StackFrame frame)
    {
        var front = kind == FrontKind.Closed ? bin.Front with { IsUsed = false }
            : bin.Front == new ExtendedFront() ? new() { IsUsed = true, Height = Math.Round(bin.Height * .45), Reach = Math.Round(frame.Depth * .35) } : bin.Front with { IsUsed = true };
        return bin with { Front = front, Lid = bin.Lid with { IsHinged = kind == FrontKind.Hinged } };
    }

    static void Replace(StackDocument document, BinDesign bin) =>
        document.Project = document.Project with { Bins = document.Project.Bins.Select((b, i) => i == document.Selected ? bin : b).ToArray() };
}
