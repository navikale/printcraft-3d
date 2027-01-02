using PrintCraft3D.Commands;
using PrintCraft3D.Geometry;
using PrintCraft3D.StackableBins.Editing;

namespace PrintCraft3D.StackableBins.Features.Presets;

/// <summary>A ready-made stack with all of its bins.</summary>
public sealed record StackSet(string Name, string Description, Func<StackProject> Create);

public static class StackSets
{
    static BinPreset Preset(string name) => BinPresets.All.Single(p => p.Name == name);

    static StackProject Of(string name, StackFrame frame, params BinDesign[] bins) => ProjectLimits.Apply(new() { Name = name, Frame = frame, Bins = bins });

    static StackProject Pegged(string name, HookDesign hooks)
    {
        var frame = new StackFrame { Width = 120, Depth = 90, Latches = LatchSides.None };
        return Of(name, frame, Preset("Hopper-front bin").Create(frame) with { Name = "Parts", Height = 80, Hooks = hooks });
    }

    public static IReadOnlyList<StackSet> All { get; } = new StackSet[]
    {
        new("Parts bin and box", "An open-front bin with a lidded box on it.", () => ProjectLimits.Apply(BinPresets.NewProject())),
        new("Parts bin tower", "Four hopper-front bins, each set back from the one below.", () =>
        {
            var frame = new StackFrame { Width = 140, Depth = 110 };
            return Of("Parts bin tower", frame, Enumerable.Range(1, 4).Select(i => Preset("Hopper-front bin").Create(frame) with { Name = $"Parts {i}", Height = 70 }).ToArray()) with { IsStepped = true };
        }),
        new("Drawer tower", "Drawers with ribbed fronts and round knobs, in sleeves that slide onto each other.", () =>
            Of("Drawer tower", new() { Width = 150, Depth = 180, CornerRadius = 14, Wall = 1.8 }, new[] { 80.0, 60, 60 }.Select((h, i) => new BinDesign { Name = $"Drawer {i + 1}", Height = h }).ToArray()) with { Drawers = new() { IsUsed = true } }),
        new("Fold-out toolbox", "A base with two trays that swing out on links to the front and to the back. Their handles meet in the middle.", () =>
        {
            var frame = new StackFrame { Width = 220, Depth = 160, CornerRadius = 6, Wall = 2, Floor = 2, Latches = LatchSides.None };
            var tray = new BinDesign { Name = "Front tray", Height = 40, Partitions = Enumerable.Range(1, 4).Select(k => new Partition { Position = 216 * k / 5.0 }).ToArray() };
            return ProjectLimits.Apply(new() { Name = "Fold-out toolbox", Frame = frame, FoldOut = new() { IsUsed = true }, Bins = new[] { new BinDesign { Name = "Base", Height = 75, Label = new() { Style = LabelStyle.RaisedText, Text = "TOOLS", Width = 90, Height = 18 } }, tray, tray with { Name = "Back tray" } } });
        }),
        new("Battery and bit box", "A lidded bin with a loose insert: round holes, slots for coin cells and compartments.", () =>
        {
            var frame = new StackFrame();
            return Of("Battery and bit box", frame, new BinDesign
            {
                Name = "Batteries", Height = 55, Lid = new() { Style = LidStyle.Flat },
                Insert = new() { IsUsed = true, Height = 32, Sections = new InsertSection[] { new() { Diameter = 15.2, Count = 12, Text = "AA" }, new() { Diameter = 7.6, Count = 10, Text = "Bits" }, new() { Kind = InsertCell.Slots, Diameter = 20, Count = 5, Text = "CR2032", IsBelow = true }, new() { Kind = InsertCell.Compartments, Columns = 1, Rows = 2 } } }
            });
        }),
        new("Pegboard parts bin", "A hopper-front bin with a label, on curled pegs for a pegboard with holes of 6.35 mm.", () => Pegged("Pegboard parts bin", new() { Kind = HookKind.Pegboard, Gap = 6 })),
        new("Leaning pegboard bin", "The same, leaning forward by 15 degrees, so that you see into it.", () => Pegged("Leaning pegboard bin", new() { Kind = HookKind.Pegboard, Gap = 6, Tilt = 15 })),
        new("Bin for IKEA SKÅDIS", "A hopper-front bin with hooks that drop into the slots.", () => Pegged("Bin for IKEA SKÅDIS", new() { Kind = HookKind.Pegboard, Board = PegBoard.Skadis, Pegs = PegStyle.Drop, Gap = 5 }))
    };

    /// <summary>What a new project begins with.</summary>
    public static StackProject New() => All.Single(s => s.Name == "Parts bin tower").Create() with { Name = new StackProject().Name };
}

/// <summary>Replaces all bins and what they share.</summary>
public sealed record UseStackSet(StackSet Set) : ICommand;

public sealed class StackSetsFeature : IFeature<StackDocument>, ICommandHandler<UseStackSet, StackDocument>
{
    public void Register(CommandDispatcher<StackDocument> commands) => commands.Handle<UseStackSet>(this);

    public CommandResult Handle(UseStackSet command, StackDocument document)
    {
        // The project keeps its printer.
        document.Project = command.Set.Create() with { Name = document.Project.Name, Template = command.Set.Name, Printer = document.Project.Printer };
        document.Selected = 0;
        return CommandResult.Applied($"{command.Set.Name} loaded.");
    }
}
