using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.HoseAdapters.Domain;

/// <summary>Adapters between hoses, pipes and machines. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record AdapterProject
{
    public string Name { get; init; } = "Untitled";
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<Adapter> Adapters { get; init; } = Array.Empty<Adapter>();
}

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

/// <summary>How an end is joined to what it goes with.</summary>
public enum EndKind { Over, Into, Barb, ThreadOutside, ThreadInside, Flange, Open }
public enum EndShape { Round, Oval, Rectangle }
/// <summary>Threads with known measures. Custom ones have measures of their own.</summary>
public enum ThreadSize { Custom, Pipe14, Pipe38, Pipe12, Pipe34, Pipe1, Garden, Bottle }

/// <summary>One end of an adapter.</summary>
public sealed record End
{
    public EndKind Kind { get; init; }
    public EndShape Shape { get; init; }
    /// <summary>Of what the end goes with: the outside of a pipe that it goes over, the inside of a hose or pipe that it goes into, the crests of an outside thread, or the opening of a flange or a nozzle. The width of other shapes.</summary>
    public double Size { get; init; } = 32;
    /// <summary>The other way across, for shapes that are not round.</summary>
    public double Depth { get; init; } = 20;
    public double CornerRadius { get; init; } = 3;
    public double Length { get; init; } = 30;
    /// <summary>Gap all around. Thread, sleeves and plugs have it.</summary>
    public double Play { get; init; } = .2;
    /// <summary>How much the diameter changes to the tip, so that the end jams.</summary>
    public double Taper { get; init; }
    /// <summary>Ends for several sizes. Each step is smaller than the last towards the tip of a plug, and larger in a sleeve.</summary>
    public int Steps { get; init; } = 1;
    public double Step { get; init; } = 3;
    public int Barbs { get; init; } = 4;

    public ThreadSize Thread { get; init; } = ThreadSize.Garden;
    public double Pitch { get; init; } = 3;
    public double ThreadDepth { get; init; } = 1.2;
    public int Starts { get; init; } = 1;
    /// <summary>Around an inside thread, to turn it.</summary>
    public LidGrip Grip { get; init; } = LidGrip.Ribs;
    public int GripCount { get; init; } = 32;

    /// <summary>Thickness of a flange.</summary>
    public double Plate { get; init; } = 4;
    public bool IsPlateSquare { get; init; }
    /// <summary>Diameter or width of a flange.</summary>
    public double PlateSize { get; init; } = 80;
    public int Screws { get; init; } = 4;
    /// <summary>Of round flanges, the diameter of the circle of screws. Of square ones, the distance between two screws next to each other.</summary>
    public double Spacing { get; init; } = 65;
    public double Screw { get; init; } = 4;

    [JsonIgnore] public bool IsThread => Kind is EndKind.ThreadOutside or EndKind.ThreadInside;
    /// <summary>Threads and barbs are round.</summary>
    [JsonIgnore] public EndShape Form => IsThread || Kind == EndKind.Barb ? EndShape.Round : Shape;
}

public sealed record Adapter
{
    public string Name { get; init; } = "Adapter";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public int Copies { get; init; } = 1;
    public double Wall { get; init; } = 2;
    /// <summary>The end that is down in the preview.</summary>
    public End Below { get; init; } = new();
    public End Above { get; init; } = new() { Kind = EndKind.Into };
    /// <summary>Length between the ends. It is longer if the slope needs it.</summary>
    public double Middle { get; init; } = 10;
    /// <summary>Angle between the ends, 0 for a straight adapter.</summary>
    public double Bend { get; init; }
    /// <summary>Of the middle of the pipe.</summary>
    public double BendRadius { get; init; } = 40;
}
