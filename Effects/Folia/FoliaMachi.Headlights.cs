using System;
using System.Collections.Generic;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    internal const uint StandardLightProfile = 0;
    internal const uint CarHeadlightProfile = 1;
    internal const uint ScooterHeadlightProfile = 2;
    internal const float HeadlightEmitterTag = -2f;
    private static readonly Vector2 CarHeadlightAperture = new(.22f, .08f);
    private static readonly Vector2 TruckHeadlightAperture = new(.30f, .11f);
    private static readonly Vector2 ScooterHeadlightAperture = new(.12f, .055f);

    private sealed class LampCluster
    {
        internal int ActorIndex;
        internal Vector3 PositionSum;
        internal Vector3 NormalSum;
        internal float Area;
        internal readonly List<int> Triangles = [];

        internal Vector3 Centroid => PositionSum / Area;
        internal Vector3 Normal => Vector3.Normalize(NormalSum);
    }

    private sealed class LensCluster
    {
        internal Vector3 PositionSum;
        internal float Area;
        internal readonly List<int> Triangles = [];
        internal readonly HashSet<uint> Vertices = [];

        internal Vector3 Centroid => PositionSum / Area;
    }

    private void BuildVehicleHeadlights(string sceneId, Light[] existingLights, out Light[] combinedLights, out DynamicLight[] dynamicLights)
    {
        var staticLights = new List<Light>(existingLights);
        var dynamicList = new List<DynamicLight>();

        var lampClusters = ExtractEmissiveHeadlightClusters();
        bool hasScooterEmitter = false;
        bool[] paired = new bool[lampClusters.Count];
        var upgradedVertices = new HashSet<uint>();

        for (int i = 0; i < lampClusters.Count; i++)
        {
            if (paired[i]) continue;
            var first = lampClusters[i];
            Vector3 firstPos = first.Centroid;
            Vector3 firstNormal = first.Normal;

            int partner = -1;
            for (int j = i + 1; j < lampClusters.Count; j++)
            {
                if (paired[j]) continue;
                var candidate = lampClusters[j];
                if (candidate.ActorIndex != first.ActorIndex) continue;
                Vector3 candidatePos = candidate.Centroid;
                if (MathF.Abs(firstPos.Y - candidatePos.Y) >= .10f) continue;
                float horizDist = Vector2.Distance(new(firstPos.X, firstPos.Z), new(candidatePos.X, candidatePos.Z));
                if (horizDist is < .70f or > 1.85f) continue;
                if (Vector3.Dot(firstNormal, candidate.Normal) <= .90f) continue;
                partner = j;
                break;
            }

            if (partner >= 0)
            {
                paired[i] = paired[partner] = true;
                var second = lampClusters[partner];
                EmitVehicleHeadlightPair(first, second, staticLights, dynamicList, upgradedVertices);
            }
            else
            {
                paired[i] = true;
                hasScooterEmitter = true;
                EmitUnpairedHeadlight(first, staticLights, dynamicList, upgradedVertices);
            }
        }

        if (sceneId == "kowloon" && !hasScooterEmitter)
            UpgradeAndEmitKowloonScooterHeadlights(staticLights);

        combinedLights = staticLights.ToArray();
        dynamicLights = dynamicList.ToArray();
    }

    private List<LampCluster> ExtractEmissiveHeadlightClusters()
    {
        var clusters = new List<LampCluster>();
        ScanRange(-1, 0, StaticIndexCount, clusters);
        for (int actorIndex = 0; actorIndex < Actors.Length; actorIndex++)
        {
            ref readonly var actor = ref Actors[actorIndex];
            ScanRange(actorIndex, (int)actor.FirstIndex, (int)(actor.FirstIndex + actor.IndexCount), clusters);
        }
        return clusters;
    }

    private void ScanRange(int actorIndex, int firstIndex, int endIndex, List<LampCluster> clusters)
    {
        for (int t = firstIndex; t < endIndex; t += 3)
        {
            ref readonly var a = ref Mesh[Indices[t]];
            if ((uint)a.PositionMaterial.W != 11) continue;
            if (MathF.Abs(a.NormalUvX.W - 2.3f) >= .15f ||
                MathF.Abs(a.UvY.X - 2.14f) >= .15f ||
                MathF.Abs(a.UvY.Y - 1.83f) >= .15f)
                continue;

            Vector3 p0 = ToVector3(a.PositionMaterial);
            Vector3 p1 = ToVector3(Mesh[Indices[t + 1]].PositionMaterial);
            Vector3 p2 = ToVector3(Mesh[Indices[t + 2]].PositionMaterial);
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            float twiceArea = cross.Length();
            if (twiceArea <= 1e-10f) continue;

            float area = twiceArea * .5f;
            Vector3 triCenter = (p0 + p1 + p2) * (1f / 3f);

            LampCluster? target = null;
            for (int c = clusters.Count - 1; c >= 0; c--)
            {
                var existing = clusters[c];
                if (existing.ActorIndex != actorIndex) break;
                if (Vector3.DistanceSquared(existing.Centroid, triCenter) < .45f * .45f)
                {
                    target = existing;
                    break;
                }
            }
            if (target == null)
            {
                target = new LampCluster { ActorIndex = actorIndex };
                clusters.Add(target);
            }
            target.PositionSum += triCenter * area;
            target.NormalSum += cross;
            target.Area += area;
            target.Triangles.Add(t);
        }
    }

    private void EmitVehicleHeadlightPair(LampCluster first, LampCluster second,
        List<Light> staticLights, List<DynamicLight> dynamicLights, HashSet<uint> upgradedVertices)
    {
        Vector3 n1 = first.Normal, n2 = second.Normal;
        Vector3 horiz = new(n1.X + n2.X, 0, n1.Z + n2.Z);
        if (horiz.LengthSquared() < 1e-8f) return;
        Vector3 forward = Vector3.Normalize(horiz);
        Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, forward));
        Vector3 pairMid = (first.Centroid + second.Centroid) * .5f;

        bool isTraffic = first.ActorIndex >= 0 && Actors[first.ActorIndex].Kind == 5;
        bool isTruck = first.ActorIndex < 0 && MathF.Max(first.Area, second.Area) > .011f;

        Vector3 color;
        float intensity, range, pitchDeg, forwardOffset;
        Vector3 lensEmission;
        if (isTraffic)
        {
            color = new(1.00f, .93f, .80f);
            intensity = 82f;
            range = 24f;
            pitchDeg = -6.2f;
            forwardOffset = .06f;
            lensEmission = new(24f, 22.0f, 19.0f);
        }
        else if (isTruck)
        {
            color = new(1.00f, .88f, .67f);
            intensity = 82f;
            range = 22f;
            pitchDeg = -8.2f;
            forwardOffset = .07f;
            lensEmission = new(22f, 19.0f, 14.0f);
        }
        else
        {
            color = new(1.00f, .90f, .72f);
            intensity = 62f;
            range = 20f;
            pitchDeg = -7.2f;
            forwardOffset = .06f;
            lensEmission = new(20f, 17.5f, 13.5f);
        }

        float pitch = pitchDeg * (MathF.PI / 180f);
        float cosInner = MathF.Cos(16f * (MathF.PI / 180f));
        const float cosOuter = .90f;
        float tanToe = MathF.Tan(1.5f * (MathF.PI / 180f));
        Vector2 aperture = isTruck ? TruckHeadlightAperture : CarHeadlightAperture;

        Span<LampCluster> pair = [first, second];
        foreach (var lamp in pair)
        {
            Vector3 center = lamp.Centroid;
            float sideSign = Vector3.Dot(center - pairMid, right) >= 0 ? 1f : -1f;
            Vector3 yawDir = Vector3.Normalize(forward + right * (sideSign * tanToe));
            Vector3 aimDir = Vector3.Normalize(yawDir * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch));
            Vector3 pos = center + forward * forwardOffset;

            if (lamp.ActorIndex >= 0)
                dynamicLights.Add(new(lamp.ActorIndex, pos, aimDir, color, intensity, range, cosInner, cosOuter, CarHeadlightProfile, aperture));
            else
                staticLights.Add(new(pos, aimDir, color, intensity, range, cosInner, cosOuter, CarHeadlightProfile, aperture));

            UpgradeEmitterCluster(lamp, lensEmission, upgradedVertices);
        }
    }

    private void EmitUnpairedHeadlight(LampCluster lamp,
        List<Light> staticLights, List<DynamicLight> dynamicLights, HashSet<uint> upgradedVertices)
    {
        Vector3 n = lamp.Normal;
        Vector3 horiz = new(n.X, 0, n.Z);
        if (horiz.LengthSquared() < 1e-8f) return;
        Vector3 forward = Vector3.Normalize(horiz);
        float pitch = -9.0f * (MathF.PI / 180f);
        Vector3 aimDir = Vector3.Normalize(forward * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch));
        Vector3 pos = lamp.Centroid + forward * .05f;
        Vector3 color = new(1.00f, .86f, .60f);
        float cosInner = MathF.Cos(14f * (MathF.PI / 180f));
        if (lamp.ActorIndex >= 0)
            dynamicLights.Add(new(lamp.ActorIndex, pos, aimDir, color, 56f, 16f, cosInner, .92f, ScooterHeadlightProfile, ScooterHeadlightAperture));
        else
            staticLights.Add(new(pos, aimDir, color, 56f, 16f, cosInner, .92f, ScooterHeadlightProfile, ScooterHeadlightAperture));
        UpgradeEmitterCluster(lamp, new(19f, 16f, 11f), upgradedVertices);
    }

    private void UpgradeEmitterCluster(LampCluster cluster, Vector3 lensEmission, HashSet<uint> upgradedVertices)
    {
        foreach (int t in cluster.Triangles)
        {
            for (int k = 0; k < 3; k++)
            {
                uint vi = Indices[t + k];
                if (!upgradedVertices.Add(vi)) continue;
                ref var v = ref Mesh[vi];
                v = v with
                {
                    NormalUvX = new(v.NormalUvX.X, v.NormalUvX.Y, v.NormalUvX.Z, lensEmission.X),
                    UvY = new(lensEmission.Y, lensEmission.Z, HeadlightEmitterTag, v.UvY.W)
                };
            }
        }
    }

    private void UpgradeAndEmitKowloonScooterHeadlights(List<Light> staticLights)
    {
        float targetR = ToLinear(206), targetG = ToLinear(217), targetB = ToLinear(221);
        var clusters = new List<LensCluster>();
        for (int t = 0; t < StaticIndexCount; t += 3)
        {
            uint ia = Indices[t], ib = Indices[t + 1], ic = Indices[t + 2];
            ref readonly var a = ref Mesh[ia];
            if ((uint)a.PositionMaterial.W != 0 || (uint)a.UvY.W != 50) continue;
            if (MathF.Abs(a.Color.X - targetR) >= .005f ||
                MathF.Abs(a.Color.Y - targetG) >= .005f ||
                MathF.Abs(a.Color.Z - targetB) >= .005f)
                continue;

            Vector3 p0 = ToVector3(a.PositionMaterial);
            Vector3 p1 = ToVector3(Mesh[ib].PositionMaterial);
            Vector3 p2 = ToVector3(Mesh[ic].PositionMaterial);
            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
            float twiceArea = cross.Length();
            if (twiceArea <= 1e-10f) continue;

            float area = twiceArea * .5f;
            Vector3 triCenter = (p0 + p1 + p2) * (1f / 3f);

            LensCluster? target = null;
            foreach (var existing in clusters)
            {
                if (Vector3.DistanceSquared(existing.Centroid, triCenter) < .35f * .35f)
                {
                    target = existing;
                    break;
                }
            }
            if (target == null)
            {
                target = new LensCluster();
                clusters.Add(target);
            }
            target.PositionSum += triCenter * area;
            target.Area += area;
            target.Triangles.Add(t);
            target.Vertices.Add(ia);
            target.Vertices.Add(ib);
            target.Vertices.Add(ic);
        }

        if (clusters.Count == 0) return;

        var extraVertices = new List<Vertex>();
        var remap = new Dictionary<uint, uint>();
        var usedByNonDipped = new HashSet<uint>();
        var dippedTriangles = new List<int>();
        var nonDippedTriangles = new List<int>();
        Vector4 dippedColor = new(ToLinear(241), ToLinear(242), ToLinear(229), 1f);

        foreach (var cluster in clusters)
        {
            Vector3 center = cluster.Centroid;
            float cxx = 0, czz = 0, cxz = 0;
            foreach (uint vi in cluster.Vertices)
            {
                Vector4 pos = Mesh[vi].PositionMaterial;
                float dx = pos.X - center.X, dz = pos.Z - center.Z;
                cxx += dx * dx;
                czz += dz * dz;
                cxz += dx * dz;
            }
            float trace = cxx + czz;
            float diff = cxx - czz;
            float disc = MathF.Sqrt(diff * diff + 4f * cxz * cxz);
            float lambdaMin = (trace - disc) * .5f;
            Vector2 ev1 = new(cxz, lambdaMin - cxx);
            Vector2 ev2 = new(lambdaMin - czz, cxz);
            Vector2 ev = ev1.LengthSquared() >= ev2.LengthSquared() ? ev1 : ev2;
            Vector3 forward = ev.LengthSquared() > 1e-12f ? Vector3.Normalize(new(ev.X, 0, ev.Y)) : Vector3.UnitX;
            Vector3 lateralAxis = Vector3.Cross(Vector3.UnitY, forward);

            float dirScore = 0;
            foreach (uint vi in cluster.Vertices)
            {
                Vector3 p = ToVector3(Mesh[vi].PositionMaterial) - center;
                if (MathF.Abs(p.Y) < .016f && MathF.Abs(Vector3.Dot(p, lateralAxis)) < .052f)
                    dirScore += Vector3.Dot(p, forward);
            }
            if (dirScore < -1e-5f || (MathF.Abs(dirScore) <= 1e-5f && forward.X < 0))
                forward = -forward;

            float maxFwd = float.NegativeInfinity;
            foreach (uint vi in cluster.Vertices)
                maxFwd = MathF.Max(maxFwd, Vector3.Dot(ToVector3(Mesh[vi].PositionMaterial) - center, forward));

            dippedTriangles.Clear();
            nonDippedTriangles.Clear();
            usedByNonDipped.Clear();
            remap.Clear();

            foreach (int t in cluster.Triangles)
            {
                Vector3 p0 = ToVector3(Mesh[Indices[t]].PositionMaterial);
                Vector3 p1 = ToVector3(Mesh[Indices[t + 1]].PositionMaterial);
                Vector3 p2 = ToVector3(Mesh[Indices[t + 2]].PositionMaterial);
                Vector3 triCenter = (p0 + p1 + p2) * (1f / 3f);
                Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                Vector3 triNormal = Vector3.Normalize(cross);
                Vector3 rel = triCenter - center;
                bool isDipped = Vector3.Dot(rel, forward) > maxFwd - .0045f
                    && MathF.Abs(rel.Y) < .016f
                    && Vector3.Dot(triNormal, forward) > .60f;
                if (isDipped)
                    dippedTriangles.Add(t);
                else
                    nonDippedTriangles.Add(t);
            }

            foreach (int t in nonDippedTriangles)
            {
                usedByNonDipped.Add(Indices[t]);
                usedByNonDipped.Add(Indices[t + 1]);
                usedByNonDipped.Add(Indices[t + 2]);
            }

            foreach (int t in dippedTriangles)
            {
                for (int k = 0; k < 3; k++)
                {
                    uint vi = Indices[t + k];
                    uint targetVi = vi;
                    if (usedByNonDipped.Contains(vi))
                    {
                        if (!remap.TryGetValue(vi, out targetVi))
                        {
                            targetVi = (uint)(Mesh.Length + extraVertices.Count);
                            remap[vi] = targetVi;
                            extraVertices.Add(UpgradeScooterVertex(in Mesh[vi], dippedColor));
                        }
                        Indices[t + k] = targetVi;
                    }
                    else
                    {
                        Mesh[vi] = UpgradeScooterVertex(in Mesh[vi], dippedColor);
                    }
                }
            }

            float pitch = -9.0f * (MathF.PI / 180f);
            Vector3 aimDir = Vector3.Normalize(forward * MathF.Cos(pitch) + Vector3.UnitY * MathF.Sin(pitch));
            Vector3 lightPos = center + forward * (maxFwd + .05f);
            staticLights.Add(new(lightPos, aimDir, new(1.00f, .86f, .60f), 56f, 16f,
                MathF.Cos(14f * (MathF.PI / 180f)), .92f, ScooterHeadlightProfile, ScooterHeadlightAperture));
        }

        if (extraVertices.Count > 0)
        {
            int originalLength = Mesh.Length;
            var expanded = new Vertex[originalLength + extraVertices.Count];
            Array.Copy(Mesh, expanded, originalLength);
            extraVertices.CopyTo(expanded, originalLength);
            Mesh = expanded;
        }
    }

    private static Vertex UpgradeScooterVertex(in Vertex v, Vector4 dippedColor) => new(
        new(v.PositionMaterial.X, v.PositionMaterial.Y, v.PositionMaterial.Z, 11f),
        dippedColor,
        new(v.NormalUvX.X, v.NormalUvX.Y, v.NormalUvX.Z, 19f),
        new(16f, 11f, HeadlightEmitterTag, 65f));

    private static Vector3 ToVector3(Vector4 value) => new(value.X, value.Y, value.Z);
}
