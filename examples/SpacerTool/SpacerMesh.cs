using PrintCraft3D.Geometry;

namespace Example.Spacer;

/// <summary>Shapes know nothing of the user interface, so they can be tested without it.</summary>
public static class SpacerMesh
{
    public static TriangleMesh Build(double outside, double hole, double height)
    {
        var mesh = new TriangleMesh();
        // An outline, its holes, and where a point of the outline goes at each height
        Solids.Prism(mesh, Shapes.Circle(0, 0, outside / 2), new[] { Shapes.Circle(0, 0, hole / 2) }, (x, y, z) => new(x, y, z), 0, height);
        return mesh;
    }
}
