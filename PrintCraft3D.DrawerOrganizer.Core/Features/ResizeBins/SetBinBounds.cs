using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>Sets the selected bin's size and position. Width and depth are inside or overall sizes, as the project is set up. Values left out stay as they are.</summary>
public sealed record SetBinBounds(double? Width = null, double? Depth = null, double? X = null, double? Y = null, double? Height = null) : ICommand;

/// <summary>Chooses whether entered sizes mean the space inside a bin or its overall size.</summary>
public sealed record SetBinSizeMode(bool Inside) : ICommand;

/// <summary>Chooses whether resizing a bin moves the divider it shares with its neighbors.</summary>
public sealed record SetSharedDivider(bool Shared) : ICommand;

public sealed class SetBinBoundsFeature : IFeature<OrganizerDocument>,
    ICommandHandler<SetBinBounds, OrganizerDocument>, ICommandHandler<SetBinSizeMode, OrganizerDocument>, ICommandHandler<SetSharedDivider, OrganizerDocument>
{
    readonly SharedDividerResizer shared;
    public SetBinBoundsFeature(SharedDividerResizer shared) => this.shared = shared;

    public void Register(CommandDispatcher<OrganizerDocument> commands) =>
        commands.Handle<SetBinBounds>(this).Handle<SetBinSizeMode>(this).Handle<SetSharedDivider>(this);

    public CommandResult Handle(SetBinBounds command, OrganizerDocument document)
    {
        if (document.SelectedBin is null) return CommandResult.Done;
        var project = document.Project;
        var bin = document.SelectedBin;
        var before = document.Snapshot();
        double width = BinSize.ToOverall(project, command.Width ?? BinSize.ToEntered(project, bin.Width));
        double depth = BinSize.ToOverall(project, command.Depth ?? BinSize.ToEntered(project, bin.Depth));
        if (bin.Shape?.LockedRatio is { } ratio)
        {
            if (command.Width is not null) depth = width / ratio;
            else if (command.Depth is not null) width = depth * ratio;
        }
        var (oldWidth, oldDepth) = (bin.Width, bin.Depth);
        bin.ChangeHeight(command.Height ?? bin.Height);
        double x = command.X ?? bin.X, y = command.Y ?? bin.Y;
        SetExtent(project, bin, LayoutAxis.X, BinEdge.Left, BinEdge.Right, x, width);
        SetExtent(project, bin, LayoutAxis.Y, BinEdge.Front, BinEdge.Back, y, depth);
        // Typed values are meant exactly. Only if they do not fit, the bin may move about as far as it grew.
        BinSnapper.MakeFit(project, bin, Math.Max(0, width - oldWidth) + Math.Max(0, depth - oldDepth));
        if (LayoutRules.IsValid(project)) return CommandResult.Done;
        document.Project = ProjectJson.Restore(before);
        return CommandResult.Rejected("The requested size or position would overlap another bin or exceed the drawer clearance or gap.");
    }

    /// <summary>When only one edge changed and dividers are shared, the neighbors make room or fill up.</summary>
    void SetExtent(OrganizerProject project, Bin bin, LayoutAxis axis, BinEdge low, BinEdge high, double start, double size)
    {
        double moved = start - axis.Start(bin), grown = size - axis.Size(bin);
        bool shares = shared.CanResize(project, bin);
        if (shares && Math.Abs(moved) < .05 && Math.Abs(grown) > .05) shared.Resize(project, bin, ResizeStep.Start(bin, high), grown);
        else if (shares && Math.Abs(moved) > .05 && Math.Abs(grown + moved) < .2) shared.Resize(project, bin, ResizeStep.Start(bin, low), moved);
        else
        {
            axis.SetStart(bin, start);
            axis.SetSize(bin, size);
        }
    }

    public CommandResult Handle(SetBinSizeMode command, OrganizerDocument document)
    {
        document.Project.BinDimensionsAreInside = command.Inside;
        return CommandResult.Done;
    }

    public CommandResult Handle(SetSharedDivider command, OrganizerDocument document)
    {
        document.Project.SharedDivider = command.Shared;
        return CommandResult.Done;
    }
}

/// <summary>Converts between stored overall sizes and the sizes users enter.</summary>
public static class BinSize
{
    static double Walls(OrganizerProject project) => project.BinDimensionsAreInside ? 2 * project.Wall : 0;
    public static double ToEntered(OrganizerProject project, double overall) => Math.Max(0, overall - Walls(project));
    public static double ToOverall(OrganizerProject project, double entered) => Math.Max(project.MinimumBinSize, entered + Walls(project));
}
