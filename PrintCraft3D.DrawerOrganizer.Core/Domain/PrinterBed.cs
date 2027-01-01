namespace PrintCraft3D.DrawerOrganizer.Domain;

/// <summary>What the printer has room for.</summary>
public sealed record PrinterBed(double Width = 256, double Depth = 256, double Height = 256)
{
    public static PrinterBed Limited(PrinterBed? bed) => bed is null ? new() : new(Math.Clamp(bed.Width, 50, 2000), Math.Clamp(bed.Depth, 50, 2000), Math.Clamp(bed.Height, 50, 2000));

    /// <summary>True if the bin fits as it is, or turned by a quarter.</summary>
    public bool Fits(Bin bin) => bin.Height <= Height && (bin.Width <= Width && bin.Depth <= Depth || bin.Width <= Depth && bin.Depth <= Width);
}
