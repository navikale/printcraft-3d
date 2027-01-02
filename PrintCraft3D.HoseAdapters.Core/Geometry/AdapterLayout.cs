using PrintCraft3D.Geometry;

namespace PrintCraft3D.HoseAdapters.Geometry;

/// <summary>A rounded rectangle around the axis of a pipe, which a circle and an oval are too.</summary>
public readonly record struct Section(double Half, double HalfDepth, double Radius)
{
    public bool IsRound => Half == HalfDepth && Radius == Half;
    public double Narrow => Math.Min(Half, HalfDepth);

    public static Section Of(End e, double size) => e.Form switch
    {
        EndShape.Round => new(size / 2, size / 2, size / 2), EndShape.Oval => new(e.Size / 2, e.Depth / 2, Math.Min(e.Size, e.Depth) / 2),
        _ => new(e.Size / 2, e.Depth / 2, Math.Min(e.CornerRadius, Math.Min(e.Size, e.Depth) / 2))
    };

    /// <summary>The same with a border around it.</summary>
    public Section Grown(double by) => new(Half + by, HalfDepth + by, Math.Max(.1, Math.Min(Radius + by, Math.Min(Half, HalfDepth) + by)));
    public static Section Between(Section a, Section b, double t) => new(a.Half + (b.Half - a.Half) * t, a.HalfDepth + (b.HalfDepth - a.HalfDepth) * t, a.Radius + (b.Radius - a.Radius) * t);

    /// <summary>Distance of the edge from the middle in a direction.</summary>
    public double At(double angle)
    {
        double c = Math.Abs(Math.Cos(angle)), s = Math.Abs(Math.Sin(angle)), x = Half - Radius, y = HalfDepth - Radius;
        if (c * (HalfDepth - Radius) >= s * Half) return Half / c;
        if (s * (Half - Radius) >= c * HalfDepth) return HalfDepth / s;
        double along = x * c + y * s;
        return along + Math.Sqrt(Math.Max(0, along * along - x * x - y * y + Radius * Radius));
    }

    /// <summary>Directions in which a corner begins, turns and ends.</summary>
    public IEnumerable<double> Corners()
    {
        if (IsRound) yield break;
        for (int k = 0; k <= 10; k++)
        {
            double a = k * Math.PI / 20, at = Math.Atan2(HalfDepth - Radius + Radius * Math.Sin(a), Half - Radius + Radius * Math.Cos(a));
            foreach (double all in new[] { at, Math.PI - at, Math.PI + at, 2 * Math.PI - at }) yield return all;
        }
    }
}

/// <summary>One end of an adapter. Places are distances from its tip.</summary>
public sealed class EndLayout
{
    /// <summary>What a pipe stops at in a sleeve.</summary>
    const double Stop = 1.5;
    const double Least = .8;

    public EndLayout(End e, double wall)
    {
        End = e;
        if (e.IsThread) (Diameter, Thread) = Threads.Of(e);
        else Diameter = e.Size;
        Base = Section.Of(e, Diameter);
        // Inner and outer edge where the end is widest or narrowest, as distance from the size it goes with
        double most = Base.Narrow - 1.5 - e.Kind switch { EndKind.Into => e.Play + (e.Steps - 1) * e.Step / 2 + e.Taper / 2, EndKind.Barb => Bite, EndKind.ThreadOutside => Thread!.Depth + e.Play / 2, _ => 0 };
        Wall = IsHollowed ? Math.Min(wall, Math.Max(Least, most)) : wall;
        IsThinner = Wall < wall - .01;
        Length = Math.Max(e.Length, Kinks().Last());
        if (e.Kind == EndKind.Flange) Length = Math.Max(Length, e.Plate + .5);
        HasStop = e.Kind is EndKind.Over or EndKind.ThreadInside && Base.Narrow > 4;
    }

