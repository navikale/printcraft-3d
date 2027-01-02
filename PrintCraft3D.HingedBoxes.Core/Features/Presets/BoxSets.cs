using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.HingedBoxes.Editing;

namespace PrintCraft3D.HingedBoxes.Features.Presets;

/// <summary>A ready-made project.</summary>
public sealed record BoxSet(string Name, string Description, Func<HingedProject> Create);

public static class BoxSets
{
    static HingedBox Case => new() { Width = 62, Depth = 96, CornerRadius = 9, Hinges = 1, Latches = 1, LatchWidth = 22, SideRibs = 0, HasBracketRibs = false, Bevel = 2 };
    /// <summary>A box with its holes and slots as sections, which can be changed and moved one by one.</summary>
    static HingedBox InSections(HingedBox box) => box.Insert.IsPart ? box with { Insert = new Insert().With(box.Insert.AsBlock(box.Depth)) } : box;
    static HoleSection[] Holes(params (double Diameter, int Count)[] sections) => sections.Select(s => new HoleSection(s.Diameter, s.Count)).ToArray();
    static SlotGroup Cell(string name, double diameter, double thickness, int count) => new(name, diameter, thickness, count);

    public static IReadOnlyList<BoxSet> All { get; } = new BoxSet[]
    {
        new("Hinged box", "A wide box with two hinges, two latches, a gasket and ribs.", () => new() { Boxes = new[] { new HingedBox() } }),
        new("Small box with strong hinges", "A small box on 4 mm screws, such as for a first aid kit.", () => new()
        {
            Boxes = new[] { new HingedBox { Name = "Small box", Width = 120, Depth = 70, BaseHeight = 30, LidHeight = 30, CornerRadius = 13, Screw = 4, LatchWidth = 18, Bevel = 4, Wall = 2.8 } }
        }),
        new("Battery cases", "Five cases for AA and AAA batteries, coin cells and small parts.", () => new()
        {
            Boxes = new[]
            {
                Case with { Name = "AA case", BaseHeight = 38, LidHeight = 20, Insert = new() { Kind = InsertKind.Holes, Sections = Holes((15.2, 0)) } },
                Case with { Name = "AAA case", BaseHeight = 32, LidHeight = 20, Insert = new() { Kind = InsertKind.Holes, Sections = Holes((11.2, 0)), Web = 1.6 } },
                Case with { Name = "Mixed case", BaseHeight = 38, LidHeight = 20, Insert = new() { Kind = InsertKind.Holes, Sections = Holes((15.2, 0), (11.2, 0)) } },
                Case with { Name = "Coin cell case", BaseHeight = 20, LidHeight = 15, Insert = new()
                {
                    Kind = InsertKind.Slots,
                    Groups = new[] { Cell("CR2032", 20, 3.2, 6), Cell("CR2025", 20, 2.5, 8), Cell("CR2016", 20, 1.6, 6), Cell("LR41", 7.9, 3.6, 6), Cell("LR44", 11.6, 5.4, 4) }
                } },
                Case with { Name = "Parts case", BaseHeight = 38, LidHeight = 20, Insert = new() { Kind = InsertKind.Compartments, Columns = 2, Rows = 3, LastRows = 2 } }
            }.Select(InSections).ToArray()
        }),
        new("Box on a pegboard", "Hangs on curled pegs. Its lid opens to the left.", () => ProjectLimits.Apply(new()
        {
            Boxes = new[] { new HingedBox { Name = "Pegboard box", Width = 140, Depth = 90, BaseHeight = 60, LidHeight = 20, HingeSide = HingeSide.Left, Hooks = new() { Kind = HookKind.Pegboard, Gap = 6 } } }
        }))
    };
}

/// <summary>Starts over with a ready-made set. The printer stays.</summary>
public sealed record UseSet(BoxSet Set) : ICommand;

public sealed class PresetsFeature : IFeature<HingedDocument>, ICommandHandler<UseSet, HingedDocument>
{
    public void Register(CommandDispatcher<HingedDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, HingedDocument document)
    {
        document.Project = command.Set.Create() with { Name = document.Project.Name, Template = command.Set.Name, Printer = document.Project.Printer };
        document.Selected = 0;
        return CommandResult.Applied($"{command.Set.Name} applied.");
    }
}
