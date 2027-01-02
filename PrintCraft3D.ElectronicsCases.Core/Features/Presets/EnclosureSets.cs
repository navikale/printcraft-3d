using PrintCraft3D.Commands;
using PrintCraft3D.ElectronicsCases.Editing;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ElectronicsCases.Features.Presets;

/// <summary>A ready-made case.</summary>
/// <param name="Group">What it is for.</param>
public sealed record EnclosureSet(string Group, string Name, string Description, Func<Enclosure> Create);

public static class EnclosureSets
{
    const string Pi = "Raspberry Pi", Small = "Arduino and ESP32", Mounted = "On a wall or a rail", Own = "Your own electronics";
    static Enclosure With(string board, string name) => Boards.Of(board).ApplyTo(new() { Name = name });
    static WallPattern Holes(PatternKind kind, double size, double gap = 2, double bottom = 8, double top = 8) => WallRelief.None with { Kind = kind, Size = size, Gap = gap, Bottom = bottom, Top = top };

    public static IReadOnlyList<EnclosureSet> All { get; } = new EnclosureSet[]
    {
        new(Pi, "Raspberry Pi 5", "Snap-on lid with holes for air.", () => With("Raspberry Pi 5", "Pi 5 case") with { IsLidVented = true, IsFloorVented = true }),
        new(Pi, "Raspberry Pi 5 with a fan", "A fan of 40 mm on the lid, which four screws close.", () => With("Raspberry Pi 5", "Pi 5 fan case") with { Above = 32, Fan = 40, IsLidScrewed = true, IsFloorVented = true }),
        new(Pi, "Raspberry Pi 4", "Snap-on lid with hexagonal holes.", () => With("Raspberry Pi 4 B", "Pi 4 case") with { Pattern = Holes(PatternKind.HexHoles, 5), IsLidVented = true, IsFloorVented = true }),
        new(Pi, "Raspberry Pi 4, hinged", "The lid turns at the back, to reach the pins.", () => With("Raspberry Pi 4 B", "Pi 4 hinged case") with { Hinge = HingeSide.Back, IsLidVented = true, IsFloorVented = true }),
        new(Pi, "Raspberry Pi 3", "Snap-on lid with diagonal stripes.", () => With("Raspberry Pi 3 B+", "Pi 3 case") with { Lid = new() { Top = LidTop.Stripes }, IsFloorVented = true }),
        new(Pi, "Raspberry Pi Zero", "Flat, with a snap-on lid.", () => With("Raspberry Pi Zero 2 W", "Pi Zero case")),
        new(Pi, "Raspberry Pi Pico", "A small case with a snap-on lid.", () => With("Raspberry Pi Pico", "Pico case") with { Lid = new() { Text = "PICO" } }),

        new(Small, "Arduino UNO", "Screws close the lid.", () => With("Arduino UNO R3", "UNO case") with { IsLidScrewed = true, IsLidVented = true }),
        new(Small, "Arduino Mega", "Snap-on lid with holes for air.", () => With("Arduino Mega 2560", "Mega case") with { IsLidVented = true }),
        new(Small, "Arduino Nano", "Clips hold the board, without screws.", () => With("Arduino Nano", "Nano case")),
        new(Small, "ESP32 sensor", "Round holes in the walls let the air reach a sensor.", () => With("ESP32-DevKitC V4", "Sensor case") with { Pattern = Holes(PatternKind.CircleHoles, 3.5), ExtraBack = 15 }),

        new(Mounted, "Raspberry Pi on a DIN rail", "A clip slides into a holder at the back.", () => With("Raspberry Pi 4 B", "Pi rail case") with { Fixing = Fixing.DinRail, IsLidVented = true, IsFloorVented = true }),
        new(Mounted, "Raspberry Pi with ears", "Screws go through ears at the floor, into a wall or below a desk.", () => With("Raspberry Pi 5", "Pi wall case") with { Fixing = Fixing.Ears, IsLidVented = true }),
        new(Mounted, "Arduino on a pegboard", "Pegs hold it on a board with holes of 6 mm.", () => With("Arduino UNO R3", "UNO peg case") with { Above = 22, Hooks = new() { Kind = HookKind.Pegboard, Gap = PegHoles.UsualThickness(PegBoard.Quarter), Rows = 1 } }),
        new(Mounted, "ESP32 on two screws", "Keyholes in the floor.", () => With("ESP32-DevKitC V4", "ESP32 wall case") with { Fixing = Fixing.FloorKeyholes, Screw = 3, ExtraBack = 12 }),

        new(Own, "Project box", "For a board of 70 × 50 mm, with a cable and screws in the lid.", () => With("Board of 70 × 50 mm", "Project box") with { IsLidScrewed = true }),
        new(Own, "Control box", "Two push buttons and a light in the lid, which turns at the back.", () => With("Board of 70 × 50 mm", "Control box") with
        {
            Above = 28, Hinge = HingeSide.Back, Latch = new() { Kind = LidLatchKind.Snap }, Ports = new[] { PortKinds.Cable.At(PortSide.Left, 25), PortKinds.Toggle.At(PortSide.Lid, 20, name: "Button 1", up: 20), PortKinds.Toggle.At(PortSide.Lid, 50, name: "Button 2", up: 20), PortKinds.Light.At(PortSide.Lid, 35, up: 38) }
        }),
        new(Own, "Box with a lever latch", "A hinged lid with a lever and a knurled wall.", () => With("Board of 70 × 50 mm", "Latched box") with { Above = 30, Hinge = HingeSide.Back, Latch = new() { Kind = LidLatchKind.Lever }, Ports = new[] { PortKinds.Cable.At(PortSide.Left, 25) }, Pattern = WallRelief.None with { Kind = PatternKind.Diamonds, Size = 5, Depth = .8, Bottom = 3, Top = 3, Faces = PatternFaces.Flat } })
    };
}

/// <summary>Puts a ready-made case in the place of the selected one, or beside it.</summary>
public sealed record UseSet(EnclosureSet Set, bool IsAdded = false) : ICommand;
/// <summary>Gives the selected case the measures of a board.</summary>
public sealed record UseBoard(BoardPreset Board) : ICommand;

public sealed class PresetsFeature : IFeature<EnclosureDocument>, ICommandHandler<UseSet, EnclosureDocument>, ICommandHandler<UseBoard, EnclosureDocument>
{
    public void Register(CommandDispatcher<EnclosureDocument> commands) => commands.Handle<UseSet>(this).Handle<UseBoard>(this);

    public CommandResult Handle(UseSet command, EnclosureDocument document)
    {
        var list = document.Project.Enclosures.ToList();
        var made = command.Set.Create() with { Template = command.Set.Name };
        if (command.IsAdded) list.Insert(++document.Selected, made);
        else list[document.Selected] = made;
        document.Project = document.Project with { Enclosures = list };
        return CommandResult.Applied($"{command.Set.Name} {(command.IsAdded ? "added" : "applied")}.");
    }

    public CommandResult Handle(UseBoard command, EnclosureDocument document)
    {
        var list = document.Project.Enclosures.ToList();
        list[document.Selected] = command.Board.ApplyTo(list[document.Selected]) with { Template = command.Board.Name };
        document.Project = document.Project with { Enclosures = list };
        return CommandResult.Applied($"The case is for {command.Board.Name}.");
    }
}
