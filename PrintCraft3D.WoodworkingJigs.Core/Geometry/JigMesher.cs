using PrintCraft3D.Geometry;

namespace PrintCraft3D.WoodworkingJigs.Geometry;

/// <param name="Suffix">What is added to the name of the jig.</param>
/// <param name="Placed">In its place of use.</param>
/// <param name="Printed">Standing as it is printed, anywhere.</param>
sealed record Solid(string Suffix, TriangleMesh Placed, TriangleMesh Printed);

/// <summary>Builds the parts of a jig.</summary>
sealed class JigMesher
{
    internal const double Engraving = .6;

    readonly ITextOutlines text;
    public JigMesher(ITextOutlines text) => this.text = text;

    /// <summary>Turned over its front edge, which shows the upper side to the printer. Turning again brings it back.</summary>
    static TriangleMesh Turned(TriangleMesh mesh, double height) => JigModelBuilder.Transformed(mesh, v => new(v.X, -v.Y, height - v.Z));

    /// <summary>The pieces of a plate, and the keys between them.</summary>
    public List<Solid> Build(JigLayout layout, Plate plate, List<string> notes)
    {
        var mesh = new TriangleMesh();
        double top = plate.Thickness;
        var holes = plate.Holes.ToList();
        var islands = new List<Outline>();
        if (plate.Label.Length > 0)
        {
            var letters = text.Outline(plate.Label).Where(o => o.Count >= 3).ToList();
            if (letters.Count > 0)
            {
                var size = Polygons.Bounds(letters.SelectMany(o => o).ToList());
                if (size.Height > 0 && layout.LabelPlace(plate, size.Width / size.Height) is { } area)
                {
                    (var pockets, islands) = Block.Engraved(Lettering.Fitted(letters, area), top, Engraving);
                    holes.AddRange(pockets);
                }
                else notes.Add("The label has no room on the plate. A shorter one or a wider margin helps.");
            }
        }
        if (plate.Cuts.Count == 0)
        {
            Block.Add(mesh, plate.Edge, holes, 0, top, (x, y, z) => new(x, y, z));
            foreach (var island in islands) Raise(mesh, island);
            foreach (var stop in plate.Stops) Solids.Upright(mesh, stop.Shape, null, -stop.Height, JigLayout.Bite);
            return new() { new(plate.Suffix, mesh, Turned(mesh, top)) };
        }

        // Every joint gets a block of its own, so the plate with its many holes is divided only once, and never cut.
        double deep = layout.Seam?.Depth ?? 0, half = layout.Seam?.HalfLength ?? 0;
        List<Pieces.Bay> Bays(int cut) => plate.Joints.Where(j => j.Cut == cut).Select(j => new Pieces.Bay(j.Y, half - .3, deep - .3)).ToList();
        var pieces = Enumerable.Range(0, plate.Cuts.Count + 1).Select(i =>
        {
            double? low = i > 0 ? plate.Cuts[i - 1] + SeamJoint.Slit : null, high = i < plate.Cuts.Count ? plate.Cuts[i] - SeamJoint.Slit : null;
            bool IsIn(Rect2 b) => (low is null || b.X > low) && (high is null || b.Right < high);
            bool IsOut(Rect2 b) => b.Right < low || b.X > high;
            // A hole that is cut goes straight through the plate there. The layout reports such a hole, if it is not the opening of a template.
            var crossed = holes.Where(h => h.IsThrough && !IsIn(h.Bounds) && !IsOut(h.Bounds)).Select(h => Hole.Turned(h.Rings[0].Ring, false));
            var piece = new TriangleMesh();
            foreach (var (outline, inner) in Pieces.Grouped(Pieces.Between(crossed.Prepend(Hole.Turned(plate.Edge, true)).ToList(), low, high, i > 0 ? Bays(i - 1) : new(), i < plate.Cuts.Count ? Bays(i) : new())))
                Block.Add(piece, outline, holes.Where(h => IsIn(h.Bounds) && Outlines.Contains(outline, h.Rings[0].Ring[0])).Concat(inner.Select(r => new Hole(new[] { (Hole.Turned(r, true), 0.0), (Hole.Turned(r, true), top) }))).ToList(), 0, top, (x, y, z) => new(x, y, z));
            foreach (var island in islands.Where(o => IsIn(Polygons.Bounds(o)))) Raise(piece, island);
            foreach (var stop in plate.Stops)
                foreach (var (outline, _) in Pieces.Grouped(Pieces.Between(new() { Hole.Turned(stop.Shape, true) }, low, high, Array.Empty<Pieces.Bay>(), Array.Empty<Pieces.Bay>())))
                    Solids.Upright(piece, outline, null, -stop.Height, JigLayout.Bite);
            // Joints are open below as they are printed, which is the upper side in use.
            return Turned(piece, top);
        }).ToList();
        var keys = new List<Solid>();
        foreach (var (cut, y) in plate.Joints)
        {
            var seam = new Seam(true, plate.Cuts[cut], -plate.Bounds.Bottom, -plate.Bounds.Y, cut, cut + 1);
            var place = new SeamPlace(-y, top);
            TriangleMesh Blank(double x)
            {
                var blank = new TriangleMesh();
                Solids.Upright(blank, Outlines.Rectangle(new(x, -y - half, deep - SeamJoint.Slit, 2 * half)), null, 0, top);
                return blank;
            }
            var (left, right) = layout.Seam!.Join(Blank(seam.At - deep), Blank(seam.At + SeamJoint.Slit), seam, place);
            pieces[cut].Append(left);
            pieces[cut + 1].Append(right);
            if (!layout.HasKeys) continue;
            var key = layout.Seam!.Key(place);
            keys.Add(new($"{plate.Suffix} - key {keys.Count + 1}", Turned(JigModelBuilder.Moved(key, seam.At, -y, 0), top), key));
        }
        return pieces.Select((p, i) => new Solid($"{plate.Suffix} - piece {i + 1}", Turned(p, top), p)).Concat(keys).ToList();

        // What stays within letters such as "o"
        void Raise(TriangleMesh to, Outline island) => Solids.Upright(to, island, null, top - Engraving - .4, top);
    }

