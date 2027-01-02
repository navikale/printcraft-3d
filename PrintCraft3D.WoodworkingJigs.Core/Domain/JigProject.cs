using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Domain;

/// <summary>Jigs for woodworking. All values are immutable, so meshes can be built on another thread. Sizes are in millimeters.</summary>
public sealed record JigProject
{
    public string Name { get; init; } = "Untitled";
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<Jig> Jigs { get; init; } = Array.Empty<Jig>();
}

/// <summary>What is known about the printer.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
    /// <summary>Printed holes are smaller than drawn. This is added to the diameter of each.</summary>
    public double HoleExtra { get; init; } = .2;
}

public enum JigKind { Drill, ShelfPins, Dowels, Hardware, Router, Setup, PocketHoles, Panels, Fronts, Clamping, RadiusGauge }
/// <summary>What lies against the edges of the board.</summary>
public enum FenceKind { None, Front, Corner }
public enum DowelJoint { Edge, Corner, Tee }
public enum HardwareKind { Knob, Handle, HingeCup, MountingPlate }
public enum RouterShape { Rectangle, Circle, Slot, Polygon, Corner }
/// <summary>Whether the router goes around inside an opening, around the outside of a template, or both, for an inlay.</summary>
public enum RouterUse { Opening, Around, Inlay }
public enum SetupKind { Stairs, Spacers, Wedge }
/// <summary>How many panels meet in a holder: two, three or four.</summary>
public enum PanelJoint { Corner, Tee, Cross }
/// <summary>One square for the inside of a corner, or two blocks for one clamp across it.</summary>
public enum ClampKind { Square, Blocks }

/// <summary>The holes that guide a drill.</summary>
public sealed record Drilling
{
    public double Bit { get; init; } = 5;
    /// <summary>Holes take a metal sleeve instead of the drill itself.</summary>
    public bool HasSleeve { get; init; }
    /// <summary>Outside of the sleeve.</summary>
    public double Sleeve { get; init; } = 8;
    /// <summary>Of the sleeve, or 0 if it ends with the plate.</summary>
    public double SleeveLength { get; init; }
    /// <summary>Holes in the wood are for threaded inserts or other parts of metal, which give them their size.</summary>
    public bool HasInsert { get; init; }
    /// <summary>The hole that an insert needs, as its maker says, and how long it is.</summary>
    public double Insert { get; init; } = 8;
    public double InsertLength { get; init; } = 13;
    public int Columns { get; init; } = 4;
    public double SpacingX { get; init; } = 32;
    public int Rows { get; init; } = 1;
    public double SpacingY { get; init; } = 32;
    /// <summary>Of the drill to the upright. Positive ones lean away from the front edge.</summary>
    public double Angle { get; init; }
    /// <summary>How deep the hole in the wood is, for the stop on the drill.</summary>
    public double Depth { get; init; } = 12;
}

/// <summary>Holes through one panel into the end of the next, drilled through a holder.</summary>
public sealed record JointHoles
{
    public bool IsOn { get; init; }
    public int Count { get; init; } = 2;
    /// <summary>From the edge of the panels, which the holder goes over, to the first hole.</summary>
    public double First { get; init; } = 20;
    public double Spacing { get; init; } = 32;
    /// <summary>How long the holder guides the drill.</summary>
    public double Guide { get; init; } = 15;
}

/// <summary>How a plate lies on the board.</summary>
public sealed record Fence
{
    public FenceKind Kind { get; init; } = FenceKind.Front;
    /// <summary>From the front edge of the board to the first row of holes, or to the shape.</summary>
    public double Front { get; init; } = 37;
    /// <summary>From the left edge of the board to the first hole.</summary>
    public double Side { get; init; } = 40;
    public double Height { get; init; } = 12;
    public double Thickness { get; init; } = 6;
    /// <summary>For the other side of a door: the side edge is at the right.</summary>
    public bool IsMirrored { get; init; }
}

public sealed record Hardware
{
    public HardwareKind Kind { get; init; }
    /// <summary>Between the screws of a handle.</summary>
    public double Spacing { get; init; } = 128;
    public bool IsUpright { get; init; }
    /// <summary>Of a hinge cup.</summary>
    public double Cup { get; init; } = 35;
    /// <summary>From the edge of the door to the cup.</summary>
    public double CupEdge { get; init; } = 5;
    /// <summary>Between the screws of a hinge, and how far they are behind the middle of the cup.</summary>
    public double CupScrews { get; init; } = 45;
    public double CupScrewsBack { get; init; } = 9.5;
}

