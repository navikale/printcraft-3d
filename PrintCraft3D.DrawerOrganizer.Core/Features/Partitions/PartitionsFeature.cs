using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Partitions;

/// <summary>Adds a partition through the middle of the selected bin.</summary>
public sealed record AddPartition(PartitionOrientation Orientation) : ICommand;

/// <summary>Replaces the partitions of the selected bin with evenly spaced ones.</summary>
public sealed record DivideBin(int Columns, int Rows) : ICommand;

/// <summary>Changes what is inside of the selected bins. What was there before is taken out.</summary>
public sealed record SetInside(InsideKind Kind) : ICommand
{
    public static InsideKind Of(Bin? bin) => bin?.Insert is { IsUsed: true } ? InsideKind.Block : bin?.Partitions.Count > 0 ? InsideKind.Fixed : InsideKind.Empty;
}

/// <summary>Deletes the selected partition.</summary>
public sealed record DeletePartition : ICommand;

/// <summary>Turns the selected partition.</summary>
public sealed record TurnPartition(PartitionOrientation Orientation) : ICommand;

/// <summary>Changes the thickness or height of all partitions of the selected bin.</summary>
public sealed record SetAllPartitions(double? Thickness = null, double? Height = null) : ICommand;

/// <summary>Changes the selected partition. Values left out stay as they are.</summary>
public sealed record SetPartitionSize(double? Offset = null, double? Length = null, double? Thickness = null, double? Height = null) : ICommand;

