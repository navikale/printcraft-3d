using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Drawer;

/// <summary>Replaces all bins with an even grid. Values left out keep the project's current ones.</summary>
public sealed record ApplyGrid(int? Rows = null, int? Columns = null, double? Gap = null) : ICommand;

public sealed class ApplyGridFeature : IFeature<OrganizerDocument>, ICommandHandler<ApplyGrid, OrganizerDocument>
{
    const int MaximumCount = 12;

    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle(this);

    public CommandResult Handle(ApplyGrid command, OrganizerDocument document)
    {
        var project = document.Project;
        int rows = Math.Clamp(command.Rows ?? project.Rows, 1, MaximumCount), columns = Math.Clamp(command.Columns ?? project.Columns, 1, MaximumCount);
        double requestedGap = Math.Max(0, command.Gap ?? project.Gap);
        // Capture the current lip footprint before replacing bins, then fit the new grid
        // inside each configured drawer-side clearance instead of resetting those insets.
        double gap = requestedGap + 2 * project.LipOverhang;
        var insets = WallInsets.Of(project);
        double width = (project.DrawerWidth - insets.Left - insets.Right - (columns - 1) * gap) / columns;
        double depth = (project.DrawerDepth - insets.Front - insets.Back - (rows - 1) * gap) / rows;
        if (Math.Min(width, depth) < project.MinimumBinSize - .001)
            return CommandResult.Rejected("That grid cannot fit inside the drawer with the current fit clearances and gap. Existing bins were kept.");

        var bins = new List<Bin>();
        var old = (project.Rows, project.Columns, project.Gap);
        (project.Rows, project.Columns, project.Gap) = (rows, columns, requestedGap);
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                var cell = new Rect2(insets.Left + x * (width + gap), insets.Front + y * (depth + gap), width, depth);
                if (project.HasShapedDrawer || project.BlockedAreas.Count > 0) bins.AddRange(DrawerFitter.Fill(project, cell, project.TrimGrid));
                else bins.Add(project.NewBin(cell.X, cell.Y, cell.Width, cell.Height));
            }
        if (bins.Count == 0)
        {
            (project.Rows, project.Columns, project.Gap) = old;
            return CommandResult.Rejected("No cell of that grid fits inside the drawer's outline. Existing bins were kept.");
        }
        project.Bins = bins;
        project.Template = null;
        project.RenumberBins();
        document.SelectOnly(0);
        return CommandResult.Applied(LayoutRules.IsValid(project)
            ? "Grid applied inside the configured drawer clearances."
            : "Grid applied; review the fit-clearance dimensions for this layout.");
    }
}
