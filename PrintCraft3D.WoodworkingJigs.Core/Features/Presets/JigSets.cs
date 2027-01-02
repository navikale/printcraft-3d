using PrintCraft3D.Commands;
using PrintCraft3D.WoodworkingJigs.Editing;

namespace PrintCraft3D.WoodworkingJigs.Features.Presets;

/// <summary>A ready-made jig.</summary>
/// <param name="Group">What it is for.</param>
public sealed record JigSet(string Group, string Name, string Description, Func<Jig> Create);

public static class JigSets
{
    const string Drilling = "Drilling", Joints = "Dowel joints", Cabinets = "Cabinets and doors", Routing = "Router templates", Setting = "Setup blocks", Assembly = "Assembly", Measuring = "Measuring";
    const double Inch = 25.4;
    static Jig Of(JigKind kind, string name) => Jig.Usual(kind) with { Name = name };
    static Jig Router(string name, Routing router) => Of(JigKind.Router, name) with { Router = router };
    static Jig Block(string name, Setup setup) => Of(JigKind.Setup, name) with { Setup = setup };

    /// <summary>Each jig remembers which one it began with.</summary>
    public static IReadOnlyList<JigSet> All { get; } = Ready().Select(set => set with { Create = () => set.Create() with { Template = set.Name } }).ToList();

