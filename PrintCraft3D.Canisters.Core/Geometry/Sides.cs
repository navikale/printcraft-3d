using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>Where the left and the right side of a body are, for joints with neighbors.</summary>
static class Sides
{
    /// <summary>Distance from the middle to the outside, at a place in front of or behind the middle.</summary>
    /// <param name="side">1 for the right, -1 for the left.</param>
    public static double At(CanisterFrame f, int side, double y)
    {
        double low = 0, high = 2 * (f.Size + f.Length);
        for (int i = 0; i < 40; i++)
        {
            double x = (low + high) / 2;
            if (Math.Sqrt(x * x + y * y) < Body.Outline(f, Math.Atan2(y, side * x), 0, f.CornerRadius)) low = x; else high = x;
        }
        return low;
    }

    /// <summary>The furthest place of a side at a joint.</summary>
    public static double Of(CanisterFrame f, int side) => Enumerable.Range(-6, 13).Max(k => At(f, side, k * SideRail.Half / 6));

    /// <summary>Joints need walls that stand upright, and the same outline all the way up.</summary>
    public static bool AreUpright(CanisterFrame f, CanisterDesign d) => d is { Form: BodyForm.Straight, Lean: 0 } && (d.Twist == 0 || f.Shape == BodyShape.Round);

    /// <summary>How far anything reaches beyond the sides.</summary>
    public static double Overhang(CanisterProject p)
    {
        var f = p.Frame;
        if (f.SideJoint == SideJoint.None) return 0;
        static double Widest(CanisterFrame f, int side) => Enumerable.Range(0, 360).Max(k => Body.Outline(f, k * Math.PI / 180, 0, f.CornerRadius) * Math.Cos(k * Math.PI / 180) * side);
        double wall = p.Canisters.Select(c => (c.Pattern.IsRaised && c.Pattern.Kind != PatternKind.None ? c.Pattern.Depth : 0) + (c.Form == BodyForm.Barrel ? c.FormAmount : 0)).DefaultIfEmpty(0).Max(), result = 0;
        foreach (int side in new[] { 1, -1 })
        {
            result = Math.Max(result, Widest(f, side) + wall - Of(f, side));
            if (!f.IsOpen) foreach (var lid in CanisterModelBuilder.Lids(p).Where(l => l.IsUsed)) result = Math.Max(result, Widest(PartMesher.LidFrame(f, lid), side) + lid.Overhang - Of(f, side));
        }
        return result;
    }

    /// <summary>Distance between the middles of neighbors that are joined. Null if they are not.</summary>
    public static double? Distance(CanisterProject p) => p.Frame.SideJoint != SideJoint.Both || p.Frame.Stacks || !p.Canisters.All(c => AreUpright(p.Frame, c)) ? null
        : Of(p.Frame, 1) + Of(p.Frame, -1) + RailOf(p.Frame, Overhang(p)).Distance;

    /// <summary>The thickness of the wall counts from the deepest place of a pattern.</summary>
    public static SideRail RailOf(CanisterFrame f, double overhang, double? click = null) => new(f.SideLink, overhang, f.Wall) { ClickFrom = click };

    /// <summary>The upper end of a joint.</summary>
    public static double JointEnd(double height) => height - PartMesher.Edge - .2;
    public static double JointEnd(OpenLayout c) => Math.Min(c.Rim(-SideRail.Half), c.Rim(SideRail.Half)) - 1.2;

    /// <summary>Canisters side by side can have different heights, but bumps and dents must meet. Null for a stack.</summary>
    public static double? ClickFrom(CanisterProject p) => p.Frame.SideLink.Kind != SideJointKind.RailClick || p.Frame.SideJoint == SideJoint.None || p.Frame.Stacks || p.Canisters.Count == 0 ? null
        : p.Canisters.Min(c => p.Frame.IsOpen ? JointEnd(new OpenLayout(p.Frame, c)) : JointEnd(c.Height));

    /// <summary>How far a side is flat, from the middle to the front and the back. 0 if it is curved.</summary>
    public static double Flat(CanisterFrame f, int side)
    {
        double x = At(f, side, 0), reach = 0;
        for (double y = .5; At(f, side, y) > x - .02 && At(f, side, -y) > x - .02 && Math.Abs(At(f, side, y) - x) < .02; y += .5) reach = y;
        return reach;
    }

    /// <summary>What does not go with magnets in a flat wall.</summary>
    public static string? FlatObstacle(CanisterProject p) => new[] { 1, -1 }.Any(side => (side > 0 ? p.Frame.SideJoint != SideJoint.LeftOnly : p.Frame.SideJoint != SideJoint.RightOnly) && Flat(p.Frame, side) < SideRail.Half)
        ? "The body is curved or has a corner at the sides. Rectangles have flat sides."
        : p.Canisters.FirstOrDefault(c => Patterns.IsHoles(c.Pattern.Kind)) is { } holes ? $"It would close the holes in the wall of {holes.Name}." : null;

}

