using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Bins;

/// <summary>Adds a bin in the best free space.</summary>
public sealed record AddBin : ICommand;

public sealed class AddBinFeature : IFeature<OrganizerDocument>, ICommandHandler<AddBin, OrganizerDocument>
{
    readonly IUnitPreferences units;
    public AddBinFeature(IUnitPreferences units) => this.units = units;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(AddBin command, OrganizerDocument document)
    {
        var project = document.Project;
        if (FindSpace(project) is not { } space)
            return CommandResult.Rejected("No contiguous free space remains for another printable bin. Resize or remove bins to make room.");
        var added = space;
        project.Bins.Add(added);
        // Validate with the same full-layout rules used by resize and drop. This
        // prevents an edge candidate or merged footprint from poisoning all
        // subsequent editing.
        if (!LayoutRules.IsValid(project))
        {
            project.Bins.Remove(added);
            return CommandResult.Rejected("No free space remains that satisfies every drawer clearance and bin gap. Existing bins were left unchanged.");
        }
        document.SelectOnly(project.Bins.Count - 1);
        return CommandResult.Applied($"Added a {units.Format(space.Width)} × {units.Format(space.Depth)} {units.Label()} bin inside the configured clearances.");
    }

    /// <summary>Tries a grid-sized bin beside every wall and bin, and shrinks it to what is free there.</summary>
    static Bin? FindSpace(OrganizerProject project)
    {
        var insets = WallInsets.Of(project);
        double width = project.CellWidth, depth = project.CellDepth, gap = project.LayoutGap, min = project.MinimumBinSize;
        double right = project.DrawerWidth - insets.Right, back = project.DrawerDepth - insets.Back;
        var occupied = project.Bins.SelectMany(b => b.Cells).Select(c => c.Area).Concat(BlockedSpace.AsObstacles(project)).ToList();
        var xs = new HashSet<double> { insets.Left };
        var ys = new HashSet<double> { insets.Front };
        foreach (var o in occupied)
        {
            xs.UnionWith(new[] { o.X + o.Width + gap, o.X - gap - width });
            ys.UnionWith(new[] { o.Y + o.Height + gap, o.Y - gap - depth });
        }

        if (project.HasShapedDrawer)
        {
            var (cornerXs, cornerYs) = DrawerArea.Of(project).CornerLines();
            foreach (double x in cornerXs) xs.UnionWith(new[] { x, x - width });
            foreach (double y in cornerYs) ys.UnionWith(new[] { y, y - depth });
        }

        Bin? best = null;
        double bestScore = double.NegativeInfinity;
        foreach (double x in xs.Where(x => x >= insets.Left - .001 && x <= right - min))
            foreach (double y in ys.Where(y => y >= insets.Front - .001 && y <= back - min))
            {
                var space = Shrink(new(x, y, Math.Min(width, right - x), Math.Min(depth, back - y)), occupied, gap, min);
                if (space.Width < min || space.Height < min || occupied.Any(o => space.IsCloserThan(gap, o, 0))) continue;
                double area = space.Width * space.Height, cut = 0;
                var bin = project.NewBin(space.X, space.Y, space.Width, space.Height);
                if (!Footprints.IsInBounds(project, bin, bin.X, bin.Y))
                {
                    var outline = DrawerArea.Of(project).Trim(space);
                    if (outline.Count < 3) continue;
                    cut = area - Polygons.Area(outline);
                    var bounds = Polygons.Bounds(outline);
                    bin = project.NewBin(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    bin.Shape = DrawerFitter.ShapeFor(outline, bounds);
                    if (cut > area * .75 || !Footprints.IsInBounds(project, bin, bin.X, bin.Y)) continue;
                }
                // A whole rectangle is worth more than a slightly larger part of one.
                double score = area - cut * 1.2 - Math.Abs(width - space.Width) * depth * .2 - Math.Abs(depth - space.Height) * width * .2;
                if (score > bestScore) (best, bestScore) = (bin, score);
            }
        return best;
    }

    /// <summary>Cuts the width or depth, whichever keeps more area, until no bin is in the way.</summary>
    static Rect2 Shrink(Rect2 space, List<Rect2> occupied, double gap, double min)
    {
        for (int pass = 0; pass <= occupied.Count; pass++)
        {
            bool changed = false;
            foreach (var o in occupied)
            {
                if (!space.IsCloserThan(gap, o, 0)) continue;
                double width = o.X > space.X ? o.X - gap - space.X : 0, depth = o.Y > space.Y ? o.Y - gap - space.Y : 0;
                if (width >= min && width * space.Width >= depth * space.Height) space = space with { Width = Math.Min(space.Width, width) };
                else if (depth >= min) space = space with { Height = Math.Min(space.Height, depth) };
                else return default;
                changed = true;
            }
            if (!changed) break;
        }
        return space;
    }
}
