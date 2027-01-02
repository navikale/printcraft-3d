using PrintCraft3D.Geometry;
using PrintCraft3D.Canisters.Editing;
using PrintCraft3D.Commands;

namespace PrintCraft3D.Canisters.Features.Presets;

/// <summary>A ready-made set of canisters with their lid.</summary>
/// <param name="Group">What it is listed under.</param>
public sealed record CanisterSet(string Group, string Name, string Description, Func<CanisterProject> Create);

public static class CanisterSets
{
    const string Jars = "Canisters and jars", Boxes = "Boxes and trays", Organizers = "Desk organizers", Pegboards = "Pegboards";
    static CanisterDesign[] Of(params CanisterDesign[] canisters) => canisters;

    public static IReadOnlyList<CanisterSet> All { get; } = new CanisterSet[]
    {
        new(Jars, "Knurled screw jars", "Round jars that screw onto each other, with a grip lid.", () => new()
        {
            Canisters = Of(new() { Name = "Tall", Height = 80 }, new() { Name = "Low", Height = 45 })
        }),
        new(Jars, "Hexagon twist-lock", "Six-sided canisters that close with a short turn.", () => new()
        {
            Frame = new() { Shape = BodyShape.Polygon, Sides = 6, Joint = JointKind.TwistLock },
            Canisters = Of(new() { Name = "Hexagon", Height = 55, Pattern = new() { Kind = PatternKind.Honeycomb, Size = 8, Depth = .8, Bottom = 6 } }, new() { Name = "Hexagon low", Height = 35, Pattern = new() { Kind = PatternKind.Honeycomb, Size = 8, Depth = .8, Bottom = 6 } }),
            Lid = new() { Grip = LidGrip.Smooth, Top = LidTop.Diamonds, Overhang = 0 }
        }),
        new(Jars, "Square pantry jars", "Separate jars with rounded corners, names and soft seals.", () => new()
        {
            Frame = new() { IsStack = false, Shape = BodyShape.Polygon, Sides = 4, Size = 90, CornerRadius = 16, Starts = 3, IsStraightInside = false },
            Canisters = Of(new() { Name = "Tea", Label = "Tea", LabelHeight = 16, Height = 90, Pattern = new() { Kind = PatternKind.Ribs, Size = 5 } }, new() { Name = "Coffee", Label = "Coffee", LabelHeight = 16, Height = 110, Pattern = new() { Kind = PatternKind.Ribs, Size = 5 } }),
            Lid = new() { HasSeal = true, Top = LidTop.Plain, Grip = LidGrip.Ribs, GripCount = 48 }
        }),
        new(Jars, "Twisted flutes", "A decorative body whose flutes wind upwards.", () => new()
        {
            Frame = new() { Shape = BodyShape.Fluted, Flutes = 14, FluteDepth = 2.8, IsStack = false },
            Canisters = Of(new CanisterDesign { Name = "Twisted", Height = 95, Twist = 70, Form = BodyForm.Barrel, FormAmount = 4, Pattern = new() { Kind = PatternKind.None } }),
            Lid = new() { Grip = LidGrip.Smooth, Top = LidTop.Rays, Overhang = .5 }
        }),
        new(Jars, "Spice shaker", "A small jar whose lid has holes.", () => new()
        {
            Frame = new() { Size = 52, Length = 70, IsStack = false, NeckHeight = 9, Depth = 1, Pitch = 3.5 },
            Canisters = Of(new CanisterDesign { Name = "Shaker", Height = 75, Pattern = new() { Kind = PatternKind.Spiral, Size = 5 }, Label = "" }),
            Lid = new() { HasHoles = true, HoleSize = 3, Grip = LidGrip.Ribs, GripCount = 36, GripDepth = .8 }
        }),
        new(Jars, "Pill and parts tower", "Low snap-on canisters with compartments.", () => new()
        {
            Frame = new() { Size = 70, Joint = JointKind.Snap, NeckHeight = 7 },
            Canisters = Of(new() { Name = "Tray", Height = 32, Compartments = 4, Pattern = new() { Kind = PatternKind.Rings, Size = 4, Bottom = 5, Top = 6 } }, new() { Name = "Tray 2", Height = 32, Compartments = 6, Pattern = new() { Kind = PatternKind.Rings, Size = 4, Bottom = 5, Top = 6 } }),
            Lid = new() { Grip = LidGrip.Scallops, GripCount = 12, Top = LidTop.Rings }
        }),
        new(Boxes, "Rectangular snap box", "A box with rounded corners, whose opening and lid are rectangular too.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Size = 70, Length = 120, CornerRadius = 12, IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true, NeckHeight = 8 },
            Canisters = Of(new CanisterDesign { Name = "Box", Height = 55, Pattern = new() { Kind = PatternKind.None } }),
            Lid = new() { Grip = LidGrip.Smooth, Top = LidTop.Plain, Overhang = 0 }
        }),
        new(Jars, "Perforated canister", "A round canister with hexagonal holes in its wall, for garlic, onions or potpourri.", () => new()
        {
            Frame = new() { Size = 90, IsStack = false },
            Canisters = Of(new CanisterDesign { Name = "Perforated", Height = 90, Pattern = new() { Kind = PatternKind.HexHoles, Size = 7, Gap = 2.4, Bottom = 8, Top = 8 } })
        }),
        new(Boxes, "Pencil case with name", "A slim ribbed case with a snap lid and a name cut in from the bottom up.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 78, Size = 46, CornerRadius = 14, IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true, NeckHeight = 9, FluteDepth = 1.8, Turn = 43 },
            Canisters = Of(new CanisterDesign { Name = "Pencil case", Height = 165, Label = "NAVNATH", LabelStyle = LabelStyle.Engraved, IsLabelUpright = true, LabelHeight = 13, LabelAcross = 15, LabelUp = -40, Pattern = Ribbed(3.2) }),
            Lid = new() { Grip = LidGrip.Ribs, GripCount = 64, GripDepth = .8, Top = LidTop.Plain, Overhang = .6 }
        }),
        new(Boxes, "Hinged pocket case", "A slim case with round ends, whose deep lid turns on a hinge at the side and snaps shut. Interlocking Y shapes cover the front and the back.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 74, Size = 36, CornerRadius = 18, IsStack = false, Joint = JointKind.Snap, HasShapedNeck = true, FluteDepth = 1.4, Turn = 50, EdgeRadius = 7 },
            Canisters = Of(new CanisterDesign { Name = "Pocket case", Height = 118, Pattern = new() { Kind = PatternKind.Tripods, Size = 27, Depth = .9, IsRaised = true, Faces = PatternFaces.FrontAndBack, Bottom = 7, Top = 1 } }),
            Lid = new() { Hinge = HingeSide.Left, Depth = 34, Thickness = 2, Top = LidTop.Plain, Latch = new() { Kind = LidLatchKind.Snap, Width = 16 } }
        }),
        new(Boxes, "Tissue box", "A long box with broad flutes. Its lid has an opening for the tissues.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 240, Size = 130, CornerRadius = 14, IsStack = false, Joint = JointKind.Slip, HasShapedNeck = true, NeckHeight = 6 },
            Canisters = Of(new CanisterDesign { Name = "Tissue box", Height = 82, Pattern = new() { Kind = PatternKind.Planks, Size = 14, Depth = 1.4, Bottom = 0, Top = 3 } }),
            Lid = new() { Grip = LidGrip.Smooth, Top = LidTop.Plain, Overhang = 0, Thickness = 3, OpeningLength = 120, OpeningWidth = 36 }
        }),
        new(Organizers, "Name cup with insert", "An open round cup with a name cut into its ribs, and compartments around a middle tube.", () => new()
        {
            Frame = new() { Size = 100, IsOpen = true },
            Canisters = Of(new CanisterDesign { Name = "Cup", Height = 88, Label = "Navnath", LabelStyle = LabelStyle.Engraved, LabelHeight = 17, LabelDepth = 1.2, LabelUp = -10, Compartments = 6, CoreWidth = 42, Dividers = new() { Drop = 5 }, Pattern = Ribbed(3.4) with { Bottom = 6 } })
        }),
        new(Organizers, "Leaning pen holder", "A ribbed holder that curves forward, with a slanted opening and a divider.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 92, Size = 100, CornerRadius = 22, IsOpen = true, Wall = 2.4 },
            Canisters = Of(new CanisterDesign { Name = "Pen holder", Height = 130, FrontHeight = 42, Lean = 58, Dividers = new() { Rows = 2, Thickness = 2, Drop = 7 }, Pattern = Ribbed(3) })
        }),
        new(Organizers, "Desk organizer with dividers", "A sloped box with loose dividers that make six compartments.", () => Organizer(new() { Dividers = new() { Columns = 2, Rows = 3, IsSeparate = true, Drop = 12 } })),
        new(Organizers, "Desk organizer with lidded bin", "A sloped box with loose dividers, and a level bin with a lid inside.", () => Organizer(new()
        {
            Dividers = new() { Rows = 3, IsSeparate = true, Drop = 12 }, Inner = new() { Side = InnerSide.Right, Width = 78, IsLevel = true, HasLid = true }
        })),
        new(Organizers, "Desk organizer with parts bin", "A sloped box with loose dividers, and a bin with small compartments inside.", () => Organizer(new()
        {
            Dividers = new() { Rows = 3, IsSeparate = true, Drop = 12 }, Inner = new() { Side = InnerSide.Right, Width = 82, Dividers = new() { Columns = 2, Rows = 3, IsSeparate = true, Drop = 14 } }
        })),
        new(Organizers, "Name pen box", "A box with three compartments, whose front is made of large letters.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 180, Size = 62, CornerRadius = 2, IsOpen = true },
            Canisters = Of(new CanisterDesign { Name = "Pen box", Height = 78, Label = "NAVNATH", LabelStyle = LabelStyle.Block, LabelDepth = 9, Dividers = new() { Columns = 3, Thickness = 2, Drop = 1 }, Pattern = new() { Kind = PatternKind.None } })
        }),
        new(Boxes, "Footed tray", "A low ribbed tray with round ends, on four feet that can have another color.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 240, Size = 110, CornerRadius = 55, IsOpen = true, Wall = 2.4 },
            Canisters = Of(new CanisterDesign { Name = "Tray", Height = 32, Feet = new() { Count = 4 }, Pattern = Ribbed(5.5) with { Depth = 1.6 } })
        }),
        new(Boxes, "Mounted container", "Three pockets that hang on a tab, such as under a mattress, or on screws in the wall. Choose the type under Mounting.", () => new()
        {
            Frame = new() { Shape = BodyShape.Rectangle, Length = 210, Size = 72, CornerRadius = 12, IsOpen = true, Wall = 2.4 },
            Canisters = Of(new CanisterDesign { Name = "Mounted container", Height = 95, Dividers = new() { Columns = 3, Thickness = 2, Drop = 1 }, TabLength = 110, TabThickness = 3, Pattern = Ribbed(5) with { Depth = 1.2 } })
        }),
        new(Pegboards, "Pegboard cup", "A round cup for pens and small tools, on curled pegs.", () => Pegged("Cup", new() { Size = 70, IsOpen = true }, 90, new() { Kind = HookKind.Pegboard, Gap = 6, Count = 1 })),
        new(Pegboards, "Leaning pegboard box", "An open box with three pockets that leans forward by 10 degrees.", () => Pegged("Box", new() { Shape = BodyShape.Rectangle, Length = 150, Size = 60, CornerRadius = 8, IsOpen = true }, 70, new() { Kind = HookKind.Pegboard, Gap = 6, Tilt = 10 }, 3)),
        new(Pegboards, "Box for IKEA SKÅDIS", "An open box with two pockets, with hooks that drop into the slots.", () => Pegged("Slot box", new() { Shape = BodyShape.Rectangle, Length = 110, Size = 60, CornerRadius = 8, IsOpen = true }, 80, new() { Kind = HookKind.Pegboard, Board = PegBoard.Skadis, Pegs = PegStyle.Drop, Gap = 5 }, 2))
    };

    static CanisterProject Pegged(string name, CanisterFrame frame, double height, HookDesign hooks, int pockets = 1) => new()
    {
        Frame = frame, Canisters = Of(new CanisterDesign { Name = name, Height = height, Hooks = hooks, Dividers = new() { Columns = pockets, Thickness = 2, Drop = 4 }, Pattern = new() { Kind = PatternKind.None } })
    };

    static CanisterProject Organizer(CanisterDesign design) => new()
    {
        Frame = new() { Shape = BodyShape.Rectangle, Length = 180, Size = 140, CornerRadius = 24, IsOpen = true },
        Canisters = Of(design with { Name = "Organizer", Height = 105, FrontHeight = 48, RimLevel = 16, Pattern = Ribbed(3) })
    };
    /// <summary>Round ribs from the bottom to the top.</summary>
    static WallPattern Ribbed(double size) => new() { Kind = PatternKind.Reeds, Size = size, Bottom = 0, Top = 0 };
}

/// <summary>Starts over with a ready-made set. The printer stays.</summary>
public sealed record UseSet(CanisterSet Set) : ICommand;

public sealed class PresetsFeature : IFeature<CanisterDocument>, ICommandHandler<UseSet, CanisterDocument>
{
    public void Register(CommandDispatcher<CanisterDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, CanisterDocument document)
    {
        document.Project = command.Set.Create() with { Name = document.Project.Name, Template = command.Set.Name, Printer = document.Project.Printer };
        document.Selected = 0;
        return CommandResult.Applied($"{command.Set.Name} applied.");
    }
}
