using PrintCraft3D.Canisters.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Domain;

/// <summary>Keeps every value within what can be built.</summary>
public static class ProjectLimits
{
    public static CanisterProject Apply(CanisterProject p)
    {
        var (frame, lid, printer) = (Apply(p.Frame ?? new()), p.Lid ?? new(), p.Printer ?? new());
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Frame = frame,
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Lid = Apply(lid),
            Canisters = (p.Canisters ?? Array.Empty<CanisterDesign>()).Where(c => c is not null).Select(c =>
            {
                var canister = Apply(c, frame);
                // Exported files are named after the canisters, so names must differ.
                var (name, stem) = (canister.Name, canister.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
                for (int i = 2; !used.Add(name); i++) name = $"{(stem.Length > 0 ? stem : canister.Name)} {i}";
                return canister with { Name = name };
            }).ToArray()
        };
    }

    static LidDesign Apply(LidDesign lid) => lid.Flip is { IsUsed: true } ? Limited(lid with { Hinge = HingeSide.None, Depth = 0 }) : Limited(lid);
    static LidDesign Limited(LidDesign lid) => lid with
    {
        Flip = FlipDesign.Limited(lid.Flip),
        Shape = Known(lid.Shape), Sides = Math.Clamp(lid.Sides, 3, 12), Hinge = Known(lid.Hinge), Latch = LidLatchDesign.Limited(lid.Latch), Thickness = Clamp(lid.Thickness, Known(lid.Hinge) == HingeSide.None ? 1.2 : LidHinge.LeastLid, 10), Depth = Deep(lid.Depth), Overhang = Clamp(lid.Overhang, 0, 8), Grip = Known(lid.Grip), GripCount = Math.Clamp(lid.GripCount, 3, 120), GripDepth = Clamp(lid.GripDepth, .2, 6),
        Top = Known(lid.Top), Text = lid.Text?.Trim() ?? "", HoleSize = Clamp(lid.HoleSize, 1, 15), OpeningLength = lid.OpeningLength < 5 ? 0 : Clamp(lid.OpeningLength, 5, 500), OpeningWidth = Clamp(lid.OpeningWidth, 5, 300)
    };

    static CanisterFrame Apply(CanisterFrame f)
    {
        var shape = Known(f.Shape);
        double size = Clamp(f.Size, 35, 300), longest = shape == BodyShape.Oval ? 1.8 : 3, length = Clamp(f.Length, Math.Max(35, size / longest), Math.Min(500, size * longest));
        double narrow = Body.Narrowest(f with { Shape = shape, Size = size, Length = length });
        double wall = Clamp(f.Wall, 1.2, Math.Min(5, narrow * .06)), depth = Clamp(f.Depth, .6, Math.Min(3, narrow * .035)), neck = Clamp(f.NeckHeight, 6, 40);
        // Flanks at 45° leave this much pitch at least.
        double pitch = Clamp(f.Pitch, 2 * depth + 1, Math.Max(2 * depth + 1, neck));
        f = f with
        {
            Shape = shape, Size = size, Length = length, Sides = Math.Clamp(f.Sides, 3, 12), CornerRadius = Clamp(f.CornerRadius, 2, narrow * (shape == BodyShape.Rectangle ? .5 : .4)),
            Flutes = Math.Clamp(f.Flutes, 3, 60), FluteDepth = Clamp(f.FluteDepth, .4, size * .04), Joint = Known(f.Joint), Wall = wall, Depth = depth, Clearance = Clamp(f.Clearance, .1, .8)
        };
        // What turns must be round.
        bool isShaped = f.HasShapedNeck && !Joint.Turns(f.Joint) && Body.CanShapeNeck(shape);
        double widest = 2 * Joint.WidestNeck(f), narrowest = 2 * (8.5 + depth + wall);
        double width = f.NeckWidth > 0 ? Clamp(f.NeckWidth, Math.Min(widest, isShaped ? Math.Max(narrowest, widest * .6) : narrowest), widest) : 0;
        double core = Math.Min(narrow / 2 - 6.5, width > 0 ? width / 2 - depth : double.MaxValue);
        int lugs = Math.Clamp(f.Lugs, 2, core < 10.5 ? 3 : core < 18.5 ? 4 : 6);
        // A lug turns past the ridge that holds it, but not as far as the entrance of the next one.
        double lug = Math.Min(24, 360.0 / lugs * .22), beside = 5.2 / core * 180 / Math.PI;
        int least = (int)Math.Ceiling(lug + beside), most = Math.Max(least, (int)(360.0 / lugs - lug - .7 * beside));
        return f with
        {
            Floor = Clamp(f.Floor, .8, 8), NeckHeight = neck, NeckWidth = width, HasShapedNeck = isShaped, Pitch = pitch, Starts = Math.Clamp(f.Starts, 1, 6),
            Lugs = lugs, Turn = Math.Clamp(f.Turn, least, most), BaseRingHeight = Clamp(f.BaseRingHeight, 2, 10), EdgeRadius = f.EdgeRadius < 1 ? 0 : Clamp(f.EdgeRadius, 1, Math.Min(20, narrow * .2)), SideJoint = Known(f.SideJoint), SideLink = SideLink.Limited(f.SideLink)
        };
    }

