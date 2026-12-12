using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

[InlineArray(FeatureIndex.CruiseSpectrumCount + 1)]
internal struct MachiSpectrumLevels
{
    internal const int Activity = FeatureIndex.CruiseSpectrumCount;
    private float _element0;
}

internal struct MachiSpectrumMotion
{
    private const float PublicationTimeout = .25f;
    private const float SpectrumFloor = .00035f;
    private const float SpectrumCeiling = .065f;
    private const float DisplayFadeStart = .00028f;
    private const float DisplayFadeEnd = .00045f;
    private const float MaximumHeight = 5;
    private static readonly float HeightScale = MaximumHeight / MathF.Log2(SpectrumCeiling / SpectrumFloor);
    // The meter sums all 19 bands. Leave headroom above the single-column ceiling.
    private const float MeterCeiling = .22f;
    private static readonly float MeterScale = .5f / MathF.Log2(MeterCeiling / SpectrumFloor);
    private MachiSpectrumLevels _spectrum;
    private float _kowloonWindowLoudness;
    private long _lastPublication;
    private float _secondsSincePublication;

    internal void Reset(long publicationCount)
    {
        _spectrum = default;
        _kowloonWindowLoudness = 0;
        _lastPublication = publicationCount;
        _secondsSincePublication = PublicationTimeout;
    }

    internal Vector4 Update(ReadOnlySpan<float> features, float elapsed, float strength, long publicationCount,
        bool isCruise, bool isKowloon, out MachiSpectrumLevels spectrum, out float kowloonWindowLoudness)
    {
        if (strength <= 0 || features.Length < FeatureIndex.Count)
        {
            Reset(publicationCount);
            spectrum = default;
            kowloonWindowLoudness = 0;
            return Vector4.Zero;
        }

        float dt = Math.Clamp(elapsed, 0, PublicationTimeout);
        _secondsSincePublication = publicationCount == _lastPublication
            ? Math.Min(PublicationTimeout, _secondsSincePublication + dt)
            : 0;
        _lastPublication = publicationCount;

        bool audioCurrent = publicationCount > 0 && _secondsSincePublication < PublicationTimeout;
        float rise = 1 - MathF.Exp(-dt / .13f);
        float columnRise = 1 - MathF.Exp(-dt / .075f);
        float columnFall = 1 - MathF.Exp(-dt / .24f);
        float displayFall = 1 - MathF.Exp(-dt / .45f);
        float peak = 0;
        float windowPower = 0;
        for (int column = 0; column < FeatureIndex.CruiseSpectrumCount; column++)
        {
            float magnitude = audioCurrent ? features[FeatureIndex.CruiseSpectrumStart + column] * strength : 0;
            if (!float.IsFinite(magnitude)) magnitude = 0;
            if (isKowloon && magnitude > 0) windowPower += magnitude * magnitude;
            float height = magnitude > SpectrumFloor
                ? Math.Min(MaximumHeight, HeightScale * MathF.Log2(magnitude / SpectrumFloor))
                : 0;
            peak = Math.Max(peak, magnitude);
            _spectrum[column] = Follow(_spectrum[column], height, columnRise, columnFall);
        }

        int activity = MachiSpectrumLevels.Activity;
        // Turn the display on before a quiet signal fills its first segment.
        float display = Math.Clamp((peak - DisplayFadeStart) / (DisplayFadeEnd - DisplayFadeStart), 0, 1);
        _spectrum[activity] = Follow(_spectrum[activity], display, rise, displayFall);
        spectrum = _spectrum;
        spectrum[activity] *= Math.Min(1, strength);
        if (isKowloon)
        {
            // Each column is already the square root of its bin power. Combine
            // the powers so the windows reflect the whole spectrum's level.
            float floorPower = SpectrumFloor * SpectrumFloor;
            float level = windowPower > floorPower
                ? Math.Min(1, MeterScale * MathF.Log2(windowPower / floorPower))
                : 0;
            _kowloonWindowLoudness = Follow(_kowloonWindowLoudness, level, columnRise, columnFall);
        }
        kowloonWindowLoudness = isKowloon ? _kowloonWindowLoudness : 0;
        if (!isCruise) return Vector4.Zero;
        // Keep an ordered peak for each of the four columns on both ends.
        return new(PeakHeight(0, 4), PeakHeight(4, 9), PeakHeight(9, 14), PeakHeight(14, FeatureIndex.CruiseSpectrumCount));
    }

    private float PeakHeight(int first, int end)
    {
        float peak = 0;
        for (int i = first; i < end; i++)
            peak = Math.Max(peak, _spectrum[i]);
        return peak;
    }

    private static float Follow(float current, float target, float rise, float fall)
    {
        float change = target - current;
        float next = current + change * (change > 0 ? rise : fall);
        return next > 1e-4f ? next : 0;
    }
}
