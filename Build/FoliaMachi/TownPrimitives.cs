using System.Numerics;
using WinExSpectrumTest.Effects.Folia;

namespace FoliaMachiAssets;

internal static class TownPrimitives
{
    internal static TownGeometry Box(double width, double height, double depth)
    {
        var positions = new List<Vector3>(24);
        var normals = new List<Vector3>(24);
        var indices = new List<int>(36);
        var uvs = new List<Vector2>(24);
        AddPlane(Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX, -depth, -height, width);
        AddPlane(Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX, depth, -height, -width);
        AddPlane(Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, width, depth, height);
        AddPlane(Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, width, -depth, -height);
        AddPlane(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, width, -height, depth);
        AddPlane(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, -width, -height, -depth);
        return new(positions.ToArray(), normals.ToArray(), uvs.ToArray(), null, indices.ToArray(), null, height);

        void AddPlane(Vector3 u, Vector3 v, Vector3 axis, double w, double h, double length)
        {
            int start = positions.Count;
            for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++)
            {
                positions.Add(u * (float)((x - 0.5) * w) + v * (float)((y - 0.5) * h) + axis * (float)(length * 0.5));
                normals.Add(axis * Math.Sign(length));
                uvs.Add(new(x, 1 - y));
            }
            indices.AddRange([start, start + 2, start + 1, start + 2, start + 3, start + 1]);
        }
    }

    internal static TownGeometry Cylinder(double top, double bottom, double height, int segments, bool turn = false)
    {
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();
        double slope = (bottom - top) / height;
        for (int ring = 0; ring < 2; ring++)
        for (int segment = 0; segment <= segments; segment++)
        {
            double angle = segment / (double)segments * Math.Tau;
            double radius = ring == 0 ? top : bottom;
            double y = (0.5 - ring) * height;
            Add(new((float)(radius * Math.Sin(angle)), (float)y, (float)(radius * Math.Cos(angle))),
                Vector3.Normalize(new((float)Math.Sin(angle), (float)slope, (float)Math.Cos(angle))));
        }
        for (int segment = 0; segment < segments; segment++)
        {
            int below = segments + 1 + segment;
            indices.AddRange([segment, below, segment + 1, below, below + 1, segment + 1]);
        }
        Cap(top, 1);
        Cap(bottom, -1);
        return new(positions.ToArray(), normals.ToArray(), null, null, indices.ToArray(), null, height);

        void Add(Vector3 point, Vector3 normal)
        {
            if (turn)
            {
                point = new(point.X, -point.Z, point.Y);
                normal = new(normal.X, -normal.Z, normal.Y);
            }
            positions.Add(point);
            normals.Add(normal);
        }

        void Cap(double radius, int sign)
        {
            Vector3 normal = new(0, sign, 0);
            float y = (float)(sign * height * 0.5);
            int firstCenter = positions.Count;
            for (int i = 0; i < segments; i++)
                Add(new(0, y, 0), normal);
            int ring = positions.Count;
            for (int i = 0; i <= segments; i++)
            {
                double angle = i / (double)segments * Math.Tau;
                Add(new((float)(radius * Math.Sin(angle)), y, (float)(radius * Math.Cos(angle))), normal);
            }
            for (int i = 0; i < segments; i++)
                indices.AddRange(sign > 0 ? [ring + i, ring + i + 1, firstCenter + i] : [ring + i + 1, ring + i, firstCenter + i]);
        }
    }

    internal static TownGeometry Ring(double radius, double opening, double depth)
    {
        Vector2[] outer = Circle(radius, clockwise: true);
        Vector2[] inner = Circle(opening, clockwise: false);
        return Extrude(outer, inner, depth, 0);
    }

    private static Vector2[] Circle(double radius, bool clockwise)
    {
        var points = new Vector2[24];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = (clockwise ? -1 : 1) * i / (double)points.Length * Math.Tau;
            points[i] = new((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)));
        }
        return points;
    }

    internal static TownGeometry FanBlade(double radius, double depth)
    {
        Vector2 Point(double x, double y) => new((float)(x * radius), (float)(y * radius));
        Vector2 start = Point(0.12, -0.06);
        var points = new List<Vector2> { start };
        AddCurve(Point(0.49, -0.25), Point(0.93, -0.12));
        AddCurve(Point(0.99, 0.04), Point(0.92, 0.20));
        AddCurve(Point(0.61, 0.29), Point(0.14, 0.10));
        points.Reverse();
        return Extrude(points.ToArray(), [], depth * 0.22, -depth * 0.11);

        void AddCurve(Vector2 control, Vector2 end)
        {
            Vector2 from = points[^1];
            for (int i = 1; i <= 5; i++)
            {
                float t = i / 5f;
                points.Add((1 - t) * (1 - t) * from + 2 * t * (1 - t) * control + t * t * end);
            }
        }
    }

    private static TownGeometry Extrude(Vector2[] outer, Vector2[] inner, double depth, double z)
    {
        Vector2[] ring = [.. outer, .. inner];
        double[] flat = new double[ring.Length * 2];
        for (int i = 0; i < ring.Length; i++)
        {
            flat[i * 2] = ring[i].X;
            flat[i * 2 + 1] = ring[i].Y;
        }
        int[] triangles = FoliaEarcut.Triangulate(flat, inner.Length == 0 ? [] : [outer.Length], default);
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        for (int i = 0; i < triangles.Length; i += 3)
            AddFace(Point(triangles[i + 2], z), Point(triangles[i + 1], z), Point(triangles[i], z));
        for (int i = 0; i < triangles.Length; i += 3)
            AddFace(Point(triangles[i], z + depth), Point(triangles[i + 1], z + depth), Point(triangles[i + 2], z + depth));
        AddWall(0, outer.Length);
        if (inner.Length != 0)
            AddWall(outer.Length, inner.Length);
        return new(positions.ToArray(), normals.ToArray(), null, null, Enumerable.Range(0, positions.Count).ToArray(), null, null);

        Vector3 Point(int index, double level) => new(ring[index], (float)level);

        void AddFace(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            positions.AddRange([a, b, c]);
            normals.AddRange([normal, normal, normal]);
        }

        void AddWall(int start, int length)
        {
            for (int i = length - 1; i >= 0; i--)
            {
                int current = start + i;
                int previous = start + (i + length - 1) % length;
                AddFace(Point(current, z), Point(previous, z), Point(current, z + depth));
                AddFace(Point(previous, z), Point(previous, z + depth), Point(current, z + depth));
            }
        }
    }
}
