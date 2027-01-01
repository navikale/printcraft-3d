using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Domain;

public enum PaperSize { A4, Letter, A3, A5, Legal, Tabloid, Custom }

/// <summary>The sheet the things lie on. Its size is what everything is measured by.</summary>
public sealed record Paper
{
    public PaperSize Size { get; init; } = PaperSize.Letter;
    /// <summary>Of a custom sheet.</summary>
    public double CustomWidth { get; init; } = 210;
    public double CustomHeight { get; init; } = 297;
    /// <summary>True if the long sides are the left and the right one in the photo.</summary>
    public bool IsUpright { get; init; }

    static readonly IReadOnlyDictionary<PaperSize, (double Short, double Long)> Sizes = new Dictionary<PaperSize, (double, double)>
    {
        [PaperSize.A5] = (148, 210), [PaperSize.A4] = (210, 297), [PaperSize.A3] = (297, 420), [PaperSize.Letter] = (215.9, 279.4), [PaperSize.Legal] = (215.9, 355.6), [PaperSize.Tabloid] = (279.4, 431.8)
    };

    [JsonIgnore] public double Short => Size == PaperSize.Custom ? Math.Min(CustomWidth, CustomHeight) : Sizes[Size].Short;
    [JsonIgnore] public double Long => Size == PaperSize.Custom ? Math.Max(CustomWidth, CustomHeight) : Sizes[Size].Long;
    /// <summary>From left to right in the photo.</summary>
    [JsonIgnore] public double Width => IsUpright ? Short : Long;
    [JsonIgnore] public double Height => IsUpright ? Long : Short;

    /// <summary>The common size whose sides have a proportion, or null if none is close.</summary>
    /// <param name="ratio">The long side divided by the short one.</param>
    public static PaperSize? Like(double ratio)
    {
        // A3 and A5 have the proportions of A4, which is far more common.
        var (size, sides) = Sizes.Where(s => s.Key is not (PaperSize.A3 or PaperSize.A5)).MinBy(s => Math.Abs(s.Value.Long / s.Value.Short - ratio));
        return Math.Abs(sides.Long / sides.Short - ratio) < .03 ? size : null;
    }
}

/// <summary>A line painted by hand, in millimeters on the sheet.</summary>
public sealed record Stroke
{
    /// <summary>True for what belongs to a thing, false for what does not.</summary>
    public bool IsAdded { get; init; }
    public double Width { get; init; } = 6;
    public IReadOnlyList<double> Points { get; init; } = Array.Empty<double>();

    public bool Equals(Stroke? o) => o is not null && (IsAdded, Width) == (o.IsAdded, o.Width) && Points.SequenceEqual(o.Points);
    public override int GetHashCode() => HashCode.Combine(IsAdded, Width, Points.Count);
}

/// <summary>How things are found in the photo.</summary>
public sealed record TraceSettings
{
    public Paper Paper { get; init; } = new();
    /// <summary>The corners of the sheet as parts of the photo, x and y in turn: top left, top right, bottom right, bottom left.</summary>
    public IReadOnlyList<double> Corners { get; init; } = new[] { .06, .06, .94, .06, .94, .94, .06, .94 };
    /// <summary>From 0 to 100. Higher values also find what is almost as bright as the paper.</summary>
    public double Sensitivity { get; init; } = 50;
    public bool RemovesShadows { get; init; } = true;
    /// <summary>Openings in things, such as the eye of a wrench, become pegs.</summary>
    public bool KeepsHoles { get; init; }
    /// <summary>Smaller things are left out. In millimeters across.</summary>
    public double LeastSize { get; init; } = 8;
    /// <summary>From the paper to the lens. 0 to take it from the photo.</summary>
    public double CameraHeight { get; init; }
    public IReadOnlyList<Stroke> Strokes { get; init; } = Array.Empty<Stroke>();

