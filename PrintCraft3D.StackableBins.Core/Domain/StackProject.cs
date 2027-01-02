using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Domain;

[Flags]
public enum Walls { None = 0, Front = 1, Right = 2, Back = 4, Left = 8, All = 15 }

/// <summary>Bins that stack on each other, listed from the bottom up. All values are immutable, so meshes can be built on another thread.</summary>
public sealed record StackProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public StackFrame Frame { get; init; } = new();
    /// <summary>Each bin is deeper than the one above. Their backs are flush, so the front of every bin stays free.</summary>
    public bool IsStepped { get; init; }
    /// <summary>How much of a bin stays free in front of the next one. Zero for as much as its lid or opening needs.</summary>
    public double Step { get; init; }
    /// <summary>Makes every bin a drawer in a sleeve of its own.</summary>
    public DrawerStyle Drawers { get; init; } = new();
    [JsonIgnore] public StackKind Kind => FoldOut.IsUsed ? StackKind.FoldOut : Drawers.IsUsed ? StackKind.Drawers : StackKind.Bins;
    /// <summary>What holds the bins or drawers of the stack on each other.</summary>
    [JsonIgnore] public StackJoint Joint => Kind == StackKind.Drawers ? Drawers.Joint : Frame.Latches == LatchSides.None ? StackJoint.Loose
        : Frame.LatchKind switch { LatchKind.Snap => StackJoint.Snap, LatchKind.SwingLever => StackJoint.SwingLever, LatchKind.Pin => StackJoint.Pin, _ => StackJoint.SpringArm };
    /// <summary>Makes the lowest bin the base of a toolbox, and the next two its trays.</summary>
    public FoldOutStyle FoldOut { get; init; } = new();
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<BinDesign> Bins { get; init; } = Array.Empty<BinDesign>();
}

/// <summary>
/// All that can hold one thing of a stack on another. Bins stand in the rim of the one below, so only latches go with them. Sleeves of drawers have
/// flat tops, on which rails, keys and magnets find a place.
/// </summary>
public enum StackJoint { Loose, Snap, SpringArm, SwingLever, Pin, Rail, RailClick, Keys, Magnets }

/// <summary>How the bins of a project belong together.</summary>
public enum StackKind { Bins, Drawers, FoldOut }

/// <summary>A toolbox with two trays that swing out to the front and to the back on links.</summary>
public sealed record FoldOutStyle
{
    public bool IsUsed { get; init; }
    /// <summary>Half a handle on each tray. Held together, they keep the box closed.</summary>
    public bool HasHandle { get; init; } = true;
    /// <summary>A handle on the left and the right side of the base, as separate parts that are screwed on.</summary>
    public bool HasSideHandles { get; init; }
    public TrayLidHold LidHold { get; init; }

    public TrayHandle Handle { get; init; }
    /// <summary>Overall length of the handle on the trays, and its height above the higher tray.</summary>
    public double HandleWidth { get; init; } = 130;
    public double HandleHeight { get; init; } = 34;
    /// <summary>Thickness of each half.</summary>
    public double HandleThickness { get; init; } = 4;

    public SideHandle SideHandle { get; init; }
    /// <summary>Length of a side handle with its feet. It gets shorter where there is less room.</summary>
    public double SideHandleLength { get; init; } = 112;
    /// <summary>How far a side handle stands out.</summary>
    public double SideHandleReach { get; init; } = 34;
    /// <summary>Thickness of the bar, away from the box.</summary>
    public double SideHandleBar { get; init; } = 8;
    /// <summary>Width of the bar, from below to above.</summary>
    public double SideHandleWidth { get; init; } = 14;
}

/// <summary>The handle on the trays: a plate with a hand hole, the same with a round top, one for each hand, or two ears for a strap.</summary>
public enum TrayHandle { Plate, Arch, Twin, Strap }

/// <summary>The handle on a side of the base: a straight bar, an arch, or a bar with hollows for the fingers.</summary>
public enum SideHandle { Bar, Arch, Fingers }

