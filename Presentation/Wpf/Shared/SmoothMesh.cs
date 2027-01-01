using System.Windows.Media.Media3D;
using PrintCraft3D.Geometry;

namespace PrintCraft3D.ToolViews;

static class SmoothMesh
{
    /// <summary>Converts a mesh, with normals that are smooth on curves but not across edges.</summary>
    public static MeshGeometry3D Convert(TriangleMesh mesh, int from, int to)
    {
        const double smooth = .85;
        var faces = mesh.Faces.Where(f => f.A >= from && f.A < to).ToArray();
        var normals = new Vector3D[faces.Length];
        var around = new List<int>[to - from];
        for (int i = 0; i < faces.Length; i++)
        {
            var (a, b, c) = faces[i];
            var n = V3.Cross(mesh.Vertices[b] - mesh.Vertices[a], mesh.Vertices[c] - mesh.Vertices[a]);
            // Kept as long as the face is large, so slivers do not tint their surroundings.
            normals[i] = new(n.X, n.Y, n.Z);
            (around[a - from] ??= new(6)).Add(i);
            (around[b - from] ??= new(6)).Add(i);
            (around[c - from] ??= new(6)).Add(i);
        }
        var (points, directions, indices) = (new List<Point3D>(faces.Length), new List<Vector3D>(faces.Length), new List<int>(faces.Length * 3));
        var added = new Dictionary<(int Vertex, Vector3D Normal), int>(faces.Length);
        for (int i = 0; i < faces.Length; i++)
        {
            var own = normals[i];
            if (own.LengthSquared < 1e-14) continue;
            own.Normalize();
            var (a, b, c) = faces[i];
            for (int k = 0; k < 3; k++)
            {
                int vertex = k == 0 ? a : k == 1 ? b : c;
                var sum = new Vector3D();
                foreach (int other in around[vertex - from]) if (Vector3D.DotProduct(own, normals[other]) >= smooth * normals[other].Length) sum += normals[other];
                sum.Normalize();
                // Rounded, so faces that agree share their corner.
                var key = (vertex, new Vector3D(Math.Round(sum.X, 3), Math.Round(sum.Y, 3), Math.Round(sum.Z, 3)));
                if (!added.TryGetValue(key, out int index))
                {
                    added[key] = index = points.Count;
                    var v = mesh.Vertices[vertex];
                    points.Add(new(v.X, v.Y, v.Z));
                    directions.Add(sum);
                }
                indices.Add(index);
            }
        }
        var result = new MeshGeometry3D { Positions = new(points), Normals = new(directions), TriangleIndices = new(indices) };
        result.Freeze();
        return result;
    }
}
