using PrintCraft3D.Geometry;
using PrintCraft3D.HingedBoxes.Geometry;

namespace PrintCraft3D.HingedBoxes.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    const double MaximumSize = 500;

    public static HingedProject Apply(HingedProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var boxes = (p.Boxes ?? Array.Empty<HingedBox>()).Where(b => b is not null).Take(20).Select(b =>
        {
            var box = Apply(b);
            // Exported files are named after the boxes, so names must differ.
            var (name, stem) = (box.Name, box.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int i = 2; !used.Add(name); i++) name = $"{(stem.Length > 0 ? stem : box.Name)} {i}";
            return box with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            SideJoint = Enum.IsDefined(p.SideJoint) ? p.SideJoint : default, SideLink = SideLink.Limited(p.SideLink),
            Boxes = boxes.Length > 0 ? boxes : new[] { Apply(new HingedBox()) }
        };
    }

    static HingedBox Apply(HingedBox b)
    {
        double width = Clamp(b.Width, 40, MaximumSize), depth = Clamp(b.Depth, 30, MaximumSize), wall = Clamp(b.Wall, 1.6, 6), floor = Clamp(b.Floor, 1.2, 6);
        var side = b.HingeSide != HingeSide.None && Enum.IsDefined(b.HingeSide) ? b.HingeSide : HingeSide.Back;
        // Brackets need a straight piece of their wall to stand on.
        double along = side is HingeSide.Left or HingeSide.Right ? depth : width;
        double corner = Clamp(b.CornerRadius, 2, Math.Min(Math.Min(width, depth) * .3, (along - BoxLayout.LeastFront) / 2)), straight = along - 2 * corner;
        var box = b with
        {
            Name = string.IsNullOrWhiteSpace(b.Name) ? "Box" : b.Name.Trim(), Label = (b.Label ?? "").Trim(), LabelStyle = Enum.IsDefined(b.LabelStyle) ? b.LabelStyle : default, LabelHeight = Clamp(b.LabelHeight, b.LabelStyle == LabelStyle.Insert ? 8 : 4, 80), LabelWidth = Clamp(b.LabelWidth, LabelHolder.LeastWidth, MaximumSize),
            Hooks = HookDesign.Limited(b.Hooks), HingeSide = side, LatchKind = Enum.IsDefined(b.LatchKind) ? b.LatchKind : LidLatchKind.Lever, MagnetDiameter = Clamp(b.MagnetDiameter, 3, 10), MagnetThickness = Clamp(b.MagnetThickness, 1, 4),
            Width = width, Depth = depth, CornerRadius = corner, Wall = wall, Floor = floor, LidThickness = b.LidThickness < .1 ? 0 : Clamp(b.LidThickness, 1.2, 10), Lid = LidFinish.Limited(b.Lid) with { HasSeal = false }, Bevel = Clamp(b.Bevel, .6, Math.Min(6, wall + corner - 1)),
            GasketWidth = Clamp(b.GasketWidth, 2, 6), Screw = Clamp(b.Screw, 2, 6), BaseRingHeight = Clamp(b.BaseRingHeight, 3, 60), RibWidth = Clamp(b.RibWidth, 2, 30), SideRibs = Math.Clamp(b.SideRibs, 0, 6)
        };
        box = box with { Pattern = WallRelief.Limited(b.Pattern, BoxLayout.RimOf(box) - wall - .3), RibDepth = Clamp(b.RibDepth, .6, BoxLayout.RimOf(box) - wall - .5), LatchWidth = Clamp(b.LatchWidth, 10, straight - BoxLayout.Beside) };
        box = box with
        {
            Latches = b.Latches >= 2 && Conflicts.FitsLatches(box) ? 2 : 1,
            Hinges = b.Hinges >= 2 && Conflicts.FitsHinges(box) ? 2 : 1
        };
        double least = BoxLayout.LeastHeight(box) - floor;
        box = box with { BaseHeight = Clamp(b.BaseHeight, least, MaximumSize), LidHeight = Clamp(b.LidHeight, BoxLayout.LeastHeight(box) - box.TopThickness, MaximumSize) };
        return box with { Insert = Apply(b.Insert ?? new(), box) };
    }

    static Insert Apply(Insert i, HingedBox box) => i with
    {
        Kind = Enum.IsDefined(i.Kind) ? i.Kind : InsertKind.None,
        Height = i.Height < .1 ? 0 : Clamp(i.Height, 6, box.BaseHeight - .5),
        Columns = Math.Clamp(i.Columns, 1, 12), Rows = Math.Clamp(i.Rows, 1, 12), LastRows = Math.Clamp(i.LastRows, 0, 12), Thickness = Clamp(i.Thickness, .8, 6),
        Layout = InsertDesign.Limited((i.Layout ?? new()) with { IsUsed = i.Kind == InsertKind.Mixed, Height = 0 }),
        Sections = Sections(i), HoleSize = null, SecondHoleSize = null, Web = Clamp(i.Web, .8, 20),
        Groups = (i.Groups ?? Array.Empty<SlotGroup>()).Where(g => g is not null).Take(24).Select(g => new SlotGroup((g.Text ?? "").Trim(), Clamp(g.Diameter, 4, 100), Clamp(g.Thickness, .8, 40), Math.Clamp(g.Count, 1, 60))).ToArray()
    };

    static HoleSection[] Sections(Insert i)
    {
        var sections = (i.Sections ?? Array.Empty<HoleSection>()).Where(s => s is not null).ToList();
        if (sections.Count == 0 && i.HoleSize is { } first)
        {
            sections.Add(new(first, 0));
            if (i.SecondHoleSize is >= 1 and { } second) sections.Add(new(second, 0));
        }
        if (sections.Count == 0 && i.Kind == InsertKind.Holes) sections.Add(new(15.2, 0));
        return sections.Take(12).Select(s => new HoleSection(Clamp(s.Diameter, 4, 100), Math.Clamp(s.Count, 0, 200))).ToArray();
    }

    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, Math.Max(minimum, maximum)) : minimum;
}
