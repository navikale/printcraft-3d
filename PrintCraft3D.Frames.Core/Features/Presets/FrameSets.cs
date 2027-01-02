using PrintCraft3D.Commands;
using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Features.Presets;

/// <summary>A ready-made project.</summary>
public sealed record FrameSet(string Name, string Description, Func<FrameProject> Create);

/// <summary>A usual size of what goes into a frame.</summary>
public sealed record CommonSize(string Name, double Width, double Height, double Radius = 0);

public static class FrameSets
{
    static FrameSet One(string name, string description, FrameDesign frame) => new(name, description, () => new() { Frames = new[] { frame } });
    static WallPattern Pattern(PatternKind kind, double size, double depth) => new() { Kind = kind, Size = size, Depth = depth, IsRaised = true, Bottom = 2, Top = 2 };

    /// <summary>Upright. Turning a frame gives the others.</summary>
    public static IReadOnlyList<CommonSize> Sizes { get; } = new CommonSize[]
    {
        new("Photo 9 × 13 cm", 89, 127), new("Photo 10 × 15 cm (4 × 6 in)", 102, 152), new("Photo 13 × 18 cm (5 × 7 in)", 127, 178), new("Photo 20 × 25 cm (8 × 10 in)", 203, 254), new("Photo 30 × 40 cm", 300, 400), new("Square 10 × 10 cm", 100, 100), new("Square 20 × 20 cm", 200, 200),
        new("A6", 105, 148), new("A5", 148, 210), new("A4", 210, 297), new("A3", 297, 420), new("US Letter", 215.9, 279.4), new("Instant photo, mini", 54, 86), new("Instant photo, square", 72, 86), new("Trading card", 64, 89, 3), new("Record cover, 12 in", 315, 315)
    };

