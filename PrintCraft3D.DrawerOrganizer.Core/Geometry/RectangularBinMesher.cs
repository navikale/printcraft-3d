using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds a bin with a rounded-rectangle footprint.</summary>
public sealed class RectangularBinMesher : IBinMesher
{
    const int ArcSegments = 12;
    readonly PartitionSolids partitions;
    readonly JointFillets fillets;

    public RectangularBinMesher(PartitionSolids partitions, JointFillets fillets) => (this.partitions, this.fillets) = (partitions, fillets);

    public bool CanBuild(Bin bin) => !bin.IsComposite;

    public TriangleMesh Build(Bin b, OrganizerProject p)
    {
        var mesh = new TriangleMesh();
        double wall = b.WallThickness(p), radius = BinOutlines.CornerRadius(b, p), lip = b.EffectiveLipWidth(p);
        bool inside = b.HasLip && b.Lip == LipContour.Inside, outside = b.HasLip && b.Lip == LipContour.Outside;
        double lipBase = b.Height - (inside || outside ? Math.Min(b.LipHeight, Math.Max(0, b.Height - p.Floor)) : 0);

        double Reach(bool active, LipWalls side) => active && b.LipWalls.HasFlag(side) ? lip : 0;
        List<V3> Ring(double inset, double z) => RingAt(b, radius, inset, inset, inset, inset, z);
        var outerBottom = Ring(0, 0);
        var innerFloor = Ring(wall, p.Floor);
        var outerBase = Ring(0, lipBase);
        var innerBase = Ring(wall, lipBase);
        // The lip is a stepped contour in the upper band. Its top stays at the
        // nominal bin height, so no selected wall rises above the others.
        var outerTop = RingAt(b, radius, -Reach(outside, LipWalls.Left), -Reach(outside, LipWalls.Right), -Reach(outside, LipWalls.Front), -Reach(outside, LipWalls.Back), b.Height);
        var innerTop = RingAt(b, radius, wall + Reach(inside, LipWalls.Left), wall + Reach(inside, LipWalls.Right), wall + Reach(inside, LipWalls.Front), wall + Reach(inside, LipWalls.Back), b.Height);

        V3 bottomCenter = new(b.X + b.Width / 2, b.Y + b.Depth / 2, 0), floorCenter = bottomCenter with { Z = p.Floor };
        if (p.BaseRing is { } ring)
        {
            // The wall is set back for the ring, and comes out again in a slope.
            double depth = BinRing.DepthIn(wall);
            outerBottom = Ring(depth, 0);
            mesh.AddBand(outerBottom, Ring(depth, ring.Height), false);
            mesh.AddBand(Ring(depth, ring.Height), Ring(0, ring.Height + depth), false);
            mesh.AddBand(Ring(0, ring.Height + depth), outerBase, false);
        }
        else mesh.AddBand(outerBottom, outerBase, false);
        for (int i = 0; i < outerBottom.Count; i++)
        {
            int j = (i + 1) % outerBottom.Count;
            mesh.Add(bottomCenter, outerBottom[j], outerBottom[i]);
            mesh.Add(floorCenter, innerFloor[i], innerFloor[j]);
        }
        mesh.AddBand(innerFloor, innerBase, true);
        mesh.AddBand(outerBase, outerTop, false);
        mesh.AddBand(innerBase, innerTop, true);
        mesh.AddBand(innerTop, outerTop, true);

        var floorOutline = Flat(innerFloor);
        partitions.Add(mesh, b, p, wall, floorOutline);
        fillets.Add(mesh, b, p, wall, floorOutline, Flat(innerTop), lipBase, inside ? lip : 0);
        return mesh;
    }

    static Outline Flat(List<V3> ring) => ring.Select(q => (q.X, q.Y)).ToList();

    /// <summary>A counter-clockwise ring of points, inset from each side of the bin by its own distance.</summary>
    static List<V3> RingAt(Bin b, double radius, double left, double right, double front, double back, double z)
    {
        double x0 = left, x1 = b.Width - right, y0 = front, y1 = b.Depth - back, w = Math.Max(.2, x1 - x0), d = Math.Max(.2, y1 - y0);
        double Corner(double a, double c) => Math.Clamp(radius - Math.Max(a, c), .05, Math.Min(w, d) * .45);
        double rb = Corner(right, back), lb = Corner(left, back), lf = Corner(left, front), rf = Corner(right, front);
        var arcs = new[] { (X: x1 - rb, Y: y1 - rb, Start: 0.0, R: rb), (X: x0 + lb, Y: y1 - lb, Start: 90.0, R: lb), (X: x0 + lf, Y: y0 + lf, Start: 180.0, R: lf), (X: x1 - rf, Y: y0 + rf, Start: 270.0, R: rf) };
        var points = new List<V3>(arcs.Length * ArcSegments);
        foreach (var arc in arcs)
            for (int k = 0; k < ArcSegments; k++)
            {
                double a = (arc.Start + 90.0 * k / ArcSegments) * Math.PI / 180;
                points.Add(new(b.X + arc.X + arc.R * Math.Cos(a), b.Y + arc.Y + arc.R * Math.Sin(a), z));
            }
        return points;
    }
}