/// <summary>What keeps the lids on the trays of a toolbox: their weight, ridges that click below others in the tray, spring arms, or levers that swing on an axle.</summary>
public enum TrayLidHold { Loose, Snap, Latches, Levers }

/// <summary>
/// How far a drawer opens. Free ones pull out of their sleeve. Extended ones ride on a carriage that comes out by half of the way itself, so the whole
/// inside is in front of the sleeve while half the length of each part still holds the next one.
/// </summary>
public enum DrawerOpening { Free, Extended }

/// <summary>The knob on the closed front of a bin.</summary>
public sealed record BinKnob
{
    public DrawerKnob Kind { get; init; } = DrawerKnob.None;
    /// <summary>Diameter, or height of what is printed with the wall.</summary>
    public double Size { get; init; } = 20;
    /// <summary>Of a bar, a cup or a handle.</summary>
    public double Width { get; init; } = 80;
    /// <summary>Of its middle above the bottom of the bin. Zero for the middle of the free wall.</summary>
    public double Middle { get; init; }
}

/// <summary>
/// Drawers in rounded sleeves. Whatever joins the sleeves also keeps an upper one in place when its drawer is pulled.
/// </summary>
public sealed record DrawerStyle
{
    public bool IsUsed { get; init; }
    public DrawerOpening Opening { get; init; }
    /// <summary>Width of the round ribs on the front. Zero for a smooth front.</summary>
    public double RibWidth { get; init; } = 4;
    public DrawerKnob Knob { get; init; }
    /// <summary>Diameter of a ball, or height of a bar.</summary>
    public double KnobSize { get; init; } = 20;
    /// <summary>Of a bar, a cup or a handle.</summary>
    public double KnobWidth { get; init; } = 80;
    /// <summary>What holds the sleeves on each other.</summary>
    public StackJoint Joint { get; init; } = StackJoint.Rail;
    /// <summary>The play of that joint, and the size of its magnets.</summary>
    public SideLink Link { get; init; } = new() { Play = .25 };
    /// <summary>Gap on every side between a drawer and its sleeve.</summary>
    public double Clearance { get; init; } = .5;
}

/// <summary>What all bins of a stack share, because they would not fit each other otherwise. Sizes are in millimeters.</summary>
public sealed record StackFrame
{
    /// <summary>Outside size, without the lip and latches.</summary>
    public double Width { get; init; } = 160;
    /// <summary>In a stepped stack, the depth of the top bin.</summary>
    public double Depth { get; init; } = 120;
    public double CornerRadius { get; init; } = 8;
    public double Wall { get; init; } = 1.6;
    public double Floor { get; init; } = 1.6;

    /// <summary>Height of the upright part of the foot that drops into the bin below.</summary>
    public double FootHeight { get; init; } = 4;
    /// <summary>Gap on every side between a foot and the bin it stands in.</summary>
    public double Clearance { get; init; } = .3;

    /// <summary>How far the rim reaches outwards. Zero for a plain rim.</summary>
    public double LipWidth { get; init; } = 1.2;
    public double LipHeight { get; init; } = 3;

    public LatchSides Latches { get; init; } = LatchSides.LeftAndRight;
    public LatchKind LatchKind { get; init; }
    public int LatchesPerSide { get; init; } = 1;
    public double LatchWidth { get; init; } = 18;

    /// <summary>Rails and grooves that hold neighboring stacks together.</summary>
    public SideJoint SideJoint { get; init; }
    public SideLink SideLink { get; init; } = new();
    /// <summary>A separate ring around the foot of the lowest bin, for a second color or a soft stand.</summary>
    public bool HasBaseRing { get; init; }
}

public enum LatchSides { None, LeftAndRight, FrontAndBack }

/// <summary>
/// What holds the part above. Spring arms bend over a catch. Levers do the same but swing on an axle. Pins go through ears
/// of both parts. Snap ridges in the rim click into a groove of the foot, with nothing on the outside.
/// </summary>
public enum LatchKind { SpringArm, SwingLever, Pin, Snap }

/// <summary>The space a printer has, to warn about parts that are too large.</summary>
public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

