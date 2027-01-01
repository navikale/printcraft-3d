using PrintCraft3D.Geometry;
using PrintCraft3D.Frames.Geometry;

namespace PrintCraft3D.Frames.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    /// <summary>The least wall beside the space for the content.</summary>
    public const double Wall = 2.4;

    public static FrameProject Apply(FrameProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var frames = (p.Frames ?? Array.Empty<FrameDesign>()).Where(f => f is not null).Take(20).Select(f =>
        {
            var frame = Apply(f);
            // Exported files are named after the frames, so names must differ.
            var (name, stem) = (frame.Name, frame.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int i = 2; !used.Add(name); i++) name = $"{(stem.Length > 0 ? stem : frame.Name)} {i}";
            return frame with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Frames = frames.Length > 0 ? frames : new[] { Apply(new FrameDesign()) }
        };
    }

    static FrameDesign Apply(FrameDesign f)
    {
        double width = Clamp(f.Width, 20, 1000), height = Clamp(f.Height, 20, 1000), smaller = Math.Min(width, height);
        var content = Known(f.Content);
        double clearance = Clamp(f.Clearance, .1, 2), lip = Clamp(f.Lip, 1.5, Math.Min(20, smaller / 5));
        f = f with
        {
            Name = string.IsNullOrWhiteSpace(f.Name) ? "Frame" : f.Name.Trim(),
            Shape = Known(f.Shape), Sides = Math.Clamp(f.Sides, 3, 12), Width = width, Height = height, ContentRadius = f.ContentRadius < .3 ? 0 : Clamp(f.ContentRadius, .3, smaller / 2 - .5),
            Content = content, Clearance = clearance, Lip = lip, Profile = Known(f.Profile),
            Pattern = WallRelief.Limited(f.Pattern, 3),
            ContentThickness = Clamp(f.ContentThickness, .1, 60), Glass = f.Glass < .3 ? 0 : Clamp(f.Glass, .3, 10), Space = f.Space < .5 ? 0 : Clamp(f.Space, 2, 100),
            Back = Known(f.Back), BackThickness = Clamp(f.BackThickness, 1.2, 8), Hold = Known(f.Hold), Behind = Clamp(f.Behind, 0, 60),
            Cable = Known(f.Cable), CableWidth = Clamp(f.CableWidth, 3, 60), CanvasGap = Clamp(f.CanvasGap, 0, 20), Mat = Apply(f.Mat ?? new()),
            Marks = Known(f.Marks), MarkHeight = Clamp(f.MarkHeight, 5, 80), ShaftHole = Clamp(f.ShaftHole, 3, 20), SignText = (f.SignText ?? "").Trim(), SignLine = (f.SignLine ?? "").Trim(),
            Mount = Known(f.Mount), Magnets = Math.Clamp(f.Magnets, 2, 12), MagnetDiameter = Clamp(f.MagnetDiameter, 3, 20), MagnetThickness = Clamp(f.MagnetThickness, 1, 6), Lean = Clamp(f.Lean, 0, 25),
            Label = (f.Label ?? "").Trim(), LabelHeight = Clamp(f.LabelHeight, 4, 60), Pieces = f.Pieces <= 0 ? 0 : new[] { 1, 2, 4, 6, 8, 10, 12 }.MinBy(n => Math.Abs(n - f.Pieces))
        };
        // Beside the lip there must be a wall.
        double face = Clamp(f.Face, f.HasRebate ? lip + clearance + Wall : 4, 80);
        f = f with { Face = face, CornerRadius = Clamp(f.CornerRadius, 0, FrameLayout.GrowthOf(f with { Face = face }) + (f.Shape == FrameShape.Rectangle ? f.ContentRadius : 0)) };
        // The profile must leave some front, and the pattern some wall for the light to fall on.
        double fall = f.Profile == FaceProfile.Flat ? 0 : Clamp(f.ProfileDepth, 1, 20);
        f = f with { ProfileDepth = Clamp(f.ProfileDepth, 1, 20), Bevel = Clamp(f.Bevel, 0, Math.Min(3, face / 4)) };
        return f with { Depth = Clamp(f.Depth, FrameLayout.RebateOf(f) + FrameLayout.LeastFront(f) + fall, 150) };
    }

    static Mat Apply(Mat m) => m with { Thickness = Clamp(m.Thickness, .6, 6), Columns = Math.Clamp(m.Columns, 1, 12), Rows = Math.Clamp(m.Rows, 1, 12), Margin = Clamp(m.Margin, 0, 200), Gap = Clamp(m.Gap, 2, 100), Window = Known(m.Window) };

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, Math.Max(minimum, maximum)) : minimum;
}
