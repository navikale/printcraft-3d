using PrintCraft3D.Geometry;

namespace PrintCraft3D.StackableBins.Domain;

/// <summary>Keeps every value within what can be built and printed. Where features get in each other's way is up to the layout.</summary>
public static class ProjectLimits
{
    const double MaximumSize = 600;

    public static StackProject Apply(StackProject p)
    {
        var foldOut = p.FoldOut ?? new();
        if (foldOut.IsUsed) p = p with { IsStepped = false, Drawers = (p.Drawers ?? new()) with { IsUsed = false } };
        var frame = Apply(p.Frame ?? new());
        if (foldOut.IsUsed) frame = frame with { Width = Math.Max(frame.Width, 80), Depth = Clamp(frame.Depth, Geometry.FoldOutBox.LeastDepth, 400) };
        var printer = p.Printer ?? new();
        var drawers = p.Drawers ?? new();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var limited = p with
        {
            Name = string.IsNullOrWhiteSpace(p.Name) ? "Untitled" : p.Name.Trim(),
            Frame = frame,
            FoldOut = foldOut with
            {
                LidHold = Known(foldOut.LidHold), Handle = Known(foldOut.Handle), HandleWidth = Clamp(foldOut.HandleWidth, 60, 400), HandleHeight = Clamp(foldOut.HandleHeight, 26, 70), HandleThickness = Clamp(foldOut.HandleThickness, 3, 8),
                SideHandle = Known(foldOut.SideHandle), SideHandleLength = Clamp(foldOut.SideHandleLength, 80, 200), SideHandleReach = Clamp(foldOut.SideHandleReach, 26, 60), SideHandleBar = Clamp(foldOut.SideHandleBar, 5, 14), SideHandleWidth = Clamp(foldOut.SideHandleWidth, 10, 24)
            },
            Drawers = drawers with { Opening = Known(drawers.Opening), Knob = Known(drawers.Knob), RibWidth = drawers.RibWidth < 1 ? 0 : Clamp(drawers.RibWidth, 2, 20), KnobSize = Clamp(drawers.KnobSize, 10, 40), KnobWidth = Clamp(drawers.KnobWidth, 20, 300), Link = SideLink.Limited(drawers.Link),
                Joint = drawers.Joint is StackJoint.Loose or StackJoint.SpringArm or StackJoint.RailClick or StackJoint.Keys or StackJoint.Magnets ? drawers.Joint : StackJoint.Rail, Clearance = Clamp(drawers.Clearance, .2, 2) },
            Step = p.Step < 1 ? 0 : Clamp(p.Step, 5, 300),
            Printer = new() { Width = Clamp(printer.Width, 50, 2000), Depth = Clamp(printer.Depth, 50, 2000), Height = Clamp(printer.Height, 50, 2000) },
            Bins = (p.Bins ?? Array.Empty<BinDesign>()).Where(b => b is not null).Select((b, index) =>
            {
                var bin = Apply(b, frame);
                if (foldOut.IsUsed)
                {
                    var lid = bin.Lid with { Hinge = bin.Lid.Hinge == HingeSide.None ? HingeSide.None : HingeSide.Front };
                    // Levers hook over an edge of this height.
                    if (foldOut.LidHold == TrayLidHold.Levers) lid = lid with { Thickness = Math.Max(lid.Thickness, Geometry.FoldOutBox.LeverLid) };
                    bin = bin with { Height = Math.Max(bin.Height, index == 0 ? Geometry.FoldOutBox.LeastBase(frame.Depth) : Geometry.FoldOutBox.LeastTray), Lid = lid };
                }
                if ((foldOut.IsUsed || drawers.IsUsed) && bin.Lid.Style == LidStyle.Flip) bin = bin with { Lid = bin.Lid with { Style = LidStyle.Flat } };
                if (drawers.IsUsed) bin = bin with { Height = Math.Max(bin.Height, 30) };
                // Exported files are named after the bins, so names must differ.
                var (name, stem) = (bin.Name, bin.Name.TrimEnd("0123456789".ToCharArray()).TrimEnd());
                for (int i = 2; !used.Add(name); i++) name = $"{(stem.Length > 0 ? stem : bin.Name)} {i}";
                return bin with { Name = name };
            }).ToArray()
        };
        // Where partitions can be depends on the depth of their bin, and that on the other bins.
        var frames = Geometry.SteppedStack.Frames(limited);
        return limited with { Bins = limited.Bins.Select((b, i) => b with { Partitions = b.Partitions.Select(q => Apply(q, frames[i], b.Height)).ToArray() }).ToArray() };
    }

    static StackFrame Apply(StackFrame f)
    {
        double width = Clamp(f.Width, 40, MaximumSize), depth = Clamp(f.Depth, 40, MaximumSize), shorter = Math.Min(width, depth);
        double wall = Clamp(f.Wall, .8, 4), clearance = Clamp(f.Clearance, .1, 1), foot = Clamp(f.FootHeight, 2, 12);
        return f with
        {
            Width = width, Depth = depth, Wall = wall, Clearance = clearance, FootHeight = foot,
            // Smaller corners would be cut away by the foot.
            CornerRadius = Clamp(f.CornerRadius, wall + clearance + .5, shorter * .3),
            Floor = Clamp(f.Floor, .6, foot),
            LipWidth = f.LipWidth < .2 ? 0 : Clamp(f.LipWidth, .4, 4),
            LipHeight = Clamp(f.LipHeight, 1, 10),
            Latches = Known(f.Latches),
            LatchKind = Known(f.LatchKind),
            SideJoint = Known(f.SideJoint), SideLink = SideLink.Limited(f.SideLink),
            LatchesPerSide = Math.Clamp(f.LatchesPerSide, 1, 4),
            LatchWidth = Clamp(f.LatchWidth, f.LatchKind is LatchKind.SwingLever or LatchKind.Pin ? 14 : 8, 60)
        };
    }

