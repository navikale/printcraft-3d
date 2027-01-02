using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>A drawer and the bins in it. This is also the content of a project file; all lengths are in millimeters.</summary>
public sealed class OrganizerProject
{
    public const string DefaultName = "Drawer Organizer";

    public string Name { get; set; } = DefaultName;
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; set; }
    public double DrawerWidth { get; set; } = 215.9;
    public double DrawerDepth { get; set; } = 127;
    /// <summary>The outline of the drawer within its width and depth, or null for a rectangle.</summary>
    public FootprintShape? DrawerShape { get; set; }
    public List<BlockedArea> BlockedAreas { get; set; } = new();
    /// <summary>Whether a new grid cuts bins to the drawer's outline, instead of leaving out those that do not fit.</summary>
    public bool TrimGrid { get; set; } = true;
    public int Rows { get; set; } = 3;
    public int Columns { get; set; } = 3;
    public double Gap { get; set; } = 1.2;
    public double Height { get; set; } = 32;
    public double Wall { get; set; } = 2;
    public double Floor { get; set; } = 2;
    public double Radius { get; set; } = 5;
    // Clearance is retained for older project files. Missing per-side values inherit it.
    public double Clearance { get; set; }
    public double? ClearanceLeft { get; set; }
    public double? ClearanceRight { get; set; }
    public double? ClearanceFront { get; set; }
    public double? ClearanceBack { get; set; }
    public bool SameClearanceForAllSides { get; set; } = true;
    // Controls how width/depth entered in the Bin size panel are interpreted.
    // Geometry is always stored as the outside envelope dimensions.
    public bool BinDimensionsAreInside { get; set; } = true;
    public double LipWidth { get; set; } = 1.5;
    public double LipHeight { get; set; } = 1.5;
    public LipContour Lip { get; set; } = LipContour.Inside;
    public LipWalls LipWalls { get; set; } = LipWalls.Left;
    public bool Snap { get; set; } = true;
    public bool SharedDivider { get; set; } = true;
    public int SelectedBin { get; set; }
    /// <summary>Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public WallClips? Clips { get; set; }
    /// <summary>A ring around the bottom of every bin. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public BinRing? BaseRing { get; set; }
    public PrinterBed Printer { get; set; } = new();
    public List<Bin> Bins { get; set; } = new();

    /// <summary>How far outside lips reach beyond the bins.</summary>
    [JsonIgnore] public double LipOverhang
    {
        get
        {
            double value = LipWalls != LipWalls.None && Lip == LipContour.Outside ? LipWidth : 0;
            foreach (var b in Bins) if (b.LipWalls != LipWalls.None && b.Lip == LipContour.Outside) value = Math.Max(value, b.LipWidth);
            return value;
        }
    }
    [JsonIgnore] public bool HasShapedDrawer => DrawerShape is { IsPlain: false };
    /// <summary>True if bins can be in the way of something else than straight edges.</summary>
    [JsonIgnore] public bool HasShapes => HasShapedDrawer || BlockedAreas.Count > 0 || Bins.Any(b => b.IsShaped);
    [JsonIgnore] public double LayoutGap => Gap + 2 * LipOverhang;
    [JsonIgnore] public double CellWidth => (DrawerWidth - 2 * LipOverhang - (Columns - 1) * LayoutGap) / Math.Max(1, Columns);
    [JsonIgnore] public double CellDepth => (DrawerDepth - 2 * LipOverhang - (Rows - 1) * LayoutGap) / Math.Max(1, Rows);
    /// <summary>The smallest width or depth a bin can have.</summary>
    [JsonIgnore] public double MinimumBinSize => Wall * 2;

    public static OrganizerProject CreateDefault()
    {
        var p = new OrganizerProject();
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                p.Bins.Add(p.NewBin(p.LipOverhang + x * (p.CellWidth + p.LayoutGap), p.LipOverhang + y * (p.CellDepth + p.LayoutGap), p.CellWidth, p.CellDepth));
        return p;
    }

    /// <summary>A bin with the project's default height and lip. It is not added to the project.</summary>
    public Bin NewBin(double x, double y, double width, double depth) => new()
    {
        Name = BinName(Bins.Count), X = x, Y = y, Width = width, Depth = depth, Height = Height,
        Lip = Lip, LipWalls = LipWalls, LipWidth = LipWidth, LipHeight = LipHeight
    };

    public void RenumberBins()
    {
        for (int i = 0; i < Bins.Count; i++) Bins[i].Name = BinName(i);
    }

    static string BinName(int index) => $"B{index + 1:00}";

    /// <summary>Brings every value into its allowed range.</summary>
    public void Normalize()
    {
        Rows = Math.Clamp(Rows, 1, 12);
        Columns = Math.Clamp(Columns, 1, 12);
        DrawerWidth = Math.Clamp(DrawerWidth, 25, 2000);
        DrawerDepth = Math.Clamp(DrawerDepth, 25, 2000);
        Gap = Math.Clamp(Gap, 0, 20);
        Wall = Math.Clamp(Wall, .6, 10);
        Floor = Math.Clamp(Floor, .6, 20);
        Height = Math.Clamp(Height, 5, 500);
        Radius = Math.Clamp(Radius, 0, Math.Min(DrawerWidth, DrawerDepth) / 3);
        LipWidth = Math.Clamp(LipWidth, 0, 20);
        LipHeight = Math.Clamp(LipHeight, 0, 20);
        Clips = WallClips.Limited(Clips);
        Printer = PrinterBed.Limited(Printer);
        BaseRing = BinRing.Limited(BaseRing);
        if (BaseRing is { } ring) Floor = Math.Max(Floor, ring.LeastFloor);
        if (DrawerShape is { IsPlain: true }) DrawerShape = null;
        BlockedAreas = (BlockedAreas ?? new()).Where(a => a is not null).Select(Normalize).ToList();
        foreach (var b in Bins)
        {
            if (b.Shape is { IsPlain: true }) b.Shape = null;
            if (b.CornerRadius is { } radius) b.CornerRadius = Math.Clamp(radius, 0, 500);
            b.Height = Math.Clamp(b.Height, 5, 500);
            b.LipWidth = Math.Clamp(b.LipWidth, 0, 20);
            b.LipHeight = Math.Clamp(b.LipHeight, 0, 20);
            b.Label = BinLabel.Limited(b.Label);
            b.Lid = BinLid.Limited(b.Lid);
            b.Hooks = b.Hooks is null ? null : HookDesign.Limited(b.Hooks);
            if (b.Insert is not null) b.Insert = InsertDesign.Limited(b.Insert);
            if (b.IsComposite)
            {
                b.FitBoundsToCells();
                b.Height = b.Cells.Max(c => c.Height);
            }
            else
            {
                b.Width = Math.Clamp(b.Width, MinimumBinSize, Math.Max(MinimumBinSize, DrawerWidth - 2 * LipOverhang));
                b.Depth = Math.Clamp(b.Depth, MinimumBinSize, Math.Max(MinimumBinSize, DrawerDepth - 2 * LipOverhang));
                if (b.Shape?.LockedRatio is > .01 and < 100 and { } ratio)
                {
                    b.Width = Math.Max(MinimumBinSize, Math.Min(b.Width, b.Depth * ratio));
                    b.Depth = Math.Max(MinimumBinSize, Math.Min(b.Depth, b.Width / ratio));
                }
                b.X = Math.Clamp(b.X, LipOverhang, Math.Max(LipOverhang, DrawerWidth - LipOverhang - b.Width));
                b.Y = Math.Clamp(b.Y, LipOverhang, Math.Max(LipOverhang, DrawerDepth - LipOverhang - b.Depth));
            }
            foreach (var part in b.Partitions ??= new()) Normalize(part, b);
        }
        SelectedBin = Math.Clamp(SelectedBin, 0, Math.Max(0, Bins.Count - 1));
    }

    BlockedArea Normalize(BlockedArea a)
    {
        double width = Math.Clamp(a.Width, 1, DrawerWidth), depth = Math.Clamp(a.Depth, 1, DrawerDepth);
        var normal = a with { Width = width, Depth = depth, X = Math.Clamp(a.X, 0, DrawerWidth - width), Y = Math.Clamp(a.Y, 0, DrawerDepth - depth), Clearance = Math.Clamp(a.Clearance, 0, 100) };
        return normal == a ? a : normal;
    }

    void Normalize(BinPartition part, Bin b)
    {
        const double min = BinPartition.MinimumLength;
        bool vertical = part.Orientation == PartitionOrientation.Vertical;
        double insideWidth = b.Width - Wall * 2, insideDepth = b.Depth - Wall * 2;
        double across = vertical ? insideWidth : insideDepth, along = vertical ? insideDepth : insideWidth;
        part.Thickness = part.UseDefaultThickness ? Wall : Math.Clamp(part.Thickness, .6, Math.Max(.6, Math.Min(b.Width, b.Depth) - Wall * 2));
        part.Height = Math.Clamp(part.Height, 2, Math.Max(2, b.Height - Floor));
        part.Offset = Math.Clamp(part.Offset, part.Thickness / 2, Math.Max(part.Thickness / 2, across - part.Thickness / 2));
        part.Start = Math.Clamp(part.Start, 0, Math.Max(0, along - min));
        part.Length = Math.Clamp(part.Length, min, Math.Max(min, along - part.Start));
    }
}
