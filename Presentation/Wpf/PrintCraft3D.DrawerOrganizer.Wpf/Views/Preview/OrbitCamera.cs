using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Moves the viewport's camera around the drawer.</summary>
sealed class OrbitCamera
{
    const double DegreesPerPixel = .45;
    readonly Viewport3D viewport;
    public OrbitCamera(Viewport3D viewport) => this.viewport = viewport;

    PerspectiveCamera? Camera => viewport.Camera as PerspectiveCamera;

    /// <summary>Looks at a block of the given size.</summary>
    public void Reset(double width, double depth, double height, double left = 0, double front = 0)
    {
        // With room for the sizes around it.
        double size = Math.Max(Math.Max(width, depth), height) * 1.2;
        var target = new Point3D(left + width / 2, front + depth / 2, Math.Max(height, 10) * .42);
        var position = target + new Vector3D(-size * .72, -size * .95, size * 1.72);
        viewport.Camera = new PerspectiveCamera(position, target - position, new Vector3D(0, 0, 1), 45);
    }

    /// <param name="factor">Above 1 to come closer.</param>
    public void Zoom(double factor)
    {
        if (Camera is { } camera) camera.Position += camera.LookDirection * (1 - 1 / factor);
    }

    public void Orbit(Vector pixels, Point3D center)
    {
        if (Camera is not { } camera) return;
        var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection);
        if (right.LengthSquared < 1e-8) right = new(1, 0, 0);
        right.Normalize();
        var rotation = Matrix3D.Identity;
        rotation.Rotate(new Quaternion(new(0, 0, 1), -pixels.X * DegreesPerPixel));
        rotation.Rotate(new Quaternion(right, -pixels.Y * DegreesPerPixel));
        var offset = rotation.Transform(camera.Position - center);
        var up = rotation.Transform(camera.UpDirection);
        if (Math.Abs(Vector3D.DotProduct(offset, up)) > offset.Length * .985) up = new(0, 1, 0);
        (camera.Position, camera.LookDirection, camera.UpDirection) = (center + offset, -offset, up);
    }

    public void Pan(Vector pixels)
    {
        if (Camera is not { } camera || Projection.Of(viewport) is not { } projection) return;
        double scale = 2 * camera.LookDirection.Length * Math.Tan(camera.FieldOfView * Math.PI / 360) / Math.Max(1, viewport.ActualHeight);
        camera.Position += projection.Right * (-pixels.X * scale) + projection.Up * (pixels.Y * scale);
    }
}
