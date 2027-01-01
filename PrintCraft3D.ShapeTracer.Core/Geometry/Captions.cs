using PrintCraft3D.Geometry;
using PrintCraft3D.ShapeTracer.Features;

namespace PrintCraft3D.ShapeTracer.Geometry;

/// <summary>A caption in its place, in the plane of the cutouts.</summary>
/// <param name="At">How far it is from the middle of the edge, where it has room.</param>
/// <param name="Frame">Around the letters.</param>
public sealed record PlacedCaption(CaptionSide Side, double At, Outline Frame, IReadOnlyList<Outline> Letters);

/// <summary>Finds the place of the caption along an edge of the block.</summary>
public static class Captions
{
    /// <summary>How deep letters are cut.</summary>
    public const double Depth = .8;

    /// <returns>Null without a text, or without room for it.</returns>
    public static PlacedCaption? Place(TraceBlock block, Rect2 area, ITextOutlines text)
    {
        if (block.Text.Length == 0 || area.Width <= 0) return null;
        var raw = text.Outline(block.Text).Where(o => o.Count >= 3).ToList();
        if (raw.Count == 0) return null;
        var (side, size, bounds) = (block.CaptionSide, block.CaptionSize, Polygons.Bounds(raw.SelectMany(o => o).ToList()));
        if (bounds.Width <= 0 || bounds.Height <= 0) return null;
        bool isAcross = side is CaptionSide.Back or CaptionSide.Front;
        double wall = (isAcross ? block.Depth : block.Width) > 0 ? Bin.Wall(block) : Math.Min(Bin.Wall(block), Bin.Margin(block)), beside = wall + .8;
        // Round corners leave less room.
        double radius = Math.Min(block.CornerRadius, Math.Min(area.Width, area.Height) * .45), corner = beside < radius ? radius - Math.Sqrt(radius * radius - (radius - beside) * (radius - beside)) : 0;
        double most = (isAcross ? area.Width : area.Height) - 2 * (corner + 1.2), width = Math.Min(most, size * bounds.Width / bounds.Height);
        if (most < 4) return null;
        double at = Math.Clamp(block.CaptionAt, (width - most) / 2, (most - width) / 2), off = beside + size / 2;
        ((double X, double Y) middle, double turn) = side switch
        {
            CaptionSide.Front => ((area.X + area.Width / 2 + at, area.Y + off), 0),
            CaptionSide.Left => ((area.X + off, area.Y + area.Height / 2 + at), 90),
            CaptionSide.Right => ((area.Right - off, area.Y + area.Height / 2 + at), -90),
            _ => ((area.X + area.Width / 2 + at, area.Bottom - off), 0)
        };
        Outline Placed(Outline o) => Outlines.Translate(o.ConvertAll(q => Snapping.Turned(q, turn)), middle.X, middle.Y);
        var strip = new Rect2(-width / 2, -size / 2, width, size);
        return new(side, at, Placed(Outlines.Rectangle(strip)), Lettering.Fitted(raw, strip).ConvertAll(Placed));
    }

    /// <summary>The block with its caption at the edge that is nearest to a place.</summary>
    public static TraceBlock Dragged(TraceBlock block, Rect2 area, (double X, double Y) to)
    {
        var side = new[] { (CaptionSide.Back, area.Bottom - to.Y), (CaptionSide.Front, to.Y - area.Y), (CaptionSide.Left, to.X - area.X), (CaptionSide.Right, area.Right - to.X) }.MinBy(s => s.Item2).Item1;
        double at = side is CaptionSide.Back or CaptionSide.Front ? to.X - area.X - area.Width / 2 : to.Y - area.Y - area.Height / 2;
        return block with { CaptionSide = side, CaptionAt = Math.Round(at, 1) };
    }
}
