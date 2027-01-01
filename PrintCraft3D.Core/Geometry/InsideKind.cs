namespace PrintCraft3D.Geometry;

/// <summary>
/// What is inside of a bin or box, of which only one goes at a time. Fixed dividers are printed with it, adjustable ones are parts that slide into slots,
/// loose ones are one part to take out, and a block has holes, slots or traced shapes.
/// </summary>
public enum InsideKind { Empty, Fixed, Adjustable, Loose, Block }
