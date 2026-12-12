using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    internal const uint CruiseBuoyActorKind = 8;

    internal struct CruiseBuoys
    {
        private const int SlotsPerSide = 3;
        internal const int Count = 2 * SlotsPerSide;
        // Keep the pair cadence out of step with the camera's 88-second orbit.
        private const double CellLength = 47 * CruiseSea.ShipSpeed;
        private const double PairLength = 2 * CellLength;
        private const float ChannelClearance = 7.5f;
        private const float MaxLateralOffset = 16;
        private const float RecycleDistance = 96;
        private const float LampFixture = -1.25f;
        private const int Faces = 8;
        // A single tapered neck leaves room for all six buoys in the ship's triangle budget.
        private const int Bands = 7;
        private const int LampBand = 4;
        private const int MeshVertices = Faces * Bands * 4 + 2 * (Faces + 1);
        private const int MeshIndices = Faces * Bands * 6 + 2 * Faces * 3;
        internal const int VertexCount = Count * MeshVertices;
        internal const int IndexCount = Count * MeshIndices;

        [InlineArray(Count)]
        private struct AnchorPairs
        {
            private long _first;
        }

        private AnchorPairs _anchorPairs;
        private Matrix4x4 _previousViewProjection;
        private double _previousTravel;
        private bool _initialized;

        internal void WriteTransforms(Span<Matrix4x4> output, in MachiCamera camera, in CruiseSea sea, double time)
        {
            double travel = time * CruiseSea.ShipSpeed;
            // Keep the current pair and a full pair in either direction so
            // recycling can happen well beyond the ship and its reflections.
            long firstPair = (long)Math.Floor(travel / PairLength) - SlotsPerSide / 2;
            int firstSlot = (int)((firstPair % SlotsPerSide + SlotsPerSide) % SlotsPerSide);
            for (int i = 0; i < Count; i++)
            {
                int side = i / SlotsPerSide;
                long desired = firstPair + (i % SlotsPerSide - firstSlot + SlotsPerSide) % SlotsPerSide;
                long pair = _anchorPairs[i];
                Vector2 position = Position(pair, side, travel);
                if (!_initialized || pair != desired && CanRecycle(position, pair, desired, side, travel, camera.ViewProjection))
                {
                    _anchorPairs[i] = desired;
                    position = Position(desired, side, travel);
                }
                output[i] = sea.BuoyTransform(position);
            }
            _previousViewProjection = camera.ViewProjection;
            _previousTravel = travel;
            _initialized = true;
        }

        private bool CanRecycle(Vector2 current, long pair, long desired, int side, double travel, in Matrix4x4 viewProjection)
        {
            Vector2 next = Position(desired, side, travel);
            // Keep distant emitters through a turn and while they can reflect
            // in the traced water around the ship. Test both sides of the jump.
            return MathF.Abs(current.X) > RecycleDistance && MathF.Abs(next.X) > RecycleDistance
                && IsOutside(current, viewProjection) && IsOutside(next, viewProjection)
                && IsOutside(Position(pair, side, _previousTravel), _previousViewProjection)
                && IsOutside(Position(desired, side, _previousTravel), _previousViewProjection);
        }

        private static bool IsOutside(Vector2 position, in Matrix4x4 m)
        {
            // This box encloses the complete buoy and its mirror image with
            // room for swell, the water's curvature, and subpixel jitter.
            Vector4 clip = Vector4.Transform(new Vector4(position.X, 0, position.Y, 1), m);
            const float Margin = 1.12f;
            float horizontal = Margin * clip.W;
            float reach = 4 * (MathF.Abs(m.M14) + MathF.Abs(m.M34)) + 6 * MathF.Abs(m.M24);
            float extentX = 4 * (MathF.Abs(m.M11) + MathF.Abs(m.M31)) + 6 * MathF.Abs(m.M21);
            float extentY = 4 * (MathF.Abs(m.M12) + MathF.Abs(m.M32)) + 6 * MathF.Abs(m.M22);
            return clip.W + reach < Near || clip.W - reach > Far
                || MathF.Abs(clip.X) - extentX > horizontal + Margin * reach
                || MathF.Abs(clip.Y) - extentY > horizontal + Margin * reach;
        }

        private static Vector2 Position(long pair, int side, double travel)
        {
            // Put one buoy in each cell, varying the order of the two sides
            // and the position within the cell (about 30–64 seconds apart).
            uint state = unchecked((uint)pair * 2654435761u ^ 0xa3c59ac3u);
            int firstSide = NextRandom(ref state) < .5f ? 0 : 1;
            int cellInPair = side == firstSide ? 0 : 1;
            state ^= unchecked((uint)side * 0x85ebca6bu);
            double x = pair * PairLength + CellLength * (cellInPair + .32 + .36 * NextRandom(ref state));
            // Keep passing near-side buoys in reach of the default camera.
            float z = ChannelClearance + (MaxLateralOffset - ChannelClearance) * NextRandom(ref state);
            return new((float)(x - travel), side == 0 ? z : -z);
        }

        internal static void WriteMesh(Span<Vertex> vertices, Span<uint> indices, Span<Actor> actors, uint firstVertex, uint firstIndex)
        {
            ReadOnlySpan<Vector2> rings =
            [
                new(.28f, -1.38f), new(.49f, -.25f), new(.43f, .18f), new(.30f, .32f),
                new(.17f, .80f), new(.17f, 1.13f), new(.21f, 1.18f), new(.10f, 1.30f)
            ];
            for (int slot = 0; slot < actors.Length; slot++)
            {
                actors[slot] = new(firstIndex, MeshIndices, CruiseBuoyActorKind, Vector3.Zero, Vector3.UnitY);
                bool warm = slot < SlotsPerSide;
                Vector3 paint = warm ? new(.46f, .092f, .013f) : new(.024f, .23f, .18f);
                Vector3 lamp = (warm ? new Vector3(3.6f, .96f, .13f) : new Vector3(.20f, 2.55f, 2.18f)) * 1.25f;
                int v = 0, index = 0;
                for (int band = 0; band < Bands; band++)
                {
                    bool emissive = band == LampBand;
                    Vector3 tint = band switch
                    {
                        2 => new(.61f, .63f, .57f), // Pale waterline stripe.
                        3 or 5 => new(.035f, .054f, .064f),
                        _ => paint
                    };
                    for (int side = 0; side < Faces; side++)
                    {
                        Vector3 a = RingPoint(rings[band], side);
                        Vector3 b = RingPoint(rings[band + 1], side);
                        Vector3 c = RingPoint(rings[band + 1], side + 1);
                        Vector3 d = RingPoint(rings[band], side + 1);
                        Vector3 normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                        Vector3 emission = emissive ? lamp : Vector3.Zero;
                        byte material = emissive ? (byte)11 : (byte)0;
                        vertices[v] = MakeVertex(a, normal, tint, material, emission);
                        vertices[v + 1] = MakeVertex(b, normal, tint, material, emission);
                        vertices[v + 2] = MakeVertex(c, normal, tint, material, emission);
                        vertices[v + 3] = MakeVertex(d, normal, tint, material, emission);
                        uint start = firstVertex + (uint)v;
                        indices[index] = start;
                        indices[index + 1] = start + 1;
                        indices[index + 2] = start + 2;
                        indices[index + 3] = start;
                        indices[index + 4] = start + 2;
                        indices[index + 5] = start + 3;
                        v += 4;
                        index += 6;
                    }
                }
                WriteCap(vertices[v..], indices[index..], firstVertex + (uint)v, rings[^1], paint, top: true);
                WriteCap(vertices[(v + Faces + 1)..], indices[(index + Faces * 3)..], firstVertex + (uint)(v + Faces + 1),
                    rings[0], paint, top: false);
                vertices = vertices[MeshVertices..];
                indices = indices[MeshIndices..];
                firstVertex += MeshVertices;
                firstIndex += MeshIndices;
            }
        }

        private static void WriteCap(Span<Vertex> vertices, Span<uint> indices, uint firstVertex, Vector2 ring, Vector3 paint, bool top)
        {
            Vector3 normal = top ? Vector3.UnitY : -Vector3.UnitY;
            vertices[0] = MakeVertex(Vector3.UnitY * ring.Y, normal, paint, 0, Vector3.Zero);
            for (int side = 0; side < Faces; side++)
            {
                vertices[side + 1] = MakeVertex(RingPoint(ring, side), normal, paint, 0, Vector3.Zero);
                uint current = firstVertex + 1 + (uint)side;
                uint next = firstVertex + 1 + (uint)((side + 1) % Faces);
                indices[3 * side] = firstVertex;
                indices[3 * side + 1] = top ? next : current;
                indices[3 * side + 2] = top ? current : next;
            }
        }

        private static Vector3 RingPoint(Vector2 ring, int side)
        {
            (float sine, float cosine) = MathF.SinCos(side % Faces * (MathF.Tau / Faces));
            return new(ring.X * cosine, ring.Y, ring.X * sine);
        }

        private static Vertex MakeVertex(Vector3 position, Vector3 normal, Vector3 tint, byte material, Vector3 emission) =>
            new(new(position, material), new(tint, 0), new(normal, emission.X),
                new(emission.Y, emission.Z, material == 11 ? LampFixture : -1, 112));
    }
}
