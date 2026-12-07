using System;
using System.Collections.Generic;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    // MachiPost reserves space for the three faces on the convenience store.
    private const int BoardFaceCapacity = 3;
    private const int BoardFaceStride = 3;
    internal const int BoardFaceConstantCount = BoardFaceCapacity * BoardFaceStride;
    private readonly BoardFace[] _boardFaces;

    private readonly record struct BoardFace(int Actor, Vector4 Plane, Vector4 U, Vector4 V)
    {
        internal bool SameProjection(in BoardFace other) => Actor == other.Actor
            && Vector4.DistanceSquared(Plane, other.Plane) < 1e-6f
            && Vector4.DistanceSquared(U, other.U) < 1e-6f
            && Vector4.DistanceSquared(V, other.V) < 1e-6f;
    }

    private BoardFace[] BuildBoardFaces()
    {
        var faces = new List<BoardFace>(BoardFaceCapacity);
        int actor = -1;
        for (int i = 0; i < Indices.Length; i += 3)
        {
            ref readonly var a = ref Mesh[Indices[i]];
            if (a.PositionMaterial.W != 2) continue;
            while (actor + 1 < Actors.Length && (uint)i >= Actors[actor + 1].FirstIndex)
                actor++;
            ref readonly var b = ref Mesh[Indices[i + 1]];
            ref readonly var c = ref Mesh[Indices[i + 2]];
            Vector3 origin = Position(a);
            Vector3 ab = Position(b) - origin;
            Vector3 ac = Position(c) - origin;
            Vector3 normal = Vector3.Cross(ab, ac);
            float area = normal.Length();
            if (area <= 1e-6f) continue;
            normal /= area;
            Vector3 bWeight = Vector3.Cross(ac, normal) / area;
            Vector3 cWeight = Vector3.Cross(normal, ab) / area;
            Vector3 u = (b.NormalUvX.W - a.NormalUvX.W) * bWeight + (c.NormalUvX.W - a.NormalUvX.W) * cWeight;
            Vector3 v = (b.UvY.X - a.UvY.X) * bWeight + (c.UvY.X - a.UvY.X) * cWeight;
            var face = new BoardFace(actor, new(normal, -Vector3.Dot(normal, origin)),
                new(u, a.NormalUvX.W - Vector3.Dot(u, origin)), new(v, a.UvY.X - Vector3.Dot(v, origin)));
            bool duplicate = false;
            foreach (var existing in faces)
                if (existing.SameProjection(in face))
                {
                    duplicate = true;
                    break;
                }
            if (duplicate) continue;
            // An unsupported mesh can still show the bounded lighting from the trace.
            if (faces.Count == BoardFaceCapacity)
                return [];
            faces.Add(face);
        }
        return faces.ToArray();

        static Vector3 Position(in Vertex vertex) =>
            new(vertex.PositionMaterial.X, vertex.PositionMaterial.Y, vertex.PositionMaterial.Z);
    }

    internal int WriteBoardFaces(Span<Vector4> destination, ReadOnlySpan<Matrix4x4> actors)
    {
        int count = 0;
        foreach (var face in _boardFaces)
        {
            int slot = count * BoardFaceStride;
            if (face.Actor < 0)
            {
                destination[slot] = face.Plane;
                destination[slot + 1] = face.U;
                destination[slot + 2] = face.V;
            }
            else
            {
                if (!Matrix4x4.Invert(actors[face.Actor], out var localFromWorld)) continue;
                var transform = Matrix4x4.Transpose(localFromWorld);
                destination[slot] = Vector4.Transform(face.Plane, transform);
                destination[slot + 1] = Vector4.Transform(face.U, transform);
                destination[slot + 2] = Vector4.Transform(face.V, transform);
            }
            count++;
        }
        return count;
    }
}
