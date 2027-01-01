namespace PrintCraft3D.Geometry;

/// <summary>A ready-made layout for an insert.</summary>
public sealed record InsertPreset(string Name, string Description, IReadOnlyList<InsertSection> Sections, string? Group = null)
{
    /// <summary>The layout in the block that is there. Its height stays.</summary>
    public InsertDesign ApplyTo(InsertDesign design) => InsertDesign.Limited(design with { IsUsed = true, Sections = Sections });
}

/// <summary>Cells of a common size, to add to an insert.</summary>
public sealed record InsertCellSize(string Group, string Name, InsertSection Section);

public static class InsertPresets
{
    static InsertSection Holes(double diameter, int count = 0, bool isBelow = false) => new() { Diameter = diameter, Count = count, IsBelow = isBelow };
    static InsertSection Slots(double width, double thickness, int count, string text = "", bool isBelow = false) => new() { Kind = InsertCell.Slots, Diameter = width, Thickness = thickness, Count = count, Text = text, IsBelow = isBelow };
    static InsertSection Compartments(int columns, int rows, bool isBelow = false) => new() { Kind = InsertCell.Compartments, Columns = columns, Rows = rows, IsBelow = isBelow };

    public static IReadOnlyList<InsertPreset> All { get; } = new InsertPreset[]
    {
        new("Compartments, 2 × 2", "Four equal compartments.", new[] { Compartments(2, 2) }),
        new("Compartments, 4 × 3", "Twelve equal compartments.", new[] { Compartments(4, 3) }),
        new("Compartments, large and small", "One large compartment beside four small ones.", new[] { Compartments(1, 1), Compartments(2, 2) }),
        new("AA batteries", "As many holes for AA batteries as fit.", new[] { Holes(15.2) }),
        new("AAA batteries", "As many holes for AAA batteries as fit.", new[] { Holes(11.2) }),
        new("AA and AAA batteries", "Half of the block for each size.", new[] { Holes(15.2), Holes(11.2) }),
        new("Coin cells", "Slots with captions for four sizes of coin cells.", new[] { Slots(20, 3.2, 5, "CR2032"), Slots(20, 2.5, 5, "CR2025"), Slots(11.6, 5.4, 4, "LR44"), Slots(24.5, 5, 3, "CR2450") }),
        new("Memory cards", "Slots for SD and microSD cards.", new[] { Slots(24, 2.1, 0, "SD"), Slots(11, 1, 0, "microSD") }),
        new("Pens and markers", "Holes for pens, and wider ones for markers.", new[] { Holes(12), Holes(18) }),
        new("Screwdriver bits", "As many holes for 1/4 inch bits as fit.", new[] { Holes(7.6) }),
        new("Tools and small parts", "Holes for screwdrivers and bits, with compartments beside them.", new[] { Holes(12, 4), Holes(7.6, 6, isBelow: true), Compartments(1, 3) }),
        new("Some of everything", "Holes for batteries, slots for coin cells and two compartments.", new[] { Holes(15.2, 6), Slots(20, 3.2, 4), Compartments(1, 2) })
    };

    public static IReadOnlyList<InsertCellSize> Sizes { get; } = new InsertCellSize[]
    {
        new("Batteries", "AA, 15.2 mm", Holes(15.2, 4)), new("Batteries", "AAA, 11.2 mm", Holes(11.2, 4)), new("Batteries", "C, 27 mm", Holes(27, 2)), new("Batteries", "D, 35 mm", Holes(35, 2)), new("Batteries", "18650, 19.2 mm", Holes(19.2, 2)), new("Batteries", "CR123A, 17.6 mm", Holes(17.6, 2)),
        new("Coin cells", "CR2032", Slots(20, 3.2, 5, "CR2032")), new("Coin cells", "CR2025", Slots(20, 2.5, 5, "CR2025")), new("Coin cells", "CR2016", Slots(20, 1.6, 5, "CR2016")), new("Coin cells", "CR2450", Slots(24.5, 5, 3, "CR2450")), new("Coin cells", "LR44", Slots(11.6, 5.4, 4, "LR44")), new("Coin cells", "LR41", Slots(7.9, 3.6, 6, "LR41")),
        new("Cards and sticks", "SD card", Slots(24, 2.1, 5, "SD")), new("Cards and sticks", "microSD card", Slots(11, 1, 5, "microSD")), new("Cards and sticks", "USB stick, plug down", Slots(12.6, 5, 4, "USB")),
        new("Pens and tools", "Pen, 12 mm", Holes(12, 4)), new("Pens and tools", "Marker, 18 mm", Holes(18, 3)), new("Pens and tools", "1/4 inch bit, 7.6 mm", Holes(7.6, 6))
    };
}
