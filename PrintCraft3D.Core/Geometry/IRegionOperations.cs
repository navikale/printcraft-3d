namespace PrintCraft3D.Geometry;

/// <summary>An area in the plane, in the form its <see cref="IRegionOperations"/> uses.</summary>
public interface IRegion { }

/// <summary>Boolean operations on areas. The implementation wraps whichever geometry library the platform offers.</summary>
public interface IRegionOperations
{
    IRegion Empty { get; }
    IRegion FromOutline(Outline outline);
    IRegion FromRectangle(Rect2 rectangle);
    IRegion Union(IRegion a, IRegion b);
    IRegion Intersect(IRegion a, IRegion b);
    IRegion Subtract(IRegion a, IRegion b);

    /// <summary>The band within <paramref name="distance"/> of the region's boundary, on both sides, with round corners.</summary>
    IRegion BoundaryBand(IRegion region, double distance);

    bool Contains(IRegion region, (double X, double Y) point);

    /// <summary>The region's boundaries as polygons without repeated vertices.</summary>
    List<Outline> ToOutlines(IRegion region);
}
