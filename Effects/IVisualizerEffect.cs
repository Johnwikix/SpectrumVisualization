using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using System;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Backdrop;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Rayscape;
using WinExSpectrumTest.Effects.Sonic;
using WinExSpectrumTest.Services;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects
{
    /// <summary>
    /// Shared services handed to Win2D effects on initialization.
    /// </summary>
    public sealed class VisualizerServices
    {
        public required CanvasAnimatedControl Control { get; init; }
        public required SpectrumAnalyzer Analyzer { get; init; }
        public required MediaInfoService Media { get; init; }
        public required AppSettings Settings { get; init; }
        internal FoliaPlaybackState? Playback { get; init; }
        internal WallpaperBackdropSurface? BackdropSurface { get; init; }
        public nint WindowHandle { get; init; }
    }

    /// <summary>
    /// A Win2D visualizer. Effects live on the CanvasAnimatedControl render
    /// thread: <see cref="Update"/> and <see cref="Draw"/> are called once per frame and
    /// must not allocate (all buffers are expected to be preallocated by the effect).
    /// </summary>
    public interface IVisualizerEffect : IDisposable
    {
        /// <summary>Stable identifier used for persistence.</summary>
        string Id { get; }

        /// <summary>Localized display name.</summary>
        string DisplayName { get; }

        /// <summary>Subscribe to shared services. Called once, before any Update/Draw.</summary>
        void Initialize(VisualizerServices services);

        /// <summary>Called when the canvas size changes (and once after initialization).</summary>
        void OnResize(float width, float height);

        /// <summary>Per-frame simulation. Runs on the render thread.</summary>
        void Update(double elapsedSeconds);

        /// <summary>Per-frame rendering. Runs on the render thread.</summary>
        void Draw(Microsoft.Graphics.Canvas.CanvasDrawingSession session, float width, float height);
    }

    /// <summary>
    /// Registry of available effect pages.
    /// </summary>
    public static class EffectRegistry
    {
        public const string DefaultEffectId = AuroraRingEffect.EffectId;

        private sealed record RegisteredEffect(EffectDescriptor Descriptor,
            Func<AppSettings, FoliaPlaybackState, IGpuVisualizerEffect>? Factory = null);

        private static readonly RegisteredEffect[] Effects =
        [
            new(new(AuroraRingEffect.EffectId, "AuroraEffectName", EffectHost.Win2D, false, null)),
            new(new(SonicTopographyEffect.EffectId, "SonicEffectName", EffectHost.Gpu, true, null,
                static settings => settings.SonicGridSize),
                static (settings, _) => new SonicGpuEffect(settings)),
            new(new(FoliaGpuEffect.EffectId, "FoliaEffectName", EffectHost.Gpu, false, null),
                static (settings, playback) => new FoliaGpuEffect(playback, settings)),
            new(new(RayscapeGpuEffect.EffectId, "RayscapeEffectName", EffectHost.Gpu, false, null,
                GetMachiQuality: static settings => settings.EffectiveFoliaMachiGpuQuality),
                static (settings, playback) => new RayscapeGpuEffect(playback, settings))
        ];

        private static RegisteredEffect Find(string? id)
        {
            foreach (var effect in Effects)
                if (effect.Descriptor.Id == id) return effect;
            return Effects[0];
        }

        internal static EffectDescriptor Resolve(string? id) => Find(id).Descriptor;

        internal static EffectDescriptor BindGpu(string id, AppSettings settings, FoliaPlaybackState playback)
        {
            var effect = Find(id);
            var factory = effect.Factory ?? throw new ArgumentException("The effect has no GPU factory.", nameof(id));
            return effect.Descriptor with { CreateGpu = () => factory(settings, playback) };
        }

        /// <returns>(id, localized display name) of every registered effect, in display order.</returns>
        public static (string Id, string DisplayName)[] GetCatalog()
        {
            // Catalog queries must not construct effects or create graphics devices.
            var result = new (string Id, string DisplayName)[Effects.Length];
            var resources = new ResourceLoader();
            for (int i = 0; i < result.Length; i++)
                result[i] = (Effects[i].Descriptor.Id, resources.GetString(Effects[i].Descriptor.ResourceKey));
            return result;
        }

        public static string GetDisplayName(string id) => new ResourceLoader().GetString(Resolve(id).ResourceKey);

    }

}
