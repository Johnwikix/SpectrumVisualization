using System;
using System.Diagnostics;
using System.Numerics;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Instanced shapes and particles for the Common background.</summary>
internal sealed class FoliaBackgroundGeometry
{
    private const float PublicationTimeout = .25f;
    private const float NoiseFloor = .00035f;
    private const float HalfResponse = .012f;
    private readonly Vector4[] _shapes = new Vector4[15];
    private readonly Vector4[] _motion = new Vector4[15];
    private readonly Vector4[] _particles = new Vector4[20];
    private readonly Vector2[] _shapeTiming = new Vector2[15];
    private readonly Vector2[] _particleTiming = new Vector2[20];
    private Vector4 _legacyBands, _realtimeBands;

    internal FoliaBackgroundGeometry()
    {
        var random = new Random(1729);
        for (int i = 0; i < _shapes.Length; i++)
        {
            _shapes[i] = new(random.NextSingle(), random.NextSingle(), 40 + random.NextSingle() * 100, random.Next(4));
            _motion[i] = new(30 + random.NextSingle() * 30, .11f + random.NextSingle() * .08f, random.NextSingle() * MathF.Tau, random.NextSingle() < .3f ? 1 : 0);
            _shapeTiming[i] = new(random.NextSingle() * 5, random.NextSingle() > .5f ? 1 : -1);
        }
        for (int i = 0; i < _particles.Length; i++)
        {
            _particles[i] = new(random.NextSingle(), random.NextSingle(), random.NextSingle() * 4 + 1, random.NextSingle() * .3f);
            _particleTiming[i] = new(15 + random.NextSingle() * 20, random.NextSingle() * 10);
        }
    }

    internal void SampleLegacyAudio(ReadOnlySpan<float> features)
    {
        _legacyBands = new(LegacyLevel(features[FeatureIndex.Bass]), LegacyLevel(features[FeatureIndex.LowMid]),
            LegacyLevel(features[FeatureIndex.Mid]), LegacyLevel((features[FeatureIndex.Brilliance] + features[FeatureIndex.Air]) * .5f));
    }

    internal void ClearLegacyAudio() => _legacyBands = default;

    internal void UpdateRealtimeAudio(SpectrumAnalyzer.AudioFrame audio, float elapsedSeconds, bool enabled, bool playing, bool reset)
    {
        if (!enabled || reset)
        {
            _realtimeBands = default;
            return;
        }
        if (!playing) return;

        Vector4 target = default;
        if (audio.PublishedTimestamp > 0 && Stopwatch.GetElapsedTime(audio.PublishedTimestamp).TotalSeconds < PublicationTimeout)
        {
            // Reuse the analyzer's sample-rate-aware bands. Their magnitudes are
            // in FFT units, while the original geometry curve expected Web Audio bytes.
            var bands = audio.Features.Slice(FeatureIndex.CruiseSpectrumStart, FeatureIndex.CruiseSpectrumCount);
            // ~24–135 Hz, 135–420 Hz, 420–3900 Hz and 3900–14000 Hz.
            target = new(BandLevel(bands[..3]), BandLevel(bands[3..7]), BandLevel(bands[7..15]), BandLevel(bands[15..]));
        }
        float attack = 1 - MathF.Exp(-elapsedSeconds / .045f);
        float release = 1 - MathF.Exp(-elapsedSeconds / .16f);
        for (int i = 0; i < 4; i++)
        {
            float change = target[i] - _realtimeBands[i];
            float next = _realtimeBands[i] + change * (change > 0 ? attack : release);
            _realtimeBands[i] = next > 1e-4f ? next : 0;
        }
    }

    private static float LegacyLevel(float band) => Math.Clamp((band * 255 - 10) / 190, 0, 1);

    private static float BandLevel(ReadOnlySpan<float> bands)
    {
        float power = 0;
        foreach (float magnitude in bands) power += magnitude * magnitude;
        float level = MathF.Sqrt(power) - NoiseFloor;
        return float.IsFinite(level) && level > 0 ? level / (level + HalfResponse) : 0;
    }

    internal int Write(Span<FoliaInstance> instances, FoliaSong song, bool realtimeMotion, float time, float width, float height, float responseGain = 1)
    {
        var painter = new FoliaPainter(instances, width, height);
        Vector4 bands = realtimeMotion ? _realtimeBands : _legacyBands;
        for (int i = 0; i < _shapes.Length; i++)
        {
            Vector4 shape = _shapes[i], motion = _motion[i];
            float phase = Math.Max(0, time - _shapeTiming[i].X) / motion.X;
            phase -= MathF.Floor(phase);
            float swing = phase <= .5f ? phase * 4 - 1 : 3 - phase * 4;
            float x = shape.X * width + swing * 15 * _shapeTiming[i].Y;
            float y = shape.Y * height - swing * 30 * _shapeTiming[i].Y;
            int band = (int)shape.W;
            float size = shape.Z * (.95f + bands[band] * (.5f * responseGain));
            int kind = band switch
            {
                0 => motion.W > 0 ? 16 : 2,
                1 => motion.W > 0 ? 1 : 7,
                2 => 8,
                _ => 9
            };
            painter.Shape(kind, x, y, size, size, song.Palette[2], motion.Y, motion.Z + phase * MathF.Tau, 1);
        }
        for (int i = 0; i < _particles.Length; i++)
        {
            var particle = _particles[i];
            float phase = Math.Max(0, time - _particleTiming[i].Y) / _particleTiming[i].X;
            phase -= MathF.Floor(phase);
            float y = particle.Y * height - phase * 100;
            float alpha = particle.W * (1 - Math.Abs(phase * 2 - 1));
            painter.Shape(16, particle.X * width, y, particle.Z, particle.Z, song.Palette[3], alpha);
        }
        return painter.Count;
    }
}
