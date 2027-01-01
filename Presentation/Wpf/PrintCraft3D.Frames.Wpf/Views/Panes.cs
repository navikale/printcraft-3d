using System.Windows;
using System.Windows.Controls;
using PrintCraft3D.Frames.Editing;
using PrintCraft3D.Frames.Features;
using PrintCraft3D.Frames.Features.Presets;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Frames.Views;

/// <summary>The frames of the project, the size, front and pieces of the selected one, and what all share.</summary>
sealed class FramePane
{
    readonly FrameSession session;

    public FramePane(FrameSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            form.Card("Frames", List(session, form),
                Ui.ToolRow(Ui.RowTool(Icons.Add, "Add a copy of this frame", () => session.Execute(new AddFrame())), Ui.RowTool(Icons.Left, "Move to the left", () => session.Execute(new MoveFrame(-1))), Ui.RowTool(Icons.Right, "Move to the right", () => session.Execute(new MoveFrame(1))), Ui.RowTool(Icons.Delete, "Delete frame", () => session.Execute(new DeleteFrame()), isDangerous: true))),
            form.Top(SetButton().Spaced(0, 0, 0, PropertyRow.Gap)),
            form.Section("Size and shape",
                form.Text("Name", () => F.Name, v => Set(F with { Name = v })),
                form.Choice("Shape", () => F.Shape, v => Set(F with { Shape = v }), (FrameShape.Rectangle, "Rectangle"), (FrameShape.Oval, "Round or oval"), (FrameShape.Polygon, "Polygon"), (FrameShape.Arch, "Arch"), (FrameShape.Heart, "Heart")),
                form.When(() => F.Shape == FrameShape.Polygon, form.Count("Sides", () => F.Sides, v => Set(F with { Sides = v }), "3 to 12")),
                form.Choice("Common size", CommonSize, SetSize, FrameSets.Sizes.Select((s, i) => (i, s.Name)).Prepend((-1, "Own size")).ToArray()),
                form.Row(form.Length("Width", () => F.Width, v => Set(F with { Width = v })), form.Length("Height", () => F.Height, v => Set(F with { Height = v }))),
                form.Caption("The size is that of what goes into the frame. The outside and the opening are written above the 3D view."),
                form.Button("Turn: swap width and height", () => Set(F.Turned())),
                form.When(() => F.Shape == FrameShape.Rectangle, form.Length("Round corners of the content", () => F.ContentRadius, v => Set(F with { ContentRadius = v }), .5, "For cards and displays. 0 for square corners.")),
                form.Length("Clearance", () => F.Clearance, v => Set(F with { Clearance = v }), .1, "Between the frame and what is in it, on every side")),
            form.Section("Front",
                form.Row(form.Length("Face width", () => F.Face, v => Set(F with { Face = v }), tip: "What is seen of the frame, from its outer edge to the opening"), form.Length("Depth", () => F.Depth, v => Set(F with { Depth = v }), tip: "From the back to the front")),
                form.Row(form.Length("Lip", () => F.Lip, v => Set(F with { Lip = v }), .5, "How far the front reaches over the edge of the content"), form.Length("Corner radius", () => F.CornerRadius, v => Set(F with { CornerRadius = v }), tip: "Of the outer corners")),
                form.Choice("Profile", () => F.Profile, v => Set(F with { Profile = v }), (FaceProfile.Flat, "Flat"), (FaceProfile.SlopeIn, "Sloped to the opening"), (FaceProfile.SlopeOut, "Sloped to the outside"), (FaceProfile.Round, "Round"), (FaceProfile.Cove, "Hollow"), (FaceProfile.Steps, "Steps"), (FaceProfile.Classic, "Classic molding")),
                form.When(() => F.Profile == FaceProfile.Flat, form.Length("Bevel", () => F.Bevel, v => Set(F with { Bevel = v }), .2, "Of both edges")),
                form.When(() => F.Profile != FaceProfile.Flat, form.Length("Profile depth", () => F.ProfileDepth, v => Set(F with { ProfileDepth = v }), .5, "How far the front falls from its highest to its lowest place")),
                form.Caption("The depth grows by itself if what is in the frame needs it. Flat frames are printed on their face, which gets smooth. Others are printed on their back, with a slope under the lip, so they need no supports either.")),
            form.Section("Pattern on the front",
                form.Choice("Pattern", () => F.Pattern.Kind, v => Set(F with { Pattern = F.Pattern with { Kind = v, Size = Patterns.SizeFor(v, F.Pattern, large: 14) } }), PatternFields.Reliefs),
                form.When(() => F.Pattern.IsRelief,
                    form.Row(form.Length("Pattern size", () => F.Pattern.Size, v => Set(F with { Pattern = F.Pattern with { Size = v } }), .5), form.Length("Pattern depth", () => F.Pattern.Depth, v => Set(F with { Pattern = F.Pattern with { Depth = v } }), .1)),
                    form.Row(form.Length("Plain outside", () => F.Pattern.Bottom, v => Set(F with { Pattern = F.Pattern with { Bottom = v } })), form.Length("Plain inside", () => F.Pattern.Top, v => Set(F with { Pattern = F.Pattern with { Top = v } }))),
                    form.Caption("It goes all the way around, and leaves room for the text and for seams."))),
            form.Section("Label",
                form.Blocked(() => Conflicts.Label(F), () => F.Label.Length > 0,
                    form.Text("Text", () => F.Label, v => Set(F with { Label = v }), "On the lower side. Empty for none."),
                    form.When(() => F.Label.Length > 0,
                        form.Length("Letter height", () => F.LabelHeight, v => Set(F with { LabelHeight = v }), .5),
                        form.Check("Print the letters separately", () => F.HasLooseLetters, on => Set(F with { HasLooseLetters = on }), "A part of its own to glue on, for another color", () => Conflicts.LooseLetters(F))))),
            form.Section("Pieces",
                form.Choice("Print in", () => F.Pieces, v => Set(F with { Pieces = v }), (0, "As many pieces as needed"), (1, "One piece"), (2, "2 pieces"), (4, "4 pieces"), (6, "6 pieces"), (8, "8 pieces"), (10, "10 pieces"), (12, "12 pieces")),
                form.Caption("Frames that are too large for the printer are divided. Keys in pockets at the back hold the pieces together.")),
            form.Section("Printer",
                form.Row(form.Length("Bed width", () => Printer.Width, v => Set(Printer with { Width = v })), form.Length("Depth", () => Printer.Depth, v => Set(Printer with { Depth = v }))),
                form.Length("Print height", () => Printer.Height, v => Set(Printer with { Height = v })),
                form.Caption("Parts that do not fit are reported above the preview.")));
    }

    static FrameworkElement List(FrameSession session, SettingsForm form) => form.Picker("Selected frame", () => session.Project.Frames.Select(f => f.Name).ToList(), () => session.Document.Selected, session.Select);

    /// <summary>Begins a panel that belongs to the selected frame.</summary>
    public static Expander Picker(FrameSession session, SettingsForm form) => form.Card("Selected frame", List(session, form));

    int CommonSize()
    {
        bool Is(double a, double b) => Math.Abs(a - b) < .06;
        return FrameSets.Sizes.ToList().FindIndex(s => Is(s.Width, F.Width) && Is(s.Height, F.Height) || Is(s.Height, F.Width) && Is(s.Width, F.Height));
    }

    /// <summary>A frame that is wider than high stays so.</summary>
    void SetSize(int index)
    {
        if (index < 0) return;
        var s = FrameSets.Sizes[index];
        Set(F.Width > F.Height ? F with { Width = s.Height, Height = s.Width, ContentRadius = s.Radius } : F with { Width = s.Width, Height = s.Height, ContentRadius = s.Radius });
    }

    Button SetButton() => PresetMenu.Button("Start from a ready-made set…", "Replace all frames", FrameSets.All.Select(set => new PresetChoice(set.Name, set.Description, () => Picture(set), () => session.Execute(new UseSet(set)))));

    IReadOnlyList<PaintedMesh> Picture(FrameSet set) => PreviewArea.Paint(PreviewScene.Create(session.Models.Build(ProjectLimits.Apply(set.Create()), CancellationToken.None), PreviewMode.Standing, null), -1).ToList();

    public StackPanel View { get; }
    FrameDesign F => session.Document.SelectedFrame;
    void Set(FrameDesign frame) => session.Execute(new ChangeFrame(frame));
    Printer Printer => session.Project.Printer;
    void Set(Printer printer) => session.Execute(new ChangePrinter(printer));
}

