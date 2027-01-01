using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Editing;
using PrintCraft3D.ShapeTracer.Geometry;
using PrintCraft3D.ShapeTracer.Imaging;
using PrintCraft3D.ShapeTracer.Shapes;

namespace PrintCraft3D.ShapeTracer.Features;

/// <summary>Takes a photo in place of the present one, finds the sheet in it, and traces what lies on it.</summary>
public sealed record UsePhoto(TracePhoto Photo) : ICommand;
/// <summary>Looks for the corners of the sheet again.</summary>
public sealed record FindPaper : ICommand;
/// <summary>Changes how things are found, and traces them again. Things that are still there keep their settings.</summary>
public sealed record ChangeTrace(TraceSettings Trace) : ICommand;
/// <summary>Adds something to the things by hand, or takes it away.</summary>
public sealed record AddStroke(Stroke Stroke) : ICommand;
public sealed record ClearStrokes : ICommand;
/// <summary>Takes the edge of the selected thing from the photo again, without what was changed by hand.</summary>
public sealed record TraceAgain : ICommand;
/// <summary>Turns the photo by 90° with everything that was traced on it. The layout stays as it is.</summary>
public sealed record RotatePhoto(bool IsLeft) : ICommand;
/// <summary>Corrects the size of the sheet by a distance on it that is known.</summary>
/// <param name="From">In millimeters on the sheet, as large as it is taken to be now.</param>
/// <param name="Length">What the distance really is.</param>
public sealed record Calibrate((double X, double Y) From, (double X, double Y) To, double Length) : ICommand;

