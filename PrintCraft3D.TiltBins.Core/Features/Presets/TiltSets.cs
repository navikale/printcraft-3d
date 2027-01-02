using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.TiltBins.Editing;

namespace PrintCraft3D.TiltBins.Features.Presets;

/// <summary>A ready-made project.</summary>
public sealed record TiltSet(string Name, string Description, Func<TiltProject> Create);

public static class TiltSets
{
    static TiltUnit Low => new() { Depth = 42, Height = 55 };
    static TiltUnit Tall => new() { Width = 42, Height = 110 };

    public static IReadOnlyList<TiltSet> All { get; } = new TiltSet[]
    {
        new("Tilt-out bin", "One cabinet with a slanted front, studded sides and a grip in another color.", () => new() { Units = new[] { new TiltUnit { Name = "Bin", HasWovenBack = true } } }),
        new("Desk set", "A tall bin beside two low ones on each other, all of the same height, held together by rails.", () => new()
        {
            Joints = new() { Stacked = StackJoint.RailClick, Sides = SideJoint.Both, HasPlainEnds = true },
            Units = new[] { Tall with { Name = "Tall bin" }, Low with { Name = "Lower bin" }, Low with { Name = "Upper bin", IsOnTop = true } }
        }),
        new("Parts wall", "Four labeled bins with partitions, on keyholes. Magnets keep them closed and join them.", () => new()
        {
            Joints = new() { Stacked = StackJoint.Magnets, Sides = SideJoint.Both, SideLink = new() { Kind = SideJointKind.Magnets }, HasPlainEnds = true },
            Units = new[] { "Screws", "Nuts", "Washers", "Anchors" }.Select((name, i) => new TiltUnit
            {
                Name = name, Width = 126, Depth = 42, Height = 60, IsOnTop = i % 2 == 1, Compartments = 3, Latch = TiltLatch.Magnets, LabelStyle = LabelStyle.Insert, LabelWidth = 60, LabelHeight = 10, Hooks = new() { Kind = HookKind.Keyholes }
            }).ToArray()
        }),
        new("Locked cabinet", "A large bin that a turning lock keeps closed, with leather grain all around.", () => new()
        {
            Units = new[] { new TiltUnit { Name = "Large bin", Width = 126, Height = 110, Latch = TiltLatch.TurnLock, Pivot = TiltPivot.Pins, Top = new() { Top = LidTop.Leather }, Front = WallRelief.None with { Kind = PatternKind.Leather, Size = 20, Depth = .8 }, Sides = WallRelief.None with { Kind = PatternKind.Leather, Size = 20, Depth = .8 } } }
        }),
        new("Pegboard cabinet", "A bin with three compartments on pegs for a pegboard.", () => new()
        {
            Units = new[] { new TiltUnit { Name = "Small parts", Width = 126, Depth = 42, Height = 60, Compartments = 3, LabelStyle = LabelStyle.Insert, LabelWidth = 60, LabelHeight = 10, Hooks = new() { Kind = HookKind.Pegboard, Gap = 6 } } }
        })
    };
}

/// <summary>Starts over with a ready-made set. The printer stays.</summary>
public sealed record UseSet(TiltSet Set) : ICommand;

public sealed class PresetsFeature : IFeature<TiltDocument>, ICommandHandler<UseSet, TiltDocument>
{
    public void Register(CommandDispatcher<TiltDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, TiltDocument document)
    {
        document.Project = command.Set.Create() with { Name = document.Project.Name, Template = command.Set.Name, Printer = document.Project.Printer };
        document.Selected = 0;
        return CommandResult.Applied($"{command.Set.Name} applied.");
    }
}
