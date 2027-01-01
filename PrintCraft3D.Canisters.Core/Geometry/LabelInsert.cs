using PrintCraft3D.Geometry;

namespace PrintCraft3D.Canisters.Geometry;

/// <summary>Where the holder of a label plate is. It stands upright, and follows the wall or is flat.</summary>
/// <param name="Plate">The plate, as (to the right, up).</param>
/// <param name="Around">All of the place that the holder takes up.</param>
/// <param name="At">A place on the holder: to the right, up, and out of its back.</param>
/// <param name="Behind">Distance of the wall behind a place on the holder, given as (to the right, up).</param>
public sealed record PlateSpot(Rect2 Plate, Rect2 Around, Func<double, double, double, V3> At, Func<double, double, double> Behind, bool IsBent);

/// <param name="Inserted">In its holder.</param>
/// <param name="Up">How far it is moved to be out of the holder.</param>
public sealed record LabelPlate(PartMesh Inserted, TriangleMesh Printed, double Up);

public sealed partial class PartMesher
{
    /// <summary>A holder that stands out more from a curved wall would look like a shelf.</summary>
    const double DeepestHolder = 14;

    /// <summary>The place for a holder that is closest to the wanted one. Null if there is no room even for a small one.</summary>
    WallLabel? PlaceHolder(CanisterDesign design, Body body, double low, double high, double top)
    {
        var (wide, tall) = design.IsLabelUpright ? (design.LabelHeight, design.LabelWidth) : (design.LabelWidth, design.LabelHeight);
        bool isFlat = f.Shape is BodyShape.Rectangle or BodyShape.Polygon;
        double flat = FlatWidth(f), room = flat;
        // Around the corners or the curve, but not as far as a joint at the sides
        if (!design.IsLabelStraight && !(f.SideJoint != SideJoint.None && f.SideLink.HasFlatWall) && (!isFlat || f.CornerRadius >= 4)) room = Math.Max(flat, body.Length * .45 - (f.SideJoint == SideJoint.None ? 0 : 2 * SideRail.Half));
        double raised = design.Pattern is { IsRaised: true, Kind: not PatternKind.None } p && !Patterns.IsHoles(p.Kind) ? p.Depth : 0;
        for (double scale = 1; ; scale *= .85)
        {
            double width = Math.Max(LabelHolder.LeastWidth, Math.Min(wide * scale, room - 2 * LabelHolder.Beside)), height = Math.Max(LabelHolder.LeastHeight, Math.Min(tall * scale, high - low - LabelHolder.Below));
            // Sideways on a flat front, and around a round one
            double free = isFlat ? Math.Max(0, (flat - width) / 2 - LabelHolder.Beside) : body.Length * .2, across = Math.Clamp(design.LabelAcross, -free, free);
            double direction = isFlat ? Body.Front : body.AngleAt(across), least = low + LabelHolder.Below, most = high - height, wanted = Math.Clamp((least + most) / 2 + design.LabelUp, least, Math.Max(least, most));
            for (double offset = 0; most >= least && offset <= most - least; offset += 2)
                foreach (double y in offset == 0 ? new[] { wanted } : new[] { wanted + offset, wanted - offset })
                    if (y >= least && y <= most && Fit(new(isFlat ? across - width / 2 : -width / 2, y, width, height), direction) is { } label) return label;
            if (width <= LabelHolder.LeastWidth && height <= LabelHolder.LeastHeight) return null;
        }

        WallLabel? Fit(Rect2 plate, double direction)
        {
            // The plate also has to get in from above.
            double above = Math.Min(top, plate.Bottom + plate.Height);
            return Place(body, design, plate, LabelHolder.Around(plate), direction, low, above, raised, isBent: !design.IsLabelStraight) is { } spot ? new(new(), TakenBy(body, spot, low), true, spot) : null;
        }
    }

    static double FlatWidth(CanisterFrame f) => f.Shape switch { BodyShape.Polygon => (f.Size - 2 * f.CornerRadius) * Math.Tan(Math.PI / f.Sides), BodyShape.Rectangle => f.Length - 2 * f.CornerRadius, _ => f.Size } - 1;