public sealed record BinDesign
{
    public string Name { get; init; } = "Bin";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    /// <summary>From the bottom of the foot to the rim.</summary>
    public double Height { get; init; } = 70;
    public IReadOnlyList<Opening> Openings { get; init; } = Array.Empty<Opening>();
    public ExtendedFront Front { get; init; } = new();
    public BinKnob Knob { get; init; } = new();
    public Perforation Perforation { get; init; } = new();
    /// <summary>Stands out from the walls where nothing else is.</summary>
    public WallPattern Pattern { get; init; } = WallRelief.None;
    public Label Label { get; init; } = new();
    public IReadOnlyList<Partition> Partitions { get; init; } = Array.Empty<Partition>();
    public PartitionSlots Slots { get; init; } = new();
    public Ribs Ribs { get; init; } = new();
    /// <summary>A loose block with holes, slots and compartments.</summary>
    public InsertDesign Insert { get; init; } = new();
    public Lid Lid { get; init; } = new();
    /// <summary>Hooks at the back, which hang the bin over an edge.</summary>
    public HookDesign Hooks { get; init; } = new();
    /// <summary>Radius of the ramp from the floor to the front wall. Zero for none.</summary>
    public double ScoopRadius { get; init; }
    /// <summary>Latch arms on the rim that hold the bin or lid above.</summary>
    public bool HasLatchArms { get; init; } = true;
    /// <summary>The front as one choice of opening and lid.</summary>
    [JsonIgnore] public FrontKind FrontKind => !Front.IsUsed ? FrontKind.Closed : Lid.IsHinged ? FrontKind.Hinged : FrontKind.Open;
    /// <summary>Thin fins in wide openings that are broken out after printing.</summary>
    public bool HasPrintSupports { get; init; }
}

/// <summary>A front that is open over the full width of the bin. The side walls slope down to a low front wall, which can lean forward.</summary>
public sealed record ExtendedFront
{
    public bool IsUsed { get; init; }
    /// <summary>Height of the front wall above the bottom of the bin.</summary>
    public double Height { get; init; } = 35;
    /// <summary>How far the opening reaches back along the rim.</summary>
    public double Reach { get; init; } = 45;
    /// <summary>How far the upper edge of the front wall stands out, so parts can be taken while bins are stacked.</summary>
    public double Extension { get; init; } = 12;
}

/// <summary>Notches cut through the rim; the other shapes leave it whole.</summary>
public enum OpeningShape { Notch, SlopedNotch, FingerNotch, Window, HandHold, Circle }

public sealed record Opening
{
    public Walls Wall { get; init; } = Walls.Front;
    public OpeningShape Shape { get; init; } = OpeningShape.Notch;
    public double Width { get; init; } = 80;
    /// <summary>Not used by notches, which reach up to the rim.</summary>
    public double Height { get; init; } = 25;
    /// <summary>Height of the lower edge above the bottom of the bin.</summary>
    public double Bottom { get; init; } = 35;
    /// <summary>Distance from the middle of the wall, to the right as seen from outside.</summary>
    public double Offset { get; init; }

    [JsonIgnore] public bool CutsRim => Shape is OpeningShape.Notch or OpeningShape.SlopedNotch or OpeningShape.FingerNotch;
}

public enum HolePattern { Round, Hexagon, Diamond, Slot }

public sealed record Perforation
{
    public Walls Walls { get; init; }
    public bool Floor { get; init; }
    public HolePattern Pattern { get; init; } = HolePattern.Hexagon;
    public double Size { get; init; } = 6;
    /// <summary>Material left between two holes.</summary>
    public double Web { get; init; } = 2.4;

    [JsonIgnore] public bool IsUsed => Floor || Walls != Walls.None;
}

public enum LabelStyle { None, Insert, RaisedText }

