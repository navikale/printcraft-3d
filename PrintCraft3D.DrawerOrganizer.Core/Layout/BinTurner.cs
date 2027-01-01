namespace PrintCraft3D.DrawerOrganizer.Layout;

/// <summary>Turns and mirrors a bin with everything on it: cells, partitions and lip.</summary>
public static class BinTurner
{
    /// <summary>Turns the bin counter-clockwise by 90°. Its front left corner stays in place.</summary>
    public static void Turn(OrganizerProject project, Bin bin)
    {
        double depth = bin.Depth, inside = depth - 2 * bin.WallThickness(project);
        if (bin.IsComposite)
            foreach (var cell in bin.CompositeBins!)
                (cell.X, cell.Y, cell.Width, cell.Depth) = (bin.X + depth - (cell.Y - bin.Y + cell.Depth), bin.Y + cell.X - bin.X, cell.Depth, cell.Width);
        (bin.Width, bin.Depth) = (bin.Depth, bin.Width);
        bin.Shape = bin.Shape?.Turned();
        foreach (var part in bin.Partitions)
        {
            if (part.Orientation == PartitionOrientation.Vertical)
            {
                part.Orientation = PartitionOrientation.Horizontal;
                Reverse(part, inside);
            }
            else (part.Orientation, part.Offset) = (PartitionOrientation.Vertical, inside - part.Offset);
        }
        MoveLip(bin, wall => wall switch { LipWalls.Left => LipWalls.Front, LipWalls.Front => LipWalls.Right, LipWalls.Right => LipWalls.Back, _ => LipWalls.Left });
    }

    public static void Flip(OrganizerProject project, Bin bin, bool sideways)
    {
        var axis = sideways ? LayoutAxis.X : LayoutAxis.Y;
        double wall = bin.WallThickness(project);
        if (bin.IsComposite)
            foreach (var cell in bin.CompositeBins!) axis.SetStart(cell, axis.Start(bin) + axis.End(bin) - axis.End(cell));
        bin.Shape = bin.Shape?.Flipped(sideways);
        double inside = axis.Size(bin) - 2 * wall;
        foreach (var part in bin.Partitions)
            if (part.Orientation == axis.Crossing) part.Offset = inside - part.Offset;
            else Reverse(part, inside);
        MoveLip(bin, side => (sideways, side) switch
        {
            (true, LipWalls.Left) => LipWalls.Right, (true, LipWalls.Right) => LipWalls.Left, (false, LipWalls.Front) => LipWalls.Back, (false, LipWalls.Back) => LipWalls.Front, _ => side
        });
    }

    static void Reverse(BinPartition part, double length)
    {
        part.Start = length - part.Start - part.Length;
        (part.StartDetachedFromJoin, part.EndDetachedFromJoin) = (part.EndDetachedFromJoin, part.StartDetachedFromJoin);
    }

    static void MoveLip(Bin bin, Func<LipWalls, LipWalls> move) =>
        bin.LipWalls = new[] { LipWalls.Front, LipWalls.Back, LipWalls.Left, LipWalls.Right }.Where(w => bin.LipWalls.HasFlag(w)).Aggregate(LipWalls.None, (all, w) => all | move(w));
}
