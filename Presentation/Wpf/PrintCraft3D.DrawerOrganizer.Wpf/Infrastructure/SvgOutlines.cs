using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;

namespace PrintCraft3D.DrawerOrganizer.Infrastructure;

/// <summary>Reads the closed shapes of an SVG drawing.</summary>
static class SvgOutlines
{
    const double FlattenTolerance = .01, MillimetersPerPixel = 25.4 / 96;
    /// <summary>These contain shapes that are not drawn where they are defined.</summary>
    static readonly HashSet<string> Hidden = new() { "defs", "clipPath", "mask", "symbol", "marker", "pattern" };

    public static List<Outline> Read(string path)
    {
        XElement root;
        try
        {
            using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            root = XDocument.Load(reader).Root!;
        }
        catch (XmlException ex) { throw new InvalidDataException($"This is not a valid SVG file. {ex.Message}", ex); }
        double scale = MillimetersPerUnit(root);
        // Upwards is positive in the drawer, but not in SVG.
        var toDrawer = new Matrix(scale, 0, 0, -scale, 0, 0);
        var result = new List<Outline>();
        foreach (var element in root.Elements()) Collect(element, toDrawer, result);
        return result;
    }

    static double MillimetersPerUnit(XElement root)
    {
        var size = Regex.Match((string?)root.Attribute("width") ?? "", @"^\s*([\d.eE+-]+)\s*([a-z%]*)\s*$");
        double? width = size.Success && size.Groups[2].Value != "%" && Parse(size.Groups[1].Value) is { } number ? number * size.Groups[2].Value switch
        {
            "mm" => 1, "cm" => 10, "in" => 25.4, "pt" => 25.4 / 72, "pc" => 25.4 / 6, _ => MillimetersPerPixel
        } : null;
        var box = Numbers((string?)root.Attribute("viewBox") ?? "");
        if (box.Count == 4 && box[2] > 0) return width is > 0 ? width.Value / box[2] : 1;
        return MillimetersPerPixel;
    }

    static void Collect(XElement element, Matrix parent, List<Outline> result)
    {
        if (Hidden.Contains(element.Name.LocalName)) return;
        var matrix = TransformOf((string?)element.Attribute("transform")) * parent;
        if (ShapeOf(element) is { } shape)
        {
            var path = PathGeometry.CreateFromGeometry(shape);
            path.Transform = new MatrixTransform(matrix);
            foreach (var figure in path.GetFlattenedPathGeometry(FlattenTolerance, ToleranceType.Absolute).Figures)
            {
                var points = new Outline { (figure.StartPoint.X, figure.StartPoint.Y) };
                foreach (var segment in figure.Segments)
                {
                    if (segment is PolyLineSegment poly) points.AddRange(poly.Points.Select(q => (q.X, q.Y)));
                    else if (segment is LineSegment line) points.Add((line.Point.X, line.Point.Y));
                }
                bool meets = Math.Abs(points[0].X - points[^1].X) + Math.Abs(points[0].Y - points[^1].Y) < .1;
                if (figure.IsClosed || meets) result.Add(points);
            }
        }
        foreach (var child in element.Elements()) Collect(child, matrix, result);
    }

    static System.Windows.Media.Geometry? ShapeOf(XElement element)
    {
        double Value(string name) => Parse(Regex.Replace((string?)element.Attribute(name) ?? "", "(px|mm)$", "")) ?? 0;
        switch (element.Name.LocalName)
        {
            case "path":
                try { return System.Windows.Media.Geometry.Parse(SeparateArcFlags((string?)element.Attribute("d") ?? "")); }
                catch (FormatException) { return null; }
            case "rect":
                double rx = Value("rx"), ry = Value("ry");
                return Value("width") > 0 && Value("height") > 0 ? new RectangleGeometry(new Rect(Value("x"), Value("y"), Value("width"), Value("height")), rx > 0 ? rx : ry, ry > 0 ? ry : rx) : null;
            case "circle": return new EllipseGeometry(new Point(Value("cx"), Value("cy")), Value("r"), Value("r"));
            case "ellipse": return new EllipseGeometry(new Point(Value("cx"), Value("cy")), Value("rx"), Value("ry"));
            case "polygon":
                var numbers = Numbers((string?)element.Attribute("points") ?? "");
                if (numbers.Count < 6) return null;
                var points = Enumerable.Range(0, numbers.Count / 2).Select(i => new Point(numbers[2 * i], numbers[2 * i + 1])).ToList();
                return new PathGeometry(new[] { new PathFigure(points[0], new[] { new PolyLineSegment(points.Skip(1), true) }, closed: true) });
            default: return null;
        }
    }

    /// <summary>The two flags of an arc may be written without a separator after them, which WPF does not accept.</summary>
    static string SeparateArcFlags(string data) => Regex.Replace(data, "[aA][^a-df-zA-DF-Z]*", arcs =>
    {
        const string number = @"[\s,]*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)", flag = @"[\s,]*([01])";
        return Regex.Replace(arcs.Value, number + number + number + flag + flag + number + number, " $1 $2 $3 $4 $5 $6 $7 ");
    });

    static Matrix TransformOf(string? text)
    {
        var result = Matrix.Identity;
        foreach (Match part in Regex.Matches(text ?? "", @"(\w+)\s*\(([^)]*)\)"))
        {
            var v = Numbers(part.Groups[2].Value);
            double At(int i, double otherwise = 0) => i < v.Count ? v[i] : otherwise;
            var step = Matrix.Identity;
            switch (part.Groups[1].Value)
            {
                case "matrix" when v.Count == 6: step = new(v[0], v[1], v[2], v[3], v[4], v[5]); break;
                case "translate": step.Translate(At(0), At(1)); break;
                case "scale": step.Scale(At(0, 1), At(1, At(0, 1))); break;
                case "rotate": step.RotateAt(At(0), At(1), At(2)); break;
                case "skewX": step.Skew(At(0), 0); break;
                case "skewY": step.Skew(0, At(0)); break;
            }
            // The last one in the list applies first.
            result = step * result;
        }
        return result;
    }

    static List<double> Numbers(string text) => Regex.Matches(text, @"[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
    static double? Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
