using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Geometry;

/// <summary>Hooks at the back of a bin, such as over the wall of the drawer or of a larger box.</summary>
public sealed record BinHooks(WallHook Shape, double[] Places, V3 At)
{
    Func<double, double, double, V3> Place => LidHinge.Place(HingeSide.Back, At);

    /// <summary>The hooks that are set for a bin. Null for none, or if something is in their way.</summary>
    public static BinHooks? Of(Bin b, OrganizerProject p) => b.Hooks is { Kind: not HookKind.None } && Conflicts.Hooks(b, p) is null ? Find(b, p) : null;

    /// <summary>The hooks of a rectangular bin, no matter what is in their way.</summary>
    internal static BinHooks Find(Bin b, OrganizerProject p)
    {
        // They begin below a lip that stands out.
        double down = b.HasLip && b.Lip == LipContour.Outside && b.LipWalls.HasFlag(LipWalls.Back) ? b.LipHeight + .1 : .1;
        double wall = b.WallThickness(p), straight = b.Width - 2 * BinOutlines.CornerRadius(b, p);
        double Lip(LipWalls side) => b.HasLip && b.Lip == LipContour.Outside && b.LipWalls.HasFlag(side) ? b.EffectiveLipWidth(p) : 0;
        double low = p.BaseRing is { } ring ? ring.Height + BinRing.DepthIn(wall) + 1 : 1;
        var shape = new WallHook(b.Hooks ?? new(), wall) { Room = new(straight, b.Width / 2 + Math.Max(Lip(LipWalls.Left), Lip(LipWalls.Right)), down, Lip(LipWalls.Back), b.Height - down - low) };
        return new(shape, shape.Places(straight), new(b.X + b.Width / 2, b.Y + b.Depth, b.Height - down));
    }

    /// <summary>What the hooks take up behind the bin, seen from above.</summary>
    internal IEnumerable<Rect2> Behind => Places.SelectMany(u => new[] { Area(u, Shape.Half, .05), Area(u, Shape.HalfOut, Math.Max(.05, Shape.HalfOut > Shape.Half ? Shape.Start : 0)) });
    Rect2 Area(double u, double half, double from) => new(At.X + u - half, At.Y + from, 2 * half, Shape.Reach - from);

    public void AddTo(TriangleMesh mesh) { foreach (double u in Places) Shape.AddToWall(mesh, Place, u); }
    /// <summary>The loose hooks in their places. None for fixed ones.</summary>
    public IEnumerable<TriangleMesh> Loose() => Places.Select(u => Shape.Loose(Place, u)).OfType<TriangleMesh>();
}
