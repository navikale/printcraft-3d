using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Domain;

/// <summary>Keeps every value within what can be built and printed.</summary>
public static class ProjectLimits
{
    public static JigProject Apply(JigProject p)
    {
        var printer = p.Printer ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = (p.Jigs ?? Array.Empty<Jig>()).Where(b => b is not null).Take(24).Select(b =>
        {
            var one = Apply(b);
            // Exported files are named after the jigs, so names must differ.
            var (name, stem) = (one.Name, one.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
            for (int k = 2; !used.Add(name); k++) name = $"{(stem.Length > 0 ? stem : one.Name)} {k}";
            return one with { Name = name };
        }).ToArray();
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000), HoleExtra = Clamp(printer.HoleExtra, 0, 1) },
            Jigs = all.Length > 0 ? all : new[] { Apply(new Jig()) }
        };
    }

    static Jig Apply(Jig j)
    {
        var router = Apply(j.Router ?? new());
        return j with
        {
            Name = string.IsNullOrWhiteSpace(j.Name) ? "Jig" : j.Name.Trim(), Copies = Math.Clamp(j.Copies, 1, 50), Kind = Known(j.Kind), Joint = Known(j.Joint),
            Thickness = Clamp(j.Thickness, 3, 60), Margin = Clamp(j.Margin, 5, 100), CornerRadius = Clamp(j.CornerRadius, 0, 30), Board = Clamp(j.Board, 6, 150), DowelOffset = Clamp(j.DowelOffset, 0, 150),
            Drill = Apply(j.Drill ?? new()), Fence = Apply(j.Fence ?? new()), Hardware = Apply(j.Hardware ?? new()), Router = router, Setup = Apply(j.Setup ?? new()),
            Pocket = Apply(j.Pocket ?? new()), Holder = Apply(j.Holder ?? new()), Holes = Apply(j.Holes ?? new()), Front = Apply(j.Front ?? new()), Clamp = Apply(j.Clamp ?? new()), Gauge = Apply(j.Gauge ?? new()),
            Split = new() { IsGlued = j.Split?.IsGlued ?? false, Link = SideLink.Limited(j.Split?.Link), Joints = Math.Clamp(j.Split?.Joints ?? 0, 0, 8) },
            Label = (j.Label ?? "").Trim() is { Length: > 40 } text ? text[..40].Trim() : (j.Label ?? "").Trim()
        };
    }

    static Drilling Apply(Drilling d)
    {
        double bit = Clamp(d.Bit, 1, 40);
        return d with
        {
            Bit = bit, Sleeve = Clamp(d.Sleeve, 2, 60), SleeveLength = Clamp(d.SleeveLength, 0, 100), Insert = Clamp(d.Insert, 2, 40), InsertLength = Clamp(d.InsertLength, 2, 100), Columns = Math.Clamp(d.Columns, 1, 40), SpacingX = Clamp(d.SpacingX, 3, 400), Rows = Math.Clamp(d.Rows, 1, 20), SpacingY = Clamp(d.SpacingY, 3, 400),
            Angle = Clamp(d.Angle, -45, 45), Depth = Clamp(d.Depth, 1, 200)
        };
    }

    static Fence Apply(Fence f) => f with { Kind = Known(f.Kind), Front = Clamp(f.Front, 2, 500), Side = Clamp(f.Side, 2, 500), Height = Clamp(f.Height, 3, 60), Thickness = Clamp(f.Thickness, 2, 30) };

    static Hardware Apply(Hardware h) => h with
    {
        Kind = Known(h.Kind), Spacing = Clamp(h.Spacing, 10, 800), Cup = Clamp(h.Cup, 15, 60), CupEdge = Clamp(h.CupEdge, 1, 30), CupScrews = Clamp(h.CupScrews, 15, 90), CupScrewsBack = Clamp(h.CupScrewsBack, 0, 30)
    };

    static Routing Apply(Routing r)
    {
        double bit = Clamp(r.Bit, 2, 60);
        var shape = Known(r.Shape);
        // A corner is part of the outside of the board.
        return r with
        {
            Shape = shape, Use = shape == RouterShape.Corner ? RouterUse.Around : Known(r.Use), Width = Clamp(r.Width, 10, 1000), Depth = Clamp(r.Depth, 10, 1000), Radius = Clamp(r.Radius, 0, 300), Sides = Math.Clamp(r.Sides, 3, 12),
            // A guide that is smaller than the bit would be cut by it.
            Bit = bit, Guide = Math.Max(bit, Clamp(r.Guide, 2, 80)), Screw = Clamp(r.Screw, 2, 10)
        };
    }

    static Setup Apply(Setup s) => s with
    {
        Kind = Known(s.Kind), First = Clamp(s.First, .5, 100), Step = Clamp(s.Step, .1, 50), Count = Math.Clamp(s.Count, 1, 24), Length = Clamp(s.Length, 8, 250), Width = Clamp(s.Width, 8, 200), Angle = Clamp(s.Angle, 1, 80)
    };

    static Pocket Apply(Pocket p) => p with { Base = Clamp(p.Base, 50, 200), Bit = Clamp(p.Bit, 3, 25), Angle = Clamp(p.Angle, 5, 20), Distance = Clamp(p.Distance, 5, 60) };
    static Holder Apply(Holder h) => h with { Joint = Known(h.Joint), Arm = Clamp(h.Arm, 30, 150), Height = Clamp(h.Height, 5, 80), Wall = Clamp(h.Wall, 2, 8), Play = Clamp(h.Play, 0, 1) };
    static JointHoles Apply(JointHoles h) => h with { Count = Math.Clamp(h.Count, 1, 6), First = Clamp(h.First, 3, 150), Spacing = Clamp(h.Spacing, 5, 150), Guide = Clamp(h.Guide, 8, 60) };
    static FrontSpacer Apply(FrontSpacer f) => f with { Gap = Clamp(f.Gap, 1, 20), Length = Clamp(f.Length, 25, 200), Reach = Clamp(f.Reach, 5, 60), Wall = Clamp(f.Wall, 1.2, 6), Play = Clamp(f.Play, 0, 1) };
    static Clamping Apply(Clamping c) => c with { Kind = Known(c.Kind), Angle = Clamp(c.Angle, 30, 150), Length = Clamp(c.Length, 30, 300) };
    static Gauge Apply(Gauge g) => g with { Largest = Clamp(g.Largest, 10, 150), Beam = Clamp(g.Beam, 8, 40), Thickness = Clamp(g.Thickness, 2, 12), Rod = Clamp(g.Rod, 1, 20), RodOffset = Clamp(g.RodOffset, -15, 15), Sleeve = Clamp(g.Sleeve, 12, 60), Play = Clamp(g.Play, 0, 1) };

    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;
}
