using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

[InlineArray(FeatureIndex.CruiseSpectrumCount + 1)]
internal struct MachiCruiseSpectrum
{
    internal const int Activity = FeatureIndex.CruiseSpectrumCount;
    private float _element0;
}

internal struct MachiCruiseWindowMotion
{
    private const float PublicationTimeout = .25f;
    private const float SpectrumFloor = .00035f;
    private const float SpectrumCeiling = .065f;
    private const float DisplayFadeStart = .00028f;
    private const float DisplayFadeEnd = .00045f;
    private const float DeckCount = 5;
    private static readonly float HeightScale = DeckCount / MathF.Log2(SpectrumCeiling / SpectrumFloor);
    private Vector4 _envelope;
    private MachiCruiseSpectrum _spectrum;
    private long _lastPublication;
    private float _secondsSincePublication;

    internal void Reset(long publicationCount)
    {
        _envelope = default;
        _spectrum = default;
        _lastPublication = publicationCount;
        _secondsSincePublication = PublicationTimeout;
    }

    internal Vector4 Update(ReadOnlySpan<float> features, float elapsed, float strength, long publicationCount,
        out MachiCruiseSpectrum spectrum)
    {
        if (strength <= 0 || features.Length < FeatureIndex.Count)
        {
            Reset(publicationCount);
            spectrum = default;
            return Vector4.Zero;
        }

        float dt = Math.Clamp(elapsed, 0, PublicationTimeout);
        _secondsSincePublication = publicationCount == _lastPublication
            ? Math.Min(PublicationTimeout, _secondsSincePublication + dt)
            : 0;
        _lastPublication = publicationCount;

        Vector4 target = default;
        bool audioCurrent = publicationCount > 0 && _secondsSincePublication < PublicationTimeout;
        if (audioCurrent)
        {
            // These features are square roots of FFT powers in fixed frequency ranges.
            var bands = new Vector3(Level(features[FeatureIndex.MotionBass]),
                Level(features[FeatureIndex.MotionMid]), Level(features[FeatureIndex.MotionTreble]));
            // Combine the bands in power for a single level shared by all windows.
            float level = bands.Length();
            var color = bands / (bands + new Vector3(.014f, .008f, .005f));
            target = new(color, level / (.04f + level));
        }

        Vector4 change = target - _envelope;
        float rise = 1 - MathF.Exp(-dt / .13f);
        float fall = 1 - MathF.Exp(-dt / .30f);
        _envelope += Vector4.Max(change, Vector4.Zero) * rise + Vector4.Min(change, Vector4.Zero) * fall;

        float columnRise = 1 - MathF.Exp(-dt / .075f);
        float columnFall = 1 - MathF.Exp(-dt / .24f);
        float displayFall = 1 - MathF.Exp(-dt / .45f);
        float peak = 0;
        for (int column = 0; column < FeatureIndex.CruiseSpectrumCount; column++)
        {
            float magnitude = audioCurrent ? features[FeatureIndex.CruiseSpectrumStart + column] * strength : 0;
            if (!float.IsFinite(magnitude)) magnitude = 0;
            float height = magnitude > SpectrumFloor
                ? Math.Min(DeckCount, HeightScale * MathF.Log2(magnitude / SpectrumFloor))
                : 0;
            peak = Math.Max(peak, magnitude);
            _spectrum[column] = Follow(_spectrum[column], height, columnRise, columnFall);
        }

        int activity = MachiCruiseSpectrum.Activity;
        // Dim the idle rows before a quiet signal fills its first cell, and keep them dim as bars fall.
        float display = Math.Clamp((peak - DisplayFadeStart) / (DisplayFadeEnd - DisplayFadeStart), 0, 1);
        _spectrum[activity] = Follow(_spectrum[activity], display, rise, displayFall);
        spectrum = _spectrum;
        spectrum[activity] *= Math.Min(1, strength);
        return _envelope * new Vector4(new Vector3(Math.Min(.92f, .72f * strength)), .08f * Math.Min(1, strength));
    }

    private static float Follow(float current, float target, float rise, float fall)
    {
        float change = target - current;
        float next = current + change * (change > 0 ? rise : fall);
        return next > 1e-4f ? next : 0;
    }

    private static float Level(float value) => float.IsFinite(value) ? Math.Clamp(value - .0006f, 0, 1) : 0;
}