    public End End { get; }
    /// <summary>Of a thread, over its crests.</summary>
    public double Diameter { get; }
    public ScrewThread? Thread { get; }
    public Section Base { get; }
    public double Wall { get; }
    /// <summary>True if the wall had to be thinner, to leave an opening.</summary>
    public bool IsThinner { get; }
    /// <summary>It can be longer than wanted, if steps or barbs need it.</summary>
    public double Length { get; }
    public bool HasStop { get; }
    /// <summary>Length with what a pipe stops at.</summary>
    public double Whole => Length + (HasStop ? Stop : 0);
    /// <summary>The wall goes inwards from the size.</summary>
    bool IsHollowed => End.Kind is EndKind.Into or EndKind.Barb or EndKind.ThreadOutside;
    bool IsSleeve => End.Kind == EndKind.Over;

    /// <summary>How deep the edges of barbs reach into a hose, and how far the pipe between them stays away from it.</summary>
    public double Bite => Math.Clamp(Diameter * .035, .4, 1.2);
    const double Loose = .15;
    double Barb => Bite + Loose;
    public double GripDepth => End.Kind == EndKind.ThreadInside && End.Grip != LidGrip.Smooth ? Math.Clamp(Diameter * .03, .8, 1.6) : 0;

    /// <summary>Where the edge changes its slope.</summary>
    IEnumerable<double> Kinks()
    {
        yield return 0;
        if (End.Kind == EndKind.Barb)
        {
            double each = Math.Max((End.Length - 2) / End.Barbs, Barb * 2.5);
            for (int k = 0; k < End.Barbs; k++)
            {
                yield return (k + 1) * each - Barb;
                yield return (k + 1) * each;
            }
            yield return End.Barbs * each + 2;
        }
        else if (End.Kind is EndKind.Over or EndKind.Into && End.Steps > 1)
        {
            double slope = End.Step / 2, each = Math.Max((End.Length + slope) / End.Steps, slope + 2);
            for (int k = 1; k <= End.Steps; k++)
            {
                yield return k * each - slope;
                if (k < End.Steps) yield return k * each;
            }
        }
    }

    /// <summary>The border of the side that touches the pipe or hose, as distance outwards from its size. Threads are extra.</summary>
    double Fit(double t)
    {
        var e = End;
        if (e.Kind is EndKind.Flange or EndKind.Open) return 0;
        if (e.Kind == EndKind.Barb)
        {
            double each = Math.Max((e.Length - 2) / e.Barbs, Barb * 2.5), along = t / each;
            int barb = (int)Math.Floor(along + 1e-9);
            if (barb >= e.Barbs) return -Loose;
            double u = t - barb * each, rise = each - Barb;
            return -Loose + Math.Clamp(u <= rise ? Barb * u / rise : each - u, 0, Barb);
        }
        if (e.IsThread) return 0;
        // Steps count from the body, where the size is the one that was given.
        double into = 0;
        if (e.Steps > 1)
        {
            double slope = e.Step / 2, each = Math.Max((e.Length + slope) / e.Steps, slope + 2), at = Math.Min(t / each, e.Steps - 1);
            int step = (int)Math.Floor(at + 1e-9);
            into = (e.Steps - 1 - step) * slope - Math.Clamp(t - (step + 1) * each + slope, 0, step < e.Steps - 1 ? slope : 0);
        }
        into += e.Taper / 2 * Math.Clamp(1 - t / Length, 0, 1);
        return IsSleeve ? e.Play + into : -e.Play - into;
    }