    /// <summary>Stands something on the wall. Null if it would stand out too far.</summary>
    /// <param name="around">All of the place it takes up.</param>
    /// <param name="above">Height up to which the wall is not in the way of what slides in.</param>
    /// <param name="raised">Height of the pattern above the holder.</param>
    static PlateSpot? Place(Body body, CanisterDesign design, Rect2 plate, Rect2 around, double direction, double low, double above, double raised, bool isBent)
    {
        const double gap = .4;
        PlateSpot spot;
        if (isBent)
        {
            IEnumerable<(double, double)> Points(double from, double to, double more) => Enumerable.Range(0, 5).Select(k => from + (to - from) * k / 4).SelectMany(z =>
            {
                double lean = OpenLayout.LeanAt(design, z);
                return Enumerable.Range(0, 720).Select(i => i * Math.PI / 360).Select(a => (Angle: a, Radius: body.Radius(a, z) + more)).Select(q => (q.Radius * Math.Cos(q.Angle), q.Radius * Math.Sin(q.Angle) - lean));
            });
            var curve = new WallCurve(Points(around.Y, around.Bottom, 0).Concat(above > around.Bottom ? Points(around.Bottom, above, raised) : Array.Empty<(double, double)>()), gap, (0, -OpenLayout.LeanAt(design, around.Y + around.Height / 2)), direction);
            V3 At(double u, double z, double h)
            {
                var (x, y) = curve.At(u, h);
                return new(x, y, z);
            }
            double deepest = Math.Min(DeepestHolder + 4, body.Radius(direction, around.Y) * .8);
            spot = new(plate, around, At, (u, z) =>
            {
                double from = 0, to = deepest, lean = OpenLayout.LeanAt(design, z);
                for (int i = 0; i < 24; i++)
                {
                    double at = (from + to) / 2;
                    var (x, y) = curve.At(u, -at);
                    y += lean;
                    double r = body.Radius(Math.Atan2(y, x), z);
                    if (x * x + y * y > r * r) from = at; else to = at;
                }
                return from;
            }, !curve.IsStraight(around.X, around.Right));
        }
        else
        {
            var across = Enumerable.Range(0, 9).Select(i => around.X + around.Width * i / 8).ToArray();
            double Farthest(double from, double to) => Enumerable.Range(0, 5).Max(k => across.Max(u => Distance(body, design, direction, u, from + (to - from) * k / 4)));
            double reach = Math.Max(Farthest(around.Y, around.Bottom), above > plate.Bottom ? Farthest(plate.Bottom, above) + raised : 0) + gap;
            var (sin, cos) = Math.SinCos(direction);
            spot = new(plate, around, (u, z, h) => new((reach + h) * cos - u * sin, (reach + h) * sin + u * cos, z), (u, z) => reach - Distance(body, design, direction, u, z), false);
        }
        double depth = DepthOf(spot);
        return depth > DeepestHolder || around.Y - depth < low ? null : spot;
    }

    /// <summary>How deep the holder is at its lower edge, and so how far its slope reaches below it.</summary>
    static double DepthOf(PlateSpot spot)
    {
        double Deepest(double z) => Enumerable.Range(0, 9).Max(i => spot.Behind(spot.Around.X + spot.Around.Width * i / 8, z));
        return Deepest(Math.Max(0, spot.Around.Y - Deepest(spot.Around.Y)));
    }

    /// <summary>The place that a holder takes up on the wall, as (way around from the middle, height).</summary>
    static Rect2 TakenBy(Body body, PlateSpot spot, double low)
    {
        var (around, depth) = (spot.Around, DepthOf(spot));
        var ways = new[] { around.X, around.Right }.Select(u => spot.At(u, 0, -spot.Behind(u, around.Y))).Select(v => body.FromFront(Math.Atan2(v.Y, v.X))).ToArray();
        return new(ways.Min(), around.Y - depth, ways.Max() - ways.Min(), around.Height + depth);
    }

