namespace PrintCraft3D.DrawerOrganizer.Domain;

public enum PartitionOrientation { Vertical, Horizontal }

/// <summary>A divider inside a bin. Offset, start and length are measured from the bin's inner walls.</summary>
public sealed class BinPartition
{
    public const double MinimumLength = 3;

    public string Name { get; set; } = "Partition";
    public PartitionOrientation Orientation { get; set; } = PartitionOrientation.Vertical;
    public double Offset { get; set; }
    public double Start { get; set; }
    public double Length { get; set; }
    public double Thickness { get; set; } = 2;
    public double Height { get; set; } = 20;
    public bool UseDefaultThickness { get; set; }
    public bool StartDetachedFromJoin { get; set; }
    public bool EndDetachedFromJoin { get; set; }
    public bool JoinStateInitialized { get; set; }

    public BinPartition Clone() => (BinPartition)MemberwiseClone();
    public double EffectiveThickness(OrganizerProject project) => UseDefaultThickness ? project.Wall : Thickness;
    public static string NameAt(int index) => $"P{index + 1:00}";
}
