using PrintCraft3D.Geometry;

namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>Where the lens was.</summary>
/// <param name="Foot">The place on the sheet straight below it.</param>
/// <param name="Height">Above the sheet, in millimeters.</param>
public sealed record CameraPose((double X, double Y) Foot, double Height);

/// <summary>Relates places on the sheet, in millimeters from its lower left corner, to pixels of the photo.</summary>
public sealed class Perspective
{
    /// <summary>Row by row. The last value is 1.</summary>
    readonly double[] h;
    readonly double[] inverse;

    Perspective(double[] h) => (this.h, inverse) = (h, Inverse(h));

    /// <param name="corners">In pixels: top left, top right, bottom right, bottom left.</param>
    /// <returns>Null if the corners do not form a proper quadrilateral.</returns>
    public static Perspective? Of(IReadOnlyList<(double X, double Y)> corners, double width, double height)
    {
        if (!IsConvex(corners)) return null;
        var sheet = new[] { (X: 0.0, Y: height), (X: width, Y: height), (X: width, Y: 0.0), (X: 0.0, Y: 0.0) };
        var a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            var ((x, y), (u, v)) = (sheet[i], corners[i]);
            var (first, second) = (new[] { x, y, 1, 0, 0, 0, -u * x, -u * y, u }, new[] { 0, 0, 0, x, y, 1, -v * x, -v * y, v });
            for (int k = 0; k < 9; k++) (a[2 * i, k], a[2 * i + 1, k]) = (first[k], second[k]);
        }
        return Solve(a) is { } h ? new(h.Append(1).ToArray()) : null;
    }

    /// <summary>True if the corners go around the middle in the order of the clock, as seen in the photo.</summary>
    static bool IsConvex(IReadOnlyList<(double X, double Y)> c) => c.Count == 4 && Enumerable.Range(0, 4).All(i =>
    {
        var (p, q, r) = (c[i], c[(i + 1) % 4], c[(i + 2) % 4]);
        return (q.X - p.X) * (r.Y - q.Y) - (q.Y - p.Y) * (r.X - q.X) > 1;
    });

    static double[]? Solve(double[,] a)
    {
        int n = a.GetLength(0);
        for (int c = 0; c < n; c++)
        {
            int best = Enumerable.Range(c, n - c).MaxBy(r => Math.Abs(a[r, c]));
            if (Math.Abs(a[best, c]) < 1e-12) return null;
            for (int k = c; k <= n; k++) (a[c, k], a[best, k]) = (a[best, k], a[c, k]);
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double f = a[r, c] / a[c, c];
                for (int k = c; k <= n; k++) a[r, k] -= f * a[c, k];
            }
        }
        return Enumerable.Range(0, n).Select(i => a[i, n] / a[i, i]).ToArray();
    }

    static double[] Inverse(double[] m)
    {
        double A = m[4] * m[8] - m[5] * m[7], B = m[5] * m[6] - m[3] * m[8], C = m[3] * m[7] - m[4] * m[6], det = m[0] * A + m[1] * B + m[2] * C;
        return new[] { A, m[2] * m[7] - m[1] * m[8], m[1] * m[5] - m[2] * m[4], B, m[0] * m[8] - m[2] * m[6], m[2] * m[3] - m[0] * m[5], C, m[1] * m[6] - m[0] * m[7], m[0] * m[4] - m[1] * m[3] }.Select(v => v / det).ToArray();
    }

    static (double X, double Y) Map(double[] m, (double X, double Y) q)
    {
        double w = m[6] * q.X + m[7] * q.Y + m[8];
        return ((m[0] * q.X + m[1] * q.Y + m[2]) / w, (m[3] * q.X + m[4] * q.Y + m[5]) / w);
    }

    public (double X, double Y) ToPhoto((double X, double Y) sheet) => Map(h, sheet);
    public (double X, double Y) ToSheet((double X, double Y) photo) => Map(inverse, photo);

    /// <summary>The two directions of the sheet as the lens sees them, and the way to its corner. Their lengths are equal if the size of the sheet is right.</summary>
    (V3 Across, V3 Up, V3 Corner) Rays(int photoWidth, int photoHeight, double focal)
    {
        double f = focal / 43.267 * Math.Sqrt((double)photoWidth * photoWidth + (double)photoHeight * photoHeight), cx = photoWidth / 2.0, cy = photoHeight / 2.0;
        V3 Ray(int c) => new((h[c] - cx * h[6 + c]) / f, (h[3 + c] - cy * h[6 + c]) / f, h[6 + c]);
        return (Ray(0), Ray(1), Ray(2));
    }

    static double Length(V3 v) => Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
    static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>How much wider the sheet is than it should be, compared with its height. 1 if the size of the sheet is right.</summary>
    /// <param name="focal">Focal length as on 35 mm film.</param>
    public double Stretch(int photoWidth, int photoHeight, double focal)
    {
        var (across, up, _) = Rays(photoWidth, photoHeight, focal);
        return Length(across) / Length(up);
    }

    /// <summary>Works out where the lens was from how the sheet is distorted.</summary>
    /// <param name="focal">Focal length as on 35 mm film.</param>
    public CameraPose Pose(int photoWidth, int photoHeight, double focal)
    {
        var (across, up, corner) = Rays(photoWidth, photoHeight, focal);
        double scale = 2 / (Length(across) + Length(up));
        V3 Scaled(V3 v, double by) => new(v.X * by, v.Y * by, v.Z * by);
        var (r1, r2, t) = (Scaled(across, 1 / Length(across)), Scaled(up, 1 / Length(up)), Scaled(corner, scale));
        // The lens is at -R' t in the axes of the sheet.
        return new((-Dot(r1, t), -Dot(r2, t)), Math.Abs(Dot(V3.Cross(r1, r2), t)));
    }
}