    public bool Equals(TraceSettings? o) => o is not null && (Paper, Sensitivity, RemovesShadows, KeepsHoles, LeastSize, CameraHeight) == (o.Paper, o.Sensitivity, o.RemovesShadows, o.KeepsHoles, o.LeastSize, o.CameraHeight) && Corners.SequenceEqual(o.Corners) && Strokes.SequenceEqual(o.Strokes);
    public override int GetHashCode() => HashCode.Combine(Paper, Sensitivity, LeastSize, Strokes.Count);
}

/// <summary>What becomes of a traced edge. Clean has straight lines where the thing has them, and smooth curves elsewhere.</summary>
public enum ShapeStyle { Clean, Traced, Hull, Rectangle, Circle }

/// <summary>Sides of a thing that are cut as one straight line. As it lies on the sheet, or before it is turned if it was drawn.</summary>
[Flags]
public enum StraightSides { None = 0, Right = 1, Top = 2, Left = 4, Bottom = 8, All = 15 }

/// <summary>A line that a part of an edge follows. Its ends are as they are seen in the photo, like the edge.</summary>
/// <param name="IsFilled">What is between the line and the edge is filled, with square corners where the line ends beside the edge.</param>
/// <param name="IsContinued">It goes on from the end of the line before it in the list, so both meet in a corner that may be beside the thing.</param>
public sealed record StraightLine(double FromX, double FromY, double ToX, double ToY, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsFilled = false, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsContinued = false);

/// <summary>What becomes of a shape: an opening, or material that stays, as large as the shape itself or as its cutout with the clearance would be.</summary>
public enum AreaUse { Cutout, FilledShape, FilledCutout }

/// <summary>A thing that was found on the paper, or a pocket that was drawn.</summary>
public sealed record TracedItem
{
    /// <summary>Stays the same as long as the thing is in the project. 0 for one that has not got its number yet.</summary>
    public int Id { get; init; }
    public string Name { get; init; } = "Tool";
    /// <summary>The edge as it is seen in the photo, in millimeters on the sheet: x and y in turn, from its lower left corner.</summary>
    public IReadOnlyList<double> Edge { get; init; } = Array.Empty<double>();
    public IReadOnlyList<IReadOnlyList<double>> Holes { get; init; } = Array.Empty<IReadOnlyList<double>>();
    /// <summary>It is not from the photo, so tracing again leaves it alone.</summary>
    public bool IsDrawn { get; init; }
    /// <summary>False to leave it out of the inset.</summary>
    public bool IsUsed { get; init; } = true;

    /// <summary>A filled area is not cut out. The material stays there in all cutouts that it lies over.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public AreaUse Use { get; init; }
    [JsonIgnore] public bool IsFilled => Use != AreaUse.Cutout;
    /// <summary>The clearance that counts for what is cut or filled.</summary>
    [JsonIgnore] public double Room => Use == AreaUse.FilledShape ? 0 : Clearance;

    public ShapeStyle Style { get; init; }
    /// <summary>Makes both halves alike.</summary>
    public bool IsSymmetric { get; init; }
    /// <summary>These sides go straight across from one end of the thing to the other, with square corners.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public StraightSides Straight { get; init; }
    /// <summary>How far the straight sides are turned to the left from those of the sheet, in degrees.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double StraightTurn { get; init; }
    /// <summary>Lines that were drawn by hand, each of which takes the place of the edge between its ends.</summary>
    public IReadOnlyList<StraightLine> StraightLines { get; init; } = Array.Empty<StraightLine>();
    /// <summary>Unevenness of this size is taken away.</summary>
    public double Smoothing { get; init; } = 1;
    /// <summary>Notches that are narrower are closed, since walls in them would break.</summary>
    public double GapWidth { get; init; } = 3;
    /// <summary>Room around it on every side. The same for all things, see <see cref="TraceBlock.Clearance"/>, but 0 if it is exact.</summary>
    public double Clearance { get; init; } = TraceBlock.UsualClearance;
    /// <summary>Its size is that of the opening, as for a pocket that was drawn.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsExact { get; init; }
    /// <summary>Height of the thing above the paper, by which its size is corrected. It is taken to be as high as the box, except that a thing whose edge was changed by hand keeps what it had, so its size stays.</summary>
    public double Thickness { get; init; } = 16;
    /// <summary>Only in older files: it is as wide on top as below. Otherwise, things are widest at half their height.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsWideOnTop { get; init; }
    /// <summary>Of the pocket.</summary>
    public double Depth { get; init; } = 10;
    /// <summary>Their places are as they are seen in the photo, like the edge. Their sizes are real.</summary>
    public IReadOnlyList<FingerGrab> Grabs { get; init; } = Array.Empty<FingerGrab>();

