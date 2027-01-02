using System.Globalization;

namespace PrintCraft3D.WoodworkingJigs.Domain;

/// <summary>Writes sizes as they are said in a workshop.</summary>
public static class Measure
{
    /// <summary>Millimeters, or inches as a fraction if it is one of 64ths.</summary>
    public static string Text(double millimeters, bool isInch)
    {
        if (!isInch) return millimeters.ToString("0.##", CultureInfo.InvariantCulture);
        double inches = millimeters / 25.4;
        int parts = (int)Math.Round(inches * 64), below = 64;
        if (parts == 0 || Math.Abs(parts / 64.0 - inches) * 25.4 > .03) return inches.ToString("0.###", CultureInfo.InvariantCulture);
        while (parts % 2 == 0 && below > 1) (parts, below) = (parts / 2, below / 2);
        return below == 1 ? $"{parts}" : parts > below ? $"{parts / below} {parts % below}/{below}" : $"{parts}/{below}";
    }

    public static string WithUnit(double millimeters, bool isInch) => $"{Text(millimeters, isInch)} {(isInch ? "in" : "mm")}";
}
