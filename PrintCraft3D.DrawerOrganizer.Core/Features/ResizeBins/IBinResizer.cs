using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.ResizeBins;

/// <summary>A resize in progress. <see cref="Line"/> is the coordinate of the edge being moved.</summary>
public sealed class ResizeStep
{
    public ResizeStep(BinEdge edge, double line) => (Edge, Line) = (edge, line);
    public static ResizeStep Start(Bin bin, BinEdge edge) => new(edge, edge.Position(bin));

    public BinEdge Edge { get; }
    /// <summary>A merged bin can have several edges on the same side. Only those on this line move.</summary>
    public double Line { get; }
}

/// <summary>One way of moving a bin's edge. Add an implementation to support a new behavior.</summary>
public interface IBinResizer
{
    bool CanResize(OrganizerProject project, Bin bin);
    /// <summary>Moves the edge by the distance, or as far as possible.</summary>
    void Resize(OrganizerProject project, Bin bin, ResizeStep step, double distance);
}

/// <summary>Resizes any bin with the first resizer that supports it.</summary>
public sealed class BinResizers
{
    readonly IReadOnlyList<IBinResizer> resizers;
    public BinResizers(params IBinResizer[] resizers) => this.resizers = resizers;

    public void Resize(OrganizerProject project, Bin bin, ResizeStep step, double distance) =>
        resizers.First(r => r.CanResize(project, bin)).Resize(project, bin, step, distance);
}
