using System;
using System.Numerics;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

internal struct MachiCruiseWindowMotion
{
    private const float PublicationTimeout = .25f;
    private Vector4 _envelope;
    private long _lastPublication;
    private float _secondsSincePublication;

    internal void Reset(long publicationCount)
    {
        _envelope = default;
        _lastPublication = publicationCount;
        _secondsSincePublication = PublicationTimeout;
    }

    internal Vector4 Update(ReadOnlySpan<float> features, float elapsed, float strength, long publicationCount)
    {
        if (strength <= 0 || features.Length < FeatureIndex.Count)
        {
            Reset(publicationCount);
            return Vector4.Zero;
        }

        float dt = Math.Clamp(elapsed, 0, PublicationTimeout);
        _secondsSincePublication = publicationCount == _lastPublication
            ? Math.Min(PublicationTimeout, _secondsSincePublication + dt)
            : 0;
        _lastPublication = publicationCount;

        Vector4 target = default;
        if (publicationCount > 0 && _secondsSincePublication < PublicationTimeout)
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
        return _envelope * new Vector4(new Vector3(Math.Min(.92f, .72f * strength)), .08f * Math.Min(1, strength));
    }

    private static float Level(float value) => float.IsFinite(value) ? Math.Clamp(value - .0006f, 0, 1) : 0;
}