/// <summary>What is in the selected frame, and what holds it there.</summary>
sealed class ContentPane
{
    readonly FrameSession session;

    public ContentPane(FrameSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            FramePane.Picker(session, form),
            form.Section("What is inside",
                form.Choice("Inside", () => F.Content, SetContent, (FrameContent.Picture, "Picture, mirror or display"), (FrameContent.Clock, "Clock with a printed dial"), (FrameContent.Sign, "Sign with raised text"), (FrameContent.Open, "Nothing, cloth or mesh"), (FrameContent.Canvas, "Stretched canvas, from the front")),
                form.When(() => F.Content is FrameContent.Picture or FrameContent.Canvas, form.Length("Thickness", () => F.ContentThickness, v => Set(F with { ContentThickness = v }), .1, "0.5 mm for a photo, about 3 mm for a mirror, or that of a display or a canvas")),
                form.When(() => F.Content == FrameContent.Canvas, form.Length("Gap around the canvas", () => F.CanvasGap, v => Set(F with { CanvasGap = v }), .5), form.Caption("The canvas lies on a ledge at the back. Screws go through the ledge into its bars.")),
                form.When(() => F.HasRebate,
                    form.Row(form.Length("Glass", () => F.Glass, v => Set(F with { Glass = v }), .5, "Thickness of the glass or acrylic. 0 for none."), form.Length("Space behind it", () => F.Space, v => Set(F with { Space = v }), tip: "For things that are not flat, or the hands of a clock. A printed ring keeps the distance. 0 for none.")))),
            form.When(() => F.Content == FrameContent.Clock, form.Section("Dial",
                form.Choice("Marks", () => F.Marks, v => Set(F with { Marks = v }), (DialMarks.Quarters, "Numbers at 12, 3, 6 and 9"), (DialMarks.Numbers, "All numbers"), (DialMarks.Roman, "Roman numerals"), (DialMarks.Bars, "Bars"), (DialMarks.None, "None")),
                form.Row(form.Length("Number height", () => F.MarkHeight, v => Set(F with { MarkHeight = v })), form.Length("Shaft hole", () => F.ShaftHole, v => Set(F with { ShaftHole = v }), .1, "8 mm for most quartz movements")),
                form.Caption("The movement and its hands are bought. Leave about 16 mm of room behind the dial for it."))),
            form.When(() => F.Content == FrameContent.Sign, form.Section("Sign",
                form.Text("Text", () => F.SignText, v => Set(F with { SignText = v })), form.Text("Second line", () => F.SignLine, v => Set(F with { SignLine = v }), "Smaller, below the text. Empty for none."), form.Caption("The text is as large as fits."))),
            form.When(() => F.Content == FrameContent.Picture, form.Section("Mat",
                form.Check("Mat with windows", () => M.IsUsed, on => Set(M with { IsUsed = on }), "A border around the picture, or windows for several pictures"),
                form.When(() => M.IsUsed,
                    form.Row(form.Count("Columns", () => M.Columns, v => Set(M with { Columns = v })), form.Count("Rows", () => M.Rows, v => Set(M with { Rows = v }))),
                    form.Row(form.Length("Margin", () => M.Margin, v => Set(M with { Margin = v }), tip: "What is seen of the mat around the windows"), form.Length("Between windows", () => M.Gap, v => Set(M with { Gap = v }))),
                    form.Row(form.Choice("Windows", () => M.Window, v => Set(M with { Window = v }), (MatWindow.Rectangle, "Rectangles"), (MatWindow.Oval, "Ovals")), form.Length("Mat thickness", () => M.Thickness, v => Set(M with { Thickness = v }), .2))))),
            form.When(() => F.Content != FrameContent.Canvas, form.Section("Back",
                form.When(() => !F.HasFace, form.Choice("Back", () => F.Back, v => Set(F with { Back = v }), (BackKind.Plate, "Printed plate"), (BackKind.Ring, "Printed ring, to clamp cloth or mesh"), (BackKind.Bought, "Cut from cardboard or hardboard"), (BackKind.None, "None"))),
                form.When(() => F.HasRebate,
                    form.Length("Thickness", () => F.BackThickness, v => Set(F with { BackThickness = v }), .2, "Of the back, the dial or the sign"),
                    form.Choice("Held by", () => F.Hold, v => Set(F with { Hold = v }), v => Conflicts.Hold(F, v), (BackHold.Snap, "Snap ridges"), (BackHold.Buttons, "Turning buttons on screws"), (BackHold.Glue, "Glue or tape")),
                    form.Blocked(() => Conflicts.Behind(F), null, form.Length("Room behind", () => F.Behind, v => Set(F with { Behind = v }), tip: "Behind the back, such as for a movement or electronics")),
                    form.Choice("Way out for a cable", () => F.Cable, v => Set(F with { Cable = v }), (CableSide.None, "None"), (CableSide.Bottom, "Below"), (CableSide.Top, "Above"), (CableSide.Left, "At the left"), (CableSide.Right, "At the right")),
                    form.When(() => F.Cable != CableSide.None, form.Length("Cable width", () => F.CableWidth, v => Set(F with { CableWidth = v })))))));
    }

    /// <summary>Another content starts with values that suit it.</summary>
    void SetContent(FrameContent content) => Set(content switch
    {
        FrameContent.Clock => F with { Content = content, Glass = 0, Behind = Math.Max(16, F.Behind), Hold = F.Hold == BackHold.Buttons ? BackHold.Snap : F.Hold },
        FrameContent.Sign => F with { Content = content, Glass = 0, BackThickness = Math.Max(2, F.BackThickness) },
        FrameContent.Open => F with { Content = content, Glass = 0, Back = F.Back == BackKind.None ? BackKind.None : BackKind.Ring },
        FrameContent.Canvas => F with { Content = content, ContentThickness = Math.Max(18, F.ContentThickness), Depth = Math.Max(26, F.Depth), Face = Math.Min(10, F.Face) },
        _ => F with { Content = content, ContentThickness = Math.Min(F.ContentThickness, 4), Back = F.Back == BackKind.Ring ? BackKind.Plate : F.Back }
    });

    public StackPanel View { get; }
    FrameDesign F => session.Document.SelectedFrame;
    Mat M => F.Mat;
    void Set(FrameDesign frame) => session.Execute(new ChangeFrame(frame));
    void Set(Mat mat) => Set(F with { Mat = mat });
}

