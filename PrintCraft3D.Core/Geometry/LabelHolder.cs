namespace PrintCraft3D.Geometry;

/// <summary>
/// A frame on a wall for a plate with a text, which slides in from above. Places are given as (to the right, up, out of the
/// wall), as seen from the front. The underside is sloped, so the frame prints without support.
/// </summary>
public static class LabelHolder
{
    public const double Play = .3, Thickness = 1.6, Slot = Thickness + .4, Front = 1.2, Side = 1.6, Cover = 1.8;
    /// <summary>How far the holder stands out, and how much it needs beside and below the plate.</summary>
    public const double Reach = Slot + Front, Beside = Play + Side, Below = Reach + 1;
    public const double LeastWidth = 12, LeastHeight = 6, TextHeight = .6;
    const double Overlap = .3;

    /// <summary>Length of the pieces of what follows a curved wall.</summary>
    public const double Piece = 1.2;
    static int Pieces(double width, bool isBent) => isBent ? Math.Max(1, (int)Math.Ceiling(width / Piece)) : 1;

    /// <summary>The whole place that a holder takes up around its plate.</summary>
    public static Rect2 Around(Rect2 plate) => new(plate.X - Beside, plate.Y - Below, plate.Width + 2 * Beside, plate.Height + Below);

    /// <param name="isBent">The place follows a curve.</param>
    public static void AddTo(TriangleMesh mesh, Rect2 plate, Func<double, double, double, V3> place, bool isBent = false)
    {
        double low = plate.Y, middle = plate.X + plate.Width / 2, inside = plate.Width / 2 + Play, outside = inside + Side;
        Solids.Sweep(mesh, new() { (low, -Overlap), (low, Reach), (low - 1, Reach), (low - Below, 0), (low - Below, -Overlap) }, (z, h, u) => place(u, z, h), middle - outside, middle + outside, Pieces(2 * outside, isBent));
        foreach (int side in new[] { -1, 1 })
            Solids.Prism(mesh, new Outline { (-Overlap, outside), (-Overlap, inside), (Slot, inside), (Slot, inside - Cover), (Reach, inside - Cover), (Reach, outside) }.ConvertAll(q => (q.X, middle + side * q.Y)), null,
                (h, u, z) => place(u, z, h), low - .5, plate.Bottom);
    }

    /// <summary>The plate, lying flat with its text on top.</summary>
    /// <param name="textStart">First vertex of the lettering.</param>
    /// <param name="isUpright">Turns the text, so it reads from the bottom to the top.</param>
    public static TriangleMesh Plate(Rect2 plate, IReadOnlyList<Outline> letters, bool isUpright, out int textStart, bool isBent = false)
    {
        var mesh = new TriangleMesh();
        static V3 Flat(double u, double z, double h) => new(u, z, h);
        Solids.Sweep(mesh, Outlines.Rectangle(new(plate.Y, 0, plate.Height, Thickness)), (z, h, u) => Flat(u, z, h), plate.X, plate.Right, Pieces(plate.Width, isBent));
        textStart = mesh.Vertices.Count;
        if (isUpright) letters = letters.Select(o => o.ConvertAll(q => (-q.Y, q.X))).ToList();
        // The sides stay free for the holder.
        double beside = Cover + .7;
        foreach (var (outline, holes) in Lettering.Grouped(Lettering.Fitted(letters, new(plate.X + beside, plate.Y + 1.2, plate.Width - 2 * beside, plate.Height - 2.4)), isBent ? Piece : double.MaxValue))
            Solids.Prism(mesh, outline, holes, Flat, Thickness - .2, Thickness + TextHeight);
        return mesh;
    }

    /// <summary>A curved plate as it is printed, standing on its lower edge.</summary>
    public static TriangleMesh Standing(TriangleMesh inserted)
    {
        var result = new TriangleMesh();
        double low = inserted.Vertices.Min(v => v.Z);
        result.Vertices.AddRange(inserted.Vertices.Select(v => v with { Z = v.Z - low }));
        result.Faces.AddRange(inserted.Faces);
        result.SolidStarts.AddRange(inserted.SolidStarts);
        return result;
    }

    /// <summary>Puts a plate into its holder.</summary>
    public static TriangleMesh Inserted(TriangleMesh plate, Func<double, double, double, V3> place)
    {
        var result = new TriangleMesh();
        result.Vertices.AddRange(plate.Vertices.Select(v => place(v.X, v.Y, v.Z + (Slot - Thickness) / 2)));
        result.Faces.AddRange(plate.Faces);
        result.SolidStarts.AddRange(plate.SolidStarts);
        return result;
    }
}
