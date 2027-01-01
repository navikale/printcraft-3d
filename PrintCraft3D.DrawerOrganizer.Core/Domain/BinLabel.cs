namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>An insert is a separate plate that slides onto the shelf.</summary>
public enum LabelStyle { None, Insert, RaisedText }

/// <summary>A label on a shelf inside of a bin, at the top of one wall, so it is read from above.</summary>
public sealed record BinLabel
{
    public LabelStyle Style { get; init; }
    /// <summary>Raised letters become a part of their own that is printed flat and glued on.</summary>
    public bool HasLooseLetters { get; init; }
    /// <summary>The label is straight at a curved wall. Otherwise it follows the shape of the wall.</summary>
    public bool IsStraight { get; init; }
    /// <summary>Empty to show the name of the bin.</summary>
    public string Text { get; init; } = "";
    /// <summary>One wall.</summary>
    public LipWalls Wall { get; init; } = LipWalls.Front;
    public double Width { get; init; } = 40;
    public double Height { get; init; } = 12;

    /// <summary>The label within what can be built, or null for none.</summary>
    public static BinLabel? Limited(BinLabel? l) => l is null || l.Style == LabelStyle.None || !Enum.IsDefined(l.Style) ? null : l with
    {
        Text = (l.Text ?? "").Trim(), Wall = l.Wall is LipWalls.Back or LipWalls.Left or LipWalls.Right ? l.Wall : LipWalls.Front,
        Width = double.IsFinite(l.Width) ? Math.Clamp(l.Width, 12, 300) : 40, Height = double.IsFinite(l.Height) ? Math.Clamp(l.Height, 6, 40) : 12
    };
}
