using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

public sealed class Bin
{
    public string Name { get; set; } = "Bin";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Depth { get; set; }
    public double Height { get; set; }
    public LipContour Lip { get; set; } = LipContour.Inside;
    public LipWalls LipWalls { get; set; } = LipWalls.Left;
    public double LipWidth { get; set; } = 1.5;
    public double LipHeight { get; set; } = 1.5;
    public List<BinPartition> Partitions { get; set; } = new();
    /// <summary>Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public BinLabel? Label { get; set; }
    /// <summary>A loose block with holes, slots and compartments. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public InsertDesign? Insert { get; set; }
    /// <summary>A loose lid. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public BinLid? Lid { get; set; }
    /// <summary>Hooks at the back. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public HookDesign? Hooks { get; set; }
    /// <summary>The outline within the width and depth, or null for a rectangle. Merged bins have cells instead.</summary>
    public FootprintShape? Shape { get; set; }
    /// <summary>The bin's own corner radius, or null for the project's.</summary>
    public double? CornerRadius { get; set; }
    /// <summary>The cells of a merged bin whose outline is not a rectangle.</summary>
    public List<Bin>? CompositeBins { get; set; }
    public bool CompositeLipConfigured { get; set; }
    public bool CompositePartitionsConverted { get; set; }
    public double CompositeJoinGap { get; set; }

    [JsonIgnore] public bool IsComposite => CompositeBins is { Count: > 0 };
    [JsonIgnore] public bool IsShaped => !IsComposite && Shape is { IsPlain: false };
    /// <summary>True if the bin is cut to the drawer's outline, so that its own depends on where it stands.</summary>
    [JsonIgnore] public bool FollowsDrawer => IsShaped && Shape!.Kind == ShapeKind.Drawer;
    /// <summary>True if the bin is not a plain rectangle.</summary>
    [JsonIgnore] public bool HasOutline => IsComposite || IsShaped;
    [JsonIgnore] public Rect2 Area => new(X, Y, Width, Depth);
    [JsonIgnore] public bool HasLip => LipWalls != LipWalls.None && LipWidth > 0 && LipHeight > 0;
    /// <summary>The rectangles the bin occupies: its cells, or itself.</summary>
    [JsonIgnore] public IReadOnlyList<Bin> Cells => IsComposite ? CompositeBins! : new[] { this };

    /// <summary>Thickness of the bin's walls. Very small bins get thinner walls so that some space remains.</summary>
    public double WallThickness(OrganizerProject project) => Math.Min(project.Wall, Math.Min(Width, Depth) * .35);

    /// <summary>Distance the lip reaches out of, or into, the bin.</summary>
    public double EffectiveLipWidth(OrganizerProject project) => Math.Min(LipWidth, Math.Max(.1, (Math.Min(Width, Depth) - 2 * WallThickness(project)) * .45));

    /// <summary>The gap between the cells of a merged bin. It stays as it was when the project's gap changes.</summary>
    public double JoinGap(OrganizerProject project) => CompositeJoinGap > 0 ? CompositeJoinGap : project.LayoutGap;

    /// <summary>Changes the height, for a merged bin of all its cells.</summary>
    public void ChangeHeight(double height)
    {
        if (height == Height) return;
        Height = height;
        if (!IsComposite) return;
        foreach (var cell in CompositeBins!) cell.Height = height;
    }

    public IEnumerable<Bin> Leaves() => IsComposite ? CompositeBins!.SelectMany(c => c.Leaves()) : new[] { this };

    public Bin Clone()
    {
        var copy = (Bin)MemberwiseClone();
        copy.Partitions = Partitions.Select(p => p.Clone()).ToList();
        copy.CompositeBins = CompositeBins?.Select(c => c.Clone()).ToList();
        return copy;
    }

    public Bin CloneAt(double x, double y)
    {
        var copy = Clone();
        copy.MoveTo(x, y);
        return copy;
    }

    public void MoveTo(double x, double y)
    {
        double dx = x - X, dy = y - Y;
        (X, Y) = (x, y);
        if (!IsComposite) return;
        foreach (var cell in CompositeBins!) (cell.X, cell.Y) = (cell.X + dx, cell.Y + dy);
    }

    /// <summary>Makes a merged bin's bounds enclose its cells again after they changed.</summary>
    public void FitBoundsToCells()
    {
        if (!IsComposite) return;
        X = Cells.Min(c => c.X);
        Y = Cells.Min(c => c.Y);
        Width = Cells.Max(c => c.X + c.Width) - X;
        Depth = Cells.Max(c => c.Y + c.Depth) - Y;
    }

    public void TakeLipFrom(OrganizerProject project)
    {
        Lip = project.Lip;
        LipWalls = project.LipWalls;
        LipWidth = project.LipWidth;
        LipHeight = project.LipHeight;
        CompositeLipConfigured = IsComposite;
    }
}