    static CanisterDesign Apply(CanisterDesign c, CanisterFrame f)
    {
        var feet = c.Feet ?? new();
        feet = feet with { Count = !f.IsOpen || feet.Count < 3 ? 0 : Math.Min(feet.Count, 8), Width = Clamp(feet.Width, 8, 80), Height = Clamp(feet.Height, feet.Mount == FootMount.Screw ? 8 : 4, 100), Inset = Clamp(feet.Inset, 0, 100), Mount = Known(feet.Mount) };
        c = c with { Feet = feet };
        double height = Clamp(c.Height, f.IsOpen ? Math.Max(f.Floor, Feet.LeastFloor(feet)) + 14 : f.NeckHeight + f.Floor + f.Wall + f.Depth + 14, 500);
        var pattern = c.Pattern ?? new();
        double size = Clamp(pattern.Size, Patterns.IsHoles(pattern.Kind) ? 2 : 1.5, 40);
        int twist = f.HasShapedNeck && !f.IsOpen ? 0 : Math.Clamp(c.Twist, -720, 720);
        // Letters are cut into walls that stand still. Among holes, there is only room for raised ones. Block letters need a flat front.
        var style = Known(c.LabelStyle);
        if (style is LabelStyle.Engraved or LabelStyle.Block && (twist != 0 || Patterns.IsHoles(pattern.Kind)) || style == LabelStyle.Block && (f.Shape is not (BodyShape.Rectangle or BodyShape.Polygon) || f.Shape == BodyShape.Rectangle && f.Length - 2 * f.CornerRadius < 5)) style = LabelStyle.Raised;
        c = Open(c with { LabelStyle = style, LabelDepth = Clamp(c.LabelDepth, .3, style switch { LabelStyle.Engraved => 2, LabelStyle.Block => 20, _ => 4 }), LabelAcross = Clamp(c.LabelAcross, -300, 300), LabelUp = Clamp(c.LabelUp, -500, 500), CoreWidth = c.CoreWidth < 8 ? 0 : Clamp(c.CoreWidth, 8, Body.Narrowest(f) * .6) }, f, height, twist);
        c = c with
        {
            Lid = c.Lid is null ? null : Apply(c.Lid), Hooks = HookDesign.Limited(c.Hooks), Name = string.IsNullOrWhiteSpace(c.Name) ? "Canister" : c.Name.Trim(), Height = height, Form = Known(c.Form), FormAmount = Clamp(c.FormAmount, 0, Math.Min(height * .25, Body.Narrowest(f) * .15)),
            // A neck that is not round only fits a body that does not turn around it.
            Twist = twist, Label = c.Label?.Trim() ?? "", LabelHeight = Clamp(c.LabelHeight, style == LabelStyle.Insert ? 8 : 3, 100), LabelWidth = Clamp(c.LabelWidth, LabelHolder.LeastWidth, 300), Compartments = c.Compartments < 2 ? 0 : Math.Min(c.Compartments, 12),
            // Steeper patterns would hang in the air while printing.
            Pattern = pattern with { Kind = Known(pattern.Kind), Faces = Known(pattern.Faces), Size = size, Gap = Clamp(pattern.Gap, .8, 20), Depth = Clamp(pattern.Depth, .1, Math.Min(4, size * .5)), Bottom = Clamp(pattern.Bottom, 0, height), Top = Clamp(pattern.Top, 0, height) }
        };
        if (feet.Count > 0) feet = Feet.Fitted(f, c);
        return c with { Insert = InsertDesign.Limited(c.Insert), Feet = feet with { Taper = Clamp(feet.Taper, 0, Math.Min(feet.Width * .3, feet.Height)) } };
    }