    /// <summary>A pin that holds the jig at the last hole, to go on with the row.</summary>
    public static Solid Pin(Jig jig, (double X, double Y) at)
    {
        double r = Math.Max(.4, jig.Drill.Bit / 2 - .08), head = r + 3, length = jig.Thickness + Math.Min(jig.Drill.Depth, 15) - 1, bevel = Math.Min(.5, r / 3);
        var mesh = new TriangleMesh();
        Solids.Lathe(mesh, new[] { (head, 0.0), (head, 4), (r, 4), (r, 4 + length - bevel), (r - bevel, 4 + length) }, (x, y, z) => new(x, y, z));
        return new(" - index pin", JigModelBuilder.Transformed(mesh, v => new(at.X + v.X, at.Y - v.Y, jig.Thickness + 4 - v.Z)), mesh);
    }

    /// <summary>A small block with one hole like those of the jig.</summary>
    public static Solid Test(Jig jig, JigLayout layout, double right)
    {
        double high = Math.Min(jig.Thickness, 15);
        var hole = layout.Bore(0, 0, high);
        var b = hole.Bounds;
        var area = b.Inflate(5);
        hole = layout.Bore(right - area.X, 0, high);
        var mesh = new TriangleMesh();
        Block.Add(mesh, RouterShapes.Arcs(Outlines.Rectangle(area with { X = right }), 2), new[] { hole }, 0, high, (x, y, z) => new(x, y, z));
        return new(" - test piece", mesh, Turned(mesh, high));
    }

    // ---- Setup blocks

