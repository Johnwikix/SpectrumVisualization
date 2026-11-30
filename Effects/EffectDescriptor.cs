using System;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects;

/// <summary>Identifies the rendering API required by an effect.</summary>
internal enum EffectHost { Win2D, Gpu }

/// <summary>Registers an effect without constructing graphics devices while listing the catalog.</summary>
internal sealed record EffectDescriptor(string Id, string ResourceKey, EffectHost Host, bool UsesMedia,
    Func<IGpuVisualizerEffect>? CreateGpu,
    Func<AppSettings, int>? GetDetail = null, Func<AppSettings, GpuQualitySettings>? GetMachiQuality = null)
{
    internal GpuSceneOptions GetSceneOptions(AppSettings settings, float pixelsPerDip = 1, int bottomInsetPixels = 0) =>
        GpuSceneOptions.FromQuality(settings.GpuQuality, GetDetail?.Invoke(settings) ?? 0) with
        {
            PixelsPerDip = float.IsFinite(pixelsPerDip) && pixelsPerDip > 0 ? pixelsPerDip : 1,
            BottomInsetPixels = Math.Max(0, bottomInsetPixels),
            MachiQuality = GetMachiQuality?.Invoke(settings) ?? default
        };
}
