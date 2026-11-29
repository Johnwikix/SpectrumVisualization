using System;
using System.Numerics;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private float _lensBulge = float.NaN, _lensSpread = float.NaN, _lensOverscan;
    /// <summary>Publishes validated tuning to the expanded native constant-buffer contract.</summary>
    private void WriteTuning()
    {
        _data[30] = new(_settings.FoliaTemperaGrain, _settings.FoliaTemperaContrast, _settings.FoliaTemperaRgbShift, _settings.FoliaTemperaVignette);
        _data[31] = new(_settings.FoliaTemperaLens, _settings.FoliaNomandOverlay ? _settings.FoliaNomandOverlayOpacity : 0, _song?.IsLightTheme == true ? 1 : 0, _backgroundAlpha);
        _data[32] = new(_settings.FoliaNomandSize, MathF.Round(_settings.FoliaNomandSteps), _settings.FoliaNomandOriginal ? 1 : 0, _settings.FoliaNomandInverted ? 1 : 0);
        _data[33] = new(_settings.FoliaNomandGlassSize, _settings.FoliaNomandGlassDistortion, _settings.FoliaNomandGlassBlur, 0);
        float normal = 2 * .65f + 1.5f * .35f + .2f * .2f + .75f * _settings.FoliaNomandPaperRoughness + .1f * _settings.FoliaNomandPaperFiber;
        _data[34] = new(_settings.FoliaNomandPaperContrast, _settings.FoliaNomandPaperRoughness, _settings.FoliaNomandPaperFiber, Overscan(1 / (1 - 2 * Math.Min(.02f * normal, .45f))));
        _data[35] = new(_settings.FoliaNomandDotSize, _settings.FoliaNomandDotRadius, _settings.FoliaNomandDotContrast, 0);
        float bulge = _settings.FoliaNomandLensBulge, spread = _settings.FoliaNomandLensSpread;
        if (bulge != _lensBulge || spread != _lensSpread)
        {
            _lensOverscan = LensOverscan();
            _lensBulge = bulge;
            _lensSpread = spread;
        }
        _data[36] = new(spread, bulge, _settings.FoliaNomandLensDispersion, _lensOverscan);
        _data[37] = new(_settings.FoliaNomandDotOriginal ? 1 : 0, _settings.FoliaNomandDotInverted ? 0 : 1, _settings.FoliaLatentMesh ? 1 : 0, _settings.FoliaLatentDither ? 1 : 0);
    }

    private static float Overscan(float scale) => scale <= 1 ? 1 : Math.Min(1.8f, scale + .01f);
    private float LensOverscan()
    {
        const float radius = 1.01986443f; // .5 * hypot(16/9, 1), the upstream reference aspect.
        float spread = _settings.FoliaNomandLensSpread;
        float reach = .7f * MathF.Pow(spread, 1.3f + 2.7f * spread);
        float room = Math.Max(.35f, 1 - reach * .2f / radius);
        float bulge = _settings.FoliaNomandLensBulge * 1.4f;
        if (bulge <= 0) return Overscan(1 / room);
        float low = Math.Max(1, 2 * radius * bulge / 1.45f), high = 1.8f;
        for (int i = 0; i < 32; i++)
        {
            float mid = (low + high) * .5f, r = 2 * radius / mid;
            float push = MathF.Tan(r * bulge) / MathF.Tan(bulge) / r;
            if (push > mid * room) low = mid;
            else high = mid;
        }
        return Overscan(high);
    }
}
