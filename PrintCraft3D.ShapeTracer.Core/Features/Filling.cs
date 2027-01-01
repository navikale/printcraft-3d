using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;
using PrintCraft3D.ShapeTracer.Shapes;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Moves one edge of the selected cutout outwards, until the usual wall is left to the next cutout or to the edge of the box.</summary>
/// <param name="At">On that edge, in millimeters on the sheet as it is cut.</param>
public sealed record FillEdge((double X, double Y) At) : ICommand;

public sealed class FillFeature : IFeature<TraceDocument>, ICommandHandler<FillEdge, TraceDocument>
{
    readonly TraceModelBuilder models;
    readonly ItemsFeature items;
    public FillFeature(TraceModelBuilder models, ItemsFeature items) => (this.models, this.items) = (models, items);
    public void Register(CommandDispatcher<TraceDocument> commands) => commands.Handle<FillEdge>(this);

    /// <summary>What the edge is after it was moved, in the block.</summary>
    delegate Outline Front(double by);

    public CommandResult Handle(FillEdge command, TraceDocument document)
    {
        if (document.SelectedItem is not { IsUsed: true } item) return CommandResult.Cancelled("Select a cutout first.");
        var (project, camera) = (document.Project, models.Camera(document.Project, document.Photo));
        var parts = TraceModelBuilder.Parts(project, camera);
        var part = parts[document.Selected];
        if (Bin.Room(project.Block, TraceModelBuilder.Area(project, parts)) is not { } room) return CommandResult.Cancelled("There is no room in the box.");
        var others = parts.Where(p => p.Index != document.Selected && p.Placed is not null && !p.Item.IsJoinedWith(item))
            .Select(p => (p.Item.Name, Outlines: TraceModelBuilder.Opening(p.Placed!).Openings.Select(o => o.Lower).ToList())).ToList();
        var middle = part.Shape.Middle;
        (double X, double Y) InBlock((double X, double Y) q)
        {
            var turned = Snapping.Turned(((q.X - middle.X) * (item.IsMirrored ? -1 : 1), q.Y - middle.Y), item.Turn);
            return (turned.X + item.X, turned.Y + item.Y);
        }

        if (item is { IsDrawn: true, Form: not null })
        {
            // Simple forms stay what they are, and are only stretched.
            var (size, at) = (PocketForms.SizeOf(item), InBlock(command.At));
            var own = Snapping.Turned((at.X - item.X, at.Y - item.Y), -item.Turn);
            var (across, along, _) = new[] { (-1, 0, size.Width / 2 + own.X), (1, 0, size.Width / 2 - own.X), (0, -1, size.Height / 2 + own.Y), (0, 1, size.Height / 2 - own.Y) }.MinBy(s => Math.Abs(s.Item3));
            TracedItem Sized(double by) => PocketForms.Dragged(item, across, along, size.Width + Math.Abs(across) * by, size.Height + Math.Abs(along) * by);
            Outline Whole(double by)
            {
                var sized = Sized(by);
                return TracedInset.ToOutline(sized.Edge).ConvertAll(q => { var t = Snapping.Turned((q.X * (item.IsMirrored ? -1 : 1), q.Y), item.Turn); return (t.X + sized.X, t.Y + sized.Y); });
            }
            var (free, stop) = Free(by => { var whole = Whole(by); whole.Add(whole[0]); return whole; }, double.MaxValue, others, room, project.Block.Wall, item.Clearance);
            return free < .05 ? Full(stop) : Told(items.Handle(new ChangeItem(Sized(free), IsAlone: true), document), free, stop);
        }

        if (Stretch.Of(part.Shape.Outline, command.At, Direction) is not { } stretch) return CommandResult.Cancelled("This edge cannot be moved.");
        var (most, until) = Free(by => stretch.At(by).Front.ConvertAll(InBlock), stretch.Most, others, room, project.Block.Wall, item.Clearance);
        // It must not run into another part of the same tool.
        if (most >= .05 && stretch.Changed(most) is null)
        {
            double low = 0, high = most;
            for (int i = 0; i < 24; i++) (low, high) = stretch.Changed((low + high) / 2) is null ? (low, (low + high) / 2) : ((low + high) / 2, high);
            (most, until) = (low - project.Block.Wall - 2 * item.Clearance, "another part of this tool");
        }
        most = Math.Floor(most * 100 + 1e-6) / 100;
        return most < .05 || stretch.Changed(most) is not { } changed ? Full(until) : Told(items.Handle(new EditOutline(changed), document), most, until);

        // Curves go straight along the box if they nearly face that way.
        (double X, double Y) Direction((double X, double Y) normal)
        {
            double sign = item.IsMirrored ? -1 : 1, angle = Math.Atan2(normal.Y, normal.X * sign) * 180 / Math.PI + item.Turn, straight = 90 * Math.Round(angle / 90);
            if (Math.Abs(angle - straight) > 35) return normal;
            var turned = Snapping.Turned((1, 0), straight - item.Turn);
            return (turned.X * sign, turned.Y);
        }
    }