    /// <summary>Where the middle of the shape goes in the inset.</summary>
    public double X { get; init; }
    public double Y { get; init; }
    public double Turn { get; init; }
    public bool IsMirrored { get; init; }

    /// <summary>Things with the same number are one cutout: they may overlap, and move together. 0 for one by itself.</summary>
    public int Group { get; init; }
    /// <summary>Numbers of the things that keep their cutout whole where this one overlaps it. A wall stays between both.</summary>
    public IReadOnlyList<int> YieldsTo { get; init; } = Array.Empty<int>();
    /// <summary>The numbers of two merged things, if this is only the opening in the wall between them. It is there as long as they are merged.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public IReadOnlyList<int>? Joins { get; init; }
    /// <summary>Where the material stays, in the same plane as the edge. See <see cref="TracedPocket.Kept"/>.</summary>
    public IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> Kept { get; init; } = Array.Empty<IReadOnlyList<IReadOnlyList<double>>>();

    /// <summary>Of a pocket that was drawn, as long as its edge was not changed. It is drawn anew when it is resized.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public PocketForm? Form { get; init; }
    /// <summary>It may be cut off where the bin ends, without a note.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsTrimmed { get; init; }

    /// <summary>Its edge was changed by hand and is used just as it is. Tracing again leaves it alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsEdited { get; init; }

    public bool IsJoinedWith(TracedItem other) => Group > 0 && Group == other.Group;
    /// <summary>It was decided what happens where both overlap.</summary>
    public bool IsSettledWith(TracedItem other) => IsJoinedWith(other) || YieldsTo.Contains(other.Id) || other.YieldsTo.Contains(Id);

    [JsonIgnore] public double PocketDepth => Depth > 0 ? Depth : UsualDepth(Thickness);
    /// <summary>In older files, the depth could follow from the height of the thing.</summary>
    public static double UsualDepth(double thickness) => Math.Max(3, Math.Round(thickness * .6));

    public bool Equals(TracedItem? o) => o is not null && (Name, IsDrawn, IsUsed, Style, IsSymmetric, Smoothing, GapWidth) == (o.Name, o.IsDrawn, o.IsUsed, o.Style, o.IsSymmetric, o.Smoothing, o.GapWidth) &&
        (Clearance, Thickness, IsWideOnTop, Depth, X, Y, Turn, IsMirrored) == (o.Clearance, o.Thickness, o.IsWideOnTop, o.Depth, o.X, o.Y, o.Turn, o.IsMirrored) &&
        (Id, Group, Form, IsTrimmed, IsExact, IsEdited, Straight) == (o.Id, o.Group, o.Form, o.IsTrimmed, o.IsExact, o.IsEdited, o.Straight) && (Use, StraightTurn) == (o.Use, o.StraightTurn) && StraightLines.SequenceEqual(o.StraightLines) && YieldsTo.SequenceEqual(o.YieldsTo) && (Joins ?? Array.Empty<int>()).SequenceEqual(o.Joins ?? Array.Empty<int>()) && Grabs.SequenceEqual(o.Grabs) && Edge.SequenceEqual(o.Edge) && TracedPocket.AreSame(Holes, o.Holes) && TracedPocket.AreSame(Kept, o.Kept);
    public override int GetHashCode() => HashCode.Combine(Name, Style, X, Y, Turn, Edge.Count);
}

