using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;
using PrintCraft3D.DrawerOrganizer.Layout;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Features.Drawer;

/// <summary>A ready-made layout of bins, which adapts to the size of any drawer.</summary>
/// <param name="Plan">One letter per cell, with the row at the back first. Cells with the same letter are one bin.</param>
/// <param name="Columns">Widths of the columns in relation to each other.</param>
/// <param name="Rows">Depths of the rows in relation to each other, the one at the back first.</param>
public sealed record DrawerSet(string Name, string Description, string Group, string[] Plan, double[] Columns, double[] Rows)
{
    /// <summary>The place of every bin in a drawer, or null if one would be too small.</summary>
    public IReadOnlyList<Rect2>? Place(OrganizerProject project)
    {
        var insets = WallInsets.Of(project);
        double gap = project.LayoutGap;
        var across = Spans(Columns, insets.Left, project.DrawerWidth - insets.Right, gap);
        // The plan reads from the back, while drawers are measured from the front.
        var along = Spans(Rows.Reverse().ToArray(), insets.Front, project.DrawerDepth - insets.Back, gap);
        var cells = new List<Rect2>();
        foreach (char letter in string.Concat(Plan).Distinct())
        {
            var at = (from row in Enumerable.Range(0, Rows.Length) from column in Enumerable.Range(0, Columns.Length) where Plan[row][column] == letter select (Row: Rows.Length - 1 - row, Column: column)).ToList();
            var (left, right, front, back) = (across[at.Min(q => q.Column)].From, across[at.Max(q => q.Column)].To, along[at.Min(q => q.Row)].From, along[at.Max(q => q.Row)].To);
            if (Math.Min(right - left, back - front) < project.MinimumBinSize) return null;
            cells.Add(new(left, front, right - left, back - front));
        }
        return cells;
    }

    static (double From, double To)[] Spans(double[] shares, double from, double to, double gap)
    {
        double unit = (to - from - (shares.Length - 1) * gap) / shares.Sum();
        double Start(int i) => from + shares.Take(i).Sum() * unit + i * gap;
        return shares.Select((share, i) => (Start(i), Start(i) + share * unit)).ToArray();
    }

    /// <summary>The layout in a drawer of a common size, such as for a picture.</summary>
    public OrganizerProject Example()
    {
        var project = new OrganizerProject { DrawerWidth = 400, DrawerDepth = 300, Height = 50 };
        foreach (var cell in Place(project)!) project.Bins.Add(project.NewBin(cell.X, cell.Y, cell.Width, cell.Height));
        return project;
    }
}

public static class DrawerSets
{
    public static IReadOnlyList<DrawerSet> All { get; } = new DrawerSet[]
    {
        new("Cutlery", "Long trays for knives, forks and spoons, with a wide one across the front", "Kitchen", new[] { "ABCD", "EEEE" }, new[] { 1, 1, 1, 1.3 }, new[] { 2.6, 1 }),
        new("Cooking tools", "Two broad trays for long tools, and four boxes for small ones", "Kitchen", new[] { "ABC", "ABD", "ABE", "ABF" }, new[] { 1.4, 1.4, 1 }, new[] { 1.0, 1, 1, 1 }),
        new("Spice jars", "Three rows from side to side", "Kitchen", new[] { "A", "B", "C" }, new[] { 1.0 }, new[] { 1.0, 1, 1 }),
        new("Desk", "Pens at the front, paper at the left, and boxes for clips and stamps", "Office", new[] { "AABC", "AADE", "FFFF" }, new[] { 1.0, 1, 1, 1 }, new[] { 1.0, 1, .8 }),
        new("Stationery", "A tray for notebooks between narrow ones for pens", "Office", new[] { "ABBC", "ABBD", "EFGG" }, new[] { .8, 1, 1, 1 }, new[] { 1.2, 1.2, 1 }),
        new("Hand tools", "Long trays for screwdrivers and pliers, with bits and bolts at the right", "Workshop", new[] { "AAC", "BBD", "FFE" }, new[] { 1.2, 1.2, 1 }, new[] { 1.0, 1, 1 }),
        new("Small parts", "Twenty boxes of equal size", "Workshop", new[] { "ABCDE", "FGHIJ", "KLMNO", "PQRST" }, new[] { 1.0, 1, 1, 1, 1 }, new[] { 1.0, 1, 1, 1 }),
        new("Screws and tools", "Boxes for screws at the back, and a tray for tools at the front", "Workshop", new[] { "ABCDE", "FGHIJ", "KKKKK" }, new[] { 1.0, 1, 1, 1, 1 }, new[] { 1.0, 1, 1.3 }),
        new("Clothes", "Rolled socks and underwear in small boxes, with shirts beside them", "Home", new[] { "ABE", "CDE" }, new[] { 1.0, 1, 1.6 }, new[] { 1.0, 1 }),
        new("Make-up", "Brushes at the left, small boxes in the middle, and bottles at the right", "Home", new[] { "ABCF", "ADEF", "AGGF" }, new[] { .8, 1, 1, 1.4 }, new[] { 1.0, 1, .9 }),
        new("Odds and ends", "A mix of sizes for keys, batteries, chargers and tape", "Home", new[] { "AAB", "CDB", "CEE" }, new[] { 1.0, 1, 1 }, new[] { 1.0, 1, 1 })
    };
}

/// <summary>Replaces all bins with a ready-made layout. The drawer stays as it is.</summary>
public sealed record UseDrawerSet(DrawerSet Set) : ICommand;

/// <summary>Changes the size of the printer, to be told about bins that do not fit.</summary>
public sealed record SetPrinter(PrinterBed Printer) : ICommand;

public sealed class DrawerSetsFeature : IFeature<OrganizerDocument>, ICommandHandler<UseDrawerSet, OrganizerDocument>, ICommandHandler<SetPrinter, OrganizerDocument>
{
    public void Register(CommandDispatcher<OrganizerDocument> commands) => commands.Handle<UseDrawerSet>(this).Handle<SetPrinter>(this);

    public CommandResult Handle(UseDrawerSet command, OrganizerDocument document)
    {
        var project = document.Project;
        if (command.Set.Place(project) is not { } cells) return CommandResult.Rejected("This drawer is too small for that layout. Existing bins were kept.");
        var bins = cells.SelectMany(cell => project.HasShapedDrawer || project.BlockedAreas.Count > 0 ? DrawerFitter.Fill(project, cell, project.TrimGrid) : new() { project.NewBin(cell.X, cell.Y, cell.Width, cell.Height) }).ToList();
        if (bins.Count == 0) return CommandResult.Rejected("No bin of that layout fits inside the drawer's outline. Existing bins were kept.");
        project.Bins = bins;
        project.Template = command.Set.Name;
        project.RenumberBins();
        document.SelectOnly(0);
        return CommandResult.Applied($"{command.Set.Name}: {bins.Count} bins.");
    }

    public CommandResult Handle(SetPrinter command, OrganizerDocument document)
    {
        document.Project.Printer = PrinterBed.Limited(command.Printer);
        return CommandResult.Done;
    }
}
