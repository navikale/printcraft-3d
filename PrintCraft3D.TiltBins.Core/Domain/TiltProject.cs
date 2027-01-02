using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.TiltBins.Domain;

/// <summary>Cabinets with bins that tilt out, side by side and on each other. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record TiltProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public TiltJoints Joints { get; init; } = new();
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<TiltUnit> Units { get; init; } = Array.Empty<TiltUnit>();

    /// <summary>Only in files of the first version, whose units were made of cells.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CellGrid? Grid { get; init; }
}

public sealed record CellGrid(double Cell = 42);

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>All that can hold one thing of a stack on another, as in the other tools. Not all of them go with cabinets.</summary>
public enum StackJoint { Loose, Snap, SpringArm, SwingLever, Pin, Rail, RailClick, Keys, Magnets }

/// <summary>What holds cabinets together. They must share it to fit each other.</summary>
public sealed record TiltJoints
{
    public StackJoint Stacked { get; init; } = StackJoint.Rail;
    /// <summary>The play of the joint between cabinets on each other, and the size of its magnets.</summary>
    public SideLink StackLink { get; init; } = new() { Play = .25 };
    /// <summary>Joins neighbors, and prepares the ends of the row for further ones.</summary>
    public SideJoint Sides { get; init; }
    public SideLink SideLink { get; init; } = new();
    /// <summary>Nothing for further cabinets at the left and the right end of the row.</summary>
    public bool HasPlainEnds { get; init; }
}

/// <summary>What a bin turns on: studs of the bin that hook into slots of the cabinet, or printed pins that are pushed in from outside.</summary>
public enum TiltPivot { Slots, Pins }

/// <summary>What keeps a bin closed.</summary>
public enum TiltLatch { None, Snap, Magnets, TurnLock }

/// <summary>What pulled a bin open in files of the first version.</summary>
public enum TiltHandle { None, Grip, Ledge, Notch }

/// <summary>An insert is a separate plate that slides into a holder.</summary>
public enum LabelStyle { None, Insert, Raised }

/// <summary>A cabinet with its bin.</summary>
public sealed record TiltUnit
{
    public string Name { get; init; } = "Bin";
    /// <summary>Outside size, without the joints.</summary>
    public double Width { get; init; } = 84;
    public double Depth { get; init; } = 84;
    /// <summary>Distance to a cabinet that stands on this one. Heights add up exactly.</summary>
    public double Height { get; init; } = 85;
    /// <summary>Stands on the units before it, instead of beside them.</summary>
    public bool IsOnTop { get; init; }
    /// <summary>Distance from the left side of the stack. Close to a neighbor on the same stack, it moves to where the joint fits.</summary>
    public double Offset { get; init; }

    public double Wall { get; init; } = 2.8;
    public double Floor { get; init; } = 1.6;
    /// <summary>Walls of the bin that tilts.</summary>
    public double BinWall { get; init; } = 1.6;
    /// <summary>How far the bin tilts out, in degrees. It stops earlier where it would fall out.</summary>
    public double Angle { get; init; } = 40;
    public int Compartments { get; init; } = 1;
    /// <summary>Radius between the floor and the front of the bin, over which small parts slide out.</summary>
    public double Scoop { get; init; } = 10;
    /// <summary>A woven pattern on the inside of the back.</summary>
    public bool HasWovenBack { get; init; }

    public TiltPivot Pivot { get; init; }
    public TiltLatch Latch { get; init; }
    public double MagnetDiameter { get; init; } = 6;
    public double MagnetThickness { get; init; } = 2;

    /// <summary>A wedge with studs on top and ribs below, instead of a knob.</summary>
    public bool HasGrip { get; init; } = true;
    public DrawerKnob Knob { get; init; } = DrawerKnob.None;
    /// <summary>Diameter, or height of what is printed with the front.</summary>
    public double KnobSize { get; init; } = 20;
    /// <summary>Of the grip, or of a knob that can be wide. 0 for one that goes with the width of the bin.</summary>
    public double HandleWidth { get; init; }
    /// <summary>The grip is a part of its own, for another color.</summary>
    public bool HasLooseHandle { get; init; } = true;

    public WallPattern Front { get; init; } = new() { Kind = PatternKind.Slashes, Size = 11, Depth = 1, IsRaised = true, Bottom = 1, Top = 1 };
    /// <summary>Stands in a sunken panel, so that cabinets can stand close to each other.</summary>
    public WallPattern Sides { get; init; } = new() { Kind = PatternKind.Diamonds, Size = 5, Depth = 1, IsRaised = true, Bottom = 1, Top = 1 };
    /// <summary>The look of the top, if no other cabinet stands on it.</summary>
    public LidFinish Top { get; init; } = new();
    /// <summary>What holds the cabinet on a wall or over an edge.</summary>
    public HookDesign Hooks { get; init; } = new();

    public LabelStyle LabelStyle { get; init; }
    /// <summary>Empty to show the name.</summary>
    public string Label { get; init; } = "";
    public double LabelWidth { get; init; } = 40;
    public double LabelHeight { get; init; } = 12;
    /// <summary>Raised letters become a part of their own that is printed flat and glued on.</summary>
    public bool HasLooseLetters { get; init; }

    /// <summary>Only in files of the first version.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Columns { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Rows { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Shift { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TiltHandle? Handle { get; init; }
    [JsonIgnore] public string LabelText => Label.Length > 0 ? Label : Name;
}