/// <summary>How the selected frame is put up, and how all are joined.</summary>
sealed class MountPane
{
    readonly FrameSession session;

    public MountPane(FrameSession session, SettingsForm form)
    {
        this.session = session;
        View = Sections.Pane(
            FramePane.Picker(session, form),
            form.Section("Hang or stand",
                form.Choice("Put up with", () => F.Mount, v => Set(F with { Mount = v }), v => Conflicts.Mount(F, v), (MountKind.None, "Nothing, or tape"), (MountKind.Keyholes, "Two keyholes for screws"), (MountKind.Nail, "Pocket for one nail"), (MountKind.Magnets, "Magnets in the back"), (MountKind.Stand, "Stand for a desk or shelf")),
                form.When(() => F.Mount == MountKind.Magnets,
                    form.Count("Magnets", () => F.Magnets, v => Set(F with { Magnets = v })),
                    form.Row(form.Length("Diameter", () => F.MagnetDiameter, v => Set(F with { MagnetDiameter = v }), .5), form.Length("Thickness", () => F.MagnetThickness, v => Set(F with { MagnetThickness = v }), .5))),
                form.When(() => F.Mount == MountKind.Stand, form.Count("Leans back by (°)", () => (int)Math.Round(F.Lean), v => Set(F with { Lean = v }), "0 to 25 degrees")),
                form.Caption("Keyholes, nail pockets and magnets are in the back of the frame, beside what is in it. Turn the 3D view around to see them.")),
            form.Section(JointNames.Sides,
                form.Check("Keys between neighbors", () => session.Project.HasSideKeys, on => session.Execute(new JoinFrames(on)), "Rectangular frames stand side by side, held by loose keys in their backs", () => Conflicts.SideKeys(session.Project)),
                form.Caption("For all frames. Press the keys in from behind. Their lower edges are level.")));
    }

    public StackPanel View { get; }
    FrameDesign F => session.Document.SelectedFrame;
    void Set(FrameDesign frame) => session.Execute(new ChangeFrame(frame));
}
