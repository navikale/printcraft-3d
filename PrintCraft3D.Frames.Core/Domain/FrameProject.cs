using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Domain;

/// <summary>Frames that are printed together. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record FrameProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    /// <summary>Rectangular frames hang together side by side, with loose keys in pockets at their backs.</summary>
    public bool HasSideKeys { get; init; }
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<FrameDesign> Frames { get; init; } = Array.Empty<FrameDesign>();
}

/// <summary>The space a printer has. Frames that are too large for it are divided.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

public enum FrameShape { Rectangle, Oval, Polygon, Arch, Heart }

/// <summary>The cross section of the front, from the outer edge to the opening.</summary>
public enum FaceProfile { Flat, SlopeIn, SlopeOut, Round, Cove, Steps, Classic }

/// <summary>What a frame is around. A canvas is put in from the front, everything else from behind.</summary>
public enum FrameContent { Picture, Clock, Sign, Open, Canvas }

/// <summary>The plate behind a picture: printed, printed as a ring that clamps cloth or mesh, or cut from something else.</summary>
public enum BackKind { Plate, Ring, Bought, None }

/// <summary>What keeps everything in the frame.</summary>
public enum BackHold { Snap, Buttons, Glue }

public enum MountKind { None, Keyholes, Nail, Magnets, Stand }

public enum CableSide { None, Bottom, Top, Left, Right }

public enum DialMarks { None, Bars, Quarters, Numbers, Roman }

/// <summary>A frame. Its size is that of what goes into it, because that is what has to fit.</summary>
public sealed record FrameDesign
{
    public string Name { get; init; } = "Frame";
    public FrameShape Shape { get; init; }
    /// <summary>Of a polygon.</summary>
    public int Sides { get; init; } = 6;
    public double Width { get; init; } = 102;
    public double Height { get; init; } = 152;
    /// <summary>Round corners of what goes into a rectangle, such as a card or a tablet.</summary>
    public double ContentRadius { get; init; }

    /// <summary>What is seen of the frame, from its outer edge to the opening.</summary>
    public double Face { get; init; } = 18;
    /// <summary>How far the front reaches over the edge of what is behind it.</summary>
    public double Lip { get; init; } = 4;
    /// <summary>From the back to the front.</summary>
    public double Depth { get; init; } = 14;
    /// <summary>Of the outer corners.</summary>
    public double CornerRadius { get; init; } = 3;
    public FaceProfile Profile { get; init; }
    /// <summary>How far the front falls from its highest to its lowest place.</summary>
    public double ProfileDepth { get; init; } = 4;
    /// <summary>Of both edges of a flat front.</summary>
    public double Bevel { get; init; } = 1;
    /// <summary>Stands out from the front. Plain strips are at the outer edge (<see cref="WallPattern.Bottom"/>) and beside the opening (<see cref="WallPattern.Top"/>).</summary>
    public WallPattern Pattern { get; init; } = WallRelief.None;

    public FrameContent Content { get; init; }
    /// <summary>Between the frame and what is in it, on every side.</summary>
    public double Clearance { get; init; } = .4;
    /// <summary>Of the picture, the mirror, or the canvas on its stretcher bars.</summary>
    public double ContentThickness { get; init; } = .5;
    /// <summary>Of the glass or acrylic in front. 0 for none.</summary>
    public double Glass { get; init; } = 2;
    /// <summary>Between the glass and what is behind it, for things that are not flat, or for the hands of a clock.</summary>
    public double Space { get; init; }
    public BackKind Back { get; init; }
    /// <summary>Also of the dial of a clock and the plate of a sign.</summary>
    public double BackThickness { get; init; } = 2;
    public BackHold Hold { get; init; }
    /// <summary>Room behind the back, such as for the movement of a clock.</summary>
    public double Behind { get; init; }
    public CableSide Cable { get; init; }
    public double CableWidth { get; init; } = 10;
    /// <summary>Between a canvas and the frame.</summary>
    public double CanvasGap { get; init; } = 5;

    public Mat Mat { get; init; } = new();
    public DialMarks Marks { get; init; } = DialMarks.Quarters;
    /// <summary>Height of the numbers of a dial.</summary>
    public double MarkHeight { get; init; } = 16;
    /// <summary>Of the hole for the shaft of the movement.</summary>
    public double ShaftHole { get; init; } = 8;
    public string SignText { get; init; } = "12";
    /// <summary>A second, smaller line. Empty for none.</summary>
    public string SignLine { get; init; } = "";

    public MountKind Mount { get; init; } = MountKind.Keyholes;
    public int Magnets { get; init; } = 4;
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;
    /// <summary>How far a frame on a stand leans back, in degrees.</summary>
    public double Lean { get; init; } = 10;

    /// <summary>Text on the lower side. Empty for none.</summary>
    public string Label { get; init; } = "";
    public double LabelHeight { get; init; } = 9;
    /// <summary>The letters become a part of their own that is glued on.</summary>
    public bool HasLooseLetters { get; init; }

    /// <summary>How many pieces the frame is printed in. 0 for as many as the printer needs.</summary>
    public int Pieces { get; init; }

    /// <summary>A plain ring around something, such as a switch, with nothing behind it.</summary>
    [JsonIgnore] public bool IsTrim => Content == FrameContent.Open && Back == BackKind.None;
    /// <summary>Its own plate closes the frame, instead of a back.</summary>
    [JsonIgnore] public bool HasFace => Content is FrameContent.Clock or FrameContent.Sign;
    [JsonIgnore] public bool HasRebate => Content != FrameContent.Canvas && !IsTrim;
    /// <summary>A flat front lies on the print bed. Others are printed on their back, and need a slope below the lip.</summary>
    [JsonIgnore] public bool IsFaceDown => Profile == FaceProfile.Flat && !Pattern.IsRelief && Content != FrameContent.Canvas && (Label.Length == 0 || HasLooseLetters);
    /// <summary>The frame lying on another side, with its opening the other way around.</summary>
    public FrameDesign Turned() => this with { Width = Height, Height = Width, Mat = Mat with { Columns = Mat.Rows, Rows = Mat.Columns } };
}

public enum MatWindow { Rectangle, Oval }

/// <summary>A sheet with windows in front of the picture, for a border or for several pictures in one frame.</summary>
public sealed record Mat
{
    public bool IsUsed { get; init; }
    public double Thickness { get; init; } = 1.6;
    public int Columns { get; init; } = 1;
    public int Rows { get; init; } = 1;
    /// <summary>What is seen of the mat around the windows.</summary>
    public double Margin { get; init; } = 12;
    /// <summary>Between two windows.</summary>
    public double Gap { get; init; } = 8;
    public MatWindow Window { get; init; }
}