    /// <summary>Puts letters on a flat pad. Null if the wall is flat there anyway, or if there is no room for a pad.</summary>
    WallLabel? PlacePad(CanisterDesign design, Body body, List<Outline> letters, Rect2 bounds, double low, double high)
    {
        const double margin = 1.5;
        bool isFlat = f.Shape is BodyShape.Rectangle or BodyShape.Polygon;
        double middle = bounds.X + bounds.Width / 2, direction = isFlat ? Body.Front : body.AngleAt(middle), sloped = design.LabelStyle == LabelStyle.Engraved ? design.LabelDepth : 0;
        for (double scale = 1; scale * bounds.Height >= 3; scale *= .85)
        {
            double width = bounds.Width * scale, height = bounds.Height * scale, x = (isFlat ? middle : 0) - width / 2;
            // Its slope needs room below.
            for (double y = bounds.Y + (bounds.Height - height) / 2; y <= high - height + 1e-6; y += 1)
            {
                var plate = new Rect2(x, y, width, height);
                var around = new Rect2(x - margin, y - margin - sloped, width + 2 * margin, height + 2 * margin + sloped);
                if (Place(body, design, plate, around, direction, low - 2, 0, 0, isBent: false) is not { } spot) continue;
                if (scale == 1 && DepthOf(spot) < .5 && spot.Behind(around.X, around.Bottom) < .5 && spot.Behind(around.Right, around.Bottom) < .5) return null;
                return new(letters.ConvertAll(o => o.ConvertAll(q => (x + (q.X - bounds.X) * scale, y + (q.Y - bounds.Y) * scale))), TakenBy(body, spot, low), true, spot);
            }
        }
        return null;
    }

    /// <summary>Distance of the wall from the middle, in a direction and beside it.</summary>
    static double Distance(Body body, CanisterDesign design, double direction, double u, double z)
    {
        double lean = OpenLayout.LeanAt(design, z), cos = Math.Cos(direction), sin = Math.Sin(direction), from = Math.Max(0, -sin * lean), to = from + 400;
        for (int i = 0; i < 26; i++)
        {
            double at = (from + to) / 2, x = at * cos - u * sin, y = at * sin + u * cos + lean, r = body.Radius(Math.Atan2(y, x), z);
            if (x * x + y * y < r * r) from = at; else to = at;
        }
        return from;
    }

    /// <summary>Fills the room between a holder and the wall. The underside is sloped by 45°.</summary>
    void AddBacking(TriangleMesh mesh, PlateSpot spot)
    {
        var around = spot.Around;
        double within = Math.Min(1, f.Wall / 2);
        int columns = Math.Max(9, (int)(around.Width / (spot.IsBent ? LabelHolder.Piece : 1.5))), rows = Math.Max(6, (int)(around.Height / 3));
        var under = Enumerable.Range(0, columns).Select(i => around.X + around.Width * i / (columns - 1)).Select(u =>
        {
            double depth = spot.Behind(u, around.Y);
            for (int k = 0; k < 4; k++) depth = spot.Behind(u, Math.Max(0, around.Y - depth));
            return (U: u, Z: around.Y - depth);
        }).ToArray();
        GridSolid.Slab(mesh, columns, rows, (side, i, j) =>
        {
            var (u, low) = under[i];
            double share = (double)j / (rows - 1), z = (side < 0 ? low : around.Y) * (1 - share) + around.Bottom * share;
            return spot.At(u, z, side < 0 ? -spot.Behind(u, z) - within : 0);
        });
    }

    LabelPlate LabelPlate(CanisterDesign design, PlateSpot spot)
    {
        var plate = LabelHolder.Plate(spot.Plate, text.Outline(design.LabelText), design.IsLabelUpright, out int textStart, spot.IsBent);
        var inserted = LabelHolder.Inserted(plate, spot.At);
        return new(new(inserted, textStart), spot.IsBent ? LabelHolder.Standing(inserted) : plate, spot.Plate.Height + 8);
    }
}
