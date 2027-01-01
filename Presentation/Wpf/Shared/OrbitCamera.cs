using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;

namespace PrintCraft3D.ToolViews;

/// <summary>A camera that circles around the model, always upright.</summary>
sealed class OrbitCamera
{
    const double DegreesPerPixel = .4, FieldOfView = 35;

    readonly Viewport3D viewport;
    readonly PerspectiveCamera camera = new() { FieldOfView = FieldOfView, UpDirection = new(0, 0, 1), NearPlaneDistance = 1 };
    double turn = -62, tilt = 28, distance = 500;
    Point3D target;

    public OrbitCamera(Viewport3D viewport)
    {
        this.viewport = viewport;
        viewport.Camera = camera;
        Apply();
    }

    /// <summary>The model is seen from another place.</summary>
    public event Action? Changed;

    /// <summary>Where a point is on the screen. Null behind the camera.</summary>
    public Point? Project(Point3D point)
    {
        var (ahead, right, up) = Axes();
        var from = point - camera.Position;
        double depth = Vector3D.DotProduct(from, ahead);
        if (depth < camera.NearPlaneDistance || viewport.ActualWidth < 1) return null;
        double scale = Scale(depth);
        return new(viewport.ActualWidth / 2 + Vector3D.DotProduct(from, right) * scale, viewport.ActualHeight / 2 - Vector3D.DotProduct(from, up) * scale);
    }

    /// <summary>How large a millimeter is at a point, if it is seen from the side.</summary>
    public double PixelsPerMillimeter(Point3D point) => Scale(Math.Max(camera.NearPlaneDistance, Vector3D.DotProduct(point - camera.Position, Axes().Ahead)));

    /// <summary>The way along a line to where it passes closest under a point of the screen. Null if the line points at the camera.</summary>
    /// <param name="axis">Of length 1.</param>
    public double? Along(Point3D start, Vector3D axis, Point at)
    {
        var (ahead, right, up) = Axes();
        double scale = Scale(1);
        var ray = ahead + right * ((at.X - viewport.ActualWidth / 2) / scale) - up * ((at.Y - viewport.ActualHeight / 2) / scale);
        ray.Normalize();
        var between = start - camera.Position;
        double common = Vector3D.DotProduct(axis, ray), rest = 1 - common * common;
        return rest < 1e-4 ? null : (common * Vector3D.DotProduct(ray, between) - Vector3D.DotProduct(axis, between)) / rest;
    }

    /// <summary>The place at some height that is seen at a point of the screen. Null if there is none.</summary>
    public Point? OnPlane(Point at, double height)
    {
        if (viewport.ActualWidth < 1) return null;
        var (ahead, right, up) = Axes();
        double scale = Scale(1);
        var ray = ahead + right * ((at.X - viewport.ActualWidth / 2) / scale) - up * ((at.Y - viewport.ActualHeight / 2) / scale);
        double far = Math.Abs(ray.Z) < 1e-9 ? -1 : (height - camera.Position.Z) / ray.Z;
        return far <= 0 ? null : new(camera.Position.X + ray.X * far, camera.Position.Y + ray.Y * far);
    }

    (Vector3D Ahead, Vector3D Right, Vector3D Up) Axes()
    {
        var ahead = camera.LookDirection;
        ahead.Normalize();
        var right = Vector3D.CrossProduct(ahead, camera.UpDirection);
        right.Normalize();
        return (ahead, right, Vector3D.CrossProduct(right, ahead));
    }

    double Scale(double depth) => viewport.ActualWidth / 2 / (depth * Math.Tan(FieldOfView * Math.PI / 360));

    /// <summary>Shows a box completely, seen from where the camera is.</summary>
    public void Fit(Rect3D box)
    {
        target = box.Location + new Vector3D(box.SizeX, box.SizeY, box.SizeZ) / 2;
        double radius = new Vector3D(box.SizeX, box.SizeY, box.SizeZ).Length / 2, half = FieldOfView * Math.PI / 360;
        // The field of view counts across; a wide window shows less of the height.
        // Large views keep room for the title, the hints and the sizes around the model.
        double height = viewport.ActualHeight > 400 ? viewport.ActualHeight - 110 : viewport.ActualHeight;
        if (viewport.ActualWidth > height && height > 0) half = Math.Atan(Math.Tan(half) * height / viewport.ActualWidth);
        distance = Math.Max(20, radius / Math.Sin(half));
        Apply();
    }

    public void Orbit(Vector pixels)
    {
        turn -= pixels.X * DegreesPerPixel;
        tilt = Math.Clamp(tilt + pixels.Y * DegreesPerPixel, -89, 89);
        Apply();
    }

    public void Pan(Vector pixels)
    {
        double scale = 2 * distance * Math.Tan(FieldOfView * Math.PI / 360) / Math.Max(1, viewport.ActualWidth);
        var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection);
        right.Normalize();
        var up = Vector3D.CrossProduct(right, camera.LookDirection);
        up.Normalize();
        target += right * (-pixels.X * scale) + up * (pixels.Y * scale);
        Apply();
    }

    /// <param name="factor">Above 1 to come closer.</param>
    public void Zoom(double factor)
    {
        distance = Math.Clamp(distance / factor, 20, 20000);
        Apply();
    }

    void Apply()
    {
        double a = turn * Math.PI / 180, b = tilt * Math.PI / 180;
        var offset = new Vector3D(Math.Cos(b) * Math.Cos(a), Math.Cos(b) * Math.Sin(a), Math.Sin(b)) * distance;
        (camera.Position, camera.LookDirection) = (target + offset, -offset);
        Changed?.Invoke();
    }
}