public enum CaptionStyle { Raised, Cut }
public enum CaptionSide { Back, Front, Left, Right }

/// <summary>The block that the pockets are in when the inset is printed by itself.</summary>
public sealed record TraceBlock
{
    public const double UsualClearance = .6;

    /// <summary>Room around all traced things. Null in older files, where each had its own.</summary>
    public double? Clearance { get; init; }
    /// <summary>The outside. 0 for what the pockets need. If it is set, the places of the pockets count from its middle.</summary>
    public double Width { get; init; }
    public double Depth { get; init; }
    public double Height { get; init; }
    /// <summary>What stays below the deepest pocket, if the height follows from it.</summary>
    public double Floor { get; init; } = 3;
    public double CornerRadius { get; init; } = 5;
    /// <summary>Of all cutouts. 0 to leave their corners as they are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double PocketRadius { get; init; }
    /// <summary>The wall that stays everywhere: between cutouts, to the outside, and where one cutout is cut back for another.</summary>
    public double Wall { get; init; } = 2;
    /// <summary>Only in older files, which had walls of their own to the outside and between cutouts.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Margin { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Gap { get; init; }
    /// <summary>Slope at the upper edge of the pockets.</summary>
    public double Bevel { get; init; } = .8;
    /// <summary>Letters beside the pockets, along one edge of the block.</summary>
    public string Text { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public CaptionStyle CaptionStyle { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public CaptionSide CaptionSide { get; init; }
    /// <summary>From the middle of the edge to the right, or up.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double CaptionAt { get; init; }
    /// <summary>Height of the letters.</summary>
    public double CaptionSize { get; init; } = 4.2;
}

public sealed record TraceProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>Key of the photo, which is kept beside the project. Empty for none.</summary>
    public string Photo { get; init; } = "";
    public TraceSettings Trace { get; init; } = new();
    public IReadOnlyList<TracedItem> Items { get; init; } = Array.Empty<TracedItem>();
    public TraceBlock Block { get; init; } = new();
    public Printer Printer { get; init; } = new();
    /// <summary>How the block is cut for the printer.</summary>
    public SplitDesign Split { get; init; } = new();
}

/// <summary>The space a printer has. A block that is too large for it is cut.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>As many pieces as the printer needs, only one, one for each cutout, or cuts at places of the user.</summary>
public enum SplitMode { AsNeeded, OnePiece, EachTool, Own }

/// <summary>A straight cut. Later ones cut the pieces that earlier ones have made.</summary>
/// <param name="IsUpright">From the front to the back. Otherwise from the left to the right.</param>
/// <param name="At">Its place in the plane of the cutouts.</param>
/// <param name="Beside">Only the piece here is cut, as a place along the cut. Null for the whole block.</param>
public sealed record BoxCut(bool IsUpright, double At, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Beside = null);

public sealed record SplitDesign
{
    public SplitMode Mode { get; init; }
    /// <summary>Only for <see cref="SplitMode.Own"/>.</summary>
    public IReadOnlyList<BoxCut> Cuts { get; init; } = Array.Empty<BoxCut>();
    /// <summary>The pieces have flat faces, without a joint.</summary>
    public bool IsGlued { get; init; }
    public SideLink Link { get; init; } = new() { Kind = SideJointKind.RailClick, Play = .2 };
    /// <summary>Joints at each cut. 0 for what suits its length.</summary>
    public int Joints { get; init; }

    public bool Equals(SplitDesign? o) => o is not null && (Mode, IsGlued, Link, Joints) == (o.Mode, o.IsGlued, o.Link, o.Joints) && Cuts.SequenceEqual(o.Cuts);
    public override int GetHashCode() => HashCode.Combine(Mode, IsGlued, Link, Joints, Cuts.Count);
}