    public List<Solid> Setup(Jig jig, List<string> notes)
    {
        var s = jig.Setup;
        string Size(double v) => Measure.Text(v, jig.IsInch);
        switch (s.Kind)
        {
            case SetupKind.Stairs:
            {
                var outline = new Outline { (0, 0), (s.Count * s.Length, 0) };
                for (int i = s.Count - 1; i >= 0; i--) outline.AddRange(new[] { ((i + 1) * s.Length, s.First + i * s.Step), (i * s.Length, s.First + i * s.Step) });
                var mesh = Upright(jig, outline, Enumerable.Range(0, s.Count).Select(i => (Size(s.First + i * s.Step), new Rect2(i * s.Length + 1.2, 1, s.Length - 2.4, s.First + i * s.Step - 2))));
                return new() { new("", mesh, mesh) };
            }
            case SetupKind.Wedge:
            {
                double tan = Math.Tan(s.Angle * Math.PI / 180), length = Math.Min(s.Length, 200 / tan);
                if (length < s.Length - .05) notes.Add($"The wedge is {length:0.#} mm long, because it would be higher than 200 mm.");
                // The text goes where the wedge is thick.
                double high = length * tan, across = Math.Min(length * .45, high * .9 / tan), up = Math.Max(1, (length - across - 1.5) * tan * .9 - 1.5);
                var mesh = Upright(jig, new() { (0, 0), (length, 0), (length, high) }, new[] { ($"{s.Angle:0.#}°", new Rect2(length - across - 1.5, 1.2, across, up - 1.2)) });
                // Lying on its back, the angle is as exact as the printer moves.
                return new() { new("", mesh, JigModelBuilder.Transformed(mesh, v => new(v.X, v.Z, s.Width - v.Y))) };
            }
            default:
                return Enumerable.Range(0, s.Count).Select(i =>
                {
                    double high = s.First + i * s.Step, y = i * (s.Width + 6);
                    var mesh = new TriangleMesh();
                    var (pockets, islands) = jig.HasLabel && high >= Engraving + .6 ? Letters(Size(high), new(1.5, 1.5, s.Length - 3, Math.Min(8, s.Width - 3)), high) : (new(), new());
                    Block.Add(mesh, Outlines.Rectangle(new(0, 0, s.Length, s.Width)), pockets, 0, high, (x, v, z) => new(x, y + v, z));
                    foreach (var island in islands) Solids.Prism(mesh, island, null, (x, v, z) => new(x, y + v, z), high - Engraving - .2, high);
                    return new Solid($" - {Size(high).Replace('/', '-')} {(jig.IsInch ? "in" : "mm")}", mesh, mesh);
                }).ToList();
        }
    }

    /// <summary>A block whose outline is seen from the front, with numbers on that side.</summary>
    TriangleMesh Upright(Jig jig, Outline outline, IEnumerable<(string Text, Rect2 Area)> numbers)
    {
        var mesh = new TriangleMesh();
        var (pockets, islands) = (new List<Hole>(), new List<Outline>());
        if (jig.HasLabel)
            foreach (var (number, area) in numbers)
            {
                var (more, inner) = Letters(number, area with { Height = Math.Min(8, area.Height) }, 0);
                pockets.AddRange(more);
                islands.AddRange(inner);
            }
        static V3 Place(double x, double z, double d) => new(x, -d, z);
        Block.Add(mesh, outline, pockets, -jig.Setup.Width, 0, Place);
        foreach (var island in islands) Solids.Prism(mesh, island, null, Place, -Engraving - .4, 0);
        return mesh;
    }

    /// <summary>Numbers of less than 2.8 mm cannot be read, and are left out.</summary>
    internal (List<Hole>, List<Outline>) Letters(string number, Rect2 area, double top)
    {
        if (area.Width <= 0 || area.Height < 2.8) return (new(), new());
        var placed = Lettering.Fitted(text.Outline(number), area);
        return placed.Count == 0 || Polygons.Bounds(placed.SelectMany(o => o).ToList()).Height < 2.8 ? (new(), new()) : Block.Engraved(placed, top, Engraving);
    }
}
