using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Lips;

/// <summary>Puts a lip on the selected bins, or on all bins and the project's default. Sizes left out keep the default.</summary>
public sealed record ApplyLip(LipContour Contour, LipWalls Walls, double? Width, double? Height, bool AllBins) : ICommand;

public sealed class LipsFeature : IFeature<OrganizerDocument>, ICommandHandler<ApplyLip, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(ApplyLip command, OrganizerDocument document)
    {
        var project = document.Project;
        double width = command.Width ?? project.LipWidth, height = command.Height ?? project.LipHeight;
        var targets = command.AllBins ? project.Bins.ToList() : document.SelectedBins.Where(i => i >= 0 && i < project.Bins.Count).Select(i => project.Bins[i]).ToList();
        if (targets.Count == 0 && document.SelectedBin is { } selected) targets.Add(selected);
        // An inside lip stays within the existing bin footprint. Running the outside
        // clearance check for it could reject a valid profile because of unrelated
        // neighboring bins, making Apply appear to do nothing.
        if (command.Contour == LipContour.Outside && !OutsideLipFits(project, targets.ToHashSet(), command.Walls, width))
            return CommandResult.Rejected("This outside lip would cross the drawer edge or another bin. Bin size and position were kept unchanged; adjust the lip or gap and apply again.");

        if (command.AllBins) (project.Lip, project.LipWalls, project.LipWidth, project.LipHeight) = (command.Contour, command.Walls, width, height);
        foreach (var bin in targets)
        {
            (bin.Lip, bin.LipWalls, bin.LipWidth, bin.LipHeight) = (command.Contour, command.Walls, width, height);
            if (bin.IsComposite) bin.CompositeLipConfigured = true;
        }
        return CommandResult.Applied(command.AllBins
            ? $"Lip profile applied to all {project.Bins.Count} bins. Existing bin dimensions and positions were preserved."
            : $"Lip profile applied to {targets.Count} selected bin(s). Existing bin dimensions and positions were preserved.");
    }

    static bool OutsideLipFits(OrganizerProject project, HashSet<Bin> updated, LipWalls walls, double width)
    {
        double gap = project.LayoutGap;
        var bounds = project.Bins.Select(b =>
        {
            bool isUpdated = updated.Contains(b), outside = isUpdated || b.Lip == LipContour.Outside;
            var sides = isUpdated ? walls : b.LipWalls;
            double Lip(LipWalls side) => outside && sides.HasFlag(side) ? isUpdated ? width : b.LipWidth : 0;
            return (Left: b.X - Lip(LipWalls.Left), Right: b.X + b.Width + Lip(LipWalls.Right), Front: b.Y - Lip(LipWalls.Front), Back: b.Y + b.Depth + Lip(LipWalls.Back));
        }).ToList();
        const double eps = 1e-6;
        if (walls != LipWalls.None && project.HasShapedDrawer)
        {
            var area = DrawerArea.Of(project).Outline;
            if (updated.Any(b => !Outlines.IsInside(Outlines.Offset(BinOutlines.OuterOutline(b, project), (x, y) => -width * BinOutlines.LipShare(walls, x, y), check: false), area, .05))) return false;
        }
        if (bounds.Any(q => q.Left < (project.ClearanceLeft ?? 0) - eps || q.Front < (project.ClearanceFront ?? 0) - eps ||
            q.Right > project.DrawerWidth - (project.ClearanceRight ?? 0) + eps || q.Back > project.DrawerDepth - (project.ClearanceBack ?? 0) + eps)) return false;
        for (int i = 0; i < bounds.Count; i++)
            for (int j = i + 1; j < bounds.Count; j++)
            {
                var (a, b) = (bounds[i], bounds[j]);
                if (a.Left < b.Right + gap && a.Right + gap > b.Left && a.Front < b.Back + gap && a.Back + gap > b.Front) return false;
            }
        return true;
    }
}
