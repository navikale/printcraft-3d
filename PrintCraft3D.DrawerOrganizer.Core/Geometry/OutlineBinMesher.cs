using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Builds merged and shaped bins from their outline.</summary>
public sealed class OutlineBinMesher : IBinMesher
{
    readonly PartitionSolids partitions;
    readonly JointFillets fillets;

    public OutlineBinMesher(PartitionSolids partitions, JointFillets fillets) => (this.partitions, this.fillets) = (partitions, fillets);

    public bool CanBuild(Bin bin) => bin.HasOutline;

    public TriangleMesh Build(Bin b, OrganizerProject p)
    {
        var mesh = new TriangleMesh();
        var (outer, inner, outerTop, innerTop) = BinOutlines.Rings(b, p);
        if (outer.Count < 3 || inner.Count < 3) return mesh;
        double wall = b.WallThickness(p), height = Math.Min(b.Height, b.Cells.Max(c => c.Height));

        bool hasLip = (b.IsShaped || b.CompositeLipConfigured) && b.HasLip && b.Lip is LipContour.Inside or LipContour.Outside;
        double lipWidth = hasLip ? b.EffectiveLipWidth(p) : 0, lipBase = height - (hasLip ? Math.Min(b.LipHeight, Math.Max(0, height - p.Floor)) : 0);

        if (p.BaseRing is { } ring)
        {
            // The wall is set back for the ring, and comes out again in a slope.
            double depth = BinRing.DepthIn(wall);
            var low = outer.Select((q, i) => (q.X + (inner[i].X - q.X) * depth / wall, q.Y + (inner[i].Y - q.Y) * depth / wall)).ToList();
            mesh.AddCap(Polygons.RemoveDuplicateVertices(low), 0, true);
            mesh.AddBand(At(low, 0), At(low, ring.Height), false);
            mesh.AddBand(At(low, ring.Height), At(outer, ring.Height + depth), false);
            mesh.AddBand(At(outer, ring.Height + depth), At(outer, lipBase), false);
        }
        else
        {
            mesh.AddCap(Polygons.RemoveDuplicateVertices(outer), 0, true);
            mesh.AddBand(At(outer, 0), At(outer, lipBase), false);
        }
        mesh.AddCap(Polygons.RemoveDuplicateVertices(inner), p.Floor, false);
        mesh.AddBand(At(inner, p.Floor), At(inner, lipBase), true);
        mesh.AddBand(At(outer, lipBase), At(outerTop, height), false);
        mesh.AddBand(At(inner, lipBase), At(innerTop, height), true);
        mesh.AddBand(At(outerTop, height), At(innerTop, height), false);

        partitions.Add(mesh, b, p, wall, inner);
        fillets.Add(mesh, b, p, wall, inner, innerTop, lipBase, b.Lip == LipContour.Inside ? lipWidth : 0);
        return mesh;
    }

    /// <summary>The ring around the bottom of a bin of any outline, in its place. Null for none.</summary>
    public static TriangleMesh? BaseRing(Bin b, OrganizerProject p)
    {
        const double play = .1;
        if (p.BaseRing is not { } ring) return null;
        var outer = Outlines.Clean(BinOutlines.OuterOutline(b, p));
        if (outer.Count < 3 || Outlines.Offset(outer, BinRing.DepthIn(b.WallThickness(p)) - play) is not { Count: >= 3 } inner) return null;
        var mesh = new TriangleMesh();
        Solids.Upright(mesh, outer, new[] { inner }, 0, ring.Height - play);
        return mesh;
    }

    static List<V3> At(Outline outline, double z) => outline.Select(q => new V3(q.X, q.Y, z)).ToList();

    /// <summary>Only the visible floor inside the walls, for previews.</summary>
    public static TriangleMesh BuildFloorSurface(Bin b, OrganizerProject p, double z)
    {
        var mesh = new TriangleMesh();
        mesh.AddCap(Polygons.RemoveDuplicateVertices(BinOutlines.InnerOutline(b, p)), z, false);
        return mesh;
    }
}
