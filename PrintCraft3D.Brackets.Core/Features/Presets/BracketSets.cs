using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.Brackets.Editing;
using PrintCraft3D.Brackets.Geometry;

namespace PrintCraft3D.Brackets.Features.Presets;

/// <summary>A ready-made bracket.</summary>
/// <param name="Group">What it is for.</param>
/// <param name="Design">Its measures, of which the plate may still be too small.</param>
public sealed record BracketSet(string Group, string Name, string Description, Func<Bracket> Design)
{
    /// <summary>The bracket, with a plate that has room for everything.</summary>
    public Bracket Create()
    {
        var bracket = Design();
        if (!bracket.HasPlate) return bracket;
        var layout = new BracketLayout(bracket);
        return bracket with { Width = Math.Ceiling(layout.Width - .01), Height = Math.Ceiling(layout.Height - .01) };
    }
}

public static class BracketSets
{
    const string Boards = "Boards and shelves", Pipes = "Pipes, rods and tools", Electrical = "Cables and electronics", Cabinets = "Cabinets and furniture", Machines = "Machines", Pegboards = "Pegboards";
    static HookDesign Pegs(int count = 1, PegBoard board = PegBoard.Quarter, PegStyle? pegs = null) => new() { Kind = HookKind.Pegboard, Board = board, Gap = PegHoles.UsualThickness(board), Pegs = pegs ?? PegHanger.BestFor(board), Count = count };