/// <summary>A template for a router, given by the shape that is cut.</summary>
public sealed record Routing
{
    public RouterShape Shape { get; init; }
    public RouterUse Use { get; init; }
    /// <summary>The width, the diameter of a circle, the length of a slot, or the distance between two sides of a polygon.</summary>
    public double Width { get; init; } = 100;
    public double Depth { get; init; } = 60;
    public double Radius { get; init; } = 10;
    public int Sides { get; init; } = 6;
    public double Bit { get; init; } = 8;
    /// <summary>The outside of the guide bushing, or of the bearing.</summary>
    public double Guide { get; init; } = 16;
    public bool HasScrews { get; init; }
    public double Screw { get; init; } = 4;
}

/// <summary>Blocks of known height to set the height of a bit or a blade, and wedges for its angle.</summary>
public sealed record Setup
{
    public SetupKind Kind { get; init; }
    public double First { get; init; } = 3;
    public double Step { get; init; } = 1;
    public int Count { get; init; } = 8;
    /// <summary>Of a step, a spacer or a wedge.</summary>
    public double Length { get; init; } = 14;
    public double Width { get; init; } = 20;
    public double Angle { get; init; } = 15;
}

/// <summary>A slope for a router that cuts pockets for screws.</summary>
public sealed record Pocket
{
    /// <summary>Of the base of the router.</summary>
    public double Base { get; init; } = 90;
    public double Bit { get; init; } = 9.5;
    /// <summary>Of the screw to the face of the board.</summary>
    public double Angle { get; init; } = 10;
    /// <summary>From the end of the board to the pocket.</summary>
    public double Distance { get; init; } = 16;
}

/// <summary>A holder that is put over the edges of panels.</summary>
public sealed record Holder
{
    public PanelJoint Joint { get; init; }
    public double Arm { get; init; } = 45;
    /// <summary>How far it reaches down at the panels.</summary>
    public double Height { get; init; } = 20;
    public double Wall { get; init; } = 4;
    public double Play { get; init; } = .3;
    /// <summary>An opening above the joint, to see it.</summary>
    public bool HasWindow { get; init; } = true;
    public bool HasLever { get; init; }
}

/// <summary>A clip at the side edges of two drawer fronts.</summary>
public sealed record FrontSpacer
{
    public double Gap { get; init; } = 3;
    public double Length { get; init; } = 50;
    /// <summary>From the side edge onto the fronts.</summary>
    public double Reach { get; init; } = 20;
    public double Wall { get; init; } = 2;
    public double Play { get; init; } = .3;
    /// <summary>Also holds the back of the fronts.</summary>
    public bool HasBack { get; init; } = true;
}

public sealed record Clamping
{
    public ClampKind Kind { get; init; }
    /// <summary>Between the boards.</summary>
    public double Angle { get; init; } = 90;
    /// <summary>Along each board.</summary>
    public double Length { get; init; } = 120;
}

/// <summary>Wings for the end of a caliper, whose depth rod then measures a radius.</summary>
public sealed record Gauge
{
    /// <summary>60° between the wings instead of 90°.</summary>
    public bool IsNarrow { get; init; }
    public double Largest { get; init; } = 50;
    /// <summary>Width and thickness of the beam of the caliper.</summary>
    public double Beam { get; init; } = 16;
    public double Thickness { get; init; } = 3.6;
    /// <summary>Width of the depth rod, and how far its middle is to the right of the middle of the beam.</summary>
    public double Rod { get; init; } = 4;
    public double RodOffset { get; init; }
    public double Sleeve { get; init; } = 25;
    public double Play { get; init; } = .2;
}

/// <summary>How a plate is cut that is too long for the printer.</summary>
public sealed record Split
{
    public bool IsGlued { get; init; }
    public SideLink Link { get; init; } = new();
    /// <summary>At each cut, or 0 for as many as suit it.</summary>
    public int Joints { get; init; }
}