    static JigSet[] Ready() => new JigSet[]
    {
        new(Drilling, "Straight drill guide", "One hole of 8 mm at a right angle, 20 mm from the edge.", () => Of(JigKind.Drill, "Drill guide 8") with { Thickness = 25, Margin = 20, Drill = new() { Bit = 8, Columns = 1, Depth = 25 }, Fence = new() { Front = 20 } }),
        new(Drilling, "Row of holes with sleeves", "Four holes for a 5 mm drill in metal sleeves of 8 mm.", () => Of(JigKind.Drill, "Sleeve guide 5") with { Thickness = 16, Drill = new() { HasSleeve = true }, HasTest = true }),
        new(Drilling, "Angled holes, 15°", "Two rows that lean back, such as for a bottle or tool rack.", () => Of(JigKind.Drill, "Angled 15") with { Thickness = 20, Drill = new() { Bit = 10, Columns = 3, SpacingX = 40, Rows = 2, SpacingY = 40, Angle = 15, Depth = 20 }, Fence = new() { Front = 30 } }),
        new(Drilling, "Grid of holes", "20 mm apart in both directions, without a stop.", () => Of(JigKind.Drill, "Grid 20") with { Drill = new() { Bit = 6, Columns = 5, SpacingX = 20, Rows = 4, SpacingY = 20 }, Fence = new() { Kind = FenceKind.None } }),
        new(Drilling, "Marking plate, 1/4 in holes", "A thin plate to mark holes 2 in apart, with sizes in inches.", () => Of(JigKind.Drill, "Quarter inch") with { Thickness = 6, IsInch = true, Drill = new() { Bit = Inch / 4, Columns = 4, SpacingX = 2 * Inch, Depth = Inch / 2 }, Fence = new() { Front = Inch, Height = 8 } }),

        new(Joints, "Corner joint, 18 mm board", "Two guides for 8 mm dowels: one for the end of a board, one for the face of the other.", () => Of(JigKind.Dowels, "Dowel corner 18") with { HasTest = true }),
        new(Joints, "Shelf in a side, 18 mm board", "For a T joint. The plate for the face is laid along a line.", () => Of(JigKind.Dowels, "Dowel T 18") with { Joint = DowelJoint.Tee }),
        new(Joints, "Panel glue-up, 20 mm board", "Three dowels in the edge, to join boards to a panel.", () => Of(JigKind.Dowels, "Dowel edge 20") with { Joint = DowelJoint.Edge, Board = 20, Drill = new() { Bit = 8, Columns = 3, SpacingX = 40, Depth = 20 } }),
        new(Joints, "Corner joint, 3/4 in board", "For 3/8 in dowels, with a stop at the side.", () => Of(JigKind.Dowels, "Dowel corner 3-4 in") with { Board = .75 * Inch, IsInch = true, Drill = new() { Bit = .375 * Inch, Columns = 2, SpacingX = 1.5 * Inch, Depth = .75 * Inch }, Fence = new() { Kind = FenceKind.Corner, Side = Inch, Height = 15 } }),

        new(Cabinets, "Shelf pins, 32 mm system", "Seven holes of 5 mm, 37 mm from the edge, and a pin to go on with the row.", () => Of(JigKind.ShelfPins, "Shelf pins 32")),
        new(Cabinets, "Shelf pins, 1/4 in", "Holes 1 1/4 in apart, with a pin to go on with the row.", () => Of(JigKind.ShelfPins, "Shelf pins 1-4 in") with { IsInch = true, Drill = new() { Bit = Inch / 4, Columns = 6, SpacingX = 1.25 * Inch, Depth = .375 * Inch }, Fence = new() { Front = 1.5 * Inch } }),
        new(Cabinets, "Shelf pins in metal inserts", "Holes of 7 mm for brass inserts of 10 mm, which take pins of 5 mm.", () => Of(JigKind.ShelfPins, "Shelf pin inserts") with { Drill = new() { Columns = 7, HasInsert = true, Insert = 7, InsertLength = 10 } }),
        new(Cabinets, "Long row of shelf pins", "13 holes in two pieces that are joined with rails.", () => Of(JigKind.ShelfPins, "Shelf pins long") with { Drill = new() { Columns = 13 } }),
        new(Cabinets, "Handles, 128 mm", "Two holes near the corner of a door.", () => Of(JigKind.Hardware, "Handle 128")),
        new(Cabinets, "Knobs on doors", "One hole, 40 mm from both edges.", () => Of(JigKind.Hardware, "Knob") with { Hardware = new() { Kind = HardwareKind.Knob }, Fence = new() { Kind = FenceKind.Corner, Front = 40, Side = 40 } }),
        new(Cabinets, "Hinge cups, 35 mm", "Marks the middle of the cup and its screws, 100 mm from the end of the door.", () => Of(JigKind.Hardware, "Hinge cup 35") with { Drill = new() { Bit = 3, Depth = 10 }, Hardware = new() { Kind = HardwareKind.HingeCup }, Fence = new() { Kind = FenceKind.Corner, Side = 100 } }),
        new(Cabinets, "Mounting plates of hinges", "Two holes 32 mm apart, 37 mm from the front of the cabinet.", () => Of(JigKind.Hardware, "Mounting plate") with { Drill = new() { Bit = 5 }, Hardware = new() { Kind = HardwareKind.MountingPlate }, Fence = new() { Kind = FenceKind.Front, Front = 37 } }),

        new(Routing, "Rectangular recess", "An opening for a recess of 100 × 60 mm, with an 8 mm bit in a 16 mm bushing.", () => Router("Recess 100 x 60", new())),
        new(Routing, "Round recess", "For a clock or a cup holder of 70 mm.", () => Router("Recess 70", new() { Shape = RouterShape.Circle, Width = 70 })),
        new(Routing, "Slot for a hand hold", "100 mm long and 30 mm wide, 40 mm from the edge of the board.", () => Router("Hand hold", new() { Shape = RouterShape.Slot, Width = 100, Depth = 30 }) with { Fence = new() { Front = 40 } }),
        new(Routing, "Rounded corners, 25 mm", "For a bit with a bearing of its own size. Stops hold it at the corner of the board.", () => Router("Corner 25", new() { Shape = RouterShape.Corner, Use = RouterUse.Around, Radius = 25, Bit = 12.7, Guide = 12.7 })),
        new(Routing, "Hexagon inlay", "Two templates, for the pocket and for the plug that fits it.", () => Router("Hexagon inlay", new() { Shape = RouterShape.Polygon, Use = RouterUse.Inlay, Width = 80, Radius = 6, Bit = 6, Guide = 16 })),

        new(Routing, "Pocket holes, 18 mm board", "A slope of 10° for a trim router with a base of 90 mm and a bit of 9.5 mm.", () => Of(JigKind.PocketHoles, "Pocket holes 18")),
        new(Routing, "Pocket holes, 3/4 in board", "For a 3/8 in bit, with sizes in inches.", () => Of(JigKind.PocketHoles, "Pocket holes 3-4 in") with { Board = .75 * Inch, IsInch = true, Pocket = new() { Bit = .375 * Inch, Distance = .625 * Inch } }),

        new(Assembly, "Corner holder, 18 mm panels", "Goes over the edges of two panels, and holds them square.", () => Of(JigKind.Panels, "Corner holder 18") with { Copies = 4 }),
        new(Assembly, "Corner holder with levers", "Two levers clamp the panels. Each turns on an M4 screw.", () => Of(JigKind.Panels, "Corner clamp 18") with { Holder = new() { HasLever = true, Arm = 60, Height = 25 } }),
        new(Assembly, "Corner holder with a drill guide", "Two holes of 4 mm through one panel into the middle of the next, for screws.", () => Of(JigKind.Panels, "Corner drill guide 18") with { Holes = new() { IsOn = true } }),
        new(Assembly, "Corner holder for metal inserts", "Holes of 8 mm for threaded inserts of M6, 13 mm long. Type the sizes of yours.", () => Of(JigKind.Panels, "Insert guide 18") with { Holes = new() { IsOn = true }, Drill = new() { HasInsert = true } }),
        new(Assembly, "T holder with sleeves and a lever", "Steel sleeves guide a 4 mm drill into the end of a shelf, while a lever clamps it.", () => Of(JigKind.Panels, "T drill guide 18") with { Holder = new() { Joint = PanelJoint.Tee, HasLever = true, Arm = 60, Height = 25 }, Holes = new() { IsOn = true }, Drill = new() { Bit = 4, Depth = 30, HasSleeve = true, Sleeve = 8, SleeveLength = 12 } }),
        new(Assembly, "T holder, 18 mm panels", "For a shelf or a middle wall.", () => Of(JigKind.Panels, "T holder 18") with { Copies = 2, Holder = new() { Joint = PanelJoint.Tee } }),
        new(Assembly, "Drawer fronts, 3 mm gap", "Four clips that keep fronts of 18 mm apart.", () => Of(JigKind.Fronts, "Front spacer 3")),
        new(Assembly, "Clamping square, 120 mm", "Lies in a corner, with an opening for clamps.", () => Of(JigKind.Clamping, "Square 120")),
        new(Assembly, "Corner blocks for frames", "Two blocks, for one clamp across a corner.", () => Of(JigKind.Clamping, "Corner blocks 90") with { Clamp = new() { Kind = ClampKind.Blocks, Length = 50 } }),
        new(Assembly, "Blocks for eight sides, 135°", "For frames and boxes with eight sides.", () => Of(JigKind.Clamping, "Corner blocks 135") with { Clamp = new() { Kind = ClampKind.Blocks, Length = 50, Angle = 135 } }),

        new(Measuring, "Radius gauge, 90°", "Wings for a caliper with a beam of 16 mm. The depth times 2.414 is the radius.", () => Of(JigKind.RadiusGauge, "Radius gauge 90")),
        new(Measuring, "Radius gauge, 60°", "The depth is the radius itself. The curve must go around by 120°.", () => Of(JigKind.RadiusGauge, "Radius gauge 60") with { Gauge = new() { IsNarrow = true, Largest = 30 } }),

        new(Setting, "Stairs, 3 to 10 mm", "Steps of 1 mm to set the height of a bit or a blade.", () => Block("Stairs 3 to 10", new())),
        new(Setting, "Stairs in inches", "Steps of 1/8 in, from 1/8 to 1 in.", () => Block("Stairs inch", new() { First = Inch / 8, Step = Inch / 8, Count = 8 }) with { IsInch = true }),
        new(Setting, "Spacers", "Bars of 2, 3, 4, 5 and 6 mm.", () => Block("Spacers", new() { Kind = SetupKind.Spacers, First = 2, Count = 5, Length = 60 })),
        new(Setting, "Wedge of 15°", "To tilt a blade or a fence.", () => Block("Wedge 15", new() { Kind = SetupKind.Wedge, Length = 80 }))
    };
}

/// <summary>Puts a ready-made jig in the place of the selected one, or beside it.</summary>
public sealed record UseSet(JigSet Set, bool IsAdded = false) : ICommand;

public sealed class PresetsFeature : IFeature<JigDocument>, ICommandHandler<UseSet, JigDocument>
{
    public void Register(CommandDispatcher<JigDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, JigDocument document)
    {
        var list = document.Project.Jigs.ToList();
        if (command.IsAdded) list.Insert(++document.Selected, command.Set.Create());
        else list[document.Selected] = command.Set.Create();
        document.Project = document.Project with { Jigs = list };
        return CommandResult.Applied($"{command.Set.Name} {(command.IsAdded ? "added" : "applied")}.");
    }
}
