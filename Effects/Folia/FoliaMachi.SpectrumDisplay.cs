using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    internal const byte SpectrumDisplayMaterial = 20;
    internal const byte KowloonWindowMaterial = 21;

    private static bool IsKowloonLoudnessWindow(in PackedVertex vertex) => vertex is
    {
        // The seven glass inserts above the bar share a plane and two sill heights.
        Material: 0 or 3, Nx: 0, Ny: 0, Nz: 32767,
        X: > -.151f and < 4.33f, Z: > -1.466f and < -1.464f,
        Y: (> 5.309f and < 5.311f) or (> 5.789f and < 5.791f)
    };

    private static Vertex KowloonMeterVertex(in PackedVertex vertex)
    {
        // The two former lit rooms are packed first. Snap both jambs of each
        // 36 cm pane to its bay in facade order, increasing rightward on +Z.
        float segment = MathF.Round(vertex.X / .69f);
        return new(new(vertex.X, vertex.Y, vertex.Z, KowloonWindowMaterial),
            new(.012f, .016f, .024f, segment), new(0, 0, 1, 0), new(0, 0, 0, 64));
    }

    private static bool IsKonbiniTowerLogo(in PackedVertex vertex) => vertex is
    {
        Material: 5, Nx: 0, Ny: 32767, Nz: 0, Y: > 6.458f and < 6.460f
    };

    private static class SpectrumDisplay
    {
        internal const float TowerBase = 6.455f;
        internal const float TowerTop = 7.23f;
        internal static readonly Vector3 StationCenter = new(3.65f, 4.765f, -1.39f);
        internal static readonly Vector3 StationSize = new(4.52f, .94f, .13f);

        // The corners of the packed lyric tower's roof cap, in winding order.
        internal static readonly Vector3 TowerA = new(-3.0451717f, TowerBase, .5042242f);
        internal static readonly Vector3 TowerB = new(.95422417f, TowerBase, -3.4951718f);
        internal static readonly Vector3 TowerC = new(-4.5090523f, TowerBase, -4.959052f);

        internal static (int Vertices, int Indices) SizeForScene(string sceneId) => sceneId switch
        {
            "konbini" => (3 * 4 + 3, 3 * 6 + 3),
            "station" or "kowloon" => (6 * 4, 6 * 6),
            _ => default
        };

        internal static void Write(string sceneId, Span<Vertex> vertices, Span<uint> indices, uint firstVertex)
        {
            switch (sceneId)
            {
                case "konbini":
                    WriteTower(vertices, indices, firstVertex);
                    break;
                case "station":
                    // Flush with the pump canopy's front edge, above the fascia.
                    WriteBox(vertices, indices, firstVertex, StationCenter - Vector3.UnitZ * (StationSize.Z * .5f), StationSize,
                        new(.062f, .051f, .038f), 1);
                    break;
                case "kowloon":
                    // Seat the back of the casing in the parapet at z=-1.50.
                    WriteBox(vertices, indices, firstVertex, new(2.10f, 6.30f, -1.40f), new(3.96f, .64f, .22f),
                        new(.068f, .027f, .056f), 2);
                    break;
            }
        }

        private static void WriteTower(Span<Vertex> vertices, Span<uint> indices, uint firstVertex)
        {
            var housing = new Vector3(.027f, .058f, .056f);
            Vector3 height = (TowerTop - TowerBase) * Vector3.UnitY;
            WriteTowerSide(vertices, indices, firstVertex, TowerA, TowerB, height, housing);
            WriteTowerSide(vertices[4..], indices[6..], firstVertex + 4, TowerB, TowerC, height, housing);
            WriteTowerSide(vertices[8..], indices[12..], firstVertex + 8, TowerC, TowerA, height, housing);

            // The existing tower cap closes the base. Close the new layer on top.
            vertices[12] = HousingVertex(TowerA + height, Vector3.UnitY, housing);
            vertices[13] = HousingVertex(TowerB + height, Vector3.UnitY, housing);
            vertices[14] = HousingVertex(TowerC + height, Vector3.UnitY, housing);
            indices[18] = firstVertex + 12;
            indices[19] = firstVertex + 13;
            indices[20] = firstVertex + 14;
        }

        private static void WriteTowerSide(Span<Vertex> vertices, Span<uint> indices, uint firstVertex,
            Vector3 start, Vector3 end, Vector3 height, Vector3 housing)
        {
            Vector3 edge = end - start;
            Vector3 normal = Vector3.Normalize(Vector3.Cross(edge, Vector3.UnitY));
            WriteFace(vertices, indices, firstVertex, (start + end + height) * .5f, edge * .5f, height * .5f,
                normal, housing, SpectrumDisplayMaterial, size: new(edge.Length(), height.Y));
        }

        private const float PaintedHousing = 112; // Roughness 7/15, dielectric.

        private static Vertex HousingVertex(Vector3 position, Vector3 normal, Vector3 color) =>
            new(new(position, 0), new(color, 0), new(normal, 0), new(0, 0, 0, PaintedHousing));

        private static void WriteBox(Span<Vertex> vertices, Span<uint> indices, uint firstVertex, Vector3 center,
            Vector3 size, Vector3 color, uint palette)
        {
            Vector3 x = Vector3.UnitX * (size.X * .5f), y = Vector3.UnitY * (size.Y * .5f), z = Vector3.UnitZ * (size.Z * .5f);
            WriteFace(vertices, indices, firstVertex, center + z, x, y, Vector3.UnitZ, color, SpectrumDisplayMaterial, palette, new(size.X, size.Y));
            WriteFace(vertices[4..], indices[6..], firstVertex + 4, center - z, -x, y, -Vector3.UnitZ, color);
            WriteFace(vertices[8..], indices[12..], firstVertex + 8, center + x, -z, y, Vector3.UnitX, color);
            WriteFace(vertices[12..], indices[18..], firstVertex + 12, center - x, z, y, -Vector3.UnitX, color);
            WriteFace(vertices[16..], indices[24..], firstVertex + 16, center + y, x, -z, Vector3.UnitY, color);
            WriteFace(vertices[20..], indices[30..], firstVertex + 20, center - y, x, z, -Vector3.UnitY, color);
        }

        private static void WriteFace(Span<Vertex> vertices, Span<uint> indices, uint firstVertex, Vector3 center,
            Vector3 u, Vector3 v, Vector3 normal, Vector3 color, byte material = 0, uint palette = 0, Vector2 size = default)
        {
            var tint = new Vector4(color, palette);
            // For the display material, alternate UVs store the physical face size for antialiasing.
            vertices[0] = new(new(center - u - v, material), tint, new(normal, 0), new(0, size.X, size.Y, PaintedHousing));
            vertices[1] = new(new(center + u - v, material), tint, new(normal, 1), new(0, size.X, size.Y, PaintedHousing));
            vertices[2] = new(new(center + u + v, material), tint, new(normal, 1), new(1, size.X, size.Y, PaintedHousing));
            vertices[3] = new(new(center - u + v, material), tint, new(normal, 0), new(1, size.X, size.Y, PaintedHousing));
            indices[0] = firstVertex;
            indices[1] = firstVertex + 1;
            indices[2] = firstVertex + 2;
            indices[3] = firstVertex;
            indices[4] = firstVertex + 2;
            indices[5] = firstVertex + 3;
        }
    }
}