    static BinDesign Apply(BinDesign b, StackFrame f)
    {
        double height = Clamp(b.Height, f.FootHeight + f.LipWidth + f.LipHeight + 3 * f.Wall + 8, MaximumSize);
        var (perforation, label, slots, ribs, lid) = (b.Perforation ?? new(), b.Label ?? new(), b.Slots ?? new(), b.Ribs ?? new(), b.Lid ?? new());
        var (front, knob) = (b.Front ?? new(), b.Knob ?? new());
        return b with
        {
            Name = string.IsNullOrWhiteSpace(b.Name) ? "Bin" : b.Name.Trim(),
            Height = height,
            Openings = (b.Openings ?? Array.Empty<Opening>()).Where(o => o is not null).Select(o => o with
            {
                Wall = SingleWall(o.Wall), Shape = Known(o.Shape), Width = Clamp(o.Width, 5, MaximumSize), Height = Clamp(o.Height, 5, MaximumSize),
                Bottom = Clamp(o.Bottom, 0, height), Offset = Clamp(o.Offset, -MaximumSize, MaximumSize)
            }).ToArray(),
            Front = front with { Height = Clamp(front.Height, 0, height), Reach = Clamp(front.Reach, 0, MaximumSize), Extension = Clamp(front.Extension, 0, 100) },
            Knob = knob with { Kind = knob.Kind != DrawerKnob.Notch && Enum.IsDefined(knob.Kind) ? knob.Kind : DrawerKnob.None, Size = Clamp(knob.Size, 10, 40), Width = Clamp(knob.Width, 20, 300), Middle = Clamp(knob.Middle, 0, height) },
            Perforation = perforation with { Walls = perforation.Walls & Walls.All, Pattern = Known(perforation.Pattern), Size = Clamp(perforation.Size, 2, 30), Web = Clamp(perforation.Web, .8, 30) },
            Pattern = WallRelief.Limited(b.Pattern, 1.5),
            Label = label with { Style = Known(label.Style), Wall = SingleWall(label.Wall), Text = label.Text ?? "", Width = Clamp(label.Width, 15, MaximumSize), Height = Clamp(label.Height, 6, 80) },
            Partitions = (b.Partitions ?? Array.Empty<Partition>()).Where(q => q is not null).ToArray(),
            Slots = slots with
            {
                Layout = Known(slots.Layout), Pitch = Clamp(slots.Pitch, 8, 200), DividerThickness = Clamp(slots.DividerThickness, .8, 4),
                Dividers = Math.Clamp(slots.Dividers, 0, 30), DividerHeight = Clamp(slots.DividerHeight, 0, height)
            },
            Insert = InsertDesign.Limited(b.Insert),
            Ribs = ribs with { PerWall = Math.Clamp(ribs.PerWall, 0, 20), Width = Clamp(ribs.Width, 1.2, 20), Depth = Clamp(ribs.Depth, .6, 6) },
            Hooks = HookDesign.Limited(b.Hooks),
            Lid = lid with { Flip = FlipDesign.Limited(lid.Flip), Finish = LidFinish.Limited(lid.Finish), HingedFinish = LidFinish.Limited(lid.HingedFinish) with { Overhang = 0, HasSeal = false }, Style = Known(lid.Style), Hinge = Known(lid.Hinge), Latch = LidLatchDesign.Limited(lid.Latch), Thickness = Clamp(lid.Thickness, Known(lid.Hinge) != HingeSide.None && lid.Style == LidStyle.Flat ? LidHinge.LeastLid : .8, 10), HingedThickness = Clamp(lid.HingedThickness ?? lid.Thickness, 1.2, 3), IsHingedVented = lid.IsHingedVented ?? lid.IsVented },
            ScoopRadius = b.ScoopRadius < 1 ? 0 : Clamp(b.ScoopRadius, 1, 150)
        };
    }

    /// <summary>The places a partition can have. They meet the straight part of a wall, not its rounded corner.</summary>
    internal static (double Least, double Most) Range(Partition q, StackFrame f)
    {
        double margin = f.CornerRadius - f.Wall + q.Thickness / 2;
        return (margin, (q.Run == Run.FrontToBack ? f.Width : f.Depth) - 2 * f.Wall - margin);
    }

    static Partition Apply(Partition q, StackFrame f, double height)
    {
        double thickness = Clamp(q.Thickness, .8, 10), across = q.Run == Run.FrontToBack ? f.Width : f.Depth;
        // Partitions meet the straight part of a wall, not its rounded corner.
        double margin = f.CornerRadius - f.Wall + thickness / 2;
        return q with { Run = Known(q.Run), Thickness = thickness, Height = Clamp(q.Height, 0, height), Position = Clamp(q.Position, margin, across - 2 * f.Wall - margin) };
    }

    static double Clamp(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, Math.Max(minimum, maximum)) : minimum;
    static T Known<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
    static Walls SingleWall(Walls wall) => wall is Walls.Right or Walls.Back or Walls.Left ? wall : Walls.Front;
}
