using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.HingedBoxes.Domain;

/// <summary>Hinged boxes with latches, side by side. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record HingedProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    /// <summary>Joints that hold neighboring boxes together, at the left and the right side of their bases.</summary>
    public SideJoint SideJoint { get; init; }
    public SideLink SideLink { get; init; } = new();
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<HingedBox> Boxes { get; init; } = Array.Empty<HingedBox>();
}

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>A box with a hinged lid. Sizes are measured inside, because that is what has to fit.</summary>
public sealed record HingedBox
{
    public string Name { get; init; } = "Box";
    public double Width { get; init; } = 160;
    public double Depth { get; init; } = 95;
    /// <summary>Height of the space below the seam.</summary>
    public double BaseHeight { get; init; } = 45;
    /// <summary>Height of the space above the seam.</summary>
    public double LidHeight { get; init; } = 28;
    public double CornerRadius { get; init; } = 10;
    public double Wall { get; init; } = 2.4;
    public double Floor { get; init; } = 2.4;
    /// <summary>Thickness of the top of the lid. 0 for that of the floor.</summary>
    public double LidThickness { get; init; }
    [JsonIgnore] public double TopThickness => LidThickness > 0 ? LidThickness : Floor;
    /// <summary>The look of the lid. Its grip is at the left and the right side.</summary>
    public LidFinish Lid { get; init; } = new();
    /// <summary>Size of the bevel around the underside and the top.</summary>
    public double Bevel { get; init; } = 3;
    /// <summary>A separate ring around the bottom, for a second color or as a soft bumper.</summary>
    public bool HasBaseRing { get; init; }
    public double BaseRingHeight { get; init; } = 8;

    /// <summary>A groove in the rim holds a soft ring, which a ridge of the lid presses on.</summary>
    public bool HasGasket { get; init; } = true;
    public double GasketWidth { get; init; } = 3;

    /// <summary>The side at which the lid turns. Latches are at the opposite one.</summary>
    public HingeSide HingeSide { get; init; } = HingeSide.Back;
    public int Hinges { get; init; } = 2;
    /// <summary>What keeps the lid closed. A lever turns on a screw of the lid and snaps over one of the base.</summary>
    public LidLatchKind LatchKind { get; init; } = LidLatchKind.Lever;
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;
    public int Latches { get; init; } = 2;
    public double LatchWidth { get; init; } = 24;
    /// <summary>Diameter of the screws that hinges and latches turn on.</summary>
    public double Screw { get; init; } = 3;
    /// <summary>Printed pins take the place of the screws.</summary>
    public bool HasPrintedPins { get; init; }
    /// <summary>Hooks at the back of the base, which hang the box over an edge.</summary>
    public HookDesign Hooks { get; init; } = new();

    /// <summary>Upright ribs on the left and the right side.</summary>
    public int SideRibs { get; init; } = 2;
    /// <summary>Continues the brackets of latches and hinges as ribs.</summary>
    public bool HasBracketRibs { get; init; } = true;
    public double RibWidth { get; init; } = 7;
    public double RibDepth { get; init; } = 2;
    /// <summary>Stands out from the walls where nothing else is, less far than the rim.</summary>
    public WallPattern Pattern { get; init; } = WallRelief.None;

    /// <summary>Text on the front, in the widest place beside the latches. Empty for none. An insert shows the name then.</summary>
    public string Label { get; init; } = "";
    public double LabelHeight { get; init; } = 14;
    /// <summary>Length of the text on a separate plate.</summary>
    public double LabelWidth { get; init; } = 40;
    public LabelStyle LabelStyle { get; init; }
    /// <summary>Raised letters become a part of their own that is printed flat and glued on.</summary>
    public bool HasLooseLetters { get; init; }
    /// <summary>The plate of an insert stays on the straight part of the front. Otherwise a wide one goes around the corners.</summary>
    public bool IsLabelStraight { get; init; }
    [JsonIgnore] public bool HasLabel => Label.Length > 0 || LabelStyle == LabelStyle.Insert;
    [JsonIgnore] public string LabelText => Label.Length > 0 ? Label : Name;
    public Insert Insert { get; init; } = new();
}

/// <summary>An insert is a separate plate that slides into a holder.</summary>
public enum LabelStyle { Raised, Insert }

public enum InsertKind { None, Compartments, Holes, Slots, Mixed }

/// <summary>What divides the space in the base.</summary>
public sealed record Insert
{
    public InsertKind Kind { get; init; }
    /// <summary>Height above the floor. Zero for all there is below the seam.</summary>
    public double Height { get; init; }

    // Compartments, printed with the base
    public int Columns { get; init; } = 2;
    public int Rows { get; init; } = 2;
    /// <summary>Rows of the column at the right. Zero for as many as the others have.</summary>
    public int LastRows { get; init; }
    /// <summary>Where the dividers stand. Null for even ones.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? ColumnsAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? RowsAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? LastRowsAt { get; init; }
    public double Thickness { get; init; } = 1.6;

    // A block with round holes, such as for batteries
    /// <summary>Sections of equal holes, side by side from the left to the right.</summary>
    public IReadOnlyList<HoleSection> Sections { get; init; } = Array.Empty<HoleSection>();
    /// <summary>Only in older files, which had up to two sizes. They become sections.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? HoleSize { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? SecondHoleSize { get; init; }
    /// <summary>Material left between two holes.</summary>
    public double Web { get; init; } = 1.2;