    /// <summary>Distance of the outside from the size at a place.</summary>
    /// <param name="along">The same place counted in the direction of the whole adapter, which the turns of a thread follow.</param>
    public double Outer(double t, double angle, double along)
    {
        var e = End;
        switch (e.Kind)
        {
            case EndKind.ThreadOutside:
                // It begins with a slope, and ends before the body.
                double ridge = Math.Min(Thread!.Ridge(angle, along), Math.Min(t, Length - t) + .2);
                return -Thread.Depth - e.Play / 2 + Math.Clamp(ridge, 0, Thread.Depth) - Math.Max(0, .4 - t);
            case EndKind.ThreadInside:
                // The grip ends in a slope before the body.
                double grip = GripDepth;
                return e.Play / 2 + Wall + grip - (grip > 0 ? Math.Min(Whole - t, grip * Relief.Grip(e.Grip, e.GripCount, angle, t, Diameter / 2 + Wall + grip)) : 0);
            case EndKind.Over: return Fit(Math.Min(t, Length)) + Wall;
            case EndKind.Into or EndKind.Barb: return Fit(t) - Chamfer(t);
            default: return Wall;
        }
    }

    /// <summary>The same for the inside.</summary>
    public double Inner(double t, double angle, double along)
    {
        double stop = HasStop ? Math.Clamp(t - Length, 0, Stop) : 0;
        return End.Kind switch
        {
            EndKind.ThreadOutside => -Thread!.Depth - End.Play / 2 - Wall,
            EndKind.ThreadInside => -Thread!.Depth + End.Play / 2 + (t <= Length ? Math.Clamp(Math.Max(Thread.Ridge(angle, along), Thread.Depth + .4 - t), 0, Thread.Depth + .4) * Math.Clamp(Length - t, 0, 1) : 0) - stop,
            EndKind.Over => Fit(Math.Min(t, Length)) + Chamfer(t) - stop,
            // Barbs have a smooth inside.
            EndKind.Barb => -Loose - Wall,
            EndKind.Into => Fit(t) - Wall,
            _ => 0
        };
    }

    /// <summary>Makes it easier to begin.</summary>
    static double Chamfer(double t) => Math.Max(0, .6 - t);

    /// <summary>Places along the end at which there have to be points.</summary>
    public IEnumerable<double> Stops()
    {
        var all = Kinks().Where(t => t <= Length).Concat(new[] { .4, .6, Length, Whole }).Concat(Enumerable.Range(1, 4).Select(k => Whole - GripDepth * k / 4)).ToList();
        bool isKnurled = GripDepth > 0 && End.Grip is LidGrip.Diamonds or LidGrip.Panels;
        if (Thread is not null || isKnurled)
        {
            double step = Math.Min(isKnurled ? .5 : 9, Thread is { } thread ? thread.Pitch / 12 : 9);
            // Long ends with fine knurls would take minutes.
            int count = Math.Min((int)Math.Ceiling(Length / step), Thread is { } turns ? Math.Max(240, (int)(Length / turns.Pitch * 8)) : 240);
            all.AddRange(Enumerable.Range(0, count + 1).Select(k => k * Length / count));
            if (Thread is not null) all.Add(Length - 1);
        }
        return all.Where(t => t >= 0 && t <= Whole).OrderBy(t => t);
    }

    /// <summary>The edges where the end meets the rest of the adapter.</summary>
    public Section OuterBody => Base.Grown(Outer(Whole, 0, 0));
    public Section InnerBody => Base.Grown(Inner(Whole, 0, 0));

    // ---- Flange

    /// <summary>The middles of the screws of a flange that have room.</summary>
    public IReadOnlyList<(double X, double Y)> Screws { get; private set; } = Array.Empty<(double, double)>();
    public int MissingScrews { get; private set; }

