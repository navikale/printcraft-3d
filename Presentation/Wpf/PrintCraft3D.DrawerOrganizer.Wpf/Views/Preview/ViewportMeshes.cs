using System.Windows.Media;
using System.Windows.Media.Media3D;
using PrintCraft3D.DrawerOrganizer.Geometry;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.DrawerOrganizer.Views.Preview;

/// <summary>Turns triangle meshes into WPF models.</summary>
static class ViewportMeshes
{
    public static GeometryModel3D Model(MeshGeometry3D mesh, Color color)
    {
        var material = new DiffuseMaterial(new SolidColorBrush(color));
        return new(mesh, material) { BackMaterial = material };
    }

    /// <summary>Converts a mesh, with normals that are smooth across rounded corners but not across edges.</summary>
    public static MeshGeometry3D Convert(TriangleMesh mesh)
    {
        const double smoothAngle = .85;
        var result = new MeshGeometry3D();
        foreach (var v in mesh.Vertices) result.Positions.Add(new(v.X, v.Y, v.Z));
        // Faces do not share vertices, so look for the same position instead.
        var places = mesh.Vertices.Select(v => ((long)Math.Round(v.X * 1000), (long)Math.Round(v.Y * 1000), (long)Math.Round(v.Z * 1000))).ToArray();
        var normalsAt = new Dictionary<(long, long, long), List<Vector3D>>();
        var faceNormals = new List<Vector3D>(mesh.Faces.Count);
        foreach (var (a, b, c) in mesh.Faces)
        {
            var normal = Vector3D.CrossProduct(result.Positions[b] - result.Positions[a], result.Positions[c] - result.Positions[a]);
            if (normal.LengthSquared > 1e-12) normal.Normalize();
            else normal = new(0, 0, 1);
            if (Math.Abs(normal.Z) > .9999) normal = new(0, 0, 1);
            faceNormals.Add(normal);
            foreach (int i in new[] { a, b, c })
            {
                result.TriangleIndices.Add(i);
                if (!normalsAt.TryGetValue(places[i], out var incident)) normalsAt[places[i]] = incident = new();
                incident.Add(normal);
            }
        }
        for (int i = 0; i < places.Length; i++)
        {
            var face = faceNormals[Math.Min(i / 3, faceNormals.Count - 1)];
            var smooth = new Vector3D();
            foreach (var other in normalsAt[places[i]]) if (Vector3D.DotProduct(face, other) > smoothAngle) smooth += other;
            if (smooth.LengthSquared < 1e-12) smooth = face;
            smooth.Normalize();
            result.Normals.Add(smooth);
        }
        return result;
    }

    /// <summary>A darker surface just above the floor, so the inside of a bin stands out.</summary>
    public static GeometryModel3D? InteriorFloor(Bin bin, OrganizerProject project, Color binColor)
    {
        const double shade = .58;
        var color = Color.FromRgb((byte)(binColor.R * shade), (byte)(binColor.G * shade), (byte)(binColor.B * shade));
        if (bin.HasOutline)
        {
            var floor = OutlineBinMesher.BuildFloorSurface(bin, project, project.Floor + .03);
            return floor.Faces.Count == 0 ? null : Model(Convert(floor), color);
        }
        double wall = bin.WallThickness(project), x0 = bin.X + wall, x1 = bin.X + bin.Width - wall, y0 = bin.Y + wall, y1 = bin.Y + bin.Depth - wall, z = Math.Min(bin.Height, project.Floor + .003);
        if (x1 <= x0 || y1 <= y0) return null;
        double r = Math.Clamp(BinOutlines.CornerRadius(bin, project) - wall, .05, Math.Min(x1 - x0, y1 - y0) * .45);
        var mesh = new MeshGeometry3D();
        mesh.Positions.Add(new((x0 + x1) / 2, (y0 + y1) / 2, z));
        foreach (var (x, y, start) in new[] { (x1 - r, y1 - r, 0.0), (x0 + r, y1 - r, 90.0), (x0 + r, y0 + r, 180.0), (x1 - r, y0 + r, 270.0) })
            for (int step = 0; step <= 6; step++)
            {
                double angle = (start + step * 15) * Math.PI / 180;
                mesh.Positions.Add(new(x + r * Math.Cos(angle), y + r * Math.Sin(angle), z));
            }
        int corners = mesh.Positions.Count - 1;
        for (int i = 0; i < corners; i++) foreach (int corner in new[] { 0, i + 1, (i + 1) % corners + 1 }) mesh.TriangleIndices.Add(corner);
        return Model(mesh, color);
    }

    public static MeshGeometry3D Prism(Outline outline, double bottom, double top)
    {
        var mesh = new TriangleMesh();
        mesh.AddPrism(outline, bottom, top);
        return Convert(mesh);
    }
}