    public static IReadOnlyList<BracketSet> All { get; } = new BracketSet[]
    {
        new(Boards, "Angle bracket", "Two legs at a right angle, with ribs at both sides and countersunk screws.", () => new() { Name = "Angle bracket", Reach = 40 }),
        new(Boards, "Shelf bracket", "Carries a shelf on its long upper leg. An open rib in the middle holds it.", () => new() { Name = "Shelf bracket", Width = 36, Height = 110, Reach = 150, Thickness = 5, IsLegOnTop = true, Rib = RibKind.Middle, Screws = 4, LegScrews = 4, Screw = 5 }),
        new(Boards, "Adjustable angle", "Slots in both legs, to move it before the screws are tightened.", () => new() { Name = "Adjustable angle", Width = 40, Height = 45, Reach = 45, Rib = RibKind.OneSide, SlotLength = 10, Head = ScrewHead.Flat }),
        new(Boards, "Joist hanger", "Carries the end of a board that stands out from the wall.", () => new() { Name = "Joist hanger", Kind = HolderKind.Channel, Gap = 18, Reach = 35, Length = 60, Height = 60, Wall = 4, LegScrews = 2, Screws = 4 }),
        new(Boards, "Panel clip", "Holds the edge of a level shelf or panel.", () => new() { Name = "Panel clip", Kind = HolderKind.Channel, IsUpright = false, Gap = 16, Reach = 20, Width = 40, LegScrews = 0 }),
        new(Boards, "Mending plate", "A flat plate over a joint.", () => new() { Name = "Mending plate", Kind = HolderKind.Flat, Width = 20, Reach = 45, Thickness = 3.5 }),
        new(Boards, "T plate", "Joins a board in the middle of another one.", () => new() { Name = "T plate", Kind = HolderKind.Flat, Shape = FlatShape.Tee, Width = 20, Reach = 45, Thickness = 3.5 }),
        new(Boards, "Offset bracket", "Holds a panel at a distance from the wall.", () => new() { Name = "Offset bracket", Kind = HolderKind.Offset, Height = 30, Reach = 25, Offset = 15, Screws = 1, LegScrews = 1 }),

        new(Pipes, "Pipe clip", "A pipe snaps into it from the front.", () => new() { Name = "Pipe clip", Kind = HolderKind.Clip, Diameter = 25, Length = 16, Width = 16, IsUpright = false }),
        new(Pipes, "Pipe clamp", "Two halves that screws press onto a pipe.", () => new() { Name = "Pipe clamp", Kind = HolderKind.Clamp, Diameter = 25, Length = 20, Width = 20, Wall = 4, Bolt = 4, IsUpright = false }),
        new(Pipes, "Pipe saddle", "A strap over a pipe that lies on the wall.", () => new() { Name = "Pipe saddle", Kind = HolderKind.Saddle, Diameter = 25, Length = 16 }),
        new(Pipes, "Closet rod socket", "Holds the end of a rod. It is open at the top, so the rod is laid in.", () => new() { Name = "Rod socket", Kind = HolderKind.Socket, Diameter = 32, Reach = 18, Wall = 4, Play = .6, Screws = 4, Thickness = 5 }),
        new(Pipes, "Hook on keyholes", "A round hook that hangs on two screws.", () => new() { Name = "Hook", Kind = HolderKind.Hook, Width = 40, Height = 70, Reach = 28, Lip = 22, Wall = 6, Fixing = Fixing.Wall, Hooks = new() { Kind = HookKind.Keyholes, Count = 1 } }),
        new(Pipes, "Pegboard tool rack", "Four rings for screwdrivers, on hooks for a pegboard.", () => new() { Name = "Tool rack", Kind = HolderKind.Ring, Count = 4, Diameter = 14, Length = 25, Height = 50, Width = 80, HasFloor = false, Fixing = Fixing.Wall, Hooks = new() { Kind = HookKind.Pegboard, Gap = 6 } }),
        new(Pipes, "Magnetic tool bar", "Magnets behind the tools, screws at the sides.", () => new() { Name = "Tool bar", Kind = HolderKind.MagnetBar, Count = 6, MagnetDiameter = 12, MagnetThickness = 3, Height = 25, ScrewsAt = ScrewPlace.Sides }),

        new(Electrical, "Cable clips", "Five clips in a row for cables below a desk.", () => new() { Name = "Cable clips", Kind = HolderKind.Clip, Count = 5, Diameter = 6, Wall = 1.8, Length = 10, Height = 10, Thickness = 3, IsUpright = true, Screw = 3 }),
        new(Electrical, "Cable tie base", "A bridge for a cable tie, on adhesive tape.", () => new() { Name = "Tie base", Kind = HolderKind.TieBase, Width = 22, Height = 22, Thickness = 2.5, Fixing = Fixing.Wall }),
        new(Electrical, "Power supply cradle", "Holds a power supply or a power strip below a desk or on a wall.", () => new() { Name = "Cradle", Kind = HolderKind.Cradle, Gap = 65, Reach = 38, Length = 60, Lip = 10, Height = 60, Screws = 4 }),
        new(Electrical, "Raspberry Pi on a DIN rail", "Posts for the circuit board, and a clip for a rail of 35 mm.", () => new() { Name = "Board holder", Kind = HolderKind.Board, BoardWidth = 58, BoardHeight = 49, Bolt = 2.5, Standoff = 6, Fixing = Fixing.DinRail }),
        new(Electrical, "Keystone jack", "An angle with an opening for a keystone module.", () => new() { Name = "Keystone angle", Leg = LegUse.Opening, OpeningWidth = 14.9, OpeningLength = 16.4, Width = 34, Height = 25, Reach = 30, Thickness = 2.5, Screw = 3, Rib = RibKind.BothSides }),
        new(Electrical, "Switch below a desk", "An angle with a round opening for a push button of 16 mm.", () => new() { Name = "Switch angle", Leg = LegUse.RoundOpening, Diameter = 16.2, Width = 36, Height = 25, Reach = 32, Thickness = 3 }),

        new(Cabinets, "Corner for three sides", "Joins two walls and a floor.", () => new() { Name = "Corner", Kind = HolderKind.Corner, Reach = 32, Screws = 1 }),
        new(Cabinets, "Shelf pins", "Four pins for the rows of holes in a cabinet.", () => new() { Name = "Shelf pin", Kind = HolderKind.ShelfPin, Diameter = 5, Length = 9, Reach = 12, Width = 12, Thickness = 5, Play = .2, Copies = 4 }),
        new(Cabinets, "French cleat strip", "The part of a cleat that is screwed to the wall.", () => new() { Name = "Cleat strip", Kind = HolderKind.CleatStrip, Width = 150, Height = 40, Gap = 12, Screws = 3 }),
        new(Cabinets, "Hook on a French cleat", "Hangs on a cleat strip, and can be moved along it.", () => new() { Name = "Cleat hook", Kind = HolderKind.Hook, Width = 36, Height = 70, Reach = 40, IsRound = false, Lip = 20, Wall = 6, Fixing = Fixing.Wall, Hooks = new() { Kind = HookKind.Cleat, Count = 1, Width = 20, Gap = 12 } }),
        new(Cabinets, "Magnetic door catch", "An angle with a magnet that catches a screw in the door.", () => new() { Name = "Door catch", Leg = LegUse.Magnet, Width = 28, Height = 25, Reach = 22, MagnetDiameter = 10, MagnetThickness = 3 }),
        new(Cabinets, "Headphone hook for a table", "Clamps onto the edge of a table with a bolt.", () => new() { Name = "Headphone hook", Kind = HolderKind.Hook, Width = 30, Reach = 45, IsRound = false, Lip = 14, Wall = 6, Thickness = 6, Fixing = Fixing.EdgeClamp, Edge = 25 }),

        new(Machines, "NEMA 17 motor mount", "An angle for a stepper motor, on an aluminum profile.", () => new() { Name = "Motor mount", Leg = LegUse.Motor, Width = 50, Height = 45, Reach = 46, Thickness = 5, Screw = 5, Head = ScrewHead.Flat, Fixing = Fixing.SlotRail, IsProfileLevel = true }),
        new(Machines, "608 bearing block", "Holds a ball bearing beside a wall or a frame.", () => new() { Name = "Bearing block", Leg = LegUse.Bearing, Width = 40, Height = 35, Reach = 32, Thickness = 5 }),
        new(Machines, "Pole mount", "A clamp for a rod, on a pole with cable ties.", () => new() { Name = "Pole mount", Kind = HolderKind.Clamp, Diameter = 16, Length = 20, Width = 30, Bolt = 4, Fixing = Fixing.Ties, IsUpright = false }),

        new(Pegboards, "Peg hook", "A round hook with its pegs in one piece, printed lying.", () => new() { Name = "Peg hook", Kind = HolderKind.Hook, Width = 10, Height = 45, Reach = 30, Lip = 14, Wall = 6, Fixing = Fixing.Wall, Hooks = Pegs() }),
        new(Pegboards, "Long flat hook", "For rolls of tape, cables and saws.", () => new() { Name = "Long hook", Kind = HolderKind.Hook, IsRound = false, Width = 12, Height = 45, Reach = 80, Lip = 8, Wall = 8, Fixing = Fixing.Wall, Hooks = Pegs() }),
        new(Pegboards, "Parts bin", "An open bin for small parts, on two parts with pegs.", () => new() { Name = "Parts bin", Kind = HolderKind.Cradle, Gap = 80, Reach = 50, Length = 40, Lip = 40, Height = 50, IsOpen = false, Wall = 2, Fixing = Fixing.Wall, Hooks = Pegs(2) }),
        new(Pegboards, "Leaning parts bin", "Leans forward by 15 degrees, so that you see into it.", () => new() { Name = "Leaning bin", Kind = HolderKind.Cradle, Gap = 80, Reach = 50, Length = 40, Lip = 40, Height = 50, IsOpen = false, Wall = 2, Fixing = Fixing.Wall, Hooks = Pegs(2) with { Tilt = 15 } }),
        new(Pegboards, "Pliers rack", "Slots for the handles of pliers and scissors.", () => new() { Name = "Pliers rack", Kind = HolderKind.Ring, Count = 3, Diameter = 26, Length = 14, Height = 45, HasFloor = false, Fixing = Fixing.Wall, Hooks = Pegs(2) }),
        new(Pegboards, "Spray can holder", "A cup with a floor for a can of up to 66 mm.", () => new() { Name = "Can holder", Kind = HolderKind.Ring, Diameter = 66, Length = 50, Height = 60, HasFloor = true, Wall = 2.4, Fixing = Fixing.Wall, Hooks = Pegs(2) }),
        new(Pegboards, "Small shelf", "A shelf with a rib at each side.", () => new() { Name = "Shelf", Width = 120, Height = 50, Reach = 70, Rib = RibKind.BothSides, LegScrews = 0, Fixing = Fixing.Wall, Hooks = Pegs(2) }),
        new(Pegboards, "Pipe clip for a pegboard", "A flashlight or a pipe snaps into it.", () => new() { Name = "Peg clip", Kind = HolderKind.Clip, IsUpright = false, Diameter = 25, Length = 14, Width = 14, Height = 45, Fixing = Fixing.Wall, Hooks = Pegs() }),
        new(Pegboards, "Heavy tool cradle", "For a drill or a charger. Bolts through the holes carry it.", () => new() { Name = "Heavy cradle", Kind = HolderKind.Cradle, Gap = 90, Reach = 70, Length = 60, Lip = 18, Height = 70, Wall = 4, Thickness = 5, Fixing = Fixing.Wall, Hooks = Pegs(3, pegs: PegStyle.Bolts) with { Width = 16 } }),
        new(Pegboards, "Hook that clicks in", "Straight pegs that click behind the board, so it stays when things are taken off.", () => new() { Name = "Click hook", Kind = HolderKind.Hook, Width = 10, Height = 45, Reach = 25, Lip = 14, Wall = 6, Fixing = Fixing.Wall, Hooks = Pegs(pegs: PegStyle.Snap) }),
        new(Pegboards, "Hook for IKEA SKÅDIS", "Drops into two slots above each other.", () => new() { Name = "Slot hook", Kind = HolderKind.Hook, Width = 10, Height = 62, Reach = 30, Lip = 14, Wall = 6, Fixing = Fixing.Wall, Hooks = Pegs(board: PegBoard.Skadis) }),
        new(Pegboards, "Cup for IKEA SKÅDIS", "For pens, brushes or scissors.", () => new() { Name = "Slot cup", Kind = HolderKind.Ring, Diameter = 60, Length = 70, Height = 80, HasFloor = true, Wall = 2, Fixing = Fixing.Wall, Hooks = Pegs(2, PegBoard.Skadis) }),
        new(Pegboards, "Hook for a steel tool wall", "For square holes of 10 mm.", () => new() { Name = "Tool wall hook", Kind = HolderKind.Hook, Width = 14, Height = 60, Reach = 40, Lip = 16, Wall = 8, Fixing = Fixing.Wall, Hooks = Pegs(board: PegBoard.Square) })
    };
}

/// <summary>Puts a ready-made bracket in the place of the selected one, or beside it.</summary>
public sealed record UseSet(BracketSet Set, bool IsAdded = false) : ICommand;

public sealed class PresetsFeature : IFeature<BracketDocument>, ICommandHandler<UseSet, BracketDocument>
{
    public void Register(CommandDispatcher<BracketDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, BracketDocument document)
    {
        var list = document.Project.Brackets.ToList();
        var made = command.Set.Create() with { Template = command.Set.Name };
        if (command.IsAdded) list.Insert(++document.Selected, made);
        else list[document.Selected] = made;
        document.Project = document.Project with { Brackets = list };
        return CommandResult.Applied($"{command.Set.Name} {(command.IsAdded ? "added" : "applied")}.");
    }
}