public sealed record Jig
{
    public string Name { get; init; } = "Jig";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public int Copies { get; init; } = 1;
    public JigKind Kind { get; init; }
    /// <summary>Of the plate, which guides the drill over this length.</summary>
    public double Thickness { get; init; } = 12;
    /// <summary>Material around the holes.</summary>
    public double Margin { get; init; } = 12;
    public double CornerRadius { get; init; } = 3;
    /// <summary>Of the wood.</summary>
    public double Board { get; init; } = 18;
    public Drilling Drill { get; init; } = new();
    public Fence Fence { get; init; } = new();
    public DowelJoint Joint { get; init; } = DowelJoint.Corner;
    /// <summary>From the outer face of the board to the dowels, or 0 for its middle.</summary>
    public double DowelOffset { get; init; }
    public Hardware Hardware { get; init; } = new();
    public Routing Router { get; init; } = new();
    public Setup Setup { get; init; } = new();
    public Pocket Pocket { get; init; } = new();
    public Holder Holder { get; init; } = new();
    public JointHoles Holes { get; init; } = new();
    public FrontSpacer Front { get; init; } = new();
    public Clamping Clamp { get; init; } = new();
    public Gauge Gauge { get; init; } = new();
    public Split Split { get; init; } = new();
    /// <summary>Notches at the edge that show the middle of each hole.</summary>
    public bool HasMarks { get; init; } = true;
    public bool HasLabel { get; init; } = true;
    /// <summary>Empty for the sizes of the jig.</summary>
    public string Label { get; init; } = "";
    /// <summary>Writes sizes on the jig in inches, as fractions where they are some.</summary>
    public bool IsInch { get; init; }
    /// <summary>Adds a small block with the same holes, to try the fit first.</summary>
    public bool HasTest { get; init; }

    /// <summary>Whether a drill goes through holes of the jig.</summary>
    [JsonIgnore] public bool IsGuide => IsDrilled || Holes.IsOn && Conflicts.Holes(this) is null;
    /// <summary>Diameter and depth of the holes in the wood. An insert has a little room below it.</summary>
    [JsonIgnore] public double Cut => Drill.HasInsert && Conflicts.Insert(this) is null ? Drill.Insert : Drill.Bit;
    [JsonIgnore] public double Deep => Drill.HasInsert && Conflicts.Insert(this) is null ? Drill.InsertLength + 1 : Drill.Depth;
    [JsonIgnore] public bool IsDrilled => Kind is JigKind.Drill or JigKind.ShelfPins or JigKind.Dowels or JigKind.Hardware;
    /// <summary>A plate that lies on the wood and can be cut for the printer. Everything else has a shape of its own.</summary>
    [JsonIgnore] public bool IsPlate => IsDrilled || Kind == JigKind.Router;
    /// <summary>What lies against the board. Dowel jigs and those that are no plates have their own.</summary>
    [JsonIgnore] public FenceKind FenceUsed => !IsPlate ? FenceKind.None : Kind == JigKind.Router && Router.Use != RouterUse.Opening ? FenceKind.None : Kind == JigKind.Dowels && Fence.Kind == FenceKind.None ? FenceKind.Front : Fence.Kind;

    /// <summary>A jig of a kind with measures that are usual for it.</summary>
    public static Jig Usual(JigKind kind) => kind switch
    {
        JigKind.ShelfPins => new() { Name = "Shelf pins", Kind = kind, Drill = new() { Columns = 7 } },
        JigKind.Dowels => new() { Name = "Dowels", Kind = kind, Thickness = 15, Drill = new() { Bit = 8, Columns = 2, SpacingX = 32, Depth = 20 }, Fence = new() { Kind = FenceKind.Front, Side = 30, Height = 15 } },
        JigKind.Hardware => new() { Name = "Handles", Kind = kind, Thickness = 8, Drill = new() { Depth = 20 }, Fence = new() { Kind = FenceKind.Corner, Front = 50, Side = 40 }, Hardware = new() { Kind = HardwareKind.Handle } },
        JigKind.Router => new() { Name = "Router template", Kind = kind, Thickness = 8, Margin = 35, Fence = new() { Kind = FenceKind.None, Front = 40 } },
        JigKind.Setup => new() { Name = "Setup block", Kind = kind, Fence = new() { Kind = FenceKind.None } },
        JigKind.PocketHoles => new() { Name = "Pocket hole jig", Kind = kind, Margin = 15, Fence = new() { Kind = FenceKind.None, Height = 12 } },
        JigKind.Panels => new() { Name = "Panel holder", Kind = kind, Drill = new() { Bit = 4, Depth = 30 }, Fence = new() { Kind = FenceKind.None } },
        JigKind.Fronts => new() { Name = "Front spacer", Kind = kind, Copies = 4, Fence = new() { Kind = FenceKind.None } },
        JigKind.Clamping => new() { Name = "Clamping square", Kind = kind, Thickness = 20, Margin = 14, Fence = new() { Kind = FenceKind.None } },
        JigKind.RadiusGauge => new() { Name = "Radius gauge", Kind = kind, HasTest = true, Fence = new() { Kind = FenceKind.None } },
        _ => new() { Name = "Drill guide" }
    };
}
