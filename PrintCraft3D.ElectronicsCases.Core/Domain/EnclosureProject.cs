using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Domain;

/// <summary>Cases for circuit boards, each with its board and its lid. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record EnclosureProject
{
    public string Name { get; init; } = "Untitled";
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<Enclosure> Enclosures { get; init; } = Array.Empty<Enclosure>();
}

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>What holds the board.</summary>
public enum BoardHold { Screws, Pins, Clips }

/// <summary>The side of a case that an opening is in, seen from above with the front below.</summary>
public enum PortSide { Front, Back, Left, Right, Lid }

/// <summary>What holds the case itself. Wall stands for all that is common to the tools, see <see cref="HookDesign"/>.</summary>
public enum Fixing { Wall, DinRail, Ears, FloorKeyholes }

/// <summary>A hole in the board, measured from its left front corner.</summary>
public sealed record BoardHole(double X, double Y);

/// <summary>An opening for a connector, a button, a light or a cable.</summary>
public sealed record Port
{
    public string Name { get; init; } = "Opening";
    public PortSide Side { get; init; }
    /// <summary>The middle of the opening, from the left end of the board, or from its front for the left and the right side.</summary>
    public double Along { get; init; } = 10;
    /// <summary>The middle of the opening above the upper side of the board. In the lid, the distance from the front of the board.</summary>
    public double Up { get; init; } = 3;
    public double Width { get; init; } = 10;
    public double Height { get; init; } = 6;
    /// <summary>Round, with the width as its diameter.</summary>
    public bool IsRound { get; init; }
    /// <summary>How far the connector stands out from the edge of the board. The case leaves that much room, so the board goes in from above.</summary>
    public double Overhang { get; init; }
}

public sealed record Enclosure
{
    public string Name { get; init; } = "Case";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public int Copies { get; init; } = 1;

    // ---- The board

    /// <summary>What the board is called, for guides.</summary>
    public string Board { get; init; } = "";
    public double BoardWidth { get; init; } = 70;
    public double BoardDepth { get; init; } = 50;
    public double BoardThickness { get; init; } = 1.6;
    public IReadOnlyList<BoardHole> Holes { get; init; } = Array.Empty<BoardHole>();
    public double HoleDiameter { get; init; } = 3.2;
    public BoardHold Hold { get; init; }
    /// <summary>Of the screws for the board.</summary>
    public double Bolt { get; init; } = 2.5;
    /// <summary>Room for threaded inserts, in the posts and below the lid.</summary>
    public bool HasInserts { get; init; }
    /// <summary>Height of the posts below the board.</summary>
    public double Standoff { get; init; } = 4;
    /// <summary>What the highest part on the board needs.</summary>
    public double Above { get; init; } = 15;
    public IReadOnlyList<Port> Ports { get; init; } = Array.Empty<Port>();

    // ---- The case

    /// <summary>Gap around the board.</summary>
    public double Room { get; init; } = 1;
    /// <summary>Room for more than the board, such as cables or a battery.</summary>
    public double ExtraLeft { get; init; }
    public double ExtraRight { get; init; }
    public double ExtraFront { get; init; }
    public double ExtraBack { get; init; }
    public double Wall { get; init; } = 2;
    public double Floor { get; init; } = 2;
    public double CornerRadius { get; init; } = 4;
    public WallPattern Pattern { get; init; } = WallRelief.None;
    /// <summary>Holes in the floor, as large as those in the walls.</summary>
    public bool IsFloorVented { get; init; }

    // ---- The lid

    public double LidThickness { get; init; } = 2.4;
    public HingeSide Hinge { get; init; }
    /// <summary>Screws at the corners close it, in place of a latch.</summary>
    public bool IsLidScrewed { get; init; }
    public double LidBolt { get; init; } = 3;
    public LidLatchDesign Latch { get; init; } = new() { Kind = LidLatchKind.Snap };
    public LidFinish Lid { get; init; } = new();
    /// <summary>The lid has the same holes as the walls.</summary>
    public bool IsLidVented { get; init; }
    /// <summary>Size of a fan on the lid. 0 for none.</summary>
    public double Fan { get; init; }

    // ---- The mounting

    public Fixing Fixing { get; init; }
    public HookDesign Hooks { get; init; } = new();
    /// <summary>Of the screws for ears and for keyholes in the floor.</summary>
    public double Screw { get; init; } = 4;

    /// <summary>Holes with the size and the gap of the wall pattern, or usual ones if it has none.</summary>
    [JsonIgnore] public WallPattern Vents => Patterns.IsHoles(Pattern.Kind) ? Pattern : new() { Kind = PatternKind.CircleHoles, Size = 4, Gap = 2 };
}
