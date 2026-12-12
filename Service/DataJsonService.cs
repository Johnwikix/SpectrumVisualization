using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage;
using WinExSpectrumTest.Manager;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Service
{
    public static class DataJsonService
    {
        private const int LegacyFoliaDefaultFontWeight = 300;
        private static readonly Lazy<SettingManager> Store = new(CreateStore);

        public static async Task<IReadOnlyList<AppSettings>> LoadWindowSettingsAsync()
        {
            var stored = await Store.Value.LoadWindowsAsync().ConfigureAwait(false);
            var windows = new AppSettings[stored.Count];
            for (int i = 0; i < stored.Count; i++)
            {
                var runtime = new AppSettings(stored[i].WindowId)
                {
                    ShowWelcome = stored[i].IsFirstLaunch && Environment.GetEnvironmentVariable("SPECTRUM_FOLIA_PREVIEW") != "1"
                };
                ApplySettings(runtime, stored[i].Settings);
                windows[i] = runtime;
            }
            return windows;
        }

        public static Task<bool> ResetSettingAsync(AppSettings runtime)
        {
            var defaults = new SaveSetting
            {
                OnlineLyricsEnabled = runtime.OnlineLyricsEnabled,
                SongOffsets = runtime.SongOffsets,
                WindowName = runtime.WindowName,
                TargetDisplayId = runtime.TargetDisplayId,
                MainWindowPlacement = runtime.MainWindowPlacement
            };
            ApplySettings(runtime, defaults);
            return SaveSettingAsync(runtime);
        }

        /// <summary>把 SaveSetting 快照写入运行时 AppSettings；每项赋值都会发布 Changed 通知。</summary>
        internal static void ApplySettings(AppSettings runtime, SaveSetting settings)
        {
            runtime.WindowName = settings.WindowName;
            runtime.TargetDisplayId = settings.TargetDisplayId;
            runtime.MainWindowPlacement = settings.MainWindowPlacement;
            runtime.SongOffsets = settings.SongOffsets;
            runtime.OnlineLyricsEnabled = settings.OnlineLyricsEnabled;
            runtime.ShowLyricsTranslation = settings.ShowLyricsTranslation;
            runtime.ReduceWhenSilent = settings.ReduceWhenSilent;
            runtime.ReduceOnBattery = settings.ReduceOnBattery;
            runtime.PauseWhenCovered = settings.PauseWhenCovered;
            runtime.LyricsCacheEnabled = settings.LyricsCacheEnabled;
            runtime.LyricsCacheFolder = settings.LyricsCacheFolder;
            runtime.BottomSubtitleEnabled = settings.BottomSubtitleEnabled;
            runtime.SubtitleFontFamily = settings.SubtitleFontFamily;
            runtime.SubtitleFontSize = settings.SubtitleFontSize;
            bool migrateMachiToRayscape = string.Equals(settings.VisualEffect, Effects.Folia.FoliaGpuEffect.EffectId, StringComparison.Ordinal)
                && string.Equals(settings.FoliaLyricMode, "machi", StringComparison.Ordinal);
            runtime.HdrPeakNits = settings.HdrPeakNits;
            runtime.HdrWhiteNits = settings.HdrWhiteNits;
            runtime.HdrEnabled = settings.HdrEnabled;
            runtime.WallpaperEnabled = settings.WallpaperEnabled;
            runtime.IsRunningBackend = settings.IsRunningBackend;
            runtime.AppStyle = settings.AppStyle ?? "Acrylic";
            runtime.CustomAcrylicOpacity = settings.CustomAcrylicOpacity;
            runtime.CustomColorAlpha = settings.CustomColorAlpha;
            runtime.CustomColorRed = settings.CustomColorRed;
            runtime.CustomColorGreen = settings.CustomColorGreen;
            runtime.CustomColorBlue = settings.CustomColorBlue;
            runtime.IsUpdateBackDrop = settings.IsUpdateBackDrop;
            runtime.AppTheme = settings.AppTheme ?? "Default";
            runtime.elementTheme = settings.elementTheme == "Light" ? Microsoft.UI.Xaml.ElementTheme.Light : settings.elementTheme == "Dark" ? Microsoft.UI.Xaml.ElementTheme.Dark : Microsoft.UI.Xaml.ElementTheme.Default;
            runtime.RefreshRate = settings.RefreshRate;
            runtime.VerticalSyncEnabled = settings.VerticalSyncEnabled;
            runtime.UsePreciseLocation = settings.UsePreciseLocation;
            runtime.ShowDebugOverlay = settings.ShowDebugOverlay;
            runtime.SampleRate = settings.SampleRate;
            runtime.BarCount = Math.Clamp(settings.BarCount, 128, 512);
            ApplyEffectSettings(runtime, settings, "folia");
            ApplyEffectSettings(runtime, settings, "rayscape");
            ApplyEffectSettings(runtime, settings, "aurora-ring");
            ApplyEffectSettings(runtime, settings, "sonic-topography");
            runtime.VisualEffect = migrateMachiToRayscape ? Effects.Rayscape.RayscapeGpuEffect.EffectId : (settings.VisualEffect ?? "aurora-ring");
            runtime.GpuQuality = GpuQualitySettings.FromSaved(settings);
        }

        // An imported preset can affect only the selected effect. The other effects,
        // desktop integration, location, online access, folders and song history stay local.
        internal static void ApplyEffectSettings(AppSettings runtime, SaveSetting settings, string effect)
        {
            if (effect == "folia")
            {
                runtime.FoliaTheme = settings.FoliaTheme;
                runtime.FoliaFumeGeometry = settings.FoliaFumeGeometry;
                runtime.FoliaFumeGeometryOpacity = settings.FoliaFumeGeometryOpacity;
                runtime.FoliaFumeGlow = settings.FoliaFumeGlow;
                runtime.FoliaDioramaSoul = settings.FoliaDioramaSoul;
                runtime.FoliaDioramaSoulActive = settings.FoliaDioramaSoulActive;
                runtime.FoliaDioramaSoulStrength = settings.FoliaDioramaSoulStrength;
                runtime.FoliaDioramaGlow = settings.FoliaDioramaGlow;
                runtime.FoliaDioramaGlowStrength = settings.FoliaDioramaGlowStrength;
                runtime.FoliaDioramaGradient = settings.FoliaDioramaGradient;
                runtime.FoliaDioramaParticleScale = settings.FoliaDioramaParticleScale;
                runtime.FoliaDioramaParticleGlow = settings.FoliaDioramaParticleGlow;
                runtime.FoliaTemperaTransitions = settings.FoliaTemperaTransitions;
                runtime.FoliaTemperaBlocks = settings.FoliaTemperaBlocks;
                runtime.FoliaTemperaDecor = settings.FoliaTemperaDecor;
                runtime.FoliaTemperaInversion = settings.FoliaTemperaInversion;
                runtime.FoliaTemperaPostProcess = settings.FoliaTemperaPostProcess;
                runtime.FoliaTemperaGrain = settings.FoliaTemperaGrain;
                runtime.FoliaTemperaContrast = settings.FoliaTemperaContrast;
                runtime.FoliaTemperaRgbShift = settings.FoliaTemperaRgbShift;
                runtime.FoliaTemperaVignette = settings.FoliaTemperaVignette;
                runtime.FoliaTemperaLens = settings.FoliaTemperaLens;
                runtime.FoliaLumiereLight = settings.FoliaLumiereLight;
                runtime.FoliaLumiereAudio = settings.FoliaLumiereAudio;
                runtime.FoliaLumiereFog = settings.FoliaLumiereFog;
                runtime.FoliaLumiereDarkField = settings.FoliaLumiereDarkField;
                runtime.FoliaLumiereBloom = settings.FoliaLumiereBloom;
                runtime.FoliaLumiereTextBloom = settings.FoliaLumiereTextBloom;
                runtime.FoliaLumiereUnlitOpacity = settings.FoliaLumiereUnlitOpacity;
                runtime.FoliaLumiereMotes = settings.FoliaLumiereMotes;
                runtime.FoliaLumiereEcho = settings.FoliaLumiereEcho;
                runtime.FoliaLumiereDecay = settings.FoliaLumiereDecay;
                runtime.FoliaLumiereLineArt = settings.FoliaLumiereLineArt;
                runtime.FoliaLumiereFrontBokeh = settings.FoliaLumiereFrontBokeh;
                runtime.FoliaLumiereTrails = settings.FoliaLumiereTrails;
                runtime.FoliaLumiereFrame = settings.FoliaLumiereFrame;
                runtime.FoliaLumiereTextOnly = settings.FoliaLumiereTextOnly;
                runtime.FoliaLumiereThemeMix = settings.FoliaLumiereThemeMix;
                runtime.FoliaLatentMesh = settings.FoliaLatentMesh;
                runtime.FoliaLatentDither = settings.FoliaLatentDither;
                runtime.FoliaLatentBeat = settings.FoliaLatentBeat;
                runtime.FoliaLatentMeshSpeed = settings.FoliaLatentMeshSpeed;
                runtime.FoliaLatentMeshAudioSpeed = settings.FoliaLatentMeshAudioSpeed;
                runtime.FoliaLatentDitherSpeed = settings.FoliaLatentDitherSpeed;
                runtime.FoliaLatentDitherAudioSpeed = settings.FoliaLatentDitherAudioSpeed;
                runtime.FoliaLatentSize = settings.FoliaLatentSize;
                runtime.FoliaLatentOpacity = settings.FoliaLatentOpacity;
                runtime.FoliaLatentDistortion = settings.FoliaLatentDistortion;
                runtime.FoliaLatentSwirl = settings.FoliaLatentSwirl;
                runtime.FoliaNomandSize = settings.FoliaNomandSize;
                runtime.FoliaNomandSteps = settings.FoliaNomandSteps;
                runtime.FoliaNomandOriginal = settings.FoliaNomandOriginal;
                runtime.FoliaNomandInverted = settings.FoliaNomandInverted;
                runtime.FoliaNomandGlassSize = settings.FoliaNomandGlassSize;
                runtime.FoliaNomandGlassDistortion = settings.FoliaNomandGlassDistortion;
                runtime.FoliaNomandGlassBlur = settings.FoliaNomandGlassBlur;
                runtime.FoliaNomandPaperContrast = settings.FoliaNomandPaperContrast;
                runtime.FoliaNomandPaperRoughness = settings.FoliaNomandPaperRoughness;
                runtime.FoliaNomandPaperFiber = settings.FoliaNomandPaperFiber;
                runtime.FoliaNomandDotSize = settings.FoliaNomandDotSize;
                runtime.FoliaNomandDotRadius = settings.FoliaNomandDotRadius;
                runtime.FoliaNomandDotContrast = settings.FoliaNomandDotContrast;
                runtime.FoliaNomandDotOriginal = settings.FoliaNomandDotOriginal;
                runtime.FoliaNomandDotInverted = settings.FoliaNomandDotInverted;
                runtime.FoliaNomandLensSpread = settings.FoliaNomandLensSpread;
                runtime.FoliaNomandLensBulge = settings.FoliaNomandLensBulge;
                runtime.FoliaNomandLensDispersion = settings.FoliaNomandLensDispersion;
                runtime.FoliaNomandOverlay = settings.FoliaNomandOverlay;
                runtime.FoliaNomandOverlayOpacity = settings.FoliaNomandOverlayOpacity;
                runtime.FoliaSonnetBackgroundMg = settings.FoliaSonnetBackgroundMg;
                runtime.FoliaSonnetFixedGeometry = settings.FoliaSonnetFixedGeometry;
                runtime.FoliaSonnetDecorations = settings.FoliaSonnetDecorations;
                runtime.FoliaSonnetGuides = settings.FoliaSonnetGuides;
                runtime.FoliaSonnetFrame = settings.FoliaSonnetFrame;
                runtime.FoliaSonnetTransitions = settings.FoliaSonnetTransitions;
                runtime.FoliaSonnetPostProcess = settings.FoliaSonnetPostProcess;
                runtime.FoliaMetaphorNegative = settings.FoliaMetaphorNegative;
                runtime.FoliaNebbiaBehind = settings.FoliaNebbiaBehind;
                runtime.FoliaNebbiaGlass = settings.FoliaNebbiaGlass;
                runtime.FoliaRealtimeMotion = settings.FoliaRealtimeMotion;
                runtime.FoliaSonnetMotionStrength = settings.FoliaSonnetMotionStrength;
                runtime.FoliaDioramaMotionStrength = settings.FoliaDioramaMotionStrength;
                runtime.FoliaPendoloMotionStrength = settings.FoliaPendoloMotionStrength;
                runtime.FoliaAudioResponse = settings.FoliaAudioResponse;
                runtime.FoliaCameraMotion = settings.FoliaCameraMotion;
                runtime.FoliaLyricMode = settings.FoliaLyricMode;
                runtime.FoliaCoverBackground = settings.FoliaCoverBackground;
                runtime.FoliaBackground = settings.FoliaBackground;
                runtime.FoliaWenflashMonochrome = settings.FoliaWenflashMonochrome;
                runtime.FoliaWenflashLetterbox = settings.FoliaWenflashLetterbox;
                runtime.FoliaImageEffect = settings.FoliaImageEffect;
                runtime.FoliaFontScale = settings.FoliaFontScale;
                runtime.FoliaFontFamily = settings.FoliaFontFamily;
                runtime.FoliaFontWeight = settings.FoliaFontWeight;
            }
            else if (effect == "rayscape")
            {
                runtime.FoliaMachiTimeOfDay = settings.FoliaMachiTimeOfDay;
                runtime.FoliaMachiWeather = settings.FoliaMachiWeather;
                runtime.FoliaMachiScene = settings.FoliaMachiScene;
                runtime.FoliaMachiMotion = settings.FoliaMachiMotion;
                runtime.FoliaMachiFocalLengthMm = settings.FoliaMachiFocalLengthMm;
                runtime.FoliaMachiDenoiser = settings.FoliaMachiDenoiser;
                runtime.FoliaMachiSamplesPerPixel = settings.FoliaMachiSamplesPerPixel;
                runtime.FoliaMachiMaxBounces = settings.FoliaMachiMaxBounces;
                runtime.FoliaMachiChromaticAberration = settings.FoliaMachiChromaticAberration;
                runtime.FoliaMachiDepthOfField = settings.FoliaMachiDepthOfField;
                runtime.FoliaMachiBloom = settings.FoliaMachiBloom;
                runtime.FoliaMachiNeonStrength = settings.FoliaMachiNeonStrength;
                runtime.RayscapeBoardFontFamily = settings.RayscapeBoardFontFamily
                    ?? (string.Equals(runtime.FoliaFontFamily, AppSettings.FoliaDefaultFontFamily, StringComparison.OrdinalIgnoreCase)
                        ? AppSettings.RayscapeBoardDefaultFontFamily : runtime.FoliaFontFamily);
                runtime.RayscapeBoardFontWeight = settings.RayscapeBoardFontWeight
                    ?? (runtime.FoliaFontWeight == LegacyFoliaDefaultFontWeight
                        ? AppSettings.RayscapeBoardDefaultFontWeight : runtime.FoliaFontWeight);
                runtime.FoliaMachiGpuQuality = new(settings.FoliaMachiRenderScalePercent, settings.FoliaMachiAntiAliasing);
                runtime.FoliaMachiDlssPreset = settings.FoliaMachiDlssPreset;
                runtime.FoliaMachiGpuQualityOverride = settings.FoliaMachiGpuQualityOverride;
            }
            else if (effect == "aurora-ring")
            {
                runtime.CoverPulseEnabled = settings.CoverPulseEnabled;
                runtime.AuroraLyricsEnabled = settings.AuroraLyricsEnabled;
                runtime.SmtcTextAnimation = Effects.AnimatedTrackText.NormalizeEffect(settings.SmtcTextAnimation);
                runtime.RotationSpeed = settings.RotationSpeed;
                runtime.CoverOpacity = settings.CoverOpacity;
                runtime.SpectrumOpacity = settings.SpectrumOpacity;
                runtime.FontOpacity = settings.FontOpacity;
                runtime.FontShadow = settings.FontShadow;
                runtime.SmoothingFactor = settings.SmoothingFactor;
                runtime.IsDrawPlainSpectrum = settings.IsDrawPlainSpectrum;
                runtime.IsDrawRoundSpectrum = settings.IsDrawRoundSpectrum;
                runtime.Sensitivity = settings.Sensitivity;
                runtime.PowCoe = settings.PowCoe;
            }
            else if (effect == "sonic-topography")
            {
                runtime.SonicTheme = settings.SonicTheme ?? "nocturnal";
                runtime.SonicAudioIntensity = settings.SonicAudioIntensity;
                runtime.SonicResponseRange = settings.SonicResponseRange;
                runtime.SonicGridSize = settings.SonicGridSize;
                runtime.SonicIdleWaveEnabled = settings.SonicIdleWaveEnabled;
                runtime.SonicRippleEnabled = settings.SonicRippleEnabled;
                runtime.SonicMeteorEnabled = settings.SonicMeteorEnabled;
                runtime.SonicAutoRotate = settings.SonicAutoRotate;
                runtime.SonicRotateSpeed = settings.SonicRotateSpeed;
                runtime.SonicPeakColorEnabled = settings.SonicPeakColorEnabled;
                runtime.SonicPeakIntensity = settings.SonicPeakIntensity;
                runtime.SonicLyricsEnabled = settings.SonicLyricsEnabled;
            }
        }

        /// <summary>把 AppSettings 快照成可序列化的 SaveSetting。</summary>
        internal static SaveSetting CreateSaveSetting(AppSettings runtime)
        {
            return new SaveSetting
            {
                WindowName = runtime.WindowName,
                TargetDisplayId = runtime.TargetDisplayId,
                MainWindowPlacement = runtime.MainWindowPlacement,
                FoliaTheme = runtime.FoliaTheme,
                SongOffsets = runtime.SongOffsets,
                OnlineLyricsEnabled = runtime.OnlineLyricsEnabled,
                ShowLyricsTranslation = runtime.ShowLyricsTranslation,
                ReduceWhenSilent = runtime.ReduceWhenSilent,
                ReduceOnBattery = runtime.ReduceOnBattery,
                PauseWhenCovered = runtime.PauseWhenCovered,
                LyricsCacheEnabled = runtime.LyricsCacheEnabled,
                LyricsCacheFolder = runtime.LyricsCacheFolder,
                BottomSubtitleEnabled = runtime.BottomSubtitleEnabled,
                SubtitleFontFamily = runtime.SubtitleFontFamily,
                SubtitleFontSize = runtime.SubtitleFontSize,
                FoliaFumeGeometry = runtime.FoliaFumeGeometry,
                FoliaFumeGeometryOpacity = runtime.FoliaFumeGeometryOpacity,
                FoliaFumeGlow = runtime.FoliaFumeGlow,
                FoliaDioramaSoul = runtime.FoliaDioramaSoul,
                FoliaDioramaSoulActive = runtime.FoliaDioramaSoulActive,
                FoliaDioramaSoulStrength = runtime.FoliaDioramaSoulStrength,
                FoliaDioramaGlow = runtime.FoliaDioramaGlow,
                FoliaDioramaGlowStrength = runtime.FoliaDioramaGlowStrength,
                FoliaDioramaGradient = runtime.FoliaDioramaGradient,
                FoliaDioramaParticleScale = runtime.FoliaDioramaParticleScale,
                FoliaDioramaParticleGlow = runtime.FoliaDioramaParticleGlow,
                FoliaTemperaTransitions = runtime.FoliaTemperaTransitions,
                FoliaTemperaBlocks = runtime.FoliaTemperaBlocks,
                FoliaTemperaDecor = runtime.FoliaTemperaDecor,
                FoliaTemperaInversion = runtime.FoliaTemperaInversion,
                FoliaTemperaPostProcess = runtime.FoliaTemperaPostProcess,
                FoliaTemperaGrain = runtime.FoliaTemperaGrain,
                FoliaTemperaContrast = runtime.FoliaTemperaContrast,
                FoliaTemperaRgbShift = runtime.FoliaTemperaRgbShift,
                FoliaTemperaVignette = runtime.FoliaTemperaVignette,
                FoliaTemperaLens = runtime.FoliaTemperaLens,
                FoliaLumiereLight = runtime.FoliaLumiereLight,
                FoliaLumiereAudio = runtime.FoliaLumiereAudio,
                FoliaLumiereFog = runtime.FoliaLumiereFog,
                FoliaLumiereDarkField = runtime.FoliaLumiereDarkField,
                FoliaLumiereBloom = runtime.FoliaLumiereBloom,
                FoliaLumiereTextBloom = runtime.FoliaLumiereTextBloom,
                FoliaLumiereUnlitOpacity = runtime.FoliaLumiereUnlitOpacity,
                FoliaLumiereMotes = runtime.FoliaLumiereMotes,
                FoliaLumiereEcho = runtime.FoliaLumiereEcho,
                FoliaLumiereDecay = runtime.FoliaLumiereDecay,
                FoliaLumiereLineArt = runtime.FoliaLumiereLineArt,
                FoliaLumiereFrontBokeh = runtime.FoliaLumiereFrontBokeh,
                FoliaLumiereTrails = runtime.FoliaLumiereTrails,
                FoliaLumiereFrame = runtime.FoliaLumiereFrame,
                FoliaLumiereTextOnly = runtime.FoliaLumiereTextOnly,
                FoliaLumiereThemeMix = runtime.FoliaLumiereThemeMix,
                FoliaLatentMesh = runtime.FoliaLatentMesh,
                FoliaLatentDither = runtime.FoliaLatentDither,
                FoliaLatentBeat = runtime.FoliaLatentBeat,
                FoliaLatentMeshSpeed = runtime.FoliaLatentMeshSpeed,
                FoliaLatentMeshAudioSpeed = runtime.FoliaLatentMeshAudioSpeed,
                FoliaLatentDitherSpeed = runtime.FoliaLatentDitherSpeed,
                FoliaLatentDitherAudioSpeed = runtime.FoliaLatentDitherAudioSpeed,
                FoliaLatentSize = runtime.FoliaLatentSize,
                FoliaLatentOpacity = runtime.FoliaLatentOpacity,
                FoliaLatentDistortion = runtime.FoliaLatentDistortion,
                FoliaLatentSwirl = runtime.FoliaLatentSwirl,
                FoliaNomandSize = runtime.FoliaNomandSize,
                FoliaNomandSteps = runtime.FoliaNomandSteps,
                FoliaNomandOriginal = runtime.FoliaNomandOriginal,
                FoliaNomandInverted = runtime.FoliaNomandInverted,
                FoliaNomandGlassSize = runtime.FoliaNomandGlassSize,
                FoliaNomandGlassDistortion = runtime.FoliaNomandGlassDistortion,
                FoliaNomandGlassBlur = runtime.FoliaNomandGlassBlur,
                FoliaNomandPaperContrast = runtime.FoliaNomandPaperContrast,
                FoliaNomandPaperRoughness = runtime.FoliaNomandPaperRoughness,
                FoliaNomandPaperFiber = runtime.FoliaNomandPaperFiber,
                FoliaNomandDotSize = runtime.FoliaNomandDotSize,
                FoliaNomandDotRadius = runtime.FoliaNomandDotRadius,
                FoliaNomandDotContrast = runtime.FoliaNomandDotContrast,
                FoliaNomandDotOriginal = runtime.FoliaNomandDotOriginal,
                FoliaNomandDotInverted = runtime.FoliaNomandDotInverted,
                FoliaNomandLensSpread = runtime.FoliaNomandLensSpread,
                FoliaNomandLensBulge = runtime.FoliaNomandLensBulge,
                FoliaNomandLensDispersion = runtime.FoliaNomandLensDispersion,
                FoliaNomandOverlay = runtime.FoliaNomandOverlay,
                FoliaNomandOverlayOpacity = runtime.FoliaNomandOverlayOpacity,
                FoliaSonnetBackgroundMg = runtime.FoliaSonnetBackgroundMg,
                FoliaSonnetFixedGeometry = runtime.FoliaSonnetFixedGeometry,
                FoliaSonnetDecorations = runtime.FoliaSonnetDecorations,
                FoliaSonnetGuides = runtime.FoliaSonnetGuides,
                FoliaSonnetFrame = runtime.FoliaSonnetFrame,
                FoliaSonnetTransitions = runtime.FoliaSonnetTransitions,
                FoliaSonnetPostProcess = runtime.FoliaSonnetPostProcess,
                FoliaMachiTimeOfDay = runtime.FoliaMachiTimeOfDay,
                FoliaMachiWeather = runtime.FoliaMachiWeather,
                FoliaMachiScene = runtime.FoliaMachiScene,
                FoliaMachiMotion = runtime.FoliaMachiMotion,
                FoliaMachiFocalLengthMm = runtime.FoliaMachiFocalLengthMm,
                FoliaMachiDenoiser = runtime.FoliaMachiDenoiser,
                FoliaMachiSamplesPerPixel = runtime.FoliaMachiSamplesPerPixel,
                FoliaMachiMaxBounces = runtime.FoliaMachiMaxBounces,
                FoliaMachiChromaticAberration = runtime.FoliaMachiChromaticAberration,
                FoliaMachiDepthOfField = runtime.FoliaMachiDepthOfField,
                FoliaMachiBloom = runtime.FoliaMachiBloom,
                FoliaMachiNeonStrength = runtime.FoliaMachiNeonStrength,
                FoliaMachiGpuQualityOverride = runtime.FoliaMachiGpuQualityOverride,
                FoliaMachiAntiAliasing = runtime.FoliaMachiGpuQuality.AntiAliasing,
                FoliaMachiDlssPreset = runtime.FoliaMachiDlssPreset,
                FoliaMachiRenderScalePercent = runtime.FoliaMachiGpuQuality.RenderScalePercent,
                FoliaMetaphorNegative = runtime.FoliaMetaphorNegative,
                FoliaNebbiaBehind = runtime.FoliaNebbiaBehind,
                FoliaNebbiaGlass = runtime.FoliaNebbiaGlass,
                FoliaRealtimeMotion = runtime.FoliaRealtimeMotion,
                FoliaSonnetMotionStrength = runtime.FoliaSonnetMotionStrength,
                FoliaDioramaMotionStrength = runtime.FoliaDioramaMotionStrength,
                FoliaPendoloMotionStrength = runtime.FoliaPendoloMotionStrength,
                FoliaAudioResponse = runtime.FoliaAudioResponse,
                FoliaCameraMotion = runtime.FoliaCameraMotion,
                FoliaLyricMode = runtime.FoliaLyricMode,
                FoliaCoverBackground = runtime.FoliaCoverBackground,
                FoliaBackground = runtime.FoliaBackground,
                FoliaWenflashMonochrome = runtime.FoliaWenflashMonochrome,
                FoliaWenflashLetterbox = runtime.FoliaWenflashLetterbox,
                FoliaImageEffect = runtime.FoliaImageEffect,
                FoliaFontScale = runtime.FoliaFontScale,
                FoliaFontFamily = runtime.FoliaFontFamily,
                FoliaFontWeight = runtime.FoliaFontWeight,
                RayscapeBoardFontFamily = runtime.RayscapeBoardFontFamily,
                RayscapeBoardFontWeight = runtime.RayscapeBoardFontWeight,
                HdrEnabled = runtime.HdrEnabled,
                HdrWhiteNits = runtime.HdrWhiteNits,
                HdrPeakNits = runtime.HdrPeakNits,
                CoverPulseEnabled = runtime.CoverPulseEnabled,
                AuroraLyricsEnabled = runtime.AuroraLyricsEnabled,
                SmtcTextAnimation = runtime.SmtcTextAnimation,
                WallpaperEnabled = runtime.WallpaperEnabled,
                IsRunningBackend = runtime.IsRunningBackend,
                RotationSpeed = runtime.RotationSpeed,
                CoverOpacity = runtime.CoverOpacity,
                SpectrumOpacity = runtime.SpectrumOpacity,
                FontOpacity = runtime.FontOpacity,
                FontShadow = runtime.FontShadow,
                SmoothingFactor = runtime.SmoothingFactor,
                IsDrawPlainSpectrum = runtime.IsDrawPlainSpectrum,
                IsDrawRoundSpectrum = runtime.IsDrawRoundSpectrum,
                Sensitivity = runtime.Sensitivity,
                PowCoe = runtime.PowCoe,
                AppStyle = runtime.AppStyle,
                CustomAcrylicOpacity = runtime.CustomAcrylicOpacity,
                CustomColorAlpha = runtime.CustomColorAlpha,
                CustomColorRed = runtime.CustomColorRed,
                CustomColorGreen = runtime.CustomColorGreen,
                CustomColorBlue = runtime.CustomColorBlue,
                IsUpdateBackDrop = runtime.IsUpdateBackDrop,
                AppTheme = runtime.AppTheme,
                elementTheme = runtime.elementTheme == Microsoft.UI.Xaml.ElementTheme.Light ? "Light" : runtime.elementTheme == Microsoft.UI.Xaml.ElementTheme.Dark ? "Dark" : "Default",
                RefreshRate = runtime.RefreshRate,
                VerticalSyncEnabled = runtime.VerticalSyncEnabled,
                UsePreciseLocation = runtime.UsePreciseLocation,
                ShowDebugOverlay = runtime.ShowDebugOverlay,
                SampleRate = runtime.SampleRate,
                BarCount = runtime.BarCount,
                VisualEffect = runtime.VisualEffect == "rayscape" && runtime.PendingEffectFallback is { } previous
                    ? previous : runtime.VisualEffect,
                SonicTheme = runtime.SonicTheme,
                SonicAudioIntensity = runtime.SonicAudioIntensity,
                SonicResponseRange = runtime.SonicResponseRange,
                SonicGridSize = runtime.SonicGridSize,
                SonicRenderScalePercent = runtime.GpuRenderScalePercent,
                SonicAntiAliasing = runtime.GpuAntiAliasing,
                SonicResolutionVersion = 1,
                SonicDlssPreset = runtime.GpuDlssPreset,
                SonicIdleWaveEnabled = runtime.SonicIdleWaveEnabled,
                SonicRippleEnabled = runtime.SonicRippleEnabled,
                SonicMeteorEnabled = runtime.SonicMeteorEnabled,
                SonicAutoRotate = runtime.SonicAutoRotate,
                SonicRotateSpeed = runtime.SonicRotateSpeed,
                SonicPeakColorEnabled = runtime.SonicPeakColorEnabled,
                SonicPeakIntensity = runtime.SonicPeakIntensity,
                SonicLyricsEnabled = runtime.SonicLyricsEnabled
            };
        }

        internal static Task<StoredWindowSettings?> LastRemovedAsync() => Store.Value.LastRemovedAsync();

        public static Task<bool> AddWindowAsync(AppSettings runtime) =>
            Store.Value.AddWindowAsync(runtime.WindowId, CreateSaveSetting(runtime));

        public static Task<bool> RemoveWindowAsync(AppSettings runtime) =>
            Store.Value.RemoveWindowAsync(runtime.WindowId);

        public static Task<bool> SaveSettingAsync(AppSettings runtime) =>
            Store.Value.SaveSettingsAsync(runtime.WindowId, CreateSaveSetting(runtime));

        /// <summary>Flushes the window snapshot and any earlier writes before process exit.</summary>
        public static bool SaveSettingNow(AppSettings runtime) =>
            Store.Value.SaveSettingsNow(runtime.WindowId, CreateSaveSetting(runtime));

        private static SettingManager CreateStore()
        {
            if (Environment.GetEnvironmentVariable("SPECTRUM_FOLIA_PREVIEW") == "1")
                return new SettingManager(AppContext.BaseDirectory, "folia-preview-settings.json", "FoliaPreviewWindows");
            try
            {
                return new SettingManager(ApplicationData.Current.LocalFolder.Path);
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex);
                return new SettingManager(AppContext.BaseDirectory);
            }
        }
    }
}
