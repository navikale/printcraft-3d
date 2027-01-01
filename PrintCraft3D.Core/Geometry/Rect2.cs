namespace PrintCraft3D.Geometry;

/// <summary>An axis-aligned rectangle. Edges belong to it, so touching rectangles intersect.</summary>
public readonly record struct Rect2(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public static Rect2 Between((double X, double Y) a, (double X, double Y) b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public bool Contains((double X, double Y) q) => q.X >= X && q.X - Width <= X && q.Y >= Y && q.Y - Height <= Y;
    public bool IntersectsWith(Rect2 o) => o.X <= Right && o.Right >= X && o.Y <= Bottom && o.Bottom >= Y;
    public Rect2 Inflate(double by) => new(X - by, Y - by, Width + 2 * by, Height + 2 * by);

    /// <summary>True if less than <paramref name="gap"/>, give or take <paramref name="tolerance"/>, separates the two.</summary>
    public bool IsCloserThan(double gap, Rect2 o, double tolerance) =>
        X < o.X + o.Width + gap - tolerance && X + Width + gap - tolerance > o.X && Y < o.Y + o.Height + gap - tolerance && Y + Height + gap - tolerance > o.Y;
}