    static CommandResult Full(string stop) => CommandResult.Cancelled($"There is no more room up to {stop}.");
    static CommandResult Told(CommandResult result, double by, string stop) => result.Outcome == CommandOutcome.Cancelled ? result : CommandResult.Applied($"Moved the edge by {by:0.##} mm, up to {stop}.");

    /// <summary>How far an edge can go, and what is there. Walls that are thinner than usual already may stay so, but do not get thinner.</summary>
    static (double By, string Stop) Free(Front front, double most, IReadOnlyList<(string Name, List<Outline> Outlines)> others, Outline room, double gap, double clearance)
    {
        // What comes from rounding does not count. It is taken off again at the end.
        const double slip = .04;
        var start = front(0);
        var walls = others.Select(o => (o.Name, o.Outlines, Least: Math.Min(gap + clearance, Distance(start, o.Outlines)))).ToList();
        var edges = start.ConvertAll(q => Math.Min(clearance, Inside(room, q)));
        double at = 0, last = 0;
        string stop = "";
        while (at < most && at < 2000)
        {
            var (slack, by) = Slack(at);
            if (slack < -slip)
            {
                stop = by;
                double high = at;
                for (int i = 0; i < 20; i++) (last, high) = Slack((last + high) / 2).Slack < -slip ? (last, (last + high) / 2) : ((last + high) / 2, high);
                return (Math.Max(0, Math.Floor((last - slip) * 100 + .5) / 100), stop);
            }
            last = at;
            // Nothing can come closer than that without being noticed.
            at += Math.Max(slack, Math.Clamp(gap / 4, .1, .5));
        }
        if (Slack(most) is var (end, name) && end < -slip) return (Math.Max(0, last - slip), name);
        return (most, "the end of the edge beside it");

        (double Slack, string Stop) Slack(double by)
        {
            var now = front(by);
            (double, string) least = (double.MaxValue, "");
            for (int i = 0; i < now.Count; i++) if (Inside(room, now[i]) - edges[Math.Min(i, edges.Count - 1)] is var left && left < least.Item1) least = (left, "the edge of the box");
            foreach (var (name, outlines, needed) in walls) if (Distance(now, outlines) - needed is var left && left < least.Item1) least = (left, name);
            return least;
        }
    }

    /// <summary>Between an open line and outlines. 0 where the line is within one.</summary>
    static double Distance(Outline line, List<Outline> outlines)
    {
        double least = double.MaxValue;
        foreach (var outline in outlines)
        {
            if (line.Any(q => Outlines.Contains(outline, q))) return 0;
            for (int i = 0; i < outline.Count; i++)
            {
                var (a, b) = (outline[i], outline[(i + 1) % outline.Count]);
                foreach (var q in line) least = Math.Min(least, Outlines.DistanceToSegment(q, a, b));
                for (int k = 0; k + 1 < line.Count; k++) least = Math.Min(least, Outlines.DistanceToSegment(a, line[k], line[k + 1]));
            }
        }
        return least;
    }

    /// <summary>How far a place is from the edge of an area. Negative outside.</summary>
    static double Inside(Outline area, (double X, double Y) q) => Outlines.Length(OutlineEdits.Nearest(area, q).At, q) * (Outlines.Contains(area, q) ? 1 : -1);
}
