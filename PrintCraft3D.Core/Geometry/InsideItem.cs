namespace PrintCraft3D.Geometry;

/// <summary>A divider, a group of cells in a loose block, or a wall between the compartments of one.</summary>
public enum InsidePart { Divider, Cells, Wall }

/// <summary>Names something inside a container.</summary>
/// <param name="Owner">Index of the container.</param>
/// <param name="Group">Tells dividers in different places apart. Of a wall, the group of cells it belongs to.</param>
/// <param name="IsAcross">True for what runs from left to right, and so moves to the front and the back.</param>
public readonly record struct InsideId(int Owner, InsidePart Part, int Group, bool IsAcross, int Index)
{
    /// <summary>The group of cells it is or belongs to, or -1.</summary>
    public int Section => Part switch { InsidePart.Cells => Index, InsidePart.Wall => Group, _ => -1 };
    public static InsideId Cells(int owner, int section) => new(owner, InsidePart.Cells, 0, false, section);
}

/// <summary>Where something is while it is dragged.</summary>
/// <param name="Area">What it covers there, seen from above.</param>
/// <param name="Room">The free space on both sides of a divider.</param>
/// <param name="Id">What it is called there, since groups of cells can change their order.</param>
/// <param name="At">The new place of a divider, as a share of the room it divides.</param>
/// <param name="Block">The new design of the block, for what belongs to one.</param>
public sealed record InsideStep(double X, double Y, Rect2 Area, (double Before, double After)? Room, InsideId Id, double At = 0, InsertDesign? Block = null)
{
    /// <summary>The corners of what it covers, for what is slanted.</summary>
    public Outline? Shape { get; init; }
}

/// <summary>Something inside a container that can be picked and moved.</summary>
/// <param name="Area">What it covers, seen from above.</param>
/// <param name="Follow">Finds the place that is closest to where it is dragged. Gets the way to the right and to the back, and the step for even sizes, or 0 for none.</param>
public sealed record InsideItem(InsideId Id, Rect2 Area, double Low, double Top, Func<double, double, double, InsideStep> Follow)
{
    const double Least = 5, Snap = 1.5;

    /// <summary>How far it moves when the container is opened.</summary>
    public V3 Slide { get; init; }
    /// <summary>How far a leaning container shifts it to the front, by the height.</summary>
    public Func<double, double> Lean { get; init; } = _ => 0;
    /// <summary>The corners of what it covers, for what is slanted. They go around a rectangle.</summary>
    public Outline? Shape { get; init; }
    /// <summary>The item when it is held at some place, for what turns and so does not follow in the same way everywhere.</summary>
    public Func<double, double, InsideItem>? Held { get; init; }

    /// <summary>A plate that turns around the middle, between its neighbors.</summary>
    /// <param name="angle">Where it is now.</param>
    /// <param name="before">The angle to the neighbor at the right, and at the left.</param>
    /// <param name="zero">The angle at which shares of the whole turn begin.</param>
    public static InsideItem Spoke(InsideId id, double angle, double from, double to, double thickness, double low, double top, double before, double after, double zero)
    {
        const double even = Math.PI / 36;
        double least = (thickness + Least) / to, middle = (from + to) / 2;
        Outline Around(double a)
        {
            var (cos, sin, half) = (Math.Cos(a), Math.Sin(a), thickness / 2);
            return new[] { (from, -half), (to, -half), (to, half), (from, half) }.Select(q => (q.Item1 * cos - q.Item2 * sin, q.Item1 * sin + q.Item2 * cos)).ToList();
        }
        InsideItem At(double heldX, double heldY) => new(id, Polygons.Bounds(Around(angle)), low, top, (x, y, step) =>
        {
            double by = Math.IEEERemainder(Math.Atan2(heldY + y, heldX + x) - Math.Atan2(heldY, heldX), 2 * Math.PI);
            if (step > 0) by = Math.Round((angle + by - zero) / even) * even + zero - angle;
            by = Math.Clamp(by, -Math.Max(0, before - least), Math.Max(0, after - least));
            var (shape, share) = (Around(angle + by), (angle + by - zero) / (2 * Math.PI));
            return new(to * (Math.Cos(angle + by) - Math.Cos(angle)), to * (Math.Sin(angle + by) - Math.Sin(angle)), Polygons.Bounds(shape), null, id, share - Math.Floor(share)) { Shape = shape };
        }) { Shape = Around(angle), Held = At };
        return At(middle * Math.Cos(angle), middle * Math.Sin(angle));
    }

