using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;

namespace PrintCraft3D.ShapeTracer.Features;

public sealed record ChangePrinter(Printer Printer) : ICommand;
/// <summary>Changes how the block is cut for the printer.</summary>
public sealed record ChangeSplit(SplitDesign Split) : ICommand;
/// <summary>Adds a cut at a good place. Those that are there now can be moved from then on.</summary>
public sealed record AddCut(bool IsUpright) : ICommand;
/// <summary>Moves cutouts apart where a cut leaves too little wall beside them. The block grows by as much.</summary>
public sealed record MakeRoomForCuts : ICommand;

public sealed class SplitFeature : IFeature<TraceDocument>, ICommandHandler<ChangePrinter, TraceDocument>, ICommandHandler<ChangeSplit, TraceDocument>, ICommandHandler<AddCut, TraceDocument>, ICommandHandler<MakeRoomForCuts, TraceDocument>
{
    readonly TraceModelBuilder models;
    public SplitFeature(TraceModelBuilder models) => this.models = models;

    public void Register(CommandDispatcher<TraceDocument> commands) => commands.Handle<ChangePrinter>(this).Handle<ChangeSplit>(this).Handle<AddCut>(this).Handle<MakeRoomForCuts>(this);

    public CommandResult Handle(ChangePrinter command, TraceDocument document)
    {
        document.Project = document.Project with { Printer = command.Printer };
        return CommandResult.Done;
    }

    public CommandResult Handle(ChangeSplit command, TraceDocument document)
    {
        var (before, split) = (document.Project.Split, command.Split);
        // Own cuts begin with those that are there.
        if (split.Mode == SplitMode.Own && before.Mode != SplitMode.Own && split.Cuts.SequenceEqual(before.Cuts) && Split(document) is { Cuts.Count: > 0 } now) split = split with { Cuts = now.Cuts };
        document.Project = document.Project with { Split = split };
        return CommandResult.Done;
    }

    BoxSplit? Split(TraceDocument document)
    {
        var project = document.Project;
        var parts = TraceModelBuilder.Parts(project, models.Camera(project, document.Photo));
        var area = TraceModelBuilder.Area(project, parts);
        return area.Width <= 0 ? null : new(project, parts, area, TraceModelBuilder.HeightOf(project), null);
    }

    public CommandResult Handle(AddCut command, TraceDocument document)
    {
        if (Split(document) is not { } split) return CommandResult.Cancelled("There is no block to cut yet.");
        if (split.Another(command.IsUpright) is not { } cut) return CommandResult.Cancelled("The pieces are too small to be cut again.");
        document.Project = document.Project with { Split = document.Project.Split with { Mode = SplitMode.Own, Cuts = split.Cuts.Append(cut).ToArray() } };
        return CommandResult.Applied("Cut added. Drag it in the layout, or enter its place.");
    }

    public CommandResult Handle(MakeRoomForCuts command, TraceDocument document)
    {
        const double more = .02;
        int moved = 0;
        for (int round = 0; round < 60 && Split(document) is { } split; round++)
        {
            if (split.Lines.FirstOrDefault(split.IsThin) is not { } line) break;
            double wall = split.Wall, lacking = 2 * wall - line.LowWall - line.HighWall;
            var project = document.Project;
            bool isOwn = project.Split.Mode == SplitMode.Own;
            double shift = lacking > 0 ? Math.Ceiling((lacking + more) * 10) / 10 : 0;
            if (shift > 0)
            {
                // Everything beyond the cut goes along, so nothing gets closer to anything else.
                var parts = TraceModelBuilder.Parts(project, models.Camera(project, document.Photo));
                double Middle(int i)
                {
                    if (parts[i].Placed is not { } placed) return line.IsUpright ? project.Items[i].X : project.Items[i].Y;
                    var bounds = Polygons.Bounds(placed.Outline);
                    return line.IsUpright ? bounds.X + bounds.Width / 2 : bounds.Y + bounds.Height / 2;
                }
                var beyond = Together.Units(project, Enumerable.Range(0, project.Items.Count)).Where(u => u.Average(Middle) > line.At).SelectMany(u => u).ToHashSet();
                var (x, y) = line.IsUpright ? (shift, 0.0) : (0.0, shift);
                project = Bin.Moved(project, x, y, beyond.Contains);
                var block = project.Block;
                if (line.IsUpright && block.Width > 0 || !line.IsUpright && block.Depth > 0)
                {
                    if ((line.IsUpright ? block.Width : block.Depth) + shift > 1000) return CommandResult.Cancelled("The box would get too large.");
                    project = project with { Block = line.IsUpright ? block with { Width = Math.Round(block.Width + shift, 2) } : block with { Depth = Math.Round(block.Depth + shift, 2) } };
                }
            }
            // The cut goes to the middle of the new wall, and those beyond it stay with their cutouts.
            double at = shift > 0 ? line.At + (line.HighWall + shift - line.LowWall) / 2 : line.At + (line.LowWall < wall ? wall - line.LowWall + more : line.HighWall - wall - more);
            if (isOwn) project = project with
            {
                Split = project.Split with
                {
                    Cuts = project.Split.Cuts.Select((c, i) => i == line.Cut ? c with { At = at } : c.IsUpright == line.IsUpright ? c.At > line.At ? c with { At = c.At + shift } : c : c.Beside > line.At ? c with { Beside = c.Beside + shift } : c).ToArray()
                }
            };
            // The middle of a block with a set size is the origin.
            if (shift > 0 && (line.IsUpright ? project.Block.Width : project.Block.Depth) > 0) project = line.IsUpright ? Bin.Moved(project, -shift / 2, 0) : Bin.Moved(project, 0, -shift / 2);
            document.Project = project;
            document.Settle();
            moved++;
        }
        if (moved == 0) return CommandResult.Cancelled("There is enough wall beside every cut.");
        return Split(document) is { } left && left.Lines.Any(left.IsThin) ? CommandResult.Applied("Some walls beside the cuts are still thin. Move the cutouts there apart.") : CommandResult.Applied($"There is a wall of {Bin.Wall(document.Project.Block):0.##} mm at both sides of every cut now.");
    }
}
