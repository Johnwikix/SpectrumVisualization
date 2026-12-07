using System;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Sonic;
namespace WinExSpectrumTest.Rendering;

/// <summary>All built-in HLSL entry points; used by both formal precompilation and manual cache rebuilds.</summary>
internal static class ShaderCatalog
{
    internal static void ForEach(Action<string, string, string> compile)
    {
        void Pair(string source, string vs, params string[] entries)
        {
            compile(source, vs, "vs_5_0");
            foreach (string entry in entries) compile(source, entry, "ps_5_0");
        }
        Pair(ColorOutputShaderSource.Source, "VS", "Encode", "PrepareAA", "EncodePrepared");
        compile(ColorOutputShaderSource.Fxaa(), "EncodeAA", "ps_5_0");
        Pair(SmaaShaderSource.Load(), "VS", "Edges", "Weights", "Blend");
        Pair(SonicTerrainSource.Code, "TerrainVS", "TerrainPS", "TerrainTemporalPS");
        Pair(SonicTerrainSource.Code, "ParticleVS", "ParticlePS");
        Pair(FoliaShaderLibrary.Background("Stage"), "Fullscreen", "PS", "CopyPS", "TemporalPS", "VignettePS", "LatentCompositePS", "BackgroundSnapshotPS", "BackgroundBlendPS");
        Pair(FoliaShaderLibrary.Background("Stage"), "SpriteVS", "SpritePS", "InkFieldPS", "WindowMaskPS");
        Pair(FoliaShaderLibrary.Background("Stage"), "WenflashSpriteVS", "WenflashSpritePS");
        Pair(FoliaShaderLibrary.Background("Stage"), "WenflashSpriteVS", "WenflashMaskedSpritePS");
        Pair(FoliaShaderLibrary.Background("Stage"), "LyricCoverageVS", "LyricCoveragePS");
        Pair(FoliaShaderLibrary.Background("Stage"), "LumiereSpriteCoverageVS", "LumiereSpriteCoveragePS");
        Pair(FoliaShaderLibrary.Background("Lumiere"), "Fullscreen", "LumiereFieldCoveragePS");
        Pair(FoliaShaderLibrary.Background("Stage"), "WenflashGlowVS", "WenflashGlowPS");
        compile(FoliaShaderLibrary.Background("Stage"), "MachiPanelVS", "vs_5_0");
        compile(FoliaShaderLibrary.Background("Stage"), "MachiPanelPS", "ps_5_0");
        Pair(FoliaShaderLibrary.Background("Machi"), "Fullscreen", "AtmospherePS", "LensPS", "MachiSdrOutputPS");
        Pair(FoliaShaderLibrary.Background("Machi"), "WeatherVS", "WeatherPS");
        Pair(FoliaShaderLibrary.Background("Machi"), "SteamVS", "SteamPS");
        compile(FoliaShaderLibrary.Load("MachiOcean"), "Displace", "cs_6_0");
        Pair(FoliaShaderLibrary.Background("Stage"), "ClockworkVS", "ClockworkPS");
        Pair(FoliaShaderLibrary.Background("LyricMaterials"), "Fullscreen", "HanabiSkyPS", "InkDevelopPS", "NebbiaFogPS", "NebbiaPS");
        Pair(FoliaShaderLibrary.Background("Wenflash"), "Fullscreen", "WenflashPrintPS");
        compile(MachiDxrShaders.Trace, "", "lib_6_3");
        foreach (string pass in MachiDxrShaders.InlinePasses)
            compile(MachiDxrShaders.InlineTrace, pass, "cs_6_5");
        string resolve = MachiDxrShaders.Resolve;
        compile(resolve, "Resolve", "cs_6_0");
        compile(resolve, "ResolveRaw", "cs_6_0");
        compile(resolve, "ResolveScale", "cs_6_0");
        foreach (string name in new[] { "mesh-gradient", "dithering", "image-dithering", "fluted-glass", "paper-texture", "halftone-dots", "lens-distortion", "Lumiere", "Print", "Sonnet" })
            Pair(FoliaShaderLibrary.Background(name), "Fullscreen", "PS");
        Pair(FoliaShaderLibrary.Background("Sora"), "VS", "PS");
        Pair(FoliaShaderLibrary.Load("Bloom"), "VS", "Down", "Up", "Combine", "CombineLinear");
        foreach (string entry in new[] { "GenerateMtsdf", "CorrectMtsdf", "ShadowHorizontal", "ShadowVertical" })
            compile(FoliaShaderLibrary.Load("GlyphGenerator"), entry, "cs_5_0");
    }
}
