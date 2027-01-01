using System.Runtime.InteropServices;

namespace PrintCraft3D.ShapeTracer.Tests;

/// <summary>A thing that is as wide as its outline at one height, and narrower elsewhere.</summary>
/// <param name="Outline">In millimeters from the lower left corner of the sheet.</param>
sealed record Thing(Outline Outline, double WidestAt, (int R, int G, int B) Color)
{
    public Outline[] Holes { get; init; } = Array.Empty<Outline>();
}

/// <summary>Takes pictures of things on a sheet, with perspective, uneven light, shadows and noise, whose measures are known exactly.</summary>
sealed class PhotoMaker : IPhotoCodec
{
    public double Focal { get; init; } = 26;
    public int Width { get; init; } = 1600;
    public int Height { get; init; } = 1200;
    public (double Width, double Height) Paper { get; init; } = (297, 210);
    /// <summary>Of the lens, from the lower left corner of the sheet.</summary>
    public (double X, double Y, double Z) Camera { get; init; } = (150, 90, 420);
    /// <summary>The place in the middle of the photo.</summary>
    public (double X, double Y) Target { get; init; } = (150, 105);
    /// <summary>In degrees.</summary>
    public double Roll { get; init; }
    public (int R, int G, int B) Table { get; init; } = (120, 84, 58);
    /// <summary>Of the light in the shadows, for red and blue. Skylight is bluer than a lamp.</summary>
    public (double Red, double Blue) ShadowTone { get; init; } = (1, 1);
    /// <summary>How much darker the paper is right beside a thing.</summary>
    public double Shadow { get; init; } = .3;

    readonly Dictionary<string, PhotoPixels> taken = new();

    /// <summary>The focal length in pixels.</summary>
    double Pixels => Focal / 43.267 * Math.Sqrt(Width * (double)Width + Height * (double)Height);

    public TracePhoto Take(params Thing[] things)
    {
        static V3 Unit(V3 v)
        {
            double length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
            return new(v.X / length, v.Y / length, v.Z / length);
        }
        var ahead = Unit(new(Target.X - Camera.X, Target.Y - Camera.Y, -Camera.Z));
        double roll = Roll * Math.PI / 180;
        var right = Unit(V3.Cross(ahead, new(Math.Sin(roll), Math.Cos(roll), 0)));
        var down = V3.Cross(ahead, right);
        var fields = things.Select(t => DistanceField.Of(t.Holes.Prepend(t.Outline).ToList(), 14)).ToArray();
        var bytes = new byte[Width * Height * 3];
        Parallel.For(0, Height, y =>
        {
            var random = new Random(y);
            for (int x = 0; x < Width; x++)
            {
                double b = 0, g = 0, r = 0;
                // Four rays for every pixel make soft edges.
                foreach (var (sx, sy) in new[] { (.25, .25), (.75, .25), (.25, .75), (.75, .75) })
                {
                    double u = (x + sx - Width / 2.0) / Pixels, v = (y + sy - Height / 2.0) / Pixels;
                    var ray = new V3(ahead.X + right.X * u + down.X * v, ahead.Y + right.Y * u + down.Y * v, ahead.Z + right.Z * u + down.Z * v);
                    (double X, double Y) At(double z) => (Camera.X + ray.X * (z - Camera.Z) / ray.Z, Camera.Y + ray.Y * (z - Camera.Z) / ray.Z);
                    var ground = At(0);
                    bool isPaper = ground.X >= 0 && ground.Y >= 0 && ground.X <= Paper.Width && ground.Y <= Paper.Height;
                    double light = 1 - .16 * ground.X / Paper.Width - .08 * ground.Y / Paper.Height;
                    var (cr, cg, cb) = isPaper ? (238, 236, 230) : Table;
                    double full = light;
                    for (int i = 0; i < things.Length; i++)
                    {
                        // The light comes from the upper left.
                        double away = fields[i].Distance((ground.X - 4, ground.Y + 4));
                        light *= 1 - Shadow * Math.Clamp(1 - Math.Max(0, away) / 9, 0, 1);
                    }
                    double shade = 1 - light / full;
                    (cr, cb) = ((int)(cr * (1 + (ShadowTone.Red - 1) * shade)), (int)(cb * (1 + (ShadowTone.Blue - 1) * shade)));
                    for (int i = 0; i < things.Length; i++)
                        if (fields[i].Distance(At(things[i].WidestAt)) < 0) ((cr, cg, cb), light) = (things[i].Color, 1);
                    (r, g, b) = (r + cr * light / 4, g + cg * light / 4, b + cb * light / 4);
                }
                int at = (y * Width + x) * 3;
                double noise = (random.NextDouble() + random.NextDouble() - 1) * 7;
                (bytes[at], bytes[at + 1], bytes[at + 2]) = ((byte)Math.Clamp(b + noise, 0, 255), (byte)Math.Clamp(g + noise, 0, 255), (byte)Math.Clamp(r + noise, 0, 255));
            }
        });
        Smear(bytes);
        string id = $"photo {taken.Count + 1}";
        taken[id] = new(Width, Height, bytes);
        return new(id, MemoryMarshal.AsBytes<int>(new[] { Width, Height }).ToArray().Concat(bytes).ToArray(), Focal);
    }

