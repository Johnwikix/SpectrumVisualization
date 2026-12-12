using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace WinExSpectrumTest.Model
{
    public partial class AppSettings
    {
        public AppSettings() : this(Guid.NewGuid())
        {
        }

        internal AppSettings(Guid windowId)
        {
            WindowId = windowId;
        }

        public event Action<string>? Changed;

        public Guid WindowId { get; }
        internal bool ShowWelcome { get; init; }
        internal string? PendingEffectFallback { get; set; }
        private string _windowName = "";
        public string WindowName { get => _windowName; set => Set(ref _windowName, value?.Trim() ?? ""); }
        private string? _targetDisplayId;
        public string? TargetDisplayId
        {
            get => _targetDisplayId;
            set => Set(ref _targetDisplayId, string.IsNullOrWhiteSpace(value) ? null : value.Trim());
        }

        internal MainWindowPlacement? MainWindowPlacement { get; set; }

        private Dictionary<string, int> _songOffsets = [];
        internal Dictionary<string, int> SongOffsets { get => _songOffsets; set => Set(ref _songOffsets, value ?? []); }
        private bool _onlineLyricsEnabled = true;
        public bool OnlineLyricsEnabled { get => _onlineLyricsEnabled; set => Set(ref _onlineLyricsEnabled, value); }
        private bool _showLyricsTranslation = true;
        public bool ShowLyricsTranslation { get => _showLyricsTranslation; set => Set(ref _showLyricsTranslation, value); }
        private bool _reduceWhenSilent = false;
        public bool ReduceWhenSilent { get => _reduceWhenSilent; set => Set(ref _reduceWhenSilent, value); }
        private bool _reduceOnBattery = false;
        public bool ReduceOnBattery { get => _reduceOnBattery; set => Set(ref _reduceOnBattery, value); }
        private bool _pauseWhenCovered = false;
        public bool PauseWhenCovered { get => _pauseWhenCovered; set => Set(ref _pauseWhenCovered, value); }

        private bool _lyricsCacheEnabled = true;
        public bool LyricsCacheEnabled { get => _lyricsCacheEnabled; set => Set(ref _lyricsCacheEnabled, value); }
        private string _lyricsCacheFolder = "";
        public string LyricsCacheFolder { get => _lyricsCacheFolder; set => Set(ref _lyricsCacheFolder, value?.Trim() ?? ""); }

        private bool _bottomSubtitleEnabled = true;
        public bool BottomSubtitleEnabled { get => _bottomSubtitleEnabled; set => Set(ref _bottomSubtitleEnabled, value); }
        public const string SubtitleDefaultFontFamily = "Microsoft YaHei";
        public const int SubtitleMinimumFontSize = 12;
        public const int SubtitleDefaultFontSize = 22;
        public const int SubtitleMaximumFontSize = 48;
        private string _subtitleFontFamily = SubtitleDefaultFontFamily;
        public string SubtitleFontFamily
        {
            get => _subtitleFontFamily;
            set => Set(ref _subtitleFontFamily, string.IsNullOrWhiteSpace(value) ? SubtitleDefaultFontFamily : value.Trim());
        }
        private int _subtitleFontSize = SubtitleDefaultFontSize;
        public int SubtitleFontSize
        {
            get => _subtitleFontSize;
            set => Set(ref _subtitleFontSize, Math.Clamp(value, SubtitleMinimumFontSize, SubtitleMaximumFontSize));
        }

        private string _foliaLyricMode = "classic";
        private FoliaAudioResponse _foliaAudioResponse = FoliaAudioResponse.Standard;
        public FoliaAudioResponse FoliaAudioResponse
        {
            get => _foliaAudioResponse;
            set => Set(ref _foliaAudioResponse, value is FoliaAudioResponse.Off or FoliaAudioResponse.Soft
                or FoliaAudioResponse.Standard or FoliaAudioResponse.Strong
                ? value : FoliaAudioResponse.Custom);
        }
        private FoliaCameraMotion _foliaCameraMotion = FoliaCameraMotion.Full;
        public FoliaCameraMotion FoliaCameraMotion
        {
            get => _foliaCameraMotion;
            set => Set(ref _foliaCameraMotion, value is FoliaCameraMotion.Full or FoliaCameraMotion.Reduced
                ? value : FoliaCameraMotion.Custom);
        }

        private bool _foliaCoverBackground;
        public bool FoliaCoverBackground { get => _foliaCoverBackground; set => Set(ref _foliaCoverBackground, value); }
        public string FoliaLyricMode { get => _foliaLyricMode; set => Set(ref _foliaLyricMode, FoliaSettings.NormalizeLyricMode(value)); }
        private string _foliaBackground = "common";
        public string FoliaBackground { get => _foliaBackground; set => Set(ref _foliaBackground, FoliaSettings.NormalizeBackground(value)); }
        private string _foliaImageEffect = "dithering";
        public string FoliaImageEffect { get => _foliaImageEffect; set => Set(ref _foliaImageEffect, FoliaSettings.NormalizeImageEffect(value)); }
        private float _foliaFontScale = 1;
        public float FoliaFontScale { get => _foliaFontScale; set => Set(ref _foliaFontScale, float.IsFinite(value) ? Math.Clamp(value, .5f, 2) : 1); }
        internal const string FoliaDefaultFontFamily = "Microsoft YaHei";
        internal const int FoliaDefaultFontWeight = 400;
        private string _foliaFontFamily = FoliaDefaultFontFamily;
        public string FoliaFontFamily { get => _foliaFontFamily; set => Set(ref _foliaFontFamily, string.IsNullOrWhiteSpace(value) ? FoliaDefaultFontFamily : value.Trim()); }
        private int _foliaFontWeight = FoliaDefaultFontWeight;
        public int FoliaFontWeight { get => _foliaFontWeight; set => Set(ref _foliaFontWeight, Math.Clamp(value, 100, 900)); }

        private bool _foliaWenflashMonochrome;
        private bool _foliaWenflashLetterbox = true;
        public bool FoliaWenflashMonochrome { get => _foliaWenflashMonochrome; set => Set(ref _foliaWenflashMonochrome, value); }
        public bool FoliaWenflashLetterbox { get => _foliaWenflashLetterbox; set => Set(ref _foliaWenflashLetterbox, value); }

        private bool _FoliaSonnetBackgroundMg = true;
        /// <summary>Gets or sets whether sonnet: geometry and hud is enabled.</summary>
        public bool FoliaSonnetBackgroundMg { get => _FoliaSonnetBackgroundMg; set => Set(ref _FoliaSonnetBackgroundMg, value); }
        private bool _FoliaSonnetFixedGeometry = true;
        /// <summary>Gets or sets whether sonnet: fixed geometry is enabled.</summary>
        public bool FoliaSonnetFixedGeometry { get => _FoliaSonnetFixedGeometry; set => Set(ref _FoliaSonnetFixedGeometry, value); }
        private bool _FoliaSonnetDecorations = true;
        /// <summary>Gets or sets whether sonnet: floating decorations is enabled.</summary>
        public bool FoliaSonnetDecorations { get => _FoliaSonnetDecorations; set => Set(ref _FoliaSonnetDecorations, value); }
        private bool _FoliaSonnetGuides = true;
        /// <summary>Gets or sets whether sonnet: text guides is enabled.</summary>
        public bool FoliaSonnetGuides { get => _FoliaSonnetGuides; set => Set(ref _FoliaSonnetGuides, value); }
        private bool _FoliaSonnetFrame = true;
        /// <summary>Gets or sets whether sonnet: viewport frame is enabled.</summary>
        public bool FoliaSonnetFrame { get => _FoliaSonnetFrame; set => Set(ref _FoliaSonnetFrame, value); }
        private bool _FoliaSonnetTransitions = true;
        /// <summary>Gets or sets whether sonnet: shot and paragraph transitions is enabled.</summary>
        public bool FoliaSonnetTransitions { get => _FoliaSonnetTransitions; set => Set(ref _FoliaSonnetTransitions, value); }
        private bool _FoliaSonnetPostProcess = true;
        /// <summary>Gets or sets whether sonnet: film and lens post processing is enabled.</summary>
        public bool FoliaSonnetPostProcess { get => _FoliaSonnetPostProcess; set => Set(ref _FoliaSonnetPostProcess, value); }

        internal const string RayscapeBoardDefaultFontFamily = "Microsoft YaHei";
        internal const int RayscapeBoardDefaultFontWeight = 400;
        private string _rayscapeBoardFontFamily = RayscapeBoardDefaultFontFamily;
        public string RayscapeBoardFontFamily
        {
            get => _rayscapeBoardFontFamily;
            set => Set(ref _rayscapeBoardFontFamily, string.IsNullOrWhiteSpace(value) ? RayscapeBoardDefaultFontFamily : value.Trim());
        }
        private int _rayscapeBoardFontWeight = RayscapeBoardDefaultFontWeight;
        public int RayscapeBoardFontWeight
        {
            get => _rayscapeBoardFontWeight;
            set => Set(ref _rayscapeBoardFontWeight, Math.Clamp(value, 100, 900));
        }

        private string _foliaMachiScene = "auto";
        private bool _foliaMachiMotion;
        public const int MachiMinimumFocalLengthMm = 28, MachiDefaultFocalLengthMm = 55, MachiMaximumFocalLengthMm = 105;
        private int _foliaMachiFocalLengthMm = MachiDefaultFocalLengthMm;
        public int FoliaMachiFocalLengthMm
        {
            get => _foliaMachiFocalLengthMm;
            set => Set(ref _foliaMachiFocalLengthMm, Math.Clamp(value, MachiMinimumFocalLengthMm, MachiMaximumFocalLengthMm));
        }
        private string _foliaMachiTimeOfDay = "cycle";
        public string FoliaMachiTimeOfDay { get => _foliaMachiTimeOfDay; set => Set(ref _foliaMachiTimeOfDay, value is "auto" or "day" or "dusk" or "night" ? value : "cycle"); }
        private string _foliaMachiWeather = "auto";
        public string FoliaMachiWeather { get => _foliaMachiWeather; set => Set(ref _foliaMachiWeather, value is "clear" or "rain" or "snow" or "fog" ? value : "auto"); }
        private string _foliaMachiDenoiser = "auto";
        public const int MachiSamplesPerPixelLimit = 16, MachiBounceLimit = 32;
        private int _foliaMachiSamplesPerPixel = 1, _foliaMachiMaxBounces = 8;
        public int FoliaMachiSamplesPerPixel { get => _foliaMachiSamplesPerPixel; set => Set(ref _foliaMachiSamplesPerPixel, Math.Clamp(value, 1, MachiSamplesPerPixelLimit)); }
        public int FoliaMachiMaxBounces { get => _foliaMachiMaxBounces; set => Set(ref _foliaMachiMaxBounces, Math.Clamp(value, 1, MachiBounceLimit)); }
        public string FoliaMachiScene { get => _foliaMachiScene; set => Set(ref _foliaMachiScene, value is "konbini" or "station" or "kowloon" or "cruise" ? value : "auto"); }
        public bool FoliaMachiMotion { get => _foliaMachiMotion; set => Set(ref _foliaMachiMotion, value); }
        public string FoliaMachiDenoiser { get => _foliaMachiDenoiser; set => Set(ref _foliaMachiDenoiser, value is "dlss-rr" or "none" or "nrd" ? value : "auto"); }
        private bool _foliaMachiChromaticAberration = true;
        public bool FoliaMachiChromaticAberration { get => _foliaMachiChromaticAberration; set => Set(ref _foliaMachiChromaticAberration, value); }
        private bool _foliaMachiDepthOfField = true;
        public bool FoliaMachiDepthOfField { get => _foliaMachiDepthOfField; set => Set(ref _foliaMachiDepthOfField, value); }
        private bool _foliaMachiBloom = true;
        public bool FoliaMachiBloom { get => _foliaMachiBloom; set => Set(ref _foliaMachiBloom, value); }
        public const float MachiDefaultNeonStrength = 1;
        private float _foliaMachiNeonStrength = MachiDefaultNeonStrength;
        public float FoliaMachiNeonStrength
        {
            get => _foliaMachiNeonStrength;
            set => Set(ref _foliaMachiNeonStrength, float.IsFinite(value) ? Math.Clamp(value, 0, 2) : MachiDefaultNeonStrength);
        }

        private bool _foliaMetaphorNegative = false;
        /// <summary>Controls the paper and ink polarity of the Metaphor stage.</summary>
        public bool FoliaMetaphorNegative { get => _foliaMetaphorNegative; set => Set(ref _foliaMetaphorNegative, value); }
        private bool _FoliaRealtimeMotion = false;
        /// <summary>Gets or sets whether realtime motion is enabled.</summary>
        public bool FoliaRealtimeMotion { get => _FoliaRealtimeMotion; set => Set(ref _FoliaRealtimeMotion, value); }
        private float _FoliaSonnetMotionStrength = 1;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaSonnetMotionStrength { get => _FoliaSonnetMotionStrength; set => Set(ref _FoliaSonnetMotionStrength, float.IsFinite(value) ? Math.Clamp(value, 0, 2) : 1); }
        private float _FoliaDioramaMotionStrength = 1;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaDioramaMotionStrength { get => _FoliaDioramaMotionStrength; set => Set(ref _FoliaDioramaMotionStrength, float.IsFinite(value) ? Math.Clamp(value, 0, 2) : 1); }
        private float _FoliaPendoloMotionStrength = 1;
        /// <summary>Gets or sets the live response strength, from zero to two.</summary>
        public float FoliaPendoloMotionStrength { get => _FoliaPendoloMotionStrength; set => Set(ref _FoliaPendoloMotionStrength, float.IsFinite(value) ? Math.Clamp(value, 0, 2) : 1); }

        private void Set<T>(ref T storage, T value, [CallerMemberName] string name = "")
        {
            if (EqualityComparer<T>.Default.Equals(storage, value)) return;
            storage = value;
            Changed?.Invoke(name);
        }

        private bool _CoverPulseEnabled = true;
        public bool CoverPulseEnabled { get => _CoverPulseEnabled; set => Set(ref _CoverPulseEnabled, value); }
        private bool _auroraLyricsEnabled = true;
        public bool AuroraLyricsEnabled { get => _auroraLyricsEnabled; set => Set(ref _auroraLyricsEnabled, value); }
        private string _SmtcTextAnimation = "none";
        public string SmtcTextAnimation { get => _SmtcTextAnimation; set => Set(ref _SmtcTextAnimation, value); }
        private bool _IsLocked = false;
        public bool IsLocked { get => _IsLocked; set => Set(ref _IsLocked, value); }
        private bool _WallpaperEnabled;
        public bool WallpaperEnabled { get => _WallpaperEnabled; set => Set(ref _WallpaperEnabled, value); }
        private bool _isRunningBackend = true;
        public bool IsRunningBackend { get => _isRunningBackend; set => Set(ref _isRunningBackend, value); }
        private bool _IsDrawPlainSpectrum = false;
        public bool IsDrawPlainSpectrum { get => _IsDrawPlainSpectrum; set => Set(ref _IsDrawPlainSpectrum, value); }
        private bool _IsDrawRoundSpectrum = true;
        public bool IsDrawRoundSpectrum { get => _IsDrawRoundSpectrum; set => Set(ref _IsDrawRoundSpectrum, value); }
        private float _RotationSpeed = 10.0f;
        public float RotationSpeed { get => _RotationSpeed; set => Set(ref _RotationSpeed, value); }
        private float _CoverOpacity = 1.0f;
        public float CoverOpacity { get => _CoverOpacity; set => Set(ref _CoverOpacity, value); }
        private float _SpectrumOpacity = 1.0f;
        public float SpectrumOpacity { get => _SpectrumOpacity; set => Set(ref _SpectrumOpacity, value); }
        private float _FontOpacity = 1.0f;
        public float FontOpacity { get => _FontOpacity; set => Set(ref _FontOpacity, value); }
        /// <summary>文字软阴影强度（0-100，0 = 关闭；阴影色 = 文字色反相）。</summary>
        private float _FontShadow = 40.0f;
        public float FontShadow { get => _FontShadow; set => Set(ref _FontShadow, value); }
        private float _SmoothingFactor = 0.9f;
        public float SmoothingFactor { get => _SmoothingFactor; set => Set(ref _SmoothingFactor, value); }
        private float _Sensitivity = 10.0f;
        public float Sensitivity { get => _Sensitivity; set => Set(ref _Sensitivity, value); }
        private int _PowCoe = 100;
        public int PowCoe { get => _PowCoe; set => Set(ref _PowCoe, value); }
        private string _AppStyle = "Acrylic";
        public string AppStyle { get => _AppStyle; set => Set(ref _AppStyle, value); }
        private float _CustomAcrylicOpacity = 0.5f;
        public float CustomAcrylicOpacity { get => _CustomAcrylicOpacity; set => Set(ref _CustomAcrylicOpacity, value); }
        private byte _CustomColorAlpha = 255;
        public byte CustomColorAlpha { get => _CustomColorAlpha; set => Set(ref _CustomColorAlpha, value); }
        private byte _CustomColorRed = 128;
        public byte CustomColorRed { get => _CustomColorRed; set => Set(ref _CustomColorRed, value); }
        private byte _CustomColorGreen = 128;
        public byte CustomColorGreen { get => _CustomColorGreen; set => Set(ref _CustomColorGreen, value); }
        private byte _CustomColorBlue = 128;
        public byte CustomColorBlue { get => _CustomColorBlue; set => Set(ref _CustomColorBlue, value); }
        private bool _IsUpdateBackDrop = false;
        public bool IsUpdateBackDrop { get => _IsUpdateBackDrop; set => Set(ref _IsUpdateBackDrop, value); }
        private string _AppTheme = "Default";
        public string AppTheme { get => _AppTheme; set => Set(ref _AppTheme, value); }
        private ElementTheme _elementTheme = ElementTheme.Default;
        public ElementTheme elementTheme { get => _elementTheme; set => Set(ref _elementTheme, value); }
        private bool _showDebugOverlay;
        public bool ShowDebugOverlay { get => _showDebugOverlay; set => Set(ref _showDebugOverlay, value); }
        private float _RefreshRate = 60.0f;
        public float RefreshRate { get => _RefreshRate; set => Set(ref _RefreshRate, FrameRateSettings.Normalize(value)); }
        private bool _verticalSyncEnabled;
        public bool VerticalSyncEnabled { get => _verticalSyncEnabled; set => Set(ref _verticalSyncEnabled, value); }
        private volatile bool _usePreciseLocation;
        public bool UsePreciseLocation
        {
            get => _usePreciseLocation;
            set
            {
                if (_usePreciseLocation == value) return;
                _usePreciseLocation = value;
                Changed?.Invoke(nameof(UsePreciseLocation));
            }
        }
        private int _SampleRate = 12000;
        public int SampleRate { get => _SampleRate; set => Set(ref _SampleRate, value); }
        private int _BarCount = 512;
        public int BarCount { get => _BarCount; set => Set(ref _BarCount, value); }

        /// <summary>Active visualizer effect page id (see EffectRegistry).</summary>
        private string _VisualEffect = "aurora-ring";
        public string VisualEffect { get => _VisualEffect; set => Set(ref _VisualEffect, value); }

        public const int HdrMaximumNits = 4000;

        private bool _hdrEnabled;
        public bool HdrEnabled { get => _hdrEnabled; set => Set(ref _hdrEnabled, value); }
        private float _hdrWhiteNits = 200f;
        public float HdrWhiteNits
        {
            get => _hdrWhiteNits;
            set
            {
                float white = float.IsFinite(value) ? Math.Clamp(value, 80f, HdrMaximumNits) : 200f;
                // Publish a valid pair even to synchronous Changed subscribers.
                bool peakChanged = _hdrPeakNits < white;
                if (peakChanged) _hdrPeakNits = white;
                Set(ref _hdrWhiteNits, white);
                if (peakChanged) Changed?.Invoke(nameof(HdrPeakNits));
            }
        }
        private float _hdrPeakNits = 1000f;
        public float HdrPeakNits
        {
            get => _hdrPeakNits;
            set
            {
                float peak = float.IsFinite(value) ? Math.Clamp(value, 80f, HdrMaximumNits) : 1000f;
                bool whiteChanged = _hdrWhiteNits > peak;
                if (whiteChanged) _hdrWhiteNits = peak;
                Set(ref _hdrPeakNits, peak);
                if (whiteChanged) Changed?.Invoke(nameof(HdrWhiteNits));
            }
        }

        // Shared quality for swap-chain effects; Win2D owns its own render path.
        private GpuQualitySettings _gpuQuality = GpuQualitySettings.Default;
        /// <summary>Gets or sets an entire quality profile before publishing a single change.</summary>
        public GpuQualitySettings GpuQuality
        {
            get => _gpuQuality;
            set => Set(ref _gpuQuality, value.Normalize());
        }
        /// <summary>Gets or sets the scene resolution as a percentage of output dimensions.</summary>
        public int GpuRenderScalePercent { get => _gpuQuality.RenderScalePercent; set => GpuQuality = _gpuQuality with { RenderScalePercent = value }; }
        /// <summary>Gets or sets the stable anti-aliasing mode identifier.</summary>
        public string GpuAntiAliasing { get => _gpuQuality.AntiAliasing; set => GpuQuality = _gpuQuality with { AntiAliasing = value }; }
        /// <summary>Gets or sets the explicit DLSS model preset independently of resolution.</summary>
        public string GpuDlssPreset { get => _gpuQuality.DlssPreset; set => GpuQuality = _gpuQuality with { DlssPreset = value }; }

        public const bool MachiDefaultGpuQualityOverride = true;
        public const int MachiDefaultRenderScalePercent = 67;
        internal const string MachiDefaultAntiAliasing = GpuQualitySettings.AutoSuperResolution;
        private bool _foliaMachiGpuQualityOverride = MachiDefaultGpuQualityOverride;
        public bool FoliaMachiGpuQualityOverride
        {
            get => _foliaMachiGpuQualityOverride;
            set => Set(ref _foliaMachiGpuQualityOverride, value);
        }

        private GpuQualitySettings _foliaMachiGpuQuality = new(MachiDefaultRenderScalePercent, MachiDefaultAntiAliasing);
        // The optional local DLSS preset is stored separately so it can inherit the global choice.
        public GpuQualitySettings FoliaMachiGpuQuality
        {
            get => _foliaMachiGpuQuality;
            set => Set(ref _foliaMachiGpuQuality, (value with { DlssPreset = GpuQualitySettings.Default.DlssPreset }).Normalize(allowAutoSuperResolution: true));
        }

        private string? _foliaMachiDlssPreset;
        public string? FoliaMachiDlssPreset
        {
            get => _foliaMachiDlssPreset;
            set => Set(ref _foliaMachiDlssPreset, value is null ? null : GpuQualitySettings.NormalizeDlssPreset(value));
        }

        public GpuQualitySettings EffectiveFoliaMachiGpuQuality => FoliaMachiGpuQualityOverride
            ? FoliaMachiGpuQuality with { DlssPreset = FoliaMachiDlssPreset ?? GpuDlssPreset }
            : GpuQuality;

        // Sonic Topography effect settings.
        private string _SonicTheme = "nocturnal";
        public string SonicTheme { get => _SonicTheme; set => Set(ref _SonicTheme, value); }
        private float _SonicAudioIntensity = 1.0f;
        public float SonicAudioIntensity { get => _SonicAudioIntensity; set => Set(ref _SonicAudioIntensity, value); }
        private float _SonicResponseRange = 1.0f;
        public float SonicResponseRange { get => _SonicResponseRange; set => Set(ref _SonicResponseRange, value); }
        private int _sonicGridSize = 160;
        /// <summary>Gets or sets the number of terrain cells on each axis.</summary>
        public int SonicGridSize { get => _sonicGridSize; set => Set(ref _sonicGridSize, Math.Clamp(value, 80, 320)); }
        private bool _SonicIdleWaveEnabled = true;
        public bool SonicIdleWaveEnabled { get => _SonicIdleWaveEnabled; set => Set(ref _SonicIdleWaveEnabled, value); }
        private bool _SonicRippleEnabled = true;
        public bool SonicRippleEnabled { get => _SonicRippleEnabled; set => Set(ref _SonicRippleEnabled, value); }
        private bool _SonicMeteorEnabled = true;
        public bool SonicMeteorEnabled { get => _SonicMeteorEnabled; set => Set(ref _SonicMeteorEnabled, value); }
        private bool _SonicAutoRotate = false;
        public bool SonicAutoRotate { get => _SonicAutoRotate; set => Set(ref _SonicAutoRotate, value); }
        private float _SonicRotateSpeed = 10.0f;
        public float SonicRotateSpeed { get => _SonicRotateSpeed; set => Set(ref _SonicRotateSpeed, value); }
        private bool _SonicPeakColorEnabled = true;
        public bool SonicPeakColorEnabled { get => _SonicPeakColorEnabled; set => Set(ref _SonicPeakColorEnabled, value); }
        private float _SonicPeakIntensity = 1.0f;
        public float SonicPeakIntensity { get => _SonicPeakIntensity; set => Set(ref _SonicPeakIntensity, value); }
        private bool _sonicLyricsEnabled = true;
        public bool SonicLyricsEnabled { get => _sonicLyricsEnabled; set => Set(ref _sonicLyricsEnabled, value); }
    }
}
