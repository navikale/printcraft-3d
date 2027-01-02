using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Brackets.Domain;

/// <summary>Brackets and holders, each with what it is mounted with. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record BracketProject
{
    public string Name { get; init; } = "Untitled";
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<Bracket> Brackets { get; init; } = Array.Empty<Bracket>();
}

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>What a bracket holds, and how.</summary>
public enum HolderKind { Angle, Flat, Corner, Offset, Channel, Hook, Cradle, Ring, Clip, Clamp, Saddle, Socket, TieBase, Board, MagnetBar, ShelfPin, CleatStrip }

/// <summary>What holds the bracket itself. Wall stands for all that is common to the tools, see <see cref="HookDesign"/>.</summary>
public enum Fixing { Screws, Wall, DinRail, SlotRail, EdgeClamp, Ties }

/// <summary>Where the screws are, seen from the front.</summary>
public enum ScrewPlace { Auto, AboveAndBelow, Above, Sides }
public enum ScrewHead { Countersunk, Flat }
public enum RibKind { None, OneSide, BothSides, Middle }
/// <summary>What the second leg of an angle is for.</summary>
public enum LegUse { Screws, Motor, Bearing, RoundOpening, Opening, Magnet }
/// <summary>Stepper motors by the size of their faces.</summary>
public enum MotorSize { Nema14, Nema17, Nema23 }
public enum BearingSize { B623, B625, B608, B6000, B6001, B6200, B6201 }
public enum FlatShape { Straight, Corner, Tee, Cross }
/// <summary>Aluminum profiles by the width of their slots.</summary>
public enum SlotSize { Slot6, Slot8, Slot10 }

/// <summary>One bracket. Only the values that go with its kind matter; the others keep what they were.</summary>
public sealed record Bracket
{
    public string Name { get; init; } = "Bracket";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    /// <summary>How many of it are printed.</summary>
    public int Copies { get; init; } = 1;
    public HolderKind Kind { get; init; }

    /// <summary>Size of the plate at the back. It grows if the holder or the mounting needs more.</summary>
    public double Width { get; init; } = 30;
    public double Height { get; init; } = 50;
    public double Thickness { get; init; } = 4;

    // ---- What it holds

    /// <summary>Of a pipe, a rod, a cable or a tool.</summary>
    public double Diameter { get; init; } = 20;
    /// <summary>Length of the second leg, or how far a holder reaches out inside.</summary>
    public double Reach { get; init; } = 40;
    /// <summary>Free space between two sides: the thickness of a board, or the width of a box.</summary>
    public double Gap { get; init; } = 18;
    /// <summary>Height of a holder that stands upright, or of a box.</summary>
    public double Length { get; init; } = 20;
    /// <summary>How much a hook or a cradle covers at the front.</summary>
    public double Lip { get; init; } = 15;
    /// <summary>Thickness of the walls of a holder.</summary>
    public double Wall { get; init; } = 3;
    /// <summary>Gap around what it holds.</summary>
    public double Play { get; init; } = .3;
    /// <summary>Clips, rings, tie bridges or magnets in a row.</summary>
    public int Count { get; init; } = 1;
    /// <summary>Width of the mouth of a clip. 0 for 80 % of the diameter.</summary>
    public double Mouth { get; init; }
    /// <summary>Pipes and boards run up and down, instead of level.</summary>
    public bool IsUpright { get; init; } = true;
    public bool HasFloor { get; init; } = true;
    /// <summary>A socket that a rod is laid into from above, or a floor with a hole for a cable.</summary>
    public bool IsOpen { get; init; } = true;
    public bool IsRound { get; init; } = true;
    /// <summary>A saddle with one ear.</summary>
    public bool IsOneSided { get; init; }

    // ---- Angles and plates

    /// <summary>Between the legs, in degrees.</summary>
    public double Angle { get; init; } = 90;
    /// <summary>The second leg is at the upper end, as below a shelf.</summary>
    public bool IsLegOnTop { get; init; }
    public RibKind Rib { get; init; } = RibKind.BothSides;
    public LegUse Leg { get; init; }
    public int LegScrews { get; init; } = 2;
    public MotorSize Motor { get; init; } = MotorSize.Nema17;
    public BearingSize Bearing { get; init; } = BearingSize.B608;
    public double OpeningWidth { get; init; } = 14.9;
    public double OpeningLength { get; init; } = 16.4;
    public FlatShape Shape { get; init; }
    /// <summary>Distance between the two planes of an offset bracket.</summary>
    public double Offset { get; init; } = 15;

    // ---- Electronics, magnets and bolts

    /// <summary>Distances between the holes of a circuit board.</summary>
    public double BoardWidth { get; init; } = 58;
    public double BoardHeight { get; init; } = 49;
    public double Standoff { get; init; } = 6;
    public double MagnetDiameter { get; init; } = 10;
    public double MagnetThickness { get; init; } = 3;
    /// <summary>Screws that close a clamp or hold a board.</summary>
    public double Bolt { get; init; } = 3;
    /// <summary>Holes for threaded inserts, instead of ones that a screw cuts its thread into.</summary>
    public bool HasInserts { get; init; }

    // ---- What holds it

    public Fixing Fixing { get; init; }
    public HookDesign Hooks { get; init; } = new();
    public double Screw { get; init; } = 4;
    public ScrewHead Head { get; init; }
    public int Screws { get; init; } = 2;
    public ScrewPlace ScrewsAt { get; init; }
    /// <summary>How far the screws can be moved to adjust it. 0 for round holes.</summary>
    public double SlotLength { get; init; }
    public SlotSize Profile { get; init; }
    /// <summary>The slot of the profile runs from left to right.</summary>
    public bool IsProfileLevel { get; init; }
    /// <summary>Thickness of a table top or a shelf that is clamped.</summary>
    public double Edge { get; init; } = 25;
    public double ClampDepth { get; init; } = 35;
    public double ClampBolt { get; init; } = 6;
    public double TieWidth { get; init; } = 5;

    /// <summary>It has a plate that takes any mounting. The others are screwed on through holes of their own, or are plugged in.</summary>
    [JsonIgnore] public bool HasPlate => Kind is not (HolderKind.Flat or HolderKind.Corner or HolderKind.Saddle or HolderKind.ShelfPin or HolderKind.CleatStrip);
    /// <summary>Its section is the same along what it holds.</summary>
    [JsonIgnore] public bool IsProfile => Kind is HolderKind.Channel or HolderKind.Ring or HolderKind.Clip or HolderKind.Clamp;
    [JsonIgnore] public string KindName => Kind switch
    {
        HolderKind.Angle => "Angle", HolderKind.Flat => "Flat plate", HolderKind.Corner => "Corner for three sides", HolderKind.Offset => "Offset bracket", HolderKind.Channel => "Channel", HolderKind.Hook => "Hook",
        HolderKind.Cradle => "Cradle", HolderKind.Ring => "Ring", HolderKind.Clip => "Clip", HolderKind.Clamp => "Clamp", HolderKind.Saddle => "Saddle", HolderKind.Socket => "Rod socket", HolderKind.TieBase => "Cable tie base",
        HolderKind.Board => "Circuit board holder", HolderKind.MagnetBar => "Magnet bar", HolderKind.ShelfPin => "Shelf pin", _ => "Cleat strip"
    };
}
