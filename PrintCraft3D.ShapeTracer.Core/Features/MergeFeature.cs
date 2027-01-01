using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Makes the selected cutout and another one a single tool, which moves together and stays on one piece.</summary>
/// <param name="Other">In the list of all things.</param>
/// <param name="OpensWall">Also takes away the wall between them.</param>
public sealed record MergeItems(int Other, bool OpensWall) : ICommand;

public sealed class MergeFeature : IFeature<TraceDocument>, ICommandHandler<MergeItems, TraceDocument>
{
    /// <summary>Wider walls are not opened, in millimeters.</summary>
    public const double MostWall = 30;

    readonly TraceModelBuilder models;
    public MergeFeature(TraceModelBuilder models) => this.models = models;
    public void Register(CommandDispatcher<TraceDocument> commands) => commands.Handle<MergeItems>(this);

    static List<Outline> Loops(TracedPart part) => part.Placed is { } placed ? TraceModelBuilder.Opening(placed).Openings.Select(o => o.Lower).ToList() : new();

    /// <summary>The wall between the selected cutout and all others, the closest first.</summary>
    public static IReadOnlyList<(int Index, double Wall)> Neighbors(TraceProject project, CameraPose? camera, int index)
    {
        var parts = TraceModelBuilder.Parts(project, camera);
        var unit = Together.Unit(project, index);
        var own = unit.SelectMany(i => Loops(parts[i])).ToList();
        if (own.Count == 0) return Array.Empty<(int, double)>();
        return Together.Units(project, Enumerable.Range(0, parts.Count).Where(i => !unit.Contains(i) && parts[i].Placed is not null)).Select(u =>
        {
            var wall = new Spacing(u.SelectMany(i => Loops(parts[i])), 0).Thinnest(own, 1e4);
            return (Index: u[0], Wall: wall?.Width ?? double.MaxValue);
        }).Where(n => n.Wall < 1e4).OrderBy(n => n.Wall).ToList();
    }

    public CommandResult Handle(MergeItems command, TraceDocument document)
    {
        var project = document.Project;
        if (document.SelectedItem is not { } item || command.Other < 0 || command.Other >= project.Items.Count || command.Other == document.Selected) return CommandResult.Cancelled("Select a tool first.");
        var other = project.Items[command.Other];
        if (item.IsJoinedWith(other)) return CommandResult.Cancelled("They are one tool already.");
        var openings = command.OpensWall ? Between(project, models.Camera(project, document.Photo), document.Selected, command.Other) : Array.Empty<TracedItem>();
        if (command.OpensWall && openings.Count == 0) return CommandResult.Cancelled("The wall between them cannot be opened. Move them closer together.");
        if (project.Items.Count + openings.Count > TracedInset.MostPockets) return CommandResult.Cancelled($"There can be no more than {TracedInset.MostPockets} pockets.");
        project = Together.Settled(project, document.Selected, command.Other, OverlapChoice.Merge);
        int group = project.Items[document.Selected].Group, next = project.Items.Max(i => i.Id);
        document.Project = project with { Items = project.Items.Concat(openings.Select((o, k) => o with { Id = next + 1 + k, Group = group })).ToArray() };
        return CommandResult.Applied($"{item.Name} and {other.Name} are one tool now.");
    }

    /// <summary>What to open so that two cutouts become one, without coming close to others.</summary>
    static IReadOnlyList<TracedItem> Between(TraceProject project, CameraPose? camera, int one, int two)
    {
        const double wider = 6, into = .6, least = 3;
        var parts = TraceModelBuilder.Parts(project, camera);
        var (first, second) = (Together.Unit(project, one), Together.Unit(project, two));
        List<Outline> Of(IEnumerable<int> unit) => unit.SelectMany(i => Loops(parts[i])).ToList();
        var (a, b) = (Of(first), Of(second));
        if (a.Count == 0 || b.Count == 0 || new Spacing(b, 0).Thinnest(a, MostWall) is not { Width: > 0 } wall) return Array.Empty<TracedItem>();
        double width = wall.Width + wider;
        var others = Of(Enumerable.Range(0, parts.Count).Except(first).Except(second));
        // Closes the gap as if both were one, but not the notches that each has by itself.
        var both = DistanceField.Closed(a.Concat(b).ToList(), width);
        if (both.Count == 0) return Array.Empty<TracedItem>();
        var fields = new[] { a, b }.Select(s => DistanceField.Of(DistanceField.Closed(s, width), 3)).ToList();
        var (closed, rest) = (DistanceField.Of(both, 3), others.Count > 0 ? DistanceField.Of(others, project.Block.Wall + 2) : null);
        var area = new DistanceField(Polygons.Bounds(both.SelectMany(o => o).ToList()).Inflate(2), 3);
        for (int y = 0; y < area.Rows; y++)
            for (int x = 0; x < area.Columns; x++)
            {
                var q = area.At(x, y);
                double value = Math.Max(closed.Distance(q), Math.Max(-fields[0].Distance(q), -fields[1].Distance(q)) - into);
                if (rest is not null) value = Math.Max(value, project.Block.Wall - rest.Distance(q));
                area.Values[y * area.Columns + x] = (float)value;
            }
        // Only what reaches both.
        var found = area.Contour(0).Where(o => Polygons.SignedArea(o) > 0 && Polygons.Area(o) > least && fields.All(f => o.Any(q => f.Distance(q) < 0))).ToList();
        double depth = Math.Min(project.Items[one].PocketDepth, project.Items[two].PocketDepth);
        return found.Select((o, i) =>
        {
            var bounds = Polygons.Bounds(o);
            return new TracedItem
            {
                Name = found.Count > 1 ? $"Opening {i + 1}" : "Opening", IsDrawn = true, IsExact = true, Style = ShapeStyle.Traced, Smoothing = 0, GapWidth = 0, Edge = TracedInset.ToPoints(o), Depth = depth,
                X = Math.Round(bounds.X + bounds.Width / 2, 3), Y = Math.Round(bounds.Y + bounds.Height / 2, 3), Joins = new[] { project.Items[one].Id, project.Items[two].Id }
            };
        }).ToList();
    }
}