    public static IReadOnlyList<FrameSet> All { get; } = new FrameSet[]
    {
        One("Photo frame", "For a photo of 10 × 15 cm with glass and a back that snaps in, to hang on the wall.", new() { Name = "Photo frame" }),
        One("Classic portrait", "An oval with a molded front on a stand.", new() { Name = "Portrait", Shape = FrameShape.Oval, Width = 100, Height = 130, Face = 24, Depth = 18, Profile = FaceProfile.Classic, ProfileDepth = 5, Mount = MountKind.Stand }),
        One("Collage", "Four photos behind a mat with windows, turning buttons, and a caption.", new() { Name = "Collage", Width = 254, Height = 203, Face = 20, Hold = BackHold.Buttons, BackThickness = 3, Label = "FAMILY", HasLooseLetters = true, Mount = MountKind.Magnets, Mat = new() { IsUsed = true, Columns = 2, Rows = 2, Margin = 14, Gap = 12 } }),
        new("Gallery of three", "Square frames that are joined side by side by keys at their backs.", () => new()
        {
            HasSideKeys = true,
            Frames = new[] { "Left", "Middle", "Right" }.Select(n => new FrameDesign { Name = n, Width = 100, Height = 100, Face = 16, CornerRadius = 0, Glass = 0, Behind = 2, Mount = MountKind.Magnets, Magnets = 4 }).ToArray()
        }),
        One("Wall clock", "A round frame with a raised pattern, and a dial with numbers for a quartz movement.", new() { Name = "Wall clock", Shape = FrameShape.Oval, Width = 200, Height = 200, Face = 22, Depth = 30, Pattern = Pattern(PatternKind.Reeds, 9, 1.6), Content = FrameContent.Clock, Marks = DialMarks.Numbers, MarkHeight = 18, Glass = 0, Behind = 16, Mount = MountKind.Nail }),
        One("Desk clock", "An arch with Roman numerals on a stand.", new() { Name = "Desk clock", Shape = FrameShape.Arch, Width = 110, Height = 140, Face = 16, Depth = 30, Profile = FaceProfile.Steps, ProfileDepth = 4, Content = FrameContent.Clock, Marks = DialMarks.Roman, MarkHeight = 14, Glass = 0, Behind = 16, Mount = MountKind.Stand, Lean = 6 }),
        One("Mirror", "Eight sides around a mirror of 3 mm.", new() { Name = "Mirror", Shape = FrameShape.Polygon, Sides = 8, Width = 180, Height = 180, Face = 26, Profile = FaceProfile.SlopeIn, ProfileDepth = 5, Depth = 19, Glass = 0, ContentThickness = 3, Behind = 1 }),
        One("Shadow box", "Deep room between the glass and the back, for medals, shells or dried flowers.", new() { Name = "Shadow box", Width = 150, Height = 150, Face = 18, Depth = 41, Space = 25, Profile = FaceProfile.Cove, ProfileDepth = 3 }),
        One("Heart", "For a small picture, on magnets.", new() { Name = "Heart", Shape = FrameShape.Heart, Width = 90, Height = 85, Face = 14, Depth = 17, Glass = 0, Behind = 1, Profile = FaceProfile.Round, ProfileDepth = 5, Mount = MountKind.Magnets, Magnets = 4 }),
        One("Trading card", "A small frame with round corners for one card, on a stand.", new() { Name = "Card", Width = 64, Height = 89, ContentRadius = 3, Face = 12, Lip = 2.5, CornerRadius = 9, Glass = 1, Back = BackKind.Plate, Depth = 11, Mount = MountKind.Stand, Lean = 14 }),
        One("House number", "A plate with raised numbers and a line below them.", new() { Name = "House number", Width = 180, Height = 130, Face = 17, Content = FrameContent.Sign, SignText = "42", SignLine = "MAPLE STREET", Glass = 0, BackThickness = 3, Behind = 2, CornerRadius = 8 }),
        One("Tablet or e-paper display", "Round corners, room behind for electronics, and a way out for the cable.", new() { Name = "Display", Width = 180, Height = 125, ContentRadius = 6, Face = 15, Lip = 5, CornerRadius = 12, Depth = 26, Glass = 0, ContentThickness = 8, Behind = 6, Cable = CableSide.Bottom, Mount = MountKind.Stand, Lean = 18 }),
        One("Lithophane light box", "Holds a printed photo in front of an LED strip, with a cable.", new() { Name = "Light box", Width = 100, Height = 140, Face = 12, Lip = 3, Depth = 40, Glass = 3, Space = 25, ContentThickness = .5, Cable = CableSide.Bottom, CableWidth = 6, Mount = MountKind.Stand, Lean = 5 }),
        One("Canvas in a floating frame", "A stretched canvas with a gap around it. The frame is printed in pieces.", new() { Name = "Canvas frame", Content = FrameContent.Canvas, Width = 300, Height = 400, ContentThickness = 18, Face = 8, Depth = 26, CornerRadius = 0, CanvasGap = 5 }),
        One("Embroidery or fly screen", "A ring at the back clamps cloth or mesh.", new() { Name = "Screen", Shape = FrameShape.Polygon, Sides = 6, Width = 160, Height = 140, Face = 14, Lip = 3, Content = FrameContent.Open, Back = BackKind.Ring, BackThickness = 3, Glass = 0, Mount = MountKind.Nail }),
        One("Switch surround", "A plain ring around a switch or a thermostat, held by magnets or tape.", new() { Name = "Surround", Width = 86, Height = 86, Face = 16, Depth = 6, CornerRadius = 6, Bevel = 2, Content = FrameContent.Open, Back = BackKind.None, Mount = MountKind.None, Pattern = WallRelief.None })
    };
}

/// <summary>Starts over with a ready-made set. The printer stays.</summary>
public sealed record UseSet(FrameSet Set) : ICommand;

public sealed class PresetsFeature : IFeature<FrameDocument>, ICommandHandler<UseSet, FrameDocument>
{
    public void Register(CommandDispatcher<FrameDocument> commands) => commands.Handle<UseSet>(this);

    public CommandResult Handle(UseSet command, FrameDocument document)
    {
        document.Project = command.Set.Create() with { Name = document.Project.Name, Template = command.Set.Name, Printer = document.Project.Printer };
        document.Selected = 0;
        return CommandResult.Applied($"{command.Set.Name} applied.");
    }
}