    public void PlaceScrews()
    {
        var e = End;
        if (e.Kind != EndKind.Flange) return;
        double hole = ScrewHole / 2, half = e.PlateSize / 2, at = e.Spacing / 2;
        var all = e.IsPlateSquare ? new[] { (at, at), (-at, at), (-at, -at), (at, -at) }.Take(e.Screws > 0 ? 4 : 0).ToList()
            : Enumerable.Range(0, e.Screws).Select(k => (k + .5) * 2 * Math.PI / e.Screws).Select(a => (at * Math.Cos(a), at * Math.Sin(a))).ToList();
        var outer = Base.Grown(Wall);
        bool Fits((double X, double Y) q)
        {
            double out_ = Math.Sqrt(q.X * q.X + q.Y * q.Y);
            bool isOnPlate = e.IsPlateSquare ? at + hole + 1.5 <= half : out_ + hole + 1.5 <= half;
            return isOnPlate && Enumerable.Range(0, 48).All(k => k * Math.PI / 24 is var a && Math.Sqrt(Math.Pow(outer.At(a) * Math.Cos(a) - q.X, 2) + Math.Pow(outer.At(a) * Math.Sin(a) - q.Y, 2)) > hole + .8) && out_ > outer.At(Math.Atan2(q.Y, q.X));
        }
        Screws = all.Where(Fits).ToList();
        // Too many on a circle would run into each other.
        if (!e.IsPlateSquare && e.Screws > 1 && 2 * at * Math.Sin(Math.PI / e.Screws) < 2 * hole + 1) Screws = Array.Empty<(double, double)>();
        MissingScrews = all.Count - Screws.Count;
    }
    public double ScrewHole => End.Screw + .5;
    /// <summary>Half the width of the flange, which is at least large enough for the pipe on it.</summary>
    public double PlateHalf
    {
        get
        {
            var pipe = Base.Grown(Wall);
            double least = End.IsPlateSquare ? Math.Max(pipe.Half, pipe.HalfDepth) : Enumerable.Range(0, 48).Select(k => k * Math.PI / 24).Concat(pipe.Corners()).Max(pipe.At);
            return Math.Max(End.PlateSize / 2, least + 1);
        }
    }
}

/// <summary>The measures of an adapter. Its axis begins at zero and goes up, and then bends to the right.</summary>
public sealed class AdapterLayout
{
    public AdapterLayout(Adapter a)
    {
        Adapter = a;
        (Below, Above) = (new(a.Below, a.Wall), new(a.Above, a.Wall));
        Below.PlaceScrews();
        Above.PlaceScrews();
        // No steeper than 45°, in every direction and on both sides of the wall
        double Most(Section one, Section other) => Enumerable.Range(0, 180).Select(k => k * Math.PI / 90).Concat(one.Corners()).Concat(other.Corners()).Max(x => Math.Abs(one.At(x) - other.At(x)));
        Needed = Math.Max(Most(Below.OuterBody, Above.OuterBody), Most(Below.InnerBody, Above.InnerBody));
        Middle = Math.Max(a.Middle, Needed);
        if (Middle < .5 && Needed > 1e-6) Middle = .5;
        Bend = a.Bend * Math.PI / 180;
        // The bend is where the pipe is narrower.
        IsBentAbove = Above.OuterBody.Half <= Below.OuterBody.Half;
        BendRadius = Math.Max(a.BendRadius, (IsBentAbove ? Above : Below).OuterBody.Half + 1);
        BendLength = Bend * BendRadius;
        BendStart = Below.Whole + (IsBentAbove ? Middle : 0);
        Length = Below.Whole + Middle + BendLength + Above.Whole;
        IsTurnedOver = a.Above.Kind == EndKind.Flange && a.Below.Kind != EndKind.Flange;
        Angles = AllAngles();
    }

    public Adapter Adapter { get; }
    public EndLayout Below { get; }
    public EndLayout Above { get; }
    /// <summary>Length between the ends that the slope needs, and what it is.</summary>
    public double Needed { get; }
    public double Middle { get; }
    public double Bend { get; }
    public double BendRadius { get; }
    public double BendLength { get; }
    double BendStart { get; }
    bool IsBentAbove { get; }
    /// <summary>Along the axis.</summary>
    public double Length { get; }
    /// <summary>It is printed standing on its upper end, because that has a flange.</summary>
    public bool IsTurnedOver { get; }

    /// <summary>Directions of the points of each ring. All rings have the same.</summary>
    public IReadOnlyList<double> Angles { get; }

