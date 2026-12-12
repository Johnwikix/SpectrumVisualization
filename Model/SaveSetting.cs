using System.Text.Json.Serialization;

namespace WinExSpectrumTest.Model
{
    public partial class SaveSetting : IJsonOnDeserializing
    {
        // A profile predating these options must keep the old renderer and defaults.
        // JSON members present in the file override these fallbacks during deserialization.
        void IJsonOnDeserializing.OnDeserializing()
        {
            FoliaAudioResponse = FoliaAudioResponse.Custom;
            FoliaCameraMotion = FoliaCameraMotion.Custom;
            FoliaSonnetPostProcess = false;
            FoliaDioramaSoulActive = false;
            // A missing board font field can inherit the corresponding customized Folia value.
            RayscapeBoardFontFamily = null;
            RayscapeBoardFontWeight = null;
        }

        public string WindowName { get; set; } = "";
        public string? TargetDisplayId { get; set; }

        [JsonInclude]
        internal MainWindowPlacement? MainWindowPlacement { get; set; }

        public FoliaThemeSettings FoliaTheme { get; set; } = FoliaThemeSettings.Default;
        public System.Collections.Generic.Dictionary<string, int> SongOffsets { get; set; } = [];
        public bool OnlineLyricsEnabled { get; set; } = true;
        public bool ShowLyricsTranslation { get; set; } = true;
        public bool ReduceWhenSilent { get; set; } = false;
        public bool ReduceOnBattery { get; set; } = false;
        public bool PauseWhenCovered { get; set; } = false;
        public bool LyricsCacheEnabled { get; set; } = true;
        public string LyricsCacheFolder { get; set; } = "";
        public bool BottomSubtitleEnabled { get; set; } = true;
        public string SubtitleFontFamily { get; set; } = AppSettings.SubtitleDefaultFontFamily;
        public int SubtitleFontSize { get; set; } = AppSettings.SubtitleDefaultFontSize;
        /// <summary>Gets or sets whether sonnet: geometry and hud is enabled.</summary>
        public bool FoliaSonnetBackgroundMg { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: fixed geometry is enabled.</summary>
        public bool FoliaSonnetFixedGeometry { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: floating decorations is enabled.</summary>
        public bool FoliaSonnetDecorations { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: text guides is enabled.</summary>
        public bool FoliaSonnetGuides { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: viewport frame is enabled.</summary>
        public bool FoliaSonnetFrame { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: shot and paragraph transitions is enabled.</summary>
        public bool FoliaSonnetTransitions { get; set; } = true;
        /// <summary>Gets or sets whether sonnet: film and lens post processing is enabled.</summary>
        public bool FoliaSonnetPostProcess { get; set; } = true;
        /// <summary>Whether Metaphor uses light ink on dark paper.</summary>
        public string FoliaMachiScene { get; set; } = "auto";
        public bool FoliaMachiMotion { get; set; }
        public int FoliaMachiFocalLengthMm { get; set; } = AppSettings.MachiDefaultFocalLengthMm;
        public string FoliaMachiTimeOfDay { get; set; } = "cycle";
        public string FoliaMachiWeather { get; set; } = "auto";
        public string FoliaMachiDenoiser { get; set; } = "auto";
        public int FoliaMachiSamplesPerPixel { get; set; } = 1;
        public int FoliaMachiMaxBounces { get; set; } = 8;
        public bool FoliaMachiChromaticAberration { get; set; } = true;
        public bool FoliaMachiDepthOfField { get; set; } = true;
        public bool FoliaMachiBloom { get; set; } = true;
        public float FoliaMachiNeonStrength { get; set; } = AppSettings.MachiDefaultNeonStrength;
        public bool FoliaMachiGpuQualityOverride { get; set; } = AppSettings.MachiDefaultGpuQualityOverride;
        public string FoliaMachiAntiAliasing { get; set; } = AppSettings.MachiDefaultAntiAliasing;
        public string? FoliaMachiDlssPreset { get; set; }
        public int FoliaMachiRenderScalePercent { get; set; } = AppSettings.MachiDefaultRenderScalePercent;
        public string? RayscapeBoardFontFamily { get; set; } = AppSettings.RayscapeBoardDefaultFontFamily;
        public int? RayscapeBoardFontWeight { get; set; } = AppSettings.RayscapeBoardDefaultFontWeight;
        public bool FoliaMetaphorNegative { get; set; } = false;
        /// <summary>Gets or sets whether realtime motion is enabled.</summary>
        public bool FoliaRealtimeMotion { get; set; } = false;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaSonnetMotionStrength { get; set; } = 1;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaDioramaMotionStrength { get; set; } = 1;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaPendoloMotionStrength { get; set; } = 1;

        public string FoliaLyricMode { get; set; } = "classic";
        public FoliaAudioResponse FoliaAudioResponse { get; set; } = FoliaAudioResponse.Standard;
        public FoliaCameraMotion FoliaCameraMotion { get; set; } = FoliaCameraMotion.Full;
        public bool FoliaCoverBackground { get; set; }
        public string FoliaBackground { get; set; } = "common";
        public string FoliaImageEffect { get; set; } = "dithering";
        public float FoliaFontScale { get; set; } = 1;
        public string FoliaFontFamily { get; set; } = AppSettings.FoliaDefaultFontFamily;
        public int FoliaFontWeight { get; set; } = AppSettings.FoliaDefaultFontWeight;
        public bool FoliaWenflashMonochrome { get; set; }
        public bool FoliaWenflashLetterbox { get; set; } = true;
        public bool CoverPulseEnabled { get; set; } = true;
        public bool AuroraLyricsEnabled { get; set; } = true;
        public string SmtcTextAnimation { get; set; } = "none";
        public bool WallpaperEnabled { get; set; } = false;
        public bool IsRunningBackend { get; set; } = true;
        public int Id { get; set; } = 1;
        public bool IsDrawPlainSpectrum { get; set; } = false;
        public bool IsDrawRoundSpectrum { get; set; } = true;
        public float RotationSpeed { get; set; } = 10.0f;
        public float CoverOpacity { get; set; } = 1.0f;
        public float SpectrumOpacity { get; set; } = 1.0f;
        public float FontOpacity { get; set; } = 1.0f;
        public float FontShadow { get; set; } = 40.0f;
        public float SmoothingFactor { get; set; } = 0.9f;
        public float Sensitivity { get; set; } = 10.0f;
        public int PowCoe { get; set; } = 100;
        public string AppStyle { get; set; } = "Acrylic";
        public float CustomAcrylicOpacity { get; set; } = 0.5f;
        public byte CustomColorAlpha { get; set; } = 255;
        public byte CustomColorRed { get; set; } = 128;
        public byte CustomColorGreen { get; set; } = 128;
        public byte CustomColorBlue { get; set; } = 128;
        public bool IsUpdateBackDrop { get; set; } = false;
        public string AppTheme { get; set; } = "Default";
        public string elementTheme { get; set; } = "Default";
        public bool ShowDebugOverlay { get; set; } = false;
        public float RefreshRate { get; set; } = 60.0f;
        public bool VerticalSyncEnabled { get; set; } = false;
        public bool UsePreciseLocation { get; set; }
        public int SampleRate { get; set; } = 12000;
        public int BarCount { get; set; } = 512;
        public string VisualEffect { get; set; } = "aurora-ring";
        public bool HdrEnabled { get; set; } = false;
        public float HdrWhiteNits { get; set; } = 200f;
        public float HdrPeakNits { get; set; } = 1000f;
        public string SonicTheme { get; set; } = "nocturnal";
        public float SonicAudioIntensity { get; set; } = 1.0f;
        public float SonicResponseRange { get; set; } = 1.0f;
        public int SonicGridSize { get; set; } = 160;
        // Shared GPU quality: keep the original JSON field names for existing installations.
        public int SonicRenderScalePercent { get; set; } = 100;
        public string SonicAntiAliasing { get; set; } = "fxaa";
        public string SonicUpscaleQuality { get; set; } = "quality";
        // Retain SonicUpscaleQuality's JSON name for one-time migration of older saves.
        public int SonicResolutionVersion { get; set; }
        public string SonicDlssPreset { get; set; } = "k";
        public bool SonicIdleWaveEnabled { get; set; } = true;
        public bool SonicRippleEnabled { get; set; } = true;
        public bool SonicMeteorEnabled { get; set; } = true;
        public bool SonicAutoRotate { get; set; } = false;
        public float SonicRotateSpeed { get; set; } = 10.0f;
        public bool SonicPeakColorEnabled { get; set; } = true;
        public float SonicPeakIntensity { get; set; } = 1.0f;
        public bool SonicLyricsEnabled { get; set; } = true;
    }
}