public sealed class PartitionsFeature : IFeature<OrganizerDocument>,
    ICommandHandler<AddPartition, OrganizerDocument>, ICommandHandler<DeletePartition, OrganizerDocument>,
    ICommandHandler<DivideBin, OrganizerDocument>, ICommandHandler<TurnPartition, OrganizerDocument>, ICommandHandler<SetPartitionSize, OrganizerDocument>,
    ICommandHandler<SetInside, OrganizerDocument>, ICommandHandler<SetAllPartitions, OrganizerDocument>
{
    const double JoinReach = 2;

    public void Register(CommandDispatcher<OrganizerDocument> commands) =>
        commands.Handle<AddPartition>(this).Handle<DivideBin>(this).Handle<DeletePartition>(this).Handle<TurnPartition>(this).Handle<SetPartitionSize>(this).Handle<SetInside>(this).Handle<SetAllPartitions>(this);

    public CommandResult Handle(AddPartition command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } bin) return CommandResult.Done;
        var project = document.Project;
        var across = LayoutAxis.CrossedBy(command.Orientation);
        double wall = bin.WallThickness(project);
        var part = Add(project, bin, command.Orientation, across.Size(bin) / 2 - wall);
        document.SelectedPartitionIndex = bin.Partitions.Count - 1;
        return CommandResult.Applied($"Added {command.Orientation.ToString().ToLowerInvariant()} partition {part.Name}. Drag its end handle away from a join to create a gap.");
    }

    static BinPartition Add(OrganizerProject project, Bin bin, PartitionOrientation orientation, double offset)
    {
        var part = new BinPartition
        {
            Name = BinPartition.NameAt(bin.Partitions.Count), Orientation = orientation, Offset = offset, Length = LayoutAxis.CrossedBy(orientation).Other.Size(bin) - 2 * bin.WallThickness(project),
            Thickness = project.Wall, Height = Math.Max(2, bin.Height - project.Floor), UseDefaultThickness = true
        };
        bin.Partitions.Add(part);
        PartitionJoins.Fill(project, bin, part);
        part.JoinStateInitialized = true;
        return part;
    }

    public CommandResult Handle(DivideBin command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } bin) return CommandResult.Done;
        return Divide(document, bin, command.Columns, command.Rows);
    }

    static CommandResult Divide(OrganizerDocument document, Bin bin, int columns, int rows)
    {
        var project = document.Project;
        var old = bin.Partitions.FirstOrDefault();
        var counts = new[] { (Orientation: PartitionOrientation.Vertical, Cells: Math.Clamp(columns, 1, 12)), (Orientation: PartitionOrientation.Horizontal, Cells: Math.Clamp(rows, 1, 12)) };
        double Inside(PartitionOrientation orientation) => LayoutAxis.CrossedBy(orientation).Size(bin) - 2 * bin.WallThickness(project);
        if (counts.Any(c => c.Cells > 1 && Inside(c.Orientation) / c.Cells < project.Wall + 3)) return CommandResult.Rejected("This bin is too small for so many compartments.");
        bin.Partitions.Clear();
        foreach (var (orientation, cells) in counts)
            for (int i = 1; i < cells; i++)
            {
                var part = Add(project, bin, orientation, Inside(orientation) * i / cells);
                // Changing their number keeps the look.
                if (old is not null) (part.Thickness, part.UseDefaultThickness, part.Height) = (old.Thickness, old.UseDefaultThickness, old.Height);
            }
        document.SelectedPartitionIndex = -1;
        return CommandResult.Applied(bin.Partitions.Count > 0 ? $"Divided into {counts[0].Cells} × {counts[1].Cells}." : "Partitions removed.");
    }

    public CommandResult Handle(SetInside command, OrganizerDocument document)
    {
        var project = document.Project;
        var targets = document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).Select(i => project.Bins[i]).ToList();
        if (targets.Count == 0 && document.SelectedBin is { } selected) targets.Add(selected);
        document.SelectedPartitionIndex = -1;
        foreach (var bin in targets.Where(b => SetInside.Of(b) != command.Kind))
        {
            if (command.Kind == InsideKind.Block && Conflicts.InsertInstead(bin, project) is { } reason) return CommandResult.Rejected($"{bin.Name}: {reason}");
            bin.Insert = command.Kind == InsideKind.Block ? InsertDesign.Limited((bin.Insert ?? new()) with { IsUsed = true }) : bin.Insert is { Sections.Count: > 0 } block ? block with { IsUsed = false } : null;
            var result = command.Kind == InsideKind.Fixed ? Divide(document, bin, 2, 1) : CommandResult.Done;
            if (command.Kind != InsideKind.Fixed) bin.Partitions.Clear();
            else if (bin.Partitions.Count == 0) return result;
        }
        return CommandResult.Done;
    }

    public CommandResult Handle(SetAllPartitions command, OrganizerDocument document)
    {
        foreach (var part in document.SelectedBin?.Partitions ?? new())
        {
            part.Thickness = Math.Max(.6, command.Thickness ?? part.Thickness);
            part.UseDefaultThickness = Math.Abs(part.Thickness - document.Project.Wall) < .01;
            part.Height = Math.Max(2, command.Height ?? part.Height);
        }
        return CommandResult.Done;
    }

    public CommandResult Handle(DeletePartition command, OrganizerDocument document)
    {
        if (document.SelectedPartition is { } part) document.SelectedBin!.Partitions.Remove(part);
        return CommandResult.Done;
    }

    public CommandResult Handle(TurnPartition command, OrganizerDocument document)
    {
        if (document.SelectedPartition is { } part) part.Orientation = command.Orientation;
        return CommandResult.Done;
    }

    public CommandResult Handle(SetPartitionSize command, OrganizerDocument document)
    {
        if (document.SelectedPartition is not { } part) return CommandResult.Done;
        var project = document.Project;
        double oldLength = part.Length;
        part.Offset = Math.Max(part.Thickness / 2, command.Offset ?? part.Offset);
        part.Length = Math.Max(BinPartition.MinimumLength, command.Length ?? part.Length);
        part.Thickness = Math.Max(.6, command.Thickness ?? part.Thickness);
        part.UseDefaultThickness = Math.Abs(part.Thickness - project.Wall) < .01;
        part.Height = Math.Max(2, command.Height ?? part.Height);
        PartitionJoins.Snap(project, document.SelectedBin!, part, JoinReach, endResized: Math.Abs(part.Length - oldLength) > .01);
        return CommandResult.Done;
    }
}