public sealed record Label
{
    public LabelStyle Style { get; init; }
    /// <summary>Raised letters become a part of their own that is printed flat and glued on.</summary>
    public bool HasLooseLetters { get; init; }
    /// <summary>Stays on the straight part of the wall. Otherwise a wide label goes around the corners.</summary>
    public bool IsStraight { get; init; }
    public Walls Wall { get; init; } = Walls.Front;
    /// <summary>Empty to show the name of the bin.</summary>
    public string Text { get; init; } = "";
    public double Width { get; init; } = 70;
    public double Height { get; init; } = 16;
}

public enum Run { LeftToRight, FrontToBack }

/// <summary>A wall inside a bin that is printed with it.</summary>
public sealed record Partition
{
    public Run Run { get; init; } = Run.FrontToBack;
    /// <summary>From the inside of the left or front wall to the middle of the partition.</summary>
    public double Position { get; init; }
    public double Thickness { get; init; } = 1.6;
    /// <summary>Height above the floor, or zero to use all there is.</summary>
    public double Height { get; init; }
}

public enum SlotLayout { None, LeftToRight, FrontToBack, Both }

/// <summary>Guides on the inside of the walls that hold separate dividers, which can be moved.</summary>
public sealed record PartitionSlots
{
    /// <summary>The way the dividers run.</summary>
    public SlotLayout Layout { get; init; }
    public double Pitch { get; init; } = 20;
    public double DividerThickness { get; init; } = 1.6;
    /// <summary>Number of dividers to print, for each direction.</summary>
    public int Dividers { get; init; } = 2;
    /// <summary>Height of the dividers, or zero to use all there is.</summary>
    public double DividerHeight { get; init; }
    /// <summary>The slots that the dividers from left to right are shown in. Null to spread them evenly.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? LeftRightAt { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Shares? FrontBackAt { get; init; }

    public Shares? At(Run run) => run == Run.LeftToRight ? LeftRightAt : FrontBackAt;

    public bool Has(Run run) => Layout == SlotLayout.Both || Layout == (run == Run.LeftToRight ? SlotLayout.LeftToRight : SlotLayout.FrontToBack);
}

/// <summary>Upright ribs that support the walls from outside.</summary>
public sealed record Ribs
{
    public int PerWall { get; init; }
    public double Width { get; init; } = 3;
    public double Depth { get; init; } = 1.2;
}

/// <summary>What the front of a bin is like.</summary>
public enum FrontKind { Closed, Open, Hinged }

/// <summary>A stackable lid has a rim of its own, so another bin can stand on it. One that flips lies between the walls and turns on two pins.</summary>
public enum LidStyle { None, Flat, Stackable, Flip }

public sealed record Lid
{
    public LidStyle Style { get; init; }
    public double Thickness { get; init; } = 2;
    /// <summary>Its edge, grip and seal are for flat lids.</summary>
    public LidFinish Finish { get; init; } = new();
    /// <summary>The look of the hinged lid, which has no edge that stands out.</summary>
    public LidFinish HingedFinish { get; init; } = new();
    /// <summary>Where a flat lid on the top bin turns, or None for a loose one. On the tray of a toolbox, it always turns at the outer side.</summary>
    public HingeSide Hinge { get; init; }
    /// <summary>What keeps a hinged lid closed, at the other side. Trays of a toolbox have the latches of the toolbox instead.</summary>
    public LidLatchDesign Latch { get; init; } = new();
    /// <summary>The pins of a lid that flips.</summary>
    public FlipDesign Flip { get; init; } = new();
    /// <summary>Gives the lid the same holes as the bin.</summary>
    public bool IsVented { get; init; }
    /// <summary>Also closes an extended front. Without it, the lid ends behind the opening. Only flat lids can, because they are printed upside down.</summary>
    public bool CoversFront { get; init; } = true;
    /// <summary>Closes an extended front with a lid that turns on pins in the side walls. It opens under a stacked bin, and goes with every style.</summary>
    public bool IsHinged { get; init; }
    /// <summary>Thickness of the hinged lid. Null in older projects, where it was that of the top lid.</summary>
    public double? HingedThickness { get; init; }
    /// <summary>Gives the hinged lid the same holes as the bin. Null in older projects.</summary>
    public bool? IsHingedVented { get; init; }
}