    /// <summary>The values that only open containers have.</summary>
    static CanisterDesign Open(CanisterDesign c, CanisterFrame f, double height, int twist)
    {
        double front = c.FrontHeight <= 0 || c.FrontHeight >= height ? 0 : Clamp(c.FrontHeight, Math.Max(Math.Max(f.Floor, Feet.LeastFloor(c.Feet)) + 8, height * .12), height);
        bool isStraight = c.Form == BodyForm.Straight && twist == 0, isRectangle = f.Shape == BodyShape.Rectangle;
        // Walls lean by 45° at most, and the opening must keep facing upwards.
        double lean = c.Lean < 1 ? 0 : Clamp(c.Lean, 0, Math.Min(height * .5, f.Size * .85));
        var inner = c.Inner ?? new();
        // A tab and a plate with screw holes both need a flat back.
        bool canMount = isRectangle && isStraight && f.Length - 2 * f.CornerRadius >= 5;
        double screw = Clamp(c.ScrewDiameter, 2.5, 6);
        // The plate above the back has settings of its own, which older files have too.
        if (f.IsOpen && canMount && lean == 0 && c.Hooks.Kind == HookKind.PlateAbove && MountPlate.MostScrews(f, c.Hooks.Screw) > 0)
        {
            screw = c.Hooks.Screw;
            c = c with { ScrewHoles = c.Hooks.Count, TabThickness = c.Hooks.Thickness, Hooks = c.Hooks with { Kind = HookKind.None } };
        }
        int screws = canMount && lean == 0 ? Math.Clamp(c.ScrewHoles, 0, MountPlate.MostScrews(f, screw)) : 0;
        return c with
        {
            FrontHeight = front, RimLevel = Clamp(c.RimLevel, 0, f.Size * .4), Lean = lean, Dividers = Apply(c.Dividers ?? new()),
            Inner = inner with { Side = isRectangle && isStraight && lean == 0 ? Known(inner.Side) : InnerSide.None, Width = Clamp(inner.Width, 25, 480), Hinge = Known(inner.Hinge), Latch = LidLatchDesign.Limited(inner.Latch), LidThickness = Clamp(inner.LidThickness, Known(inner.Hinge) == HingeSide.None ? 1.2 : LidHinge.LeastLid, 10), LidFinish = LidFinish.Limited(inner.LidFinish) with { Overhang = 0, HasSeal = false }, Dividers = Apply(inner.Dividers ?? new()) },
            RimLid = Apply(c.RimLid ?? new()),
            ScrewHoles = screws, ScrewDiameter = screw, TabLength = canMount && screws == 0 && c.TabLength >= 5 ? Clamp(c.TabLength, 5, 250) : 0, TabThickness = Clamp(c.TabThickness, 1.2, 8)
        };
    }

    /// <summary>The space in a lid, which is flat or deep enough to have walls.</summary>
    static double Deep(double depth) => double.IsFinite(depth) && depth >= 3 ? Clamp(depth, 6, 400) : 0;

    static RimLid Apply(RimLid lid) => lid.Flip is { IsUsed: true } ? Limited(lid with { Hinge = HingeSide.None, Depth = 0 }) : Limited(lid);
    static RimLid Limited(RimLid lid) => lid with { Flip = FlipDesign.Limited(lid.Flip), Depth = Deep(lid.Depth), Thickness = Clamp(lid.Thickness, lid.Hinge == HingeSide.None ? 1.2 : LidHinge.LeastLid, 10), Hinge = Known(lid.Hinge), Latch = LidLatchDesign.Limited(lid.Latch), Finish = LidFinish.Limited(lid.Finish) with { Overhang = 0, HasSeal = false } };

    static DividerGrid Apply(DividerGrid d) => d with { Columns = Math.Clamp(d.Columns, 1, 12), Rows = Math.Clamp(d.Rows, 1, 12), Thickness = Clamp(d.Thickness, .8, 5), Drop = Clamp(d.Drop, 0, 200) };

    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, Math.Max(minimum, maximum)) : minimum;
    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
}
