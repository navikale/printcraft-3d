using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Converts between the 3D scene and the screen for the viewport's current camera.</summary>
sealed class Projection
{
    readonly Point3D position;
    readonly double width, height, focalLength;

    Projection(PerspectiveCamera camera, double width, double height, Vector3D right, Vector3D up, Vector3D forward)
    {
        (position, this.width, this.height, Right, Up, Forward) = (camera.Position, width, height, right, up, forward);
        focalLength = width / (2 * Math.Tan(camera.FieldOfView * Math.PI / 360));
    }

    public Vector3D Right { get; }
    public Vector3D Up { get; }
    public Vector3D Forward { get; }

    public static Projection? Of(Viewport3D viewport)
    {
        if (viewport.Camera is not PerspectiveCamera camera || viewport.ActualWidth < 1 || viewport.ActualHeight < 1) return null;
        var forward = camera.LookDirection;
        var right = Vector3D.CrossProduct(forward, camera.UpDirection);
        if (forward.LengthSquared < 1e-12 || right.LengthSquared < 1e-12) return null;
        forward.Normalize();
        right.Normalize();
        return new(camera, viewport.ActualWidth, viewport.ActualHeight, right, Vector3D.CrossProduct(right, forward), forward);
    }

    /// <returns>Null for points behind the camera.</returns>
    public Point? ToScreen(double x, double y, double z)
    {
        var offset = new Point3D(x, y, z) - position;
        double depth = Vector3D.DotProduct(offset, Forward);
        if (depth <= .1) return null;
        var screen = new Point(width / 2 + Vector3D.DotProduct(offset, Right) * focalLength / depth, height / 2 - Vector3D.DotProduct(offset, Up) * focalLength / depth);
        return double.IsFinite(screen.X) && double.IsFinite(screen.Y) ? screen : null;
    }

    /// <summary>Finds the point at a given height under a point on the screen.</summary>
    public Point? ToPlane(Point screen, double z)
    {
        var ray = Forward + Right * ((screen.X - width / 2) / focalLength) + Up * ((height / 2 - screen.Y) / focalLength);
        if (Math.Abs(ray.Z) < 1e-9) return null;
        double distance = (z - position.Z) / ray.Z;
        if (distance <= 0) return null;
        var hit = position + ray * distance;
        return double.IsFinite(hit.X) && double.IsFinite(hit.Y) ? new Point(hit.X, hit.Y) : null;
    }
}
