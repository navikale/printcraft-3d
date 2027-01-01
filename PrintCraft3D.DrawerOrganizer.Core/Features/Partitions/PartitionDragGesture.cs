using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;

namespace PrintCraft3D.DrawerOrganizer.Features.Partitions;

public enum PartitionGrip { Whole, Start, End }

/// <summary>Dragging the selected partition, or one of its ends.</summary>
public sealed class PartitionDragGesture : IGesture
{
    readonly OrganizerDocument document;
    readonly PartitionGrip grip;
    readonly string before;

    public PartitionDragGesture(OrganizerDocument document, PartitionGrip grip)
    {
        (this.document, this.grip, before) = (document, grip, document.Snapshot());
    }

    public BinPartition Partition => document.SelectedPartition!;

    /// <param name="joinReach">Distance at which ends join walls and other partitions.</param>
    public void MoveBy(double dx, double dy, double joinReach)
    {
        const double min = BinPartition.MinimumLength;
        var (project, bin, part) = (document.Project, document.SelectedBin!, Partition);
        var across = LayoutAxis.CrossedBy(part.Orientation);
        double walls = 2 * bin.WallThickness(project), span = across.Other.Size(bin) - walls;
        var (sideways, along) = part.Orientation == PartitionOrientation.Vertical ? (dx, dy) : (dy, dx);
        switch (grip)
        {
            case PartitionGrip.Start:
                double end = part.Start + part.Length;
                part.Start = Math.Clamp(part.Start + along, 0, Math.Max(0, end - min));
                part.Length = end - part.Start;
                break;
            case PartitionGrip.End:
                part.Length = Math.Clamp(part.Length + along, min, Math.Max(min, span - part.Start));
                break;
            default:
                double half = part.EffectiveThickness(project) / 2;
                part.Offset = Math.Clamp(part.Offset + sideways, half, Math.Max(half, across.Size(bin) - walls - half));
                part.Start = Math.Clamp(part.Start + along, 0, Math.Max(0, span - part.Length));
                break;
        }
        PartitionJoins.Snap(project, bin, part, joinReach, grip == PartitionGrip.Start, grip == PartitionGrip.End);
    }

    public string? Complete()
    {
        document.RecordIfChanged(before);
        return null;
    }

    public void Cancel() => document.Project = ProjectJson.Restore(before);
}