public sealed partial class PartMesher
{
    /// <summary>Adds the rail and the groove. False if they are wanted but have no room.</summary>
    /// <param name="key">The loose key at the right side, if there are any.</param>
    /// <param name="highest">The least height of the rim as far as this from the middle.</param>
    bool AddJoints(ref TriangleMesh mesh, CanisterDesign design, Body body, double from, double to, out (PartMesh Placed, TriangleMesh Printed)? key, bool isClosed = true, Func<double, double>? highest = null)
    {
        key = null;
        if (f.SideJoint == SideJoint.None) return true;
        var rail = Sides.RailOf(f, Overhang, ClickFrom);
        double bite = OpenLayout.Skin(f, design) - f.Wall * .4;
        // A canister above a twisted one is turned.
        if (!Sides.AreUpright(f, design) || f.Shape != BodyShape.Round && Math.Abs(body.PhaseAt(0)) > 1e-6) return false;
        foreach (int side in new[] { 1, -1 })
        {
            if (!(side > 0 ? f.SideJoint.HasRight() : f.SideJoint.HasLeft())) continue;
            if (rail.IsFlat)
            {
                double flat = Sides.Flat(f, side), at = Sides.At(f, side, 0), high = Math.Min(to, highest?.Invoke(flat) ?? to);
                if (flat < SideRail.Half || high - from < rail.LeastLength()) return false;
                int text = mesh.Vertices.Count;
                mesh = rail.WithFlatSide(mesh, ref text, from, high, high, false, (-flat, flat), (u, d, s) => new(side * (at + d), -side * u, s), -bite);
                continue;
            }
            double x = Sides.Of(f, side), curve = x - Enumerable.Range(-6, 13).Min(k => Sides.At(f, side, k * SideRail.Half / 6)) + bite;
            if (to - from < rail.LeastLength(curve: curve)) return false;
            var walls = new Dictionary<double, double>();
            V3 Place(double u, double d, double s) => new(side * (x + d), -side * u, s);
            double start = rail.AddTo(mesh, side > 0, from, to, false, Place,
                u => walls.TryGetValue(u, out double wall) ? wall : walls[u] = Sides.At(f, side, -side * u) - x - bite, isClosed);
            if (side > 0 && rail.HasKeys) key = (Finish(rail.Key(start, to, Place)), rail.PrintedKey(start, to));
        }
        return true;
    }

    static PartMesh Finish(TriangleMesh mesh) => new(mesh, mesh.Vertices.Count);

    static Func<double, double> Room(CanisterLayout c) => a => c.Room(a) - .5;
    static Func<double, double> Room(OpenLayout c)
    {
        double low = c.FloorTop + OpenLayout.Bevel, top = c.LowestRim - c.Drop(1);
        return a => Enumerable.Range(0, 9).Min(k => c.Wall(a, low + (top - low) * k / 8)) - .5;
    }
    static Outline BlockOutline(Body body, Func<double, double> room, double into) => Angles(body, 180).Select(a => (Angle: a, Radius: room(a) - into)).Select(q => (q.Radius * Math.Cos(q.Angle), q.Radius * Math.Sin(q.Angle))).ToList();

    /// <summary>The outline of a loose block in one of the canisters.</summary>
    public static Outline BlockOutline(CanisterProject project, int index)
    {
        var frame = project.Frame;
        if (frame.IsOpen)
        {
            var open = new OpenLayout(frame, project.Canisters[index]);
            return BlockOutline(open.Body, Room(open), 0);
        }
        // In a stack, the shape goes on from the canister below.
        var layout = new CanisterLayout(frame, project.Canisters[index], hasSocket: frame.Stacks && index > 0, HingedLids.PhaseOf(project, index), HingedLids.Of(project, index));
        return BlockOutline(layout.Body, Room(layout), 0);
    }

    /// <summary>The loose block in a canister. It goes in through the neck.</summary>
    public PartMesh? Block(CanisterLayout c, List<string> notes) => Block(c.Design, c.Body, Room(c), c.FloorTop + .1, c.InsideTop, notes);

    /// <summary>The loose block in an open container.</summary>
    public PartMesh? Block(OpenLayout c, List<string> notes)
    {
        if (c.Design.Lean > 0 || c.Design.Dividers.IsUsed || c.Design.Inner.Side != InnerSide.None)
        {
            notes.Add(c.Design.Lean > 0 ? "There is no insert, because it cannot be put into leaning walls." : "There is no insert, because dividers or an inner bin are in its way.");
            return null;
        }
        double low = c.FloorTop + OpenLayout.Bevel, top = c.LowestRim - c.Drop(1);
        return Block(c.Design, c.Body, Room(c), c.FloorTop + .1, top, notes);
    }

    PartMesh? Block(CanisterDesign design, Body body, Func<double, double> room, double low, double most, List<string> notes)
    {
        const double soft = 2.2;
        Outline Around(double into) => BlockOutline(body, room, into);
        return InsertBlock.Build(design.Insert, Around(0), low, design.Insert.Height > 0 ? Math.Min(most, low + design.Insert.Height) : most, text, notes, soft, Around) is { } block ? new(block.Mesh, block.TextStart) { Inside = block.Inside } : null;
    }
}
