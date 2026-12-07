using WinExSpectrumTest.Model;
using System;
using System.Threading;
using System.Numerics;
using WinExSpectrumTest.Audio;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Original Latent palette, onset response and independent Paper shader clocks.
/// Cover extraction is cold; frame updates consume the analyzer's existing feature buffer.</summary>
internal sealed class FoliaLatent
{
    private byte[]? _cover;
    private Vector3[] _colors = [];
    private bool _active;
    private float _power, _bass, _mid, _beat, _previousEnergy, _onset;
    private double _meshTime, _ditherTime, _ambientMeshTime, _ambientDitherTime;

    internal void Prepare(FoliaSong song)
    {
        if (ReferenceEquals(_cover, song.CoverRgba))
            return;
        _colors = Extract(song);
        _cover = song.CoverRgba;
    }
    internal void SetPalette(FoliaSong song, Vector3[] colors)
    {
        _cover = song.CoverRgba;
        _colors = colors;
    }

    internal static Vector3[] Extract(FoliaSong song, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        return song.CoverColors ?? FoliaCoverPalette.Extract(song.CoverRgba, song.CoverWidth, song.CoverHeight, token);
    }

    internal void Update(AppSettings settings, bool active, bool paused, double elapsed, ReadOnlySpan<float> features,
        FoliaAudioProfile response, Span<Vector4> colors, out Vector4 frame, out Vector4 style, out Vector4 distortion)
    {
        if (!active)
        {
            _active = false;
            frame = style = distortion = default;
            return;
        }
        if (!_active)
        {
            _active = true;
            ResetAudio();
            _meshTime = _ditherTime = _ambientMeshTime = _ambientDitherTime = 0;
        }
        float dt = (float)Math.Clamp(elapsed, 0, .1);
        float meshSpeed = settings.FoliaLatentMeshSpeed, ditherSpeed = settings.FoliaLatentDitherSpeed;
        _ambientMeshTime += dt * (paused ? .036f : meshSpeed);
        _ambientDitherTime += dt * (paused ? .012f : ditherSpeed);
        if (response.Enabled)
        {
            SampleAudio(features, paused, !response.IsCustom || settings.FoliaLatentBeat, dt * 60);
            float beat = response.Curve(_beat);
            float meshAudioSpeed = response.IsCustom ? settings.FoliaLatentMeshAudioSpeed : 2;
            float ditherAudioSpeed = response.IsCustom ? settings.FoliaLatentDitherAudioSpeed : Math.Max(ditherSpeed, 1.2f);
            _meshTime += dt * (paused ? .036f : Math.Clamp(meshSpeed + (meshAudioSpeed - meshSpeed) * beat, 0, 2));
            _ditherTime += dt * (paused ? .012f : Math.Clamp(ditherSpeed + (ditherAudioSpeed - ditherSpeed) * beat, 0, 2));
        }
        else
        {
            ResetAudio();
            // Keep an independent clock so previous acceleration cannot affect a muted frame.
            _meshTime = _ambientMeshTime;
            _ditherTime = _ambientDitherTime;
        }
        float bass = response.Curve(_bass), mid = response.Curve(_mid), power = response.Curve(_power);
        frame = new((float)_meshTime, (float)_ditherTime, Math.Max(.5f, settings.FoliaLatentSize * (1 - bass * .34f)), Math.Min(1, settings.FoliaLatentOpacity + bass * .25f));
        style = new(1.025f + power * .018f, 1.015f + bass * .025f, 1.04f + mid * .34f, .94f + power * .16f);
        distortion = new(settings.FoliaLatentDistortion + power * .62f, settings.FoliaLatentSwirl + mid * .38f, 0, 0);
        // colors initially holds the theme fallback supplied by the effect.
        Vector4 primary = _colors.Length > 0 ? new(_colors[0], 1) : colors[0];
        Vector4 secondary = _colors.Length > 1 ? new(_colors[1], 1) : colors[1];
        colors[0] = primary;
        colors[1] = secondary;
        colors[2] = _colors.Length > 2 ? new(_colors[2], 1) : primary;
        colors[3] = _colors.Length > 3 ? new(_colors[3], 1) : secondary;
    }

    private void SampleAudio(ReadOnlySpan<float> features, bool paused, bool enhanceBeat, float ticks)
    {
        float power = paused ? 0 : Math.Clamp(features[FeatureIndex.Energy], 0, 1);
        float bass = paused ? 0 : Math.Clamp(features[FeatureIndex.Bass], 0, 1);
        float lowMid = paused ? 0 : Math.Clamp(features[FeatureIndex.LowMid], 0, 1);
        float mid = paused ? 0 : Math.Clamp(features[FeatureIndex.Mid], 0, 1);
        // The analyzer publishes fixed bands; map Folia's vocal / treble groups without another capture.
        float vocal = paused ? 0 : Math.Clamp((features[FeatureIndex.Mid] + features[FeatureIndex.HighMid] + features[FeatureIndex.Presence]) / 3, 0, 1);
        float treble = paused ? 0 : Math.Clamp((features[FeatureIndex.Brilliance] + features[FeatureIndex.Air]) * .5f, 0, 1);
        float energy = MathF.Pow(bass * .22f + lowMid * .18f + mid * .22f + vocal * .28f + treble * .1f, .55f);
        _power = Smooth(_power, power, .12f, ticks);
        _bass = Smooth(_bass, bass, .16f, ticks);
        _mid = Smooth(_mid, Math.Max(mid, vocal), .13f, ticks);
        _onset = Math.Max(_onset * MathF.Pow(.84f, ticks), Math.Clamp((energy - _previousEnergy) * 7, 0, 1));
        _previousEnergy = energy;
        float beat = enhanceBeat ? Math.Clamp(energy * .42f + _onset * .85f, 0, 1) : energy;
        _beat = Smooth(_beat, beat, beat > _beat ? .42f : .14f, ticks);
    }

    private void ResetAudio() => _power = _bass = _mid = _beat = _previousEnergy = _onset = 0;
    private static float Smooth(float current, float target, float amount, float ticks) => current + (target - current) * (1 - MathF.Pow(1 - amount, ticks));
}
