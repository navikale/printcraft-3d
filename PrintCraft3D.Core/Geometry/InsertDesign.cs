using System.Text.Json.Serialization;

namespace PrintCraft3D.Geometry;

/// <summary>What a section of an insert has: round holes, narrow slots for coins or cells that stand upright, rectangular compartments, or pockets in the shape of traced things.</summary>
public enum InsertCell { Holes, Slots, Compartments, Traced }

/// <summary>A part of an insert with cells of one kind. Sections stand side by side, or below each other in one column.</summary>
public sealed record InsertSection
{
    public InsertCell Kind { get; init; }
    /// <summary>True to go below the section before it, instead of beginning a new column.</summary>
    public bool IsBelow { get; init; }
    /// <summary>Of a hole, or of the coins in a slot.</summary>
    public double Diameter { get; init; } = 15.2;
    /// <summary>Of the coins in a slot.</summary>
    public double Thickness { get; init; } = 3.2;
    /// <summary>Holes, slots or traced shapes. 0 for as many as fit.</summary>
    public int Count { get; init; }
    /// <summary>Of compartments.</summary>
    public int Columns { get; init; } = 2;
    public int Rows { get; init; } = 2;
    /// <summary>Width of the column. 0 for what it needs, or for a share of what is free.</summary>
    public double Width { get; init; }
    /// <summary>Depth of the cells. 0 for the whole height, for slots as deep as the coins need, or for traced pockets as deep as each is.</summary>
    public double Depth { get; init; }
    /// <summary>Caption on the upper side. Empty for none.</summary>
    public string Text { get; init; } = "";
    /// <summary>The traced pockets. It is part of the section, so a project does not depend on the file they came from.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TracedInset? Shape { get; init; }
    /// <summary>Of traced pockets, to the left in degrees.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Turn { get; init; }

    /// <summary>Where the walls between compartments stand. Null for even ones.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? ColumnsAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? RowsAt { get; init; }
    /// <summary>Where the section was dragged to. Null if it is arranged with the others.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CellPlace? Place { get; init; }

    /// <summary>True if the section uses all the room it gets.</summary>
    [JsonIgnore] public bool IsOpen => Kind == InsertCell.Compartments || Count == 0;

    /// <summary>A section with one place for each thing of an inset.</summary>
    public static InsertSection Of(TracedInset shape) => new() { Kind = InsertCell.Traced, Shape = shape, Count = 1 };
}

/// <summary>The place of a section in its block, measured from the middle of both.</summary>
/// <param name="InWidth">Width of the block when it was put there. The place follows when that changes.</param>
public sealed record CellPlace(double X, double Y, double Width, double Height, double InWidth, double InHeight)
{
    [JsonIgnore] public bool IsValid => new[] { X, Y, Width, Height, InWidth, InHeight }.All(double.IsFinite) && Width > 0 && Height > 0 && InWidth > 1 && InHeight > 1;
}

/// <summary>A loose block that divides the inside of a container, with sections that can be of different kinds.</summary>
public sealed record InsertDesign
{
    public const int MostSections = 24;

    public bool IsUsed { get; init; }
    /// <summary>0 for as high as there is room.</summary>
    public double Height { get; init; }
    /// <summary>The least wall between cells.</summary>
    public double Web { get; init; } = 1.6;
    public IReadOnlyList<InsertSection> Sections { get; init; } = Array.Empty<InsertSection>();

    // A list has no equality of its own.
    public bool Equals(InsertDesign? o) => o is not null && (IsUsed, Height, Web) == (o.IsUsed, o.Height, o.Web) && Sections.SequenceEqual(o.Sections);
    public override int GetHashCode() => HashCode.Combine(IsUsed, Height, Web, Sections.Count);

    /// <summary>The block with one more section. A design without a block gets one.</summary>
    /// <param name="at">Where the section goes in the list.</param>
    public InsertDesign Adding(InsertSection added, int at)
    {
        var design = Limited(this with { IsUsed = true });
        var sections = design.Sections.ToList();
        // A traced shape takes the place of the compartments that a new block begins with, since it needs the room.
        if (added.Kind == InsertCell.Traced && sections.Count == 1 && sections[0] == new InsertSection { Kind = InsertCell.Compartments }) sections.Clear();
        sections.Insert(Math.Clamp(at, 0, sections.Count), added with { Place = null });
        return Limited(design with { Sections = sections });
    }

    [JsonIgnore] public bool HasPlaces => Sections.Any(s => s.Place is not null);
    /// <summary>The design with all sections side by side again.</summary>
    public InsertDesign WithoutPlaces() => this with { Sections = Sections.Select(s => s with { Place = null }).ToArray() };

    /// <summary>The design with every value within what can be built.</summary>
    public static InsertDesign Limited(InsertDesign? d)
    {
        static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
        if (d is null) return new();
        var sections = (d.Sections ?? Array.Empty<InsertSection>()).Where(s => s is not null).Take(MostSections).Select((s, i) => s with
        {
            Kind = Enum.IsDefined(s.Kind) ? s.Kind : default, IsBelow = s.IsBelow && i > 0, Diameter = Clamp(s.Diameter, 3, 200), Thickness = Clamp(s.Thickness, .8, 60), Count = Math.Clamp(s.Count, 0, 200),
            Columns = Math.Clamp(s.Columns, 1, 12), Rows = Math.Clamp(s.Rows, 1, 12), Place = s.Place is { IsValid: true } ? s.Place : null, Width = s.Width < 1 ? 0 : Clamp(s.Width, 5, 600), Depth = s.Depth < .5 ? 0 : Clamp(s.Depth, 2, 500), Text = (s.Text ?? "").Trim()
        }).Select(s => s.Kind != InsertCell.Traced ? s with { Shape = null, Turn = 0 } : TracedInset.Limited(s.Shape) is { } shape ? s with { Shape = shape.Equals(s.Shape) ? s.Shape : shape, Turn = double.IsFinite(s.Turn) ? Math.Round((s.Turn % 360 + 360) % 360, 2) : 0 }
            : s with { Kind = InsertCell.Compartments, Shape = null, Turn = 0 }).ToArray();
        if (d.IsUsed && sections.Length == 0) sections = new InsertSection[] { new() { Kind = InsertCell.Compartments } };
        return d with { Height = d.Height < .1 ? 0 : Clamp(d.Height, 6, 500), Web = Clamp(d.Web, .8, 20), Sections = sections };
    }
}