    /// <summary>Upright slots with a caption, such as for coin cells.</summary>
    public IReadOnlyList<SlotGroup> Groups { get; init; } = Array.Empty<SlotGroup>();

    [JsonIgnore] public bool IsPart => Kind is InsertKind.Holes or InsertKind.Slots or InsertKind.Mixed;
    /// <summary>Holes, slots and compartments in one block.</summary>
    public InsertDesign Layout { get; init; } = new();

    /// <summary>The insert as a block of mixed sections. Holes and slots, which have kinds of their own in older files, become sections.</summary>
    /// <param name="depth">Of the inside of the box. Slots go on in the next column where it ends.</param>
    public InsertDesign AsBlock(double depth)
    {
        if (!IsPart || Kind == InsertKind.Mixed) return Layout with { IsUsed = IsPart, Height = Height };
        var sections = new List<InsertSection>();
        if (Kind == InsertKind.Holes) sections.AddRange(Sections.Select(s => new InsertSection { Diameter = s.Diameter, Count = s.Count }));
        double used = 0;
        foreach (var g in Kind == InsertKind.Slots ? Groups : Array.Empty<SlotGroup>())
        {
            // Small cells need fewer rows when they stand beside each other.
            double widest = Math.Max(g.Diameter, sections.LastOrDefault()?.Diameter ?? 0) + .6;
            int across = Math.Max(1, (int)((widest + Web) / (g.Diameter + .6 + Web))), rows = (g.Count + across - 1) / across;
            double height = rows * (g.Thickness + .5 + Web) + (g.Text.Length > 0 ? 6 : 0);
            bool isBelow = used > 0 && used + height <= depth - 4;
            used = isBelow ? used + height : height;
            sections.Add(new() { Kind = InsertCell.Slots, Diameter = g.Diameter, Thickness = g.Thickness, Count = g.Count, Text = g.Text, IsBelow = isBelow });
        }
        return new() { IsUsed = true, Height = Height, Web = Web, Sections = sections };
    }

    /// <summary>The insert with another block. Without one, dividers that were set before come back.</summary>
    public Insert With(InsertDesign block) => this with { Kind = block.IsUsed ? InsertKind.Mixed : HasDividers ? InsertKind.Compartments : InsertKind.None, Height = block.IsUsed ? block.Height : Height, Layout = block, HasDividers = block.IsUsed && (HasDividers || Kind == InsertKind.Compartments) };

    /// <summary>The insert with dividers that are printed with the base, or none for a single compartment.</summary>
    public Insert Divided(int columns, int rows) => this with { Columns = columns, Rows = rows, ColumnsAt = columns == Columns ? ColumnsAt : null, RowsAt = rows == Rows ? RowsAt : null, Kind = columns > 1 || rows > 1 ? InsertKind.Compartments : InsertKind.None };

    /// <summary>The insert with something in it moved to another place.</summary>
    public Insert Moved(InsideStep step) => step.Block is { } block ? With(block) : step.Id switch
    {
        { IsAcross: false, Index: var k } => this with { ColumnsAt = Shares.Moved(ColumnsAt, Columns, k, step.At) },
        { Group: 1, Index: var k } => this with { LastRowsAt = Shares.Moved(LastRowsAt, LastRows, k, step.At) },
        { Index: var k } => this with { RowsAt = Shares.Moved(RowsAt, Rows, k, step.At) }
    };

    [JsonIgnore] public InsideKind Inside => IsPart ? InsideKind.Block : Kind == InsertKind.Compartments ? InsideKind.Fixed : InsideKind.Empty;
    /// <summary>The insert with something else inside.</summary>
    /// <param name="depth">Of the inside of the box.</param>
    public Insert With(InsideKind kind, double depth)
    {
        if (kind == Inside) return this;
        var other = With(InsertDesign.Limited(AsBlock(depth) with { IsUsed = kind == InsideKind.Block }));
        return kind == InsideKind.Block ? other : kind == InsideKind.Empty ? other.Divided(1, 1) : other.Columns > 1 || other.Rows > 1 ? other.Divided(other.Columns, other.Rows) : other.Divided(2, 1);
    }

    /// <summary>Dividers to go back to when the block is taken out.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool HasDividers { get; init; }

    // A list has no equality of its own.
    public bool Equals(Insert? o) => o is not null && (Kind, Height, Columns, Rows, LastRows, Thickness) == (o.Kind, o.Height, o.Columns, o.Rows, o.LastRows, o.Thickness)
        && (ColumnsAt, RowsAt, LastRowsAt) == (o.ColumnsAt, o.RowsAt, o.LastRowsAt) && (HoleSize, SecondHoleSize, Web) == (o.HoleSize, o.SecondHoleSize, o.Web) && Sections.SequenceEqual(o.Sections) && Groups.SequenceEqual(o.Groups) && (Layout, HasDividers) == (o.Layout, o.HasDividers);
    public override int GetHashCode() => HashCode.Combine(Kind, Height, Columns, Rows, Sections.Count, Groups.Count);
}

/// <param name="Count">How many holes are needed. Zero for as many as there is room for.</param>
public sealed record HoleSection(double Diameter, int Count);

/// <param name="Text">Caption above the slots. Empty for none.</param>
/// <param name="Diameter">Of the coins or cells, which stand upright in their slots.</param>
/// <param name="Thickness">Of one coin or cell.</param>
public sealed record SlotGroup(string Text, double Diameter, double Thickness, int Count);
