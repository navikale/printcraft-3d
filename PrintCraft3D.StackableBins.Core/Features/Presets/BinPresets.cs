using PrintCraft3D.Commands;
using PrintCraft3D.StackableBins.Editing;

namespace PrintCraft3D.StackableBins.Features.Presets;

/// <summary>A ready-made bin design.</summary>
public sealed record BinPreset(string Name, string Description, Func<StackFrame, BinDesign> Create);

public static class BinPresets
{
    public static IReadOnlyList<BinPreset> All { get; } = new BinPreset[]
    {
        new("Plain bin", "Closed walls that latch onto the bin above.", _ => new() { Name = "Bin" }),
        new("Open-front parts bin", "A sloped opening, a ramp to slide small parts out, and a label insert.", f => new()
        {
            Name = "Parts bin", Height = 80, ScoopRadius = 18,
            Openings = new[] { new Opening { Shape = OpeningShape.SlopedNotch, Width = f.Width * .75, Bottom = 42 } },
            Label = new() { Style = LabelStyle.Insert, Width = Math.Min(80, f.Width * .5), Height = 14 }
        }),
        new("Lidded storage box", "Latched lid, ribbed walls and a raised name.", f => new()
        {
            Name = "Box", Height = 80, Lid = new() { Style = LidStyle.Flat },
            Label = new() { Style = LabelStyle.RaisedText, Width = Math.Min(80, f.Width * .5), Height = 18 },
            Ribs = new() { PerWall = 4 }
        }),
        new("Hopper-front bin", "Open over the full width, with sloped sides and a front that stands out. Parts stay in reach when stacked.", f => new()
        {
            Name = "Hopper bin", Height = 80, Front = new() { IsUsed = true, Height = 36, Reach = Math.Round(f.Depth * .35), Extension = 12 }, Ribs = new() { PerWall = 4 },
            Label = new() { Style = LabelStyle.Insert, Width = Math.Min(80, f.Width * .5), Height = 14 }
        }),
        new("Ventilated crate", "Perforated walls and floor, with hand holds.", f => new()
        {
            Name = "Crate", Height = 90, HasPrintSupports = true, Perforation = new() { Walls = Walls.All, Floor = true, Size = 8, Web = 3 },
            Openings = new[] { Walls.Front, Walls.Back }.Select(w => new Opening { Wall = w, Shape = OpeningShape.HandHold, Width = Math.Min(80, f.Width * .5), Height = 20, Bottom = 58 }).ToArray()
        }),
        new("Adjustable organizer", "Slots on all walls and dividers that can be moved.", f => new()
        {
            Name = "Organizer", Height = 55, Slots = new() { Layout = SlotLayout.Both, Dividers = 2 },
            Label = new() { Style = LabelStyle.Insert, Width = Math.Min(60, f.Width * .4), Height = 12 }
        }),
        new("Compartment tray", "Fixed partitions in a three by two grid.", f => new()
        {
            Name = "Tray", Height = 45, Partitions = ThreeByTwo(f)
        })
    };

    /// <summary>Designs of drawers, which have a height, a label and what is inside. All else is the same for the whole stack.</summary>
    public static IReadOnlyList<BinPreset> Drawers { get; } = new BinPreset[]
    {
        new("Plain drawer", "Empty, with a smooth or ribbed front as set for the stack.", _ => new() { Name = "Drawer", Height = 60 }),
        new("Shallow drawer", "Low, for flat things.", _ => new() { Name = "Drawer", Height = 40 }),
        new("Deep drawer", "High, for large things.", _ => new() { Name = "Drawer", Height = 100 }),
        new("Drawer with a label", "A label insert that can be changed, above the knob.", f => new()
        {
            Name = "Drawer", Height = 70, Label = new() { Style = LabelStyle.Insert, Width = Math.Min(80, f.Width * .5), Height = 12 }
        }),
        new("Drawer with compartments", "Fixed partitions in a three by two grid.", f => new() { Name = "Drawer", Height = 60, Partitions = ThreeByTwo(f) })
    };

    static Partition[] ThreeByTwo(StackFrame f) => new Partition[]
    {
        new() { Position = (f.Width - 2 * f.Wall) / 3 }, new() { Position = (f.Width - 2 * f.Wall) * 2 / 3 },
        new() { Run = Run.LeftToRight, Position = f.Depth / 2 - f.Wall }
    };

    /// <summary>The designs that go with a kind of stack.</summary>
    public static IReadOnlyList<BinPreset> For(StackKind kind) => kind == StackKind.Drawers ? Drawers : All;

    public static StackProject NewProject()
    {
        var frame = new StackFrame();
        return new() { Frame = frame, Bins = new[] { All[1].Create(frame), All[2].Create(frame) } };
    }
}

/// <summary>Puts a new bin above the selected one.</summary>
public sealed record AddBin(BinPreset Preset) : ICommand;
/// <summary>Gives the selected bin the design of a preset. It keeps its name.</summary>
public sealed record UsePreset(BinPreset Preset) : ICommand;

public sealed class PresetsFeature : IFeature<StackDocument>, ICommandHandler<AddBin, StackDocument>, ICommandHandler<UsePreset, StackDocument>
{
    public void Register(CommandDispatcher<StackDocument> commands) => commands.Handle<AddBin>(this).Handle<UsePreset>(this);

    public CommandResult Handle(AddBin command, StackDocument document)
    {
        if (Conflicts.Add(document.Project) is { } reason) return CommandResult.Cancelled(reason);
        var bins = document.Project.Bins.ToList();
        var added = command.Preset.Create(document.Project.Frame) with { Template = command.Preset.Name };
        // Drawers of a stack are numbered.
        if (document.Project.Kind == StackKind.Drawers) added = added with { Name = Enumerable.Range(1, bins.Count + 1).Select(i => $"{added.Name} {i}").First(name => bins.All(b => b.Name != name)) };
        bins.Insert(++document.Selected, added);
        document.Project = document.Project with { Bins = bins };
        return CommandResult.Applied($"{command.Preset.Name} added.");
    }

    public CommandResult Handle(UsePreset command, StackDocument document)
    {
        var bins = document.Project.Bins.ToArray();
        bins[document.Selected] = command.Preset.Create(document.Project.Frame) with { Name = document.SelectedBin.Name, Template = command.Preset.Name };
        document.Project = document.Project with { Bins = bins };
        return CommandResult.Applied($"{command.Preset.Name} applied.");
    }
}
