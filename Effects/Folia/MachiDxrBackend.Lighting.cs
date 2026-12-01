using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D12;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class MachiDxrBackend
{
    private const uint DynamicLightFlag = 4u;

    [StructLayout(LayoutKind.Sequential)]
    private struct AnalyticLight
    {
        public Vector4 PositionRange;
        public Vector4 DirectionOuter;
        public Vector4 RadianceInner;
        public Vector4 Aperture;
        public uint Alias;
        public float Threshold;
        public float Probability;
        public uint Flags;
    }

    private ID3D12Resource _analyticLights = null!;
    private byte* _analyticLightsMapped;
    private int _analyticSlotBytes;
    private int _analyticCount;
    private float _analyticFraction;

    private FoliaMachi.Light[] _staticLights = [];
    private FoliaMachi.DynamicLight[] _dynamicLights = [];
    private AnalyticLight[] _activeLightsScratch = [];
    private float[] _activeWeightsScratch = [];
    private AliasEntry[] _aliasScratch = [];
    private int[] _aliasLowScratch = [];
    private int[] _aliasHighScratch = [];

    private void InitializeAnalyticLights(ReadOnlySpan<FoliaMachi.Light> lights, ReadOnlySpan<FoliaMachi.DynamicLight> dynamicLights)
    {
        _staticLights = lights.ToArray();
        _dynamicLights = dynamicLights.ToArray();

        int capacity = Math.Max(1, _staticLights.Length + _dynamicLights.Length);
        _activeLightsScratch = new AnalyticLight[capacity];
        _activeWeightsScratch = new float[capacity];
        _aliasScratch = new AliasEntry[capacity];
        _aliasLowScratch = new int[capacity];
        _aliasHighScratch = new int[capacity];

        _analyticSlotBytes = ((capacity * sizeof(AnalyticLight)) + 255) & ~255;
        _analyticLights = SceneBuffer(checked((ulong)FrameSlots * (ulong)_analyticSlotBytes));
        _analyticLightsMapped = _analyticLights.Map<byte>(0);

        for (int slot = 0; slot < FrameSlots; slot++)
            UpdateAnalyticLights(slot, default, 0f);
    }

    private void UpdateAnalyticLights(int frameSlot, ReadOnlySpan<Matrix4x4> actorTransforms, float headlightIntensity)
    {
        bool headlightsOn = headlightIntensity > 1e-4f;
        Vector3 luma = new(.2126f, .7152f, .0722f);
        int count = 0;
        float total = 0f;

        for (int i = 0; i < _staticLights.Length; i++)
        {
            ref readonly var light = ref _staticLights[i];
            if (light.Profile != 0 && !headlightsOn) continue;
            float scale = light.Profile != 0 ? headlightIntensity : 1f;
            float luminance = Vector3.Dot(light.Color, luma);
            float solidAngle = light.CosOuter < 0 ? 4f : 2f * (1f - light.CosOuter);
            float weight = Math.Max(0f, luminance * light.Intensity * solidAngle * scale);
            if (weight <= 0f) continue;

            _activeLightsScratch[count] = new AnalyticLight
            {
                PositionRange = new(light.Position, light.Range),
                DirectionOuter = new(light.Direction, light.CosOuter),
                RadianceInner = new(light.Color * light.Intensity, light.CosInner),
                Aperture = new(light.Aperture.X * .5f, light.Aperture.Y * .5f, 0f, 0f),
                Flags = light.Profile
            };
            _activeWeightsScratch[count] = weight;
            total += weight;
            count++;
        }

        if (headlightsOn && !actorTransforms.IsEmpty)
        {
            for (int i = 0; i < _dynamicLights.Length; i++)
            {
                ref readonly var dyn = ref _dynamicLights[i];
                if ((uint)dyn.ActorIndex >= (uint)actorTransforms.Length) continue;
                Matrix4x4 transform = actorTransforms[dyn.ActorIndex];
                if (_instances[dyn.ActorIndex + 1].Kind == 5 && transform == Matrix4x4.Identity) continue;

                float luminance = Vector3.Dot(dyn.Color, luma);
                float solidAngle = dyn.CosOuter < 0 ? 4f : 2f * (1f - dyn.CosOuter);
                float weight = Math.Max(0f, luminance * dyn.Intensity * solidAngle * headlightIntensity);
                if (weight <= 0f) continue;

                Vector3 worldPos = Vector3.Transform(dyn.LocalPosition, transform);
                Vector3 worldDir = Vector3.TransformNormal(dyn.LocalDirection, transform);
                float dirLenSq = worldDir.LengthSquared();
                if (dirLenSq <= 1e-12f) continue;
                worldDir /= MathF.Sqrt(dirLenSq);

                _activeLightsScratch[count] = new AnalyticLight
                {
                    PositionRange = new(worldPos, dyn.Range),
                    DirectionOuter = new(worldDir, dyn.CosOuter),
                    RadianceInner = new(dyn.Color * dyn.Intensity, dyn.CosInner),
                    Aperture = new(dyn.Aperture.X * .5f, dyn.Aperture.Y * .5f, 0f, 0f),
                    Flags = dyn.Profile | DynamicLightFlag
                };
                _activeWeightsScratch[count] = weight;
                total += weight;
                count++;
            }
        }

        AnalyticLight* target = (AnalyticLight*)(_analyticLightsMapped + frameSlot * _analyticSlotBytes);
        if (count == 0 || total <= 0f)
        {
            target[0] = default;
            _analyticCount = 0;
            _analyticFraction = 0f;
            return;
        }

        float inverseWeight = 1f / total;
        BuildAliasTableInPlace(count, inverseWeight);
        for (int i = 0; i < count; i++)
        {
            AnalyticLight entry = _activeLightsScratch[i];
            entry.Alias = _aliasScratch[i].Alias;
            entry.Threshold = _aliasScratch[i].Threshold;
            entry.Probability = _activeWeightsScratch[i] * inverseWeight;
            target[i] = entry;
        }
        _analyticCount = count;
        _analyticFraction = _emitterWeight > 0 ? Math.Clamp(total / (total + _emitterWeight), .15f, .95f) : 1f;
    }

    private void BuildAliasTableInPlace(int count, float inverseWeight)
    {
        int lowCount = 0;
        int highCount = 0;
        for (int i = 0; i < count; i++)
        {
            float normalized = _activeWeightsScratch[i] * inverseWeight * count;
            _aliasScratch[i] = new((uint)i, normalized);
            if (normalized < 1f)
                _aliasLowScratch[lowCount++] = i;
            else
                _aliasHighScratch[highCount++] = i;
        }

        while (lowCount > 0 && highCount > 0)
        {
            int alias = _aliasHighScratch[--highCount];
            int entry = _aliasLowScratch[--lowCount];
            _aliasScratch[entry] = _aliasScratch[entry] with { Alias = (uint)alias };
            float remaining = _aliasScratch[alias].Threshold + _aliasScratch[entry].Threshold - 1f;
            _aliasScratch[alias] = _aliasScratch[alias] with { Threshold = remaining };
            if (remaining < 1f)
                _aliasLowScratch[lowCount++] = alias;
            else
                _aliasHighScratch[highCount++] = alias;
        }

        while (lowCount > 0)
        {
            int entry = _aliasLowScratch[--lowCount];
            _aliasScratch[entry] = _aliasScratch[entry] with { Threshold = 1f };
        }
        while (highCount > 0)
        {
            int entry = _aliasHighScratch[--highCount];
            _aliasScratch[entry] = _aliasScratch[entry] with { Threshold = 1f };
        }
    }
}