    /// <summary>JPEG files keep colors only roughly, and in blocks.</summary>
    void Smear(byte[] bytes)
    {
        const int block = 3;
        Parallel.For(0, (Height + block - 1) / block, row =>
        {
            for (int left = 0; left < Width; left += block)
            {
                double red = 0, blue = 0, count = 0;
                int right = Math.Min(Width, left + block), bottom = Math.Min(Height, (row + 1) * block);
                static double Light(byte[] p, int at) => .114 * p[at] + .587 * p[at + 1] + .299 * p[at + 2];
                for (int y = row * block; y < bottom; y++)
                    for (int x = left; x < right; x++, count++)
                    {
                        int at = (y * Width + x) * 3;
                        (blue, red) = (blue + bytes[at] - Light(bytes, at), red + bytes[at + 2] - Light(bytes, at));
                    }
                (red, blue) = (red / count, blue / count);
                for (int y = row * block; y < bottom; y++)
                    for (int x = left; x < right; x++)
                    {
                        int at = (y * Width + x) * 3;
                        double light = Light(bytes, at);
                        static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
                        (bytes[at], bytes[at + 1], bytes[at + 2]) = (Byte(light + blue), Byte(light - (.114 * blue + .299 * red) / .587), Byte(light + red));
                    }
            }
        });
    }

    public TracePhoto Import(byte[] file) => new($"import {file.Length}", file, Focal);
    public PhotoPixels Decode(TracePhoto photo) => taken.TryGetValue(photo.Id, out var known) ? known : new(BitConverter.ToInt32(photo.Data, 0), BitConverter.ToInt32(photo.Data, 4), photo.Data[8..]);
}

static class Things
{
    static Outline Placed(Outline outline, double x, double y, double degrees)
    {
        double a = degrees * Math.PI / 180;
        return outline.ConvertAll(q => (x + q.X * Math.Cos(a) - q.Y * Math.Sin(a), y + q.X * Math.Sin(a) + q.Y * Math.Cos(a)));
    }

    public static Outline Bar(double x, double y, double length, double width, double degrees, double radius = 0) => Placed(Polygons.RoundPolygon(Outlines.Rectangle(new(-length / 2, -width / 2, length, width)), radius, 12), x, y, degrees);
    public static Outline Disc(double x, double y, double diameter) => Outlines.Ellipse(new(x - diameter / 2, y - diameter / 2, diameter, diameter));

    /// <summary>A handle with round ends, a thin shaft and a wider tip. 180 mm long.</summary>
    public static Outline Screwdriver(double x, double y, double degrees)
    {
        var half = new Outline { (-90, 9), (-86, 13), (-20, 13), (-12, 9), (-5, 9), (-5, 3.5), (80, 3.5), (84, 5), (90, 4) };
        return Placed(half.Concat(Enumerable.Reverse(half).Select(q => (q.X, -q.Y))).Reverse().ToList(), x, y, degrees);
    }
}