public sealed class PhotoFeature : IFeature<TraceDocument>, ICommandHandler<UsePhoto, TraceDocument>, ICommandHandler<FindPaper, TraceDocument>, ICommandHandler<ChangeTrace, TraceDocument>,
    ICommandHandler<AddStroke, TraceDocument>, ICommandHandler<ClearStrokes, TraceDocument>, ICommandHandler<Calibrate, TraceDocument>, ICommandHandler<RotatePhoto, TraceDocument>, ICommandHandler<TraceAgain, TraceDocument>
{
    readonly TraceStudio studio;
    readonly Arranger arranger;
    public PhotoFeature(TraceStudio studio, Arranger arranger) => (this.studio, this.arranger) = (studio, arranger);

    public void Register(CommandDispatcher<TraceDocument> commands) => commands.Handle<UsePhoto>(this).Handle<FindPaper>(this).Handle<ChangeTrace>(this).Handle<AddStroke>(this).Handle<ClearStrokes>(this).Handle<Calibrate>(this).Handle<RotatePhoto>(this).Handle<TraceAgain>(this);

    public CommandResult Handle(UsePhoto command, TraceDocument document)
    {
        document.Use(command.Photo);
        // What was painted and traced belongs to the photo before.
        document.Project = document.Project with { Trace = document.Project.Trace with { Strokes = Array.Empty<Stroke>() }, Items = document.Project.Items.Where(i => i.IsDrawn).ToArray() };
        return Look(document);
    }

    public CommandResult Handle(FindPaper command, TraceDocument document) => document.Photo is null ? CommandResult.Cancelled("Open a photo first.") : Look(document);

    CommandResult Look(TraceDocument document)
    {
        var settings = document.Project.Trace;
        if (studio.FindPaper(document.Photo!, settings) is not { } found)
        {
            document.Project = document.Project with { Trace = studio.Unplaced(document.Photo!, settings) };
            Trace(document);
            return CommandResult.Applied("The paper was not found. Drag the four corners to those of the paper.");
        }
        // A sheet of another size than the chosen one would make everything too wide and too short.
        var likely = studio.View(document.Photo!, found).LikelyPaper;
        if (likely is { } size) found = found with { Paper = found.Paper with { Size = size } };
        Move(document, found);
        var result = Trace(document);
        return likely is null ? result : CommandResult.Applied($"{result.Message} The paper has the proportions of {likely}, so this size was taken.");
    }

    /// <summary>Takes other settings. What was drawn by hand stays where it is in the photo.</summary>
    void Move(TraceDocument document, TraceSettings settings)
    {
        var (project, old) = (document.Project, document.Project.Trace);
        document.Project = project with { Trace = settings };
        if (document.Photo is not { } photo || (old.Paper.Width, old.Paper.Height) == (settings.Paper.Width, settings.Paper.Height) && old.Corners.SequenceEqual(settings.Corners)) return;
        if (studio.View(photo, old).View is not { } before || studio.View(photo, settings).View is not { } after) return;
        (double X, double Y) Place(double x, double y)
        {
            var q = after.ToSheet(before.ToPhoto((x, y)));
            return (Math.Round(q.X, 3), Math.Round(q.Y, 3));
        }
        IReadOnlyList<double> All(IReadOnlyList<double> points) => TracedInset.ToPoints(TracedInset.ToOutline(points).ConvertAll(q => Place(q.X, q.Y)));
        document.Project = document.Project with
        {
            Trace = settings with { Strokes = settings.Strokes.Select(s => s with { Points = All(s.Points) }).ToArray() },
            Items = project.Items.Select(i => i.IsDrawn ? i : i with
            {
                Edge = All(i.Edge), Holes = i.Holes.Select(All).ToArray(), Kept = i.Kept.Select(a => a.Select(All).ToArray()).ToArray(),
                Grabs = i.Grabs.Select(g => TraceModelBuilder.Moved(g, Place(g.X, g.Y))).ToArray(),
                StraightLines = i.StraightLines.Select(l =>
                {
                    var (a, b) = (Place(l.FromX, l.FromY), Place(l.ToX, l.ToY));
                    return l with { FromX = a.X, FromY = a.Y, ToX = b.X, ToY = b.Y };
                }).ToArray()
            }).ToArray()
        };
    }

    public CommandResult Handle(RotatePhoto command, TraceDocument document)
    {
        if (document.Photo is not { } photo) return CommandResult.Cancelled("Open a photo first.");
        int quarters = command.IsLeft ? 1 : 3;
        document.Use(photo.Turned(quarters));
        for (int i = 0; i < quarters; i++) document.Project = TurnedLeft(document.Project);
        return CommandResult.Applied($"Turned the photo to the {(command.IsLeft ? "left" : "right")}. The box stays as it is.");
    }

    /// <summary>What was found and drawn in a photo that is turned to the left by 90°.</summary>
    static TraceProject TurnedLeft(TraceProject project)
    {
        var trace = project.Trace;
        double height = trace.Paper.Height;
        (double X, double Y) Place(double x, double y) => (Math.Round(height - y, 3), x);
        IReadOnlyList<double> All(IReadOnlyList<double> points) => TracedInset.ToPoints(TracedInset.ToOutline(points).ConvertAll(q => Place(q.X, q.Y)));
        // The upper right corner becomes the upper left one.
        var corners = TracedInset.ToOutline(trace.Corners);
        return project with
        {
            Trace = trace with
            {
                Paper = trace.Paper with { IsUpright = !trace.Paper.IsUpright }, Corners = Enumerable.Range(1, 4).Select(i => corners[i % 4]).SelectMany(c => new[] { c.Y, Math.Round(1 - c.X, 6) }).ToArray(),
                Strokes = trace.Strokes.Select(s => s with { Points = All(s.Points) }).ToArray()
            },
            Items = project.Items.Select(i => i.IsDrawn ? i : i with
            {
                Edge = All(i.Edge), Holes = i.Holes.Select(All).ToArray(), Kept = i.Kept.Select(a => a.Select(All).ToArray()).ToArray(),
                Grabs = i.Grabs.Select(g => TraceModelBuilder.Moved(g, Place(g.X, g.Y)) with { Angle = g.Angle + 90 }).ToArray(),
                StraightLines = i.StraightLines.Select(l => (Line: l, From: Place(l.FromX, l.FromY), To: Place(l.ToX, l.ToY))).Select(l => l.Line with { FromX = l.From.X, FromY = l.From.Y, ToX = l.To.X, ToY = l.To.Y }).ToArray(),
                // Each side becomes the next one around: right, top, left, bottom.
                Straight = (StraightSides)((int)i.Straight << 1 | (int)i.Straight >> 3) & StraightSides.All,
                // It lies in its pocket as before.
                Turn = i.Turn + (i.IsMirrored ? 90 : -90)
            }).ToArray()
        };
    }

    public CommandResult Handle(Calibrate command, TraceDocument document)
    {
        var trace = document.Project.Trace;
        var (x, y) = (Math.Abs(command.To.X - command.From.X), Math.Abs(command.To.Y - command.From.Y));
        double length = Math.Sqrt(x * x + y * y), by = command.Length / length;
        if (document.Photo is null || length < 5) return CommandResult.Cancelled("Measure a longer distance on the paper first.");
        if (by is not (> .5 and < 2)) return CommandResult.Cancelled("This is too far from what was measured. Check the corners of the paper and its size first.");
        // A distance along one side tells nothing about the other side.
        const double slope = .2;
        double width = trace.Paper.Width * (x > slope * y ? by : 1), height = trace.Paper.Height * (y > slope * x ? by : 1);
        Move(document, trace with { Paper = trace.Paper with { Size = PaperSize.Custom, CustomWidth = Math.Round(width, 2), CustomHeight = Math.Round(height, 2), IsUpright = height > width } });
        Trace(document);
        return CommandResult.Applied(x <= slope * y ? "Corrected the size from top to bottom. Measure across as well." : y <= slope * x ? "Corrected the size from left to right. Measure from top to bottom as well." : "Corrected the size.");
    }

    public CommandResult Handle(ChangeTrace command, TraceDocument document)
    {
        var (old, next) = (document.Project.Trace, command.Trace);
        Move(document, document.Photo is { } photo && old.Paper == next.Paper && !old.Corners.SequenceEqual(next.Corners) ? studio.Followed(photo, old, next) : next);
        return Trace(document);
    }

    public CommandResult Handle(AddStroke command, TraceDocument document)
    {
        var trace = document.Project.Trace;
        document.Project = document.Project with { Trace = trace with { Strokes = trace.Strokes.Append(command.Stroke).ToArray() } };
        return Trace(document);
    }

    public CommandResult Handle(TraceAgain command, TraceDocument document)
    {
        if (document.SelectedItem is not { IsDrawn: false } item || document.Photo is null) return CommandResult.Cancelled("Select a tool from the photo first.");
        document.Project = document.Project with { Items = document.Project.Items.Select((t, i) => i == document.Selected ? item with { IsEdited = false, Straight = 0, StraightTurn = 0, StraightLines = Array.Empty<StraightLine>() } : t).ToArray() };
        Trace(document);
        int index = document.Project.Items.ToList().FindIndex(i => i.Id == item.Id);
        if (index >= 0) document.Project = document.Project with { Items = document.Project.Items.Select((t, i) => i == index ? ShapeFitter.Suited(t with { Style = ShapeStyle.Clean, IsSymmetric = false }) : t).ToArray() };
        return CommandResult.Applied("Took the edge from the photo again.");
    }

    public CommandResult Handle(ClearStrokes command, TraceDocument document)
    {
        document.Project = document.Project with { Trace = document.Project.Trace with { Strokes = Array.Empty<Stroke>() } };
        return Trace(document);
    }

    CommandResult Trace(TraceDocument document)
    {
        document.Settle();
        if (document.Photo is not { } photo) return CommandResult.Done;
        var found = studio.Things(photo, document.Project.Trace);
        var old = document.Project.Items.Where(i => !i.IsDrawn).ToList();
        var selected = document.SelectedItem;
        bool isFirst = old.Count == 0;
        var camera = studio.View(photo, document.Project.Trace).Camera;
        var order = old.ToList();
        var (items, added) = (new List<(TracedItem Item, int Place)>(), new List<TracedItem>());
        foreach (var thing in found.Take(TracedInset.MostPockets))
        {
            var (edge, holes) = (TracedInset.ToPoints(thing.Edge), thing.Holes.Select(TracedInset.ToPoints).ToArray());
            // The thing that was traced here before.
            if (old.Where(o => Shared(o.Edge, thing.Edge) > .3).MaxBy(o => Shared(o.Edge, thing.Edge)) is { } known)
            {
                old.Remove(known);
                if (known.IsEdited)
                {
                    items.Add((known, order.IndexOf(known)));
                    continue;
                }
                if (known == selected) selected = known with { Edge = edge, Holes = holes };
                items.Add((known with { Edge = edge, Holes = holes }, order.IndexOf(known)));
                continue;
            }
            var item = ShapeFitter.Suited(new() { Name = $"Tool {order.Count + added.Count + 1}", Edge = edge, Holes = holes });
            var grab = FingerGrabs.Across(ShapeFitter.Fit(item, camera).Outline);
            added.Add(item with { Grabs = new[] { TraceModelBuilder.Moved(grab, ShapeFitter.Seen((grab.X, grab.Y), item, camera)) } });
        }
        items.AddRange(old.Where(o => o.IsEdited).Select(o => (o, order.IndexOf(o))));
        // New ones come last, so the list does not jump.
        var kept = items.OrderBy(i => i.Place).Select(i => i.Item).Concat(document.Project.Items.Where(i => i.IsDrawn)).ToList();
        document.Project = document.Project with { Items = kept.Concat(added).ToArray() };
        document.Selected = selected is null ? 0 : Math.Max(0, document.Project.Items.ToList().IndexOf(selected));
        document.Settle();
        if (isFirst && added.Count > 0) document.Project = arranger.Arranged(document.Project, photo);
        else if (added.Count > 0) document.Project = arranger.Beside(document.Project, photo, Enumerable.Range(kept.Count, document.Project.Items.Count - kept.Count).ToList());
        return CommandResult.Applied(found.Count switch { 0 => "Nothing was found on the paper. Try a higher sensitivity.", 1 => "Found 1 thing on the paper.", _ => $"Found {found.Count} things on the paper." });
    }

    /// <summary>How much the areas around two edges have in common, from 0 to 1.</summary>
    static double Shared(IReadOnlyList<double> first, Outline second)
    {
        var (a, b) = (Polygons.Bounds(TracedInset.ToOutline(first)), Polygons.Bounds(second));
        double width = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X), height = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        return width <= 0 || height <= 0 ? 0 : width * height / (a.Width * a.Height + b.Width * b.Height - width * height);
    }
}
