using System.Text.Json.Serialization;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Domain;

/// <summary>Canisters that close and stack with one kind of joint, listed from the bottom up. Sizes are in millimeters.</summary>
public sealed record CanisterProject
{
    public string Name { get; init; } = "Untitled";
    /// <summary>The ready-made design that it began with, to show its name. Null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Template { get; init; }
    public CanisterFrame Frame { get; init; } = new();
    /// <summary>The lid of a stack, and of every separate jar that has none of its own.</summary>
    public LidDesign Lid { get; init; } = new();
    /// <summary>The lid that closes a canister. In a stack, that is the one on the top canister.</summary>
    public LidDesign LidOf(int canister) => Frame.Stacks ? Lid : Canisters[canister].Lid ?? Lid;
    public Printer Printer { get; init; } = new();
    public IReadOnlyList<CanisterDesign> Canisters { get; init; } = Array.Empty<CanisterDesign>();
}

public sealed record Printer
{
    public double Width { get; init; } = 256;
    public double Depth { get; init; } = 256;
    public double Height { get; init; } = 256;
}

public enum BodyShape { Round, Polygon, Fluted, Oval, Rectangle }

/// <summary>How canisters and lids hold on to a neck.</summary>
public enum JointKind { Thread, TwistLock, Snap, Slip }

/// <summary>What all canisters and lids share, because they would not fit each other otherwise.</summary>
public sealed record CanisterFrame
{
    /// <summary>True if canisters stand in each other, false for separate jars with a lid each.</summary>
    public bool IsStack { get; init; } = true;
    /// <summary>True for open containers that stand side by side, such as pen holders. They have no neck and no lid.</summary>
    public bool IsOpen { get; init; }
    /// <summary>True if canisters really stand in each other, which open containers never do.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Stacks => IsStack && !IsOpen;

    public BodyShape Shape { get; init; }
    /// <summary>Diameter, or the width across flat sides.</summary>
    public double Size { get; init; } = 80;
    /// <summary>From left to right, for ovals and rectangles. Their size is then from front to back.</summary>
    public double Length { get; init; } = 105;
    public int Sides { get; init; } = 6;
    public double CornerRadius { get; init; } = 8;
    public int Flutes { get; init; } = 16;
    public double FluteDepth { get; init; } = 2;

    public double Wall { get; init; } = 2;
    public double Floor { get; init; } = 2;
    /// <summary>Makes the inside as narrow as the neck, so nothing catches when it is emptied.</summary>
    public bool IsStraightInside { get; init; }

    public JointKind Joint { get; init; }
    public double NeckHeight { get; init; } = 10;
    /// <summary>Outer width of the neck, at its narrowest. 0 for as wide as the body allows.</summary>
    public double NeckWidth { get; init; }
    /// <summary>Gives neck and opening the outline of the body. Only for joints that do not turn.</summary>
    public bool HasShapedNeck { get; init; }
    /// <summary>Distance between neighboring ridges of the thread.</summary>
    public double Pitch { get; init; } = 4;
    /// <summary>Threads that run beside each other. More of them close with less turning.</summary>
    public int Starts { get; init; } = 2;
    /// <summary>How far threads or lugs stand out.</summary>
    public double Depth { get; init; } = 1.2;
    public int Lugs { get; init; } = 3;
    /// <summary>Degrees to turn a twist-lock.</summary>
    public int Turn { get; init; } = 40;
    /// <summary>Gap between a neck and what goes over it, on every side.</summary>
    public double Clearance { get; init; } = .3;

    /// <summary>Canisters that stand in others get their floor as a separate disc. In one piece, the floor would hang in the air while printing.</summary>
    public bool HasSeparateFloor { get; init; }
    public bool HasBaseRing { get; init; }
    public double BaseRingHeight { get; init; } = 5;
    /// <summary>Height of a rounded edge around the bottom, and around the top of deep lids. 0 for a small bevel.</summary>
    public double EdgeRadius { get; init; }
    /// <summary>Rails and grooves that hold neighbors together.</summary>
    public SideJoint SideJoint { get; init; }
    public SideLink SideLink { get; init; } = new();
}