    /// <summary>A divider that can stand anywhere between its neighbors.</summary>
    /// <param name="at">Its place, as a share of the length.</param>
    /// <param name="before">Free space at the left or in front of it.</param>
    /// <param name="ends">Between which places it has to stay, as shares. Null for everywhere.</param>
    public static InsideItem Divider(InsideId id, Rect2 area, double low, double top, double at, double length, double before, double after, (double From, double To)? ends = null) => new(id, area, low, top, (x, y, step) =>
    {
        double by = id.IsAcross ? y : x;
        if (step > 0) by = Math.Abs(before + by - (after - by)) < 2 * Snap ? (after - before) / 2 : Math.Round((before + by) / step) * step - before;
        var (least, most) = (-Math.Max(0, before - Least), Math.Max(0, after - Least));
        if (ends is var (from, to)) (least, most) = (Math.Min(0, Math.Max(least, (from - at) * length)), Math.Max(0, Math.Min(most, (to - at) * length)));
        by = Math.Clamp(by, least, most);
        return Moved(id, area, by, at + by / length) with { Room = (before + by, after - by) };
    });

    /// <summary>A loose divider that can stand in some places only.</summary>
    /// <param name="places">The ways to them, with the share that stands for each.</param>
    public static InsideItem Slotted(InsideId id, Rect2 area, double low, double top, IReadOnlyList<(double By, double At)> places) => new(id, area, low, top, (x, y, _) =>
    {
        var (by, at) = places.MinBy(p => Math.Abs(p.By - (id.IsAcross ? y : x)));
        return Moved(id, area, by, at);
    });

    static InsideStep Moved(InsideId id, Rect2 area, double by, double at) =>
        id.IsAcross ? new(0, by, area with { Y = area.Y + by }, null, id, at) : new(by, 0, area with { X = area.X + by }, null, id, at);

    /// <summary>The free space on both sides of every divider in a row.</summary>
    public static (double Before, double After)[] Rooms(IReadOnlyList<(double Middle, double Thickness)> dividers, double from, double to) => dividers.Select((d, k) =>
    {
        double before = d.Middle - from, after = to - d.Middle;
        for (int i = 0; i < dividers.Count; i++)
        {
            if (i == k) continue;
            double way = dividers[i].Middle - d.Middle;
            if (way > 0 || way == 0 && i > k) after = Math.Min(after, way - dividers[i].Thickness / 2);
            else before = Math.Min(before, -way - dividers[i].Thickness / 2);
        }
        return (before - d.Thickness / 2, after - d.Thickness / 2);
    }).ToArray();

    public InsideItem Of(int owner) => this with { Id = Id with { Owner = owner }, Held = Held is null ? null : (x, y) => Held(x, y).Of(owner), Follow = (x, y, step) => Follow(x, y, step) is var s ? s with { Id = s.Id with { Owner = owner } } : s };

    public InsideItem Placed(double dx, double dy, double dz)
    {
        Rect2 Put(Rect2 r) => r with { X = r.X + dx, Y = r.Y + dy };
        Outline? Moved(Outline? o) => o is null ? null : Outlines.Translate(o, dx, dy);
        return this with
        {
            Area = Put(Area), Shape = Moved(Shape), Low = Low + dz, Top = Top + dz, Lean = z => Lean(z - dz), Held = Held is null ? null : (x, y) => Held(x - dx, y - dy).Placed(dx, dy, dz),
            Follow = (x, y, step) => Follow(x, y, step) is var s ? s with { Area = Put(s.Area), Shape = Moved(s.Shape) } : s
        };
    }

    /// <summary>Turned from the front to the back of something.</summary>
    public InsideItem Turned(double width, double depth)
    {
        Rect2 Put(Rect2 r) => new(width - r.Right, depth - r.Bottom, r.Width, r.Height);
        Outline? Around(Outline? o) => o?.ConvertAll(q => (width - q.X, depth - q.Y));
        return this with
        {
            Shape = Around(Shape), Held = Held is null ? null : (x, y) => Held(width - x, depth - y).Turned(width, depth),
            Area = Put(Area), Slide = new(-Slide.X, -Slide.Y, Slide.Z),
            Follow = (x, y, step) => Follow(-x, -y, step) is var s ? s with { X = -s.X, Y = -s.Y, Area = Put(s.Area), Shape = Around(s.Shape), Room = s.Room is { } q ? (q.After, q.Before) : null } : s
        };
    }

    /// <summary>True if a point of the model belongs to it.</summary>
    public bool Contains(V3 q) => q.Z > Low - .5 && q.Z < Top + 1 && Area.Inflate(.15).Contains((q.X, q.Y + Lean(q.Z))) && (Shape is null || IsWithin(Shape, q.X, q.Y + Lean(q.Z)));

    static bool IsWithin(Outline corners, double x, double y)
    {
        bool Between((double X, double Y) from, (double X, double Y) to)
        {
            var (across, along) = (to.X - from.X, to.Y - from.Y);
            double length = Math.Sqrt(across * across + along * along), at = ((x - from.X) * across + (y - from.Y) * along) / length;
            return at > -.15 && at < length + .15;
        }
        return Between(corners[0], corners[1]) && Between(corners[1], corners[2]);
    }
}

/// <summary>What is picked inside a container. The 3D view and the panels share it.</summary>
public sealed class InsidePick
{
    public InsideId? Id { get; private set; }
    public event Action? Changed;

    public void Set(InsideId? id)
    {
        if (id == Id) return;
        Id = id;
        Changed?.Invoke();
    }
}
