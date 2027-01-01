using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Features.Partitions;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Shapes;

/// <summary>Gives the selected bins, or all, another shape within their present width and depth.</summary>
public sealed record SetBinShape(ShapeKind Kind, bool AllBins = false) : ICommand;

/// <summary>Changes the sizes of the selected bin's shape, and of the other chosen bins with the same kind of shape.</summary>
public sealed record EditBinShape(ShapeEdit Edit, bool AllBins = false) : ICommand;

/// <summary>Sets the corner radius of the selected bins, or returns to the project's for null.</summary>
public sealed record SetBinRadius(double? Radius, bool AllBins = false) : ICommand;

/// <summary>Turns the selected bin counter-clockwise by 90°.</summary>
public sealed record TurnBin : ICommand;

/// <summary>Mirrors the selected bin left to right, or front to back.</summary>
public sealed record FlipBin(bool Sideways) : ICommand;

/// <summary>Makes an oval a circle, or the sides of a polygon equal.</summary>
public sealed record MakeBinRegular : ICommand;

public sealed record LockBinProportions(bool Locked) : ICommand;

/// <summary>Uses an outline, in millimeters, for the selected bin. It is scaled down if it does not fit in its place.</summary>
public sealed record ImportBinOutline(IReadOnlyList<(double X, double Y)> Outline) : ICommand;

