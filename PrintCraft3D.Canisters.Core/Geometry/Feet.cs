using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>Where the feet of an open container are, and how they hold on to its floor.</summary>
public static class Feet
{
    /// <summary>Measures of the peg, and of a countersunk 4 mm screw.</summary>
    public const double PegLength = 3, SocketDepth = 3.2, PegPlay = .15, ScrewHole = 4.5, ScrewHead = 8.8, PilotHole = 3.3;

    public static bool IsPrinted(FootDesign f) => f.Count > 0 && f.Mount != FootMount.Bought;
    /// <summary>How far printed feet lift the container.</summary>
    public static double Rise(FootDesign f) => IsPrinted(f) ? f.Height : 0;
    /// <summary>The thinnest floor that holds a socket or the head of a screw.</summary>
    public static double LeastFloor(FootDesign f) => f.Count == 0 ? 0 : f.Mount == FootMount.Peg ? SocketDepth + 1.2 : 3.2;
    public static double Socket(FootDesign f) => Math.Clamp(f.Width / 2, 4, 12);
    public static double Pilot(FootDesign f) => Math.Min(f.Height - 2, 14);
    /// <summary>The longest common screw that does not reach the end of its hole.</summary>
    public static int ScrewLength(FootDesign f, double floor) => new[] { 8, 10, 12, 16 }.Last(l => l == 8 || l <= floor + Pilot(f));

    /// <summary>The middles of the feet. Rectangles have them at the corners, and pairs of more along the longer sides.</summary>
    public static IReadOnlyList<(double X, double Y)> Places(CanisterFrame frame, CanisterDesign design)
    {
        var feet = design.Feet;
        if (feet.Count == 0) return Array.Empty<(double, double)>();
        double inset = OpenLayout.OuterEdge + feet.Inset + feet.Width / 2, skin = OpenLayout.Skin(frame, design);
        if (feet.Mount == FootMount.Peg) inset = Math.Max(inset, skin - frame.Wall + Socket(feet) / 2 + 1);
        else
        {
            // The head of a screw needs a flat place on the inside, where a waisted body is narrower already.
            var upright = new Body(frame, design with { Twist = 0 });
            double narrower = Math.Max(0, upright.Radius(0, 0) - upright.Radius(0, Math.Max(frame.Floor, LeastFloor(feet))));
            inset = Math.Max(inset, skin + narrower + OpenLayout.Bevel + ScrewHead / 2 + .6);
        }
        if (frame.Shape != BodyShape.Rectangle)
        {
            var body = new Body(frame with { Size = frame.Size - (frame.Shape == BodyShape.Fluted ? 2 * frame.FluteDepth : 0), FluteDepth = frame.Shape == BodyShape.Fluted ? 0 : frame.FluteDepth });
            return Enumerable.Range(0, feet.Count).Select(k => Body.Front + (k + .5) * 2 * Math.PI / feet.Count).Select(a => (R: body.Inset(a, 0, inset), A: a)).Select(q => (q.R * Math.Cos(q.A), q.R * Math.Sin(q.A))).ToList();
        }
        // Halfway around the rounding of a corner
        double around = Math.Max(0, frame.CornerRadius - inset), back = Math.Max(inset, frame.CornerRadius) - around * Math.Sqrt(.5), x = frame.Length / 2 - back, y = frame.Size / 2 - back;
        int along = feet.Count / 2;
        return Enumerable.Range(0, feet.Count).Select(k => (Share: 2.0 * (k % along) / (along - 1) - 1, Side: k < along ? -1 : 1)).Select(q => frame.Length >= frame.Size ? (q.Share * x, q.Side * y) : (q.Side * x, q.Share * y)).ToList();
    }

    /// <summary>Makes feet smaller, or fewer, until they have room below the container.</summary>
    public static FootDesign Fitted(CanisterFrame frame, CanisterDesign design)
    {
        const double least = 8;
        var wanted = design.Feet;
        bool isRectangle = frame.Shape == BodyShape.Rectangle;
        var body = new Body(frame);
        var edge = Enumerable.Range(0, 180).Select(i => i * Math.PI / 90).Select(a => (X: body.Radius(a, 0) * Math.Cos(a), Y: body.Radius(a, 0) * Math.Sin(a))).ToList();
        for (int count = isRectangle ? wanted.Count / 2 * 2 : wanted.Count; count >= (isRectangle ? 4 : 3); count -= isRectangle ? 2 : 1)
            for (var feet = wanted with { Count = count }; ; feet = feet with { Width = Math.Max(least, feet.Width * .93), Inset = feet.Inset < .2 ? 0 : feet.Inset * .9 })
            {
                if (HaveRoom(feet)) return feet;
                if (feet.Width <= least && feet.Inset == 0) break;
            }
        return wanted with { Count = 0 };

        bool HaveRoom(FootDesign feet)
        {
            var places = Places(frame, design with { Feet = feet });
            if (feet.Mount != FootMount.Peg)
            {
                var layout = new OpenLayout(frame, design with { Feet = feet });
                if (edge.Select((_, i) => i * Math.PI / 90).Select(a => (R: layout.Inside(a, layout.FloorTop), A: a)).Any(q => places.Any(p => Distance((q.R * Math.Cos(q.A), q.R * Math.Sin(q.A)), p) < ScrewHead / 2 + .3))) return false;
            }
            double apart = Math.Max(feet.Width + 1, ScrewHead + 1);
            for (int i = 0; i < places.Count; i++)
            {
                var p = places[i];
                if (edge.Any(e => Distance(e, p) < feet.Width / 2 + .3)) return false;
                // On the far side of the middle, a foot would have changed places with another one.
                if (p.X * p.X + p.Y * p.Y < apart * apart / 4) return false;
                for (int k = 0; k < i; k++) if (Distance(places[k], p) < apart) return false;
            }
            return true;
        }
        static double Distance((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>What is left out of the floor for one foot, as radius and height from the underside up.</summary>
    internal static IReadOnlyList<(double Radius, double Z)> Opening(FootDesign f, double from, double to) => f.Mount == FootMount.Peg
        ? new[] { (Socket(f) / 2, from), (Socket(f) / 2, from + SocketDepth) }
        : new[] { (ScrewHole / 2, from), (ScrewHole / 2, to - (ScrewHead - ScrewHole) / 2), (ScrewHead / 2, to) };

    /// <summary>One foot, standing around the origin as it is printed.</summary>
    internal static PartMesh Mesh(FootDesign f)
    {
        const double edge = .6;
        double top = f.Width / 2, bottom = top - f.Taper, h = f.Height, peg = Socket(f) / 2 - PegPlay;
        var profile = new List<(double, double)> { (bottom - edge, 0), (bottom, edge), (top, h) };
        profile.AddRange(f.Mount == FootMount.Peg ? new[] { (peg, h), (peg, h + PegLength - edge), (peg - edge, h + PegLength) } : new[] { (PilotHole / 2, h), (PilotHole / 2, h - Pilot(f)) });
        var mesh = new TriangleMesh();
        Solids.Lathe(mesh, profile, (x, y, z) => new(x, y, z), 72);
        return new(mesh, mesh.Vertices.Count);
    }
}
