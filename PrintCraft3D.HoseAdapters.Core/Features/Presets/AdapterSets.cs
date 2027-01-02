using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.HoseAdapters.Editing;

namespace PrintCraft3D.HoseAdapters.Features.Presets;

/// <summary>A ready-made adapter.</summary>
/// <param name="Group">What it is for.</param>
public sealed record AdapterSet(string Group, string Name, string Description, Func<Adapter> Create);

public static class AdapterSets
{
    const string Vacuum = "Vacuum cleaners", Dust = "Dust collection", Air = "Air and fans", Water = "Water and bottles", Pipes = "Pipes and joints";
    static End Over(double size, double length = 30) => new() { Kind = EndKind.Over, Size = size, Length = length };
    static End Into(double size, double length = 30) => new() { Kind = EndKind.Into, Size = size, Length = length };
    static End Barb(double size, double length = 25) => new() { Kind = EndKind.Barb, Size = size, Length = length, Barbs = 4 };
    static End Thread(EndKind kind, ThreadSize size, double length = 12) => new() { Kind = kind, Thread = size, Length = length };

    public static IReadOnlyList<AdapterSet> All { get; } = new AdapterSet[]
    {
        new(Vacuum, "Vacuum hose, 35 to 32 mm", "Goes over a tube of 35 mm and into one of 32 mm.", () => new() { Name = "Vacuum 35 to 32", Below = Over(35), Above = Into(32) with { Taper = .6 } }),
        new(Vacuum, "Shop vacuum, 2 1/2 to 1 1/4 in", "From a large hose to a small one.", () => new() { Name = "Shop vac 64 to 32", Wall = 2.4, Middle = 12, Below = Into(57.5, 35) with { Taper = .8 }, Above = Over(31.8) }),
        new(Vacuum, "Step adapter for many hoses", "Four steps from 41 down to 32 mm go into hoses, and a sleeve over a tube of 35 mm.", () => new() { Name = "Step adapter", Below = Over(35), Above = Into(41, 60) with { Steps = 4, Step = 3 } }),
        new(Vacuum, "Crevice nozzle", "A flat nozzle on a tube of 35 mm.", () => new() { Name = "Crevice nozzle", Wall = 1.8, Below = Over(35), Middle = 90, Above = new() { Kind = EndKind.Open, Shape = EndShape.Oval, Size = 40, Depth = 8, Length = 30 } }),
        new(Vacuum, "Wide nozzle", "A rectangular mouth of 90 × 12 mm.", () => new() { Name = "Wide nozzle", Below = Over(35), Middle = 40, Above = new() { Kind = EndKind.Open, Shape = EndShape.Rectangle, Size = 90, Depth = 12, CornerRadius = 3, Length = 8 } }),

        new(Dust, "Dust port, 100 to 57 mm", "From a 4 in hose of a dust collector to a 2 1/4 in port.", () => new() { Name = "Dust port 100 to 57", Wall = 2.4, Middle = 21, Below = Into(100, 40) with { Taper = 1 }, Above = Over(57.5) }),
        new(Dust, "Power tool port", "A sleeve with two steps over the port of a sander or a saw, and a tube for the hose.", () => new() { Name = "Tool port", Below = Over(35, 36) with { Steps = 2, Step = 2 }, Above = Into(32) with { Taper = .6 } }),
        new(Dust, "Flange for a machine", "Screwed over an opening, with a tube for a hose of 57 mm.", () => new() { Name = "Machine flange", Below = new() { Kind = EndKind.Flange, Size = 53, Length = 8, PlateSize = 95, Spacing = 78, Screws = 4 }, Above = Into(57.5, 35) with { Taper = .8 } }),
        new(Dust, "Elbow, 45°", "Turns a hose of 57 mm without supports.", () => new() { Name = "Elbow 57", Below = Over(57.5), Above = Into(57.5) with { Taper = .8 }, Bend = 45, BendRadius = 60 }),

        new(Air, "Fan of 120 mm to a hose", "Screwed on a fan, with a tube for a hose of 100 mm.", () => new() { Name = "Fan 120 to 100", Below = new() { Kind = EndKind.Flange, Size = 112, Length = 8, IsPlateSquare = true, PlateSize = 120, Spacing = 105, Screws = 4, Screw = 4 }, Above = Into(100) }),
        new(Air, "Flat duct to a round hose", "From a flat duct of 220 × 90 mm to a hose of 150 mm.", () => new() { Name = "Duct 220 x 90 to 150", Wall = 2.4, Middle = 45, Below = new() { Kind = EndKind.Into, Shape = EndShape.Rectangle, Size = 219, Depth = 89, CornerRadius = 4, Length = 30, Play = .5 }, Above = Into(150, 40) with { Play = .5 } }),
        new(Air, "Fan of 40 mm to a hose", "For a small blower or to cool a print.", () => new() { Name = "Fan 40 to 19", Wall = 1.6, Below = new() { Kind = EndKind.Flange, Size = 34, Length = 6, Plate = 3, IsPlateSquare = true, PlateSize = 40, Spacing = 32, Screws = 4, Screw = 3 }, Above = Barb(19) }),

        new(Water, "Garden hose thread to a 13 mm hose", "Screwed on a faucet with a 3/4 in hose thread, for North America.", () => new() { Name = "Garden 34 to 13", Wall = 2.4, Middle = 11, Below = Thread(EndKind.ThreadInside, ThreadSize.Garden), Above = Barb(13) }),
        new(Water, "Faucet, G 3/4 to a 13 mm hose", "The usual thread of faucets in Europe.", () => new() { Name = "G34 to 13", Wall = 2.4, Middle = 11, Below = Thread(EndKind.ThreadInside, ThreadSize.Pipe34), Above = Barb(13) }),
        new(Water, "Thread adapter, G 3/4 to G 1/2", "An inside and an outside thread.", () => new() { Name = "G34 to G12", Wall = 2.4, Below = Thread(EndKind.ThreadInside, ThreadSize.Pipe34), Above = Thread(EndKind.ThreadOutside, ThreadSize.Pipe12) }),
        new(Water, "Funnel for a bottle", "Screwed on a bottle for soft drinks.", () => new() { Name = "Bottle funnel", Wall = 1.6, Middle = 35, Below = Thread(EndKind.ThreadInside, ThreadSize.Bottle, 10), Above = new() { Kind = EndKind.Open, Size = 90, Length = 5 } }),
        new(Water, "Hose reducer, 16 to 12 mm", "Barbs at both ends.", () => new() { Name = "Hose 16 to 12", Wall = 1.6, Below = Barb(16), Above = Barb(12), Middle = 6 }),

        new(Pipes, "Coupling for a pipe of 32 mm", "A sleeve over two pipes, with a stop in the middle.", () => new() { Name = "Coupling 32", Below = Over(32), Above = Over(32), Middle = 2 }),
        new(Pipes, "Reducer, 40 to 32 mm", "Goes over a pipe of 40 mm and into one of 32 mm.", () => new() { Name = "Reducer 40 to 32", Below = Over(40), Above = Into(28.4) }),
        new(Pipes, "Square to round", "From a square tube of 40 mm to a round one.", () => new() { Name = "Square to round", Middle = 12, Below = new() { Kind = EndKind.Over, Shape = EndShape.Rectangle, Size = 40, Depth = 40, CornerRadius = 2, Length = 25 }, Above = Over(32, 25) })
    };
}

/// <summary>Puts a ready-made adapter in the place of the selected one, or beside it.</summary>
public sealed record UseSet(AdapterSet Set, bool IsAdded = false) : ICommand;

public sealed class PresetsFeature : IFeature<AdapterDocument>, ICommandHandler<UseSet, AdapterDocument>
{
    public void Register(CommandDispatcher<AdapterDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, AdapterDocument document)
    {
        var list = document.Project.Adapters.ToList();
        var made = command.Set.Create() with { Template = command.Set.Name };
        if (command.IsAdded) list.Insert(++document.Selected, made);
        else list[document.Selected] = made;
        document.Project = document.Project with { Adapters = list };
        return CommandResult.Applied($"{command.Set.Name} {(command.IsAdded ? "added" : "applied")}.");
    }
}