public sealed class BinShapesFeature : IFeature<OrganizerDocument>,
    ICommandHandler<SetBinShape, OrganizerDocument>, ICommandHandler<EditBinShape, OrganizerDocument>, ICommandHandler<SetBinRadius, OrganizerDocument>,
    ICommandHandler<TurnBin, OrganizerDocument>, ICommandHandler<FlipBin, OrganizerDocument>, ICommandHandler<MakeBinRegular, OrganizerDocument>,
    ICommandHandler<LockBinProportions, OrganizerDocument>, ICommandHandler<ImportBinOutline, OrganizerDocument>
{
    const double TurnReach = 40;
    const string DoesNotFit = "That shape does not fit: it would be too narrow for the walls, leave the drawer, or touch another bin. The previous shape was kept.";

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<SetBinShape>(this).Handle<EditBinShape>(this).Handle<SetBinRadius>(this)
        .Handle<TurnBin>(this).Handle<FlipBin>(this).Handle<MakeBinRegular>(this).Handle<LockBinProportions>(this).Handle<ImportBinOutline>(this);

    static List<Bin> Targets(OrganizerDocument document, bool all)
    {
        var bins = document.Project.Bins;
        if (all) return bins.ToList();
        var chosen = document.SelectedBins.Where(i => i >= 0 && i < bins.Count).Select(i => bins[i]).ToList();
        if (chosen.Count == 0 && document.SelectedBin is { } selected) chosen.Add(selected);
        return chosen;
    }

    /// <summary>Changes bins and takes everything back if one of them no longer fits.</summary>
    static CommandResult Change(OrganizerDocument document, IReadOnlyList<Bin> bins, Action<Bin> change, string done, string refused = DoesNotFit)
    {
        var before = document.Snapshot();
        foreach (var bin in bins) change(bin);
        var project = document.Project;
        project.Normalize();
        DrawerFitter.Tighten(project);
        foreach (var bin in bins.Where(b => !b.IsComposite)) PartitionJoins.Refit(project, bin);
        if (bins.All(b => DrawerFitter.Fits(project, b))) return CommandResult.Applied(done);
        document.Project = ProjectJson.Restore(before);
        return CommandResult.Rejected(refused);
    }

    public CommandResult Handle(SetBinShape command, OrganizerDocument document)
    {
        var project = document.Project;
        var bins = Targets(document, command.AllBins);
        return Change(document, bins, bin =>
        {
            var shape = command.Kind switch
            {
                ShapeKind.Rectangle => null,
                ShapeKind.Custom => CustomOutline.Of(bin, project),
                _ => FootprintShape.Preset(command.Kind, bin.Width, bin.Depth)
            };
            (bin.CompositeBins, bin.Shape) = (null, shape);
        }, $"Shape changed for {bins.Count} bin(s).");
    }

    public CommandResult Handle(EditBinShape command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { Shape: { } edited }) return CommandResult.Done;
        var bins = Targets(document, command.AllBins).Where(b => b.Shape?.Kind == edited.Kind).ToList();
        return Change(document, bins, bin => bin.Shape = command.Edit.ApplyTo(bin.Shape!), "Shape updated.");
    }

    public CommandResult Handle(SetBinRadius command, OrganizerDocument document) =>
        Change(document, Targets(document, command.AllBins), bin => bin.CornerRadius = command.Radius, command.Radius is null ? "The bins use the default corner radius." : "Corner radius updated.");

    public CommandResult Handle(TurnBin command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } selected) return CommandResult.Done;
        var project = document.Project;
        return Change(document, new[] { selected }, bin =>
        {
            double x = bin.X + (bin.Width - bin.Depth) / 2, y = bin.Y + (bin.Depth - bin.Width) / 2;
            BinTurner.Turn(project, bin);
            if (DrawerFitter.Fits(project, bin)) return;
            var others = Footprints.ObstaclesFor(project, bin);
            if (ContactFinder.Nearest(x, y, TurnReach, (tx, ty) => Footprints.IsFree(project, bin, tx, ty, others)) is { } spot) bin.MoveTo(spot.X, spot.Y);
        }, "Bin turned by 90°.", "There is no room to turn this bin here. Move or shrink it first.");
    }

    public CommandResult Handle(FlipBin command, OrganizerDocument document) => document.SelectedBin is not { } selected ? CommandResult.Done
        : Change(document, new[] { selected }, bin => BinTurner.Flip(document.Project, bin, command.Sideways), "Bin mirrored.");

    public CommandResult Handle(MakeBinRegular command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { Shape: { } shape } selected) return CommandResult.Done;
        double ratio = shape.RegularRatio;
        return Change(document, new[] { selected }, bin =>
        {
            double width = Math.Min(bin.Width, bin.Depth * ratio), depth = width / ratio;
            bin.Shape = shape with { LockedRatio = shape.LockedRatio is null ? null : ratio };
            DrawerFitter.SetBounds(bin, new(bin.X + (bin.Width - width) / 2, bin.Y + (bin.Depth - depth) / 2, width, depth));
        }, "All sides of the bin are equal now.");
    }

    public CommandResult Handle(LockBinProportions command, OrganizerDocument document)
    {
        if (document.SelectedBin is { Shape: { } shape } bin) bin.Shape = shape with { LockedRatio = command.Locked ? bin.Width / bin.Depth : null };
        return CommandResult.Done;
    }

    public CommandResult Handle(ImportBinOutline command, OrganizerDocument document)
    {
        if (document.SelectedBin is not { } bin) return CommandResult.Done;
        var outline = Outlines.Clean(command.Outline, .005);
        if (!Outlines.IsSimple(outline)) return CommandResult.Rejected("The outline in that file crosses itself, so it cannot be a bin.");
        var (bounds, place) = (Polygons.Bounds(outline), bin.Area);
        var shape = FootprintShape.FromPoints(outline, bounds);
        CommandResult Place(double scale, string done) => Change(document, new[] { document.SelectedBin! }, b =>
        {
            (b.CompositeBins, b.Shape) = (null, shape);
            DrawerFitter.SetBounds(b, new(place.X, place.Y, bounds.Width * scale, bounds.Height * scale));
        }, done);
        var result = Place(1, "Outline imported at its original size.");
        return result.Outcome == CommandOutcome.Applied ? result
            : Place(Math.Min(place.Width / bounds.Width, place.Height / bounds.Height), "Outline imported and scaled to the size of the bin, because its original size does not fit here.");
    }
}