    double[] AllAngles()
    {
        int Count(EndLayout e) => e.GripDepth > 0 ? e.End.Grip is LidGrip.Ribs or LidGrip.Scallops ? 8 * e.End.GripCount : (int)(Math.PI * e.Diameter / .6) : 0;
        int count = Math.Clamp(Math.Max(Count(Below), Count(Above)), 144, 720);
        var sections = new[] { Below.OuterBody, Below.InnerBody, Above.OuterBody, Above.InnerBody }.Distinct();
        var all = Enumerable.Range(0, count).Select(k => k * 2 * Math.PI / count).Concat(sections.SelectMany(s => s.Corners()).Select(x => (x + 2 * Math.PI) % (2 * Math.PI))).OrderBy(x => x).ToList();
        // Points that nearly coincide make bad triangles.
        var result = new List<double>();
        foreach (double x in all) if ((result.Count == 0 || x - result[^1] > .002) && x < 2 * Math.PI - .002) result.Add(x);
        return result.ToArray();
    }

    /// <summary>Brings a place beside the axis into space.</summary>
    public V3 Place(double x, double y, double along)
    {
        double into = along - BendStart, turned = Bend == 0 ? 0 : Math.Clamp(into / BendRadius, 0, Bend), rest = into - turned * BendRadius;
        double cx = BendRadius * (1 - Math.Cos(turned)), cz = BendStart + BendRadius * Math.Sin(turned);
        return new(cx + x * Math.Cos(turned) + rest * Math.Sin(turned), y, cz - x * Math.Sin(turned) + rest * Math.Cos(turned));
    }

    /// <summary>The way from the assembled adapter to one that stands on its upper end.</summary>
    public V3 TurnedOver(V3 v)
    {
        var origin = Place(0, 0, Length);
        var (x, z) = (v.X - origin.X, v.Z - origin.Z);
        double c = Math.Cos(Bend), s = Math.Sin(Bend);
        return new(x * c - z * s, -v.Y, -(x * s + z * c));
    }

    /// <summary>The edge of a ring at a place along the axis.</summary>
    public double Radius(bool isOuter, double angle, double along)
    {
        double high = Length - along;
        if (along <= Below.Whole + 1e-9) return Edge(Below, along, angle, along);
        if (high <= Above.Whole + 1e-9) return Edge(Above, Math.Max(0, high), angle, -high);
        double start = IsBentAbove ? Below.Whole : Below.Whole + BendLength, t = Middle <= 0 ? 1 : Math.Clamp((along - start) / Middle, 0, 1);
        return isOuter ? Section.Between(Below.OuterBody, Above.OuterBody, t).At(angle) : Section.Between(Below.InnerBody, Above.InnerBody, t).At(angle);

        double Edge(EndLayout e, double t, double a, double z) => e.Base.Grown(isOuter ? e.Outer(t, a, z) : e.Inner(t, a, z)).At(a);
    }

    /// <summary>All places along the axis with a ring.</summary>
    public IReadOnlyList<double> Stops()
    {
        var all = Below.Stops().Concat(Above.Stops().Select(t => Length - t)).ToList();
        double start = Below.Whole, end = Length - Above.Whole;
        all.AddRange(new[] { start, IsBentAbove ? start + Middle : start + BendLength, end });
        // Between round and other shapes, edges are curved.
        int pieces = Below.Base.IsRound && Above.Base.IsRound ? 1 : 12, turns = Math.Max(1, (int)Math.Ceiling(Adapter.Bend / 4));
        double middle = IsBentAbove ? start : start + BendLength;
        all.AddRange(Enumerable.Range(0, pieces + 1).Select(k => middle + Middle * k / pieces));
        if (Bend > 0) all.AddRange(Enumerable.Range(0, turns + 1).Select(k => BendStart + BendLength * k / turns));
        all.Sort();
        var result = new List<double> { 0 };
        foreach (double s in all) if (s - result[^1] > .02 && s < Length - .02) result.Add(s);
        result.Add(Length);
        return result;
    }
}