public enum BodyForm { Straight, Barrel, Waisted }

public sealed record CanisterDesign
{
    public string Name { get; init; } = "Canister";
    /// <summary>Height of the body, without the neck.</summary>
    public double Height { get; init; } = 70;
    public BodyForm Form { get; init; }
    /// <summary>How far the middle bulges out or curves in.</summary>
    public double FormAmount { get; init; } = 4;
    /// <summary>Degrees by which the shape turns from the bottom to the top.</summary>
    public int Twist { get; init; }
    public WallPattern Pattern { get; init; } = new();
    /// <summary>Empty for none. An insert shows the name then.</summary>
    public string Label { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore] public bool HasLabel => Label.Length > 0 || LabelStyle == LabelStyle.Insert;
    [System.Text.Json.Serialization.JsonIgnore] public string LabelText => Label.Length > 0 || LabelStyle != LabelStyle.Insert ? Label : Name;
    public double LabelHeight { get; init; } = 10;
    /// <summary>Length of the text on a separate plate.</summary>
    public double LabelWidth { get; init; } = 40;
    public LabelStyle LabelStyle { get; init; }
    /// <summary>How far the letters stand out, or are cut in.</summary>
    public double LabelDepth { get; init; } = .8;
    /// <summary>Raised and block letters become a part of their own that is printed flat and glued on, in another color and without supports.</summary>
    public bool HasLooseLetters { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public bool LettersAreLoose => HasLooseLetters && Label.Length > 0 && LabelStyle is (LabelStyle.Raised or LabelStyle.Block);
    /// <summary>The label is flat where the wall is curved. Otherwise it follows the shape of the wall.</summary>
    public bool IsLabelStraight { get; init; }
    /// <summary>Turns the text, so it reads from the bottom to the top.</summary>
    public bool IsLabelUpright { get; init; }
    /// <summary>Moves the label to the right and up from its place in the middle.</summary>
    public double LabelAcross { get; init; }
    public double LabelUp { get; init; }
    /// <summary>Compartments of a removable insert, around its middle. Below 2 for none.</summary>
    public int Compartments { get; init; }
    /// <summary>Where the plates of that insert stand, as shares of the whole turn from the front. Null for even ones.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public Shares? PlatesAt { get; init; }
    /// <summary>The place of a plate. Places for another number of compartments do not count.</summary>
    public double PlateAt(int i) => PlatesAt is { } places && places.Values.Count == Compartments ? places.Values[i] : (i + .5) / Compartments;
    /// <summary>Tells the plates of the round insert from other dividers.</summary>
    public const int PlateGroup = 2;
    /// <summary>Outer width of a round compartment in the middle of the insert. 0 for none.</summary>
    public double CoreWidth { get; init; }
    /// <summary>A loose block with holes, slots and compartments, instead of the round insert.</summary>
    public InsertDesign Insert { get; init; } = new();

    /// <summary>The lid of a separate jar. Null for that of the project.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public LidDesign? Lid { get; init; }

    /// <summary>Hooks at the back, which hang the canister over an edge.</summary>
    public HookDesign Hooks { get; init; } = new();

    // ---- Only for open containers

    /// <summary>Height of the rim at the front. 0 for a level rim.</summary>
    public double FrontHeight { get; init; }
    /// <summary>How far a sloped rim stays level at the front and the back.</summary>
    public double RimLevel { get; init; }
    /// <summary>How far the walls curve forward on their way up.</summary>
    public double Lean { get; init; }
    public DividerGrid Dividers { get; init; } = new();
    /// <summary>The design with something inside moved to another place.</summary>
    public CanisterDesign With(InsideStep step) => step.Block is { } block ? this with { Insert = block }
        : step.Id.Group == PlateGroup ? this with { PlatesAt = new(Enumerable.Range(0, Compartments).Select(i => i == step.Id.Index ? step.At : PlateAt(i))) }
        : step.Id.Group == 1 ? this with { Inner = Inner with { Dividers = Inner.Dividers.With(step) } } : this with { Dividers = Dividers.With(step) };
    public InsideKind Inside(CanisterFrame frame) => Insert.IsUsed ? InsideKind.Block : !frame.IsOpen || !Dividers.IsUsed ? InsideKind.Empty : Dividers.IsSeparate ? InsideKind.Loose : InsideKind.Fixed;
    /// <summary>The canister with something else inside. What was there before is taken out.</summary>
    public CanisterDesign With(InsideKind kind) => this with
    {
        Insert = InsertDesign.Limited(Insert with { IsUsed = kind == InsideKind.Block }),
        Dividers = kind is InsideKind.Fixed or InsideKind.Loose ? Dividers with { Columns = Dividers.IsUsed ? Dividers.Columns : 2, IsSeparate = kind == InsideKind.Loose } : Dividers with { Columns = 1, Rows = 1 }
    };

    /// <summary>True if the walls are straight and upright, which an inner bin needs.</summary>
    public bool CanHoldBin(CanisterFrame frame) => frame is { IsOpen: true, Shape: BodyShape.Rectangle } && Lean == 0 && Form == BodyForm.Straight;
    public InnerBin Inner { get; init; } = new();
    public RimLid RimLid { get; init; } = new();
    /// <summary>Length of a plate behind the upper edge that holds the container, such as under a mattress. 0 for none.</summary>
    public double TabLength { get; init; }
    /// <summary>Holes in a plate above the back, to screw the container to a wall. 0 for none. It has no tab then.</summary>
    public int ScrewHoles { get; init; }
    public double ScrewDiameter { get; init; } = 4;
    /// <summary>Thickness of the tab, or of the plate with the screw holes.</summary>
    public double TabThickness { get; init; } = 3;
    public FootDesign Feet { get; init; } = new();
}

/// <summary>How feet hold on: with a peg in a socket below the floor, or with screws from the inside. Bought ones are not printed.</summary>
public enum FootMount { Peg, Screw, Bought }

/// <summary>Round feet below an open container, as separate parts that can have another color.</summary>
public sealed record FootDesign
{
    /// <summary>0 for none. Rectangles have 4, 6 or 8.</summary>
    public int Count { get; init; }
    public double Width { get; init; } = 28;
    public double Height { get; init; } = 18;
    /// <summary>How much smaller the radius is at the bottom.</summary>
    public double Taper { get; init; }
    /// <summary>Distance from the edge of the container.</summary>
    public double Inset { get; init; } = 4;
    public FootMount Mount { get; init; }
}

/// <summary>Block letters are as large as the front, so the front is made of them. An insert is a separate plate that slides into a holder.</summary>
public enum LabelStyle { Raised, Engraved, Block, Insert }

/// <summary>Upright walls that divide a container into equal compartments.</summary>
public sealed record DividerGrid
{
    /// <summary>Compartments from left to right.</summary>
    public int Columns { get; init; } = 1;
    /// <summary>Compartments from front to back.</summary>
    public int Rows { get; init; } = 1;
    public double Thickness { get; init; } = 1.6;
    /// <summary>How far the dividers stay below the rim.</summary>
    public double Drop { get; init; } = 4;
    /// <summary>One loose part to take out, instead of walls that are printed with the container.</summary>
    public bool IsSeparate { get; init; }

