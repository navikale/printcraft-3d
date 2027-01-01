namespace PrintCraft3D.ShapeTracer.Imaging;

/// <summary>A decoded photo.</summary>
/// <param name="Bytes">Blue, green and red of every pixel, row by row from the top.</param>
public sealed record PhotoPixels(int Width, int Height, byte[] Bytes)
{
    /// <summary>Turned to the left by 90°.</summary>
    public PhotoPixels Turned()
    {
        var bytes = new byte[Width * Height * 3];
        Parallel.For(0, Width, y =>
        {
            for (int x = 0; x < Height; x++) Bytes.AsSpan((x * Width + Width - 1 - y) * 3, 3).CopyTo(bytes.AsSpan((y * Height + x) * 3, 3));
        });
        return new(Height, Width, bytes);
    }
}

/// <summary>Reads image files. The platform supplies it.</summary>
public interface IPhotoCodec
{
    /// <summary>Reads any image file, turns it upright, and makes it no larger than tracing needs.</summary>
    /// <exception cref="InvalidDataException">The file is not an image that can be read.</exception>
    TracePhoto Import(byte[] file);
    /// <summary>The pixels of the file, without regard to <see cref="TracePhoto.Turn"/>.</summary>
    /// <exception cref="InvalidDataException">The photo is damaged.</exception>
    PhotoPixels Decode(TracePhoto photo);
}

/// <summary>The sheet as seen from straight above.</summary>
/// <param name="Scale">Pixels per millimeter.</param>
/// <param name="Bytes">Blue, green and red of every pixel, row by row from the lower edge.</param>
public sealed record SheetImage(double Width, double Height, double Scale, int Columns, int Rows, byte[] Bytes)
{
    const double MostPixels = 2.2e6, MostScale = 6;

    public static SheetImage From(PhotoPixels photo, Perspective view, double width, double height)
    {
        double scale = Math.Min(MostScale, Math.Sqrt(MostPixels / (width * height)));
        int columns = Math.Max(8, (int)Math.Round(width * scale)), rows = Math.Max(8, (int)Math.Round(height * scale));
        var bytes = new byte[columns * rows * 3];
        Parallel.For(0, rows, y =>
        {
            for (int x = 0; x < columns; x++)
            {
                var (px, py) = view.ToPhoto(((x + .5) / scale, (y + .5) / scale));
                double u = Math.Clamp(px - .5, 0, photo.Width - 1.001), v = Math.Clamp(py - .5, 0, photo.Height - 1.001);
                int i = (int)u, j = (int)v, at = (j * photo.Width + i) * 3, below = at + photo.Width * 3, to = (y * columns + x) * 3;
                double a = u - i, b = v - j;
                for (int c = 0; c < 3; c++) bytes[to + c] = (byte)((photo.Bytes[at + c] * (1 - a) + photo.Bytes[at + 3 + c] * a) * (1 - b) + (photo.Bytes[below + c] * (1 - a) + photo.Bytes[below + 3 + c] * a) * b + .5);
            }
        });
        return new(width, height, scale, columns, rows, bytes);
    }
}
