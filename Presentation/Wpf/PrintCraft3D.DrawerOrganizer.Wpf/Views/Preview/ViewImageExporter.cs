using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PrintCraft3D.DrawerOrganizer.Features.Export;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Saves the preview as it is on the screen.</summary>
sealed class ViewImageExporter : IProjectExporter
{
    const double Dpi = 144;
    /// <summary>Elements drawn over each other, all in the same parent. The first one sets the size.</summary>
    readonly Func<IReadOnlyList<FrameworkElement>> layers;
    readonly Func<BitmapEncoder> createEncoder;

    ViewImageExporter(Func<IReadOnlyList<FrameworkElement>> layers, Func<BitmapEncoder> createEncoder, ExportFormat format) => (this.layers, this.createEncoder, Format) = (layers, createEncoder, format);

    public static ViewImageExporter Png(Func<IReadOnlyList<FrameworkElement>> layers) =>
        new(layers, () => new PngBitmapEncoder(), new(ExportGroup.Drawing, "PNG image (.png)", "PNG image", "png", "DrawerOrganizer.png", "PNG view exported."));
    public static ViewImageExporter Bmp(Func<IReadOnlyList<FrameworkElement>> layers) =>
        new(layers, () => new BmpBitmapEncoder(), new(ExportGroup.Drawing, "BMP image (.bmp)", "BMP bitmap", "bmp", "DrawerOrganizer.bmp", "BMP view exported."));

    public ExportFormat Format { get; }

    public void Write(Stream stream, OrganizerProject project)
    {
        var elements = layers();
        static int Pixels(double length) => Math.Max(1, (int)Math.Ceiling(length * Dpi / 96));
        var image = new RenderTargetBitmap(Pixels(elements[0].ActualWidth), Pixels(elements[0].ActualHeight), Dpi, Dpi, PixelFormats.Pbgra32);
        // An element is drawn at its place within its parent, so the layers line up.
        foreach (var element in elements) image.Render(element);
        var encoder = createEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(stream);
    }
}