    /// <summary>Where the dividers stand. Null for even ones.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public Shares? ColumnsAt { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public Shares? RowsAt { get; init; }

    [System.Text.Json.Serialization.JsonIgnore] public bool IsUsed => Columns > 1 || Rows > 1;
    public DividerGrid With(InsideStep step) => step.Id.IsAcross ? this with { RowsAt = Shares.Moved(RowsAt, Rows, step.Id.Index, step.At) } : this with { ColumnsAt = Shares.Moved(ColumnsAt, Columns, step.Id.Index, step.At) };
}

public enum InnerSide { None, Left, Right }

/// <summary>A smaller bin that stands in a container, at one side of it.</summary>
public sealed record InnerBin
{
    public InnerSide Side { get; init; }
    public double Width { get; init; } = 60;
    /// <summary>Makes it as high as the back all around, instead of following the rim.</summary>
    public bool IsLevel { get; init; }
    public DividerGrid Dividers { get; init; } = new();
    /// <summary>A loose lid for a level bin.</summary>
    public bool HasLid { get; init; }
    public double LidThickness { get; init; } = 2.4;
    /// <summary>The look of the lid. Its opening is a hole for the finger.</summary>
    public LidFinish LidFinish { get; init; } = new() { OpeningLength = 24, OpeningWidth = 18 };
    /// <summary>Where that lid turns, or None for a loose one.</summary>
    public HingeSide Hinge { get; init; }
    public LidLatchDesign Latch { get; init; } = new();
}

/// <summary>A lid that lies on the rim of an open container.</summary>
public sealed record RimLid
{
    public bool IsUsed { get; init; }
    public double Thickness { get; init; } = 2.4;
    /// <summary>Height of the space in a deep lid, whose walls go on from those below. 0 for a flat one.</summary>
    public double Depth { get; init; }
    [System.Text.Json.Serialization.JsonIgnore] public double Height => Depth + Thickness;
    /// <summary>The look of the lid. Its opening is a hole for the finger.</summary>
    public LidFinish Finish { get; init; } = new() { OpeningLength = 24, OpeningWidth = 18 };
    /// <summary>Where the lid turns, or None for a loose one.</summary>
    public HingeSide Hinge { get; init; }
    /// <summary>What keeps a hinged lid closed, at the other side.</summary>
    public LidLatchDesign Latch { get; init; } = new();
    /// <summary>A lid between the walls that turns on two pins, instead of one on the rim.</summary>
    public FlipDesign Flip { get; init; } = new();
}

/// <summary>The outline of a lid. All but the first are made large enough to cover the body.</summary>
public enum LidShape { SameAsBody, Round, Polygon, Fluted }

public sealed record LidDesign
{
    public bool IsUsed { get; init; } = true;
    public LidShape Shape { get; init; }
    /// <summary>Sides of a polygon.</summary>
    public int Sides { get; init; } = 4;
    public double Thickness { get; init; } = 2.4;
    /// <summary>How far the lid stands out from the body.</summary>
    public double Overhang { get; init; } = 1;
    public LidGrip Grip { get; init; } = LidGrip.Panels;
    public int GripCount { get; init; } = 8;
    public double GripDepth { get; init; } = 1.4;
    public LidTop Top { get; init; } = LidTop.Stripes;
    /// <summary>Cut into the top, in place of its pattern.</summary>
    public string Text { get; init; } = "";
    public bool HasHoles { get; init; }
    public double HoleSize { get; init; } = 4;
    /// <summary>Size of a rounded opening in the middle, such as for tissues. 0 for none.</summary>
    public double OpeningLength { get; init; }
    public double OpeningWidth { get; init; } = 30;
    /// <summary>Leaves room for a ring of soft material between the rim and the lid.</summary>
    public bool HasSeal { get; init; }
    /// <summary>Height of the space in a deep lid with a hinge, whose walls go on from those of the canister. 0 for a flat one.</summary>
    public double Depth { get; init; }
    /// <summary>Where the lid turns, or None for one that closes over a neck. With a hinge, the canister has a level rim instead of the neck.</summary>
    public HingeSide Hinge { get; init; }
    /// <summary>What keeps a hinged lid closed, at the other side.</summary>
    public LidLatchDesign Latch { get; init; } = new();
    /// <summary>A lid between the walls that turns on two pins, instead of one on the rim.</summary>
    public FlipDesign Flip { get; init; } = new();
}
