using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PrintCraft3D.ShapeTracer.Imaging;

namespace PrintCraft3D.ShapeTracer.Views;

/// <summary>Reads photos with the codecs of Windows, and what the camera noted about them.</summary>
sealed class PhotoCodec : IPhotoCodec
{
    /// <summary>In pixels. More would only make tracing slower.</summary>
    const double LargestSide = 3000;

    public TracePhoto Import(byte[] file) => Try(() =>
    {
        var frame = Frame(file);
        var notes = frame.Metadata as BitmapMetadata;
        int turn = Number(notes, "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}") ?? 1;
        int? wide = Number(notes, "/app1/ifd/exif/{ushort=40962}", "/ifd/exif/{ushort=40962}"), high = Number(notes, "/app1/ifd/exif/{ushort=40963}", "/ifd/exif/{ushort=40963}");
        double focal = Number(notes, "/app1/ifd/exif/{ushort=41989}", "/ifd/exif/{ushort=41989}") ?? 0;
        double sides = Math.Max(frame.PixelWidth, frame.PixelHeight) / (double)Math.Min(frame.PixelWidth, frame.PixelHeight);
        // In a photo that was cropped, the middle and the angle of view are not those of the camera any more.
        if (wide > 0 && high > 0 && Math.Abs(Math.Max(wide.Value, high.Value) / (double)Math.Min(wide.Value, high.Value) - sides) > .02) focal = 0;
        // Some codecs turn the picture themselves.
        if (turn >= 5 && wide > 0 && high > 0 && wide != high && wide > high != frame.PixelWidth > frame.PixelHeight) turn = 1;

        var change = new TransformGroup();
        double scale = Math.Min(1, LargestSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
        change.Children.Add(new ScaleTransform(turn is 2 or 4 or 5 or 7 ? -scale : scale, scale));
        change.Children.Add(new RotateTransform(turn switch { 3 or 4 => 180, 5 or 8 => 270, 6 or 7 => 90, _ => 0 }));
        var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
        encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(new FormatConvertedBitmap(frame, PixelFormats.Bgr24, null, 0), change)));
        using var result = new MemoryStream();
        encoder.Save(result);
        var data = result.ToArray();
        return new TracePhoto(Convert.ToHexString(SHA256.HashData(data))[..16], data, focal);
    });

    public PhotoPixels Decode(TracePhoto photo) => Try(() =>
    {
        var frame = new FormatConvertedBitmap(Frame(photo.Data), PixelFormats.Bgr24, null, 0);
        var bytes = new byte[frame.PixelWidth * frame.PixelHeight * 3];
        frame.CopyPixels(bytes, frame.PixelWidth * 3, 0);
        return new PhotoPixels(frame.PixelWidth, frame.PixelHeight, bytes);
    });

    static BitmapFrame Frame(byte[] file) => BitmapDecoder.Create(new MemoryStream(file), BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];

    /// <summary>The first of several places in the notes of the camera that holds a number.</summary>
    static int? Number(BitmapMetadata? notes, params string[] places)
    {
        foreach (var place in places)
        {
            try { if (notes?.GetQuery(place) is IConvertible value) return Convert.ToInt32(value); }
            // Not every format has every place.
            catch (Exception ex) when (IsUnreadable(ex) || ex is FormatException) { }
        }
        return null;
    }

    static bool IsUnreadable(Exception ex) => ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or COMException or OverflowException or IOException;

    static T Try<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception ex) when (IsUnreadable(ex)) { throw new InvalidDataException("This is not a picture that Windows can read. HEIC photos need the HEIF extension from the Microsoft Store.", ex); }
    }
}
