using System;
using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.Graphics.Canvas.Text;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    private static FontChoice[]? _systemFonts;
    private ObservableCollection<FontChoice>? _foliaFonts;
    public ObservableCollection<FontChoice> FoliaFonts
    {
        get
        {
            if (_foliaFonts is not null) return _foliaFonts;
            _foliaFonts = [];
            try
            {
                _systemFonts ??= EnumerateFonts();
                _foliaFonts = new(_systemFonts);
            }
            catch (Exception ex) { App.WriteCrashLog("System lyric fonts", ex.Message, ex); }
            return _foliaFonts;
        }
    }

    private static FontChoice[] EnumerateFonts()
    {
        var names = CanvasTextFormat.GetSystemFontFamilies();
        // Pass a real array: the compiler's IReadOnlyList collection-literal helper has no NativeAOT CCW.
        string[] cultures = [CultureInfo.CurrentUICulture.Name];
        var displayNames = CanvasTextFormat.GetSystemFontFamilies(cultures);
        var choices = new FontChoice[names.Length];
        for (int i = 0; i < names.Length; i++) choices[i] = new(names[i], i < displayNames.Length ? displayNames[i] : names[i]);
        Array.Sort(choices, static (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.DisplayName, b.DisplayName));
        return choices;
    }

    private FontChoice ResolveFontChoice(string family)
    {
        foreach (var font in FoliaFonts)
            if (string.Equals(font.Name, family, StringComparison.OrdinalIgnoreCase)) return font;
        // Keep an unavailable saved face; opening settings must not silently replace it.
        var saved = new FontChoice(family, family);
        FoliaFonts.Add(saved);
        return saved;
    }

    public FontChoice SelectedFoliaFont
    {
        get => ResolveFontChoice(_settings.FoliaFontFamily);
        set { if (value is not null) _settings.FoliaFontFamily = value.Name; }
    }

    public FontChoice SelectedRayscapeBoardFont
    {
        get => ResolveFontChoice(_settings.RayscapeBoardFontFamily);
        set { if (_isInitialized && value is not null) _settings.RayscapeBoardFontFamily = value.Name; }
    }

    public double RayscapeBoardFontWeight
    {
        get => _settings.RayscapeBoardFontWeight;
        set { if (_isInitialized && double.IsFinite(value)) _settings.RayscapeBoardFontWeight = (int)Math.Clamp(value, 100, 900); }
    }

    public bool BottomSubtitleEnabled
    {
        get => _settings.BottomSubtitleEnabled;
        set { if (_isInitialized) _settings.BottomSubtitleEnabled = value; }
    }

    public ObservableCollection<FontChoice> SubtitleFonts => FoliaFonts;

    public FontChoice SelectedSubtitleFont
    {
        get => ResolveFontChoice(_settings.SubtitleFontFamily);
        set { if (_isInitialized && value is not null) _settings.SubtitleFontFamily = value.Name; }
    }

    public double SubtitleFontSize
    {
        get => _settings.SubtitleFontSize;
        set { if (_isInitialized && double.IsFinite(value)) _settings.SubtitleFontSize = (int)Math.Round(value); }
    }

    public string SubtitleFontSizeLabel => $"{_settings.SubtitleFontSize} px";
    public string FoliaLyricMode
    {
        get => _settings.FoliaLyricMode;
        set { if (value != null) _settings.FoliaLyricMode = value; }
    }

    public int FoliaLyricModeIndex
    {
        get => FoliaSettings.IndexOf(FoliaSettings.LyricModes, _settings.FoliaLyricMode);
        set { if (_isInitialized && (uint)value < (uint)FoliaSettings.LyricModes.Length) FoliaLyricMode = FoliaSettings.LyricModes[value]; }
    }

    public int FoliaAudioResponseIndex
    {
        get => (int)_settings.FoliaAudioResponse;
        set
        {
            if (_isInitialized && value is >= (int)FoliaAudioResponse.Off and <= (int)FoliaAudioResponse.Custom)
                _settings.FoliaAudioResponse = (FoliaAudioResponse)value;
        }
    }

    public int FoliaCameraMotionIndex
    {
        get => (int)_settings.FoliaCameraMotion;
        set
        {
            if (_isInitialized && value is >= (int)FoliaCameraMotion.Full and <= (int)FoliaCameraMotion.Custom)
                _settings.FoliaCameraMotion = (FoliaCameraMotion)value;
        }
    }

    public bool IsFoliaAudioResponseCustom => _settings.FoliaAudioResponse == FoliaAudioResponse.Custom;
    public bool CanAdjustFoliaStageAudio => IsFoliaAudioResponseCustom && _settings.FoliaRealtimeMotion;
    public bool ShowFoliaTemperaCameraSettings => IsFoliaTemperaMode && _settings.FoliaCameraMotion == FoliaCameraMotion.Custom;
    public bool ShowFoliaSonnetCameraSettings => IsFoliaSonnetMode && _settings.FoliaCameraMotion == FoliaCameraMotion.Custom;

    public bool IsFoliaFumeMode => FoliaLyricMode == "fume";
    public bool IsFoliaTemperaMode => FoliaLyricMode == "tempera";
    public bool IsFoliaLumiereMode => FoliaLyricMode == "lumiere";
    public bool IsFoliaSonnetMode => FoliaLyricMode == "sonnet";
    public bool IsFoliaDioramaMode => FoliaLyricMode == "diorama";
    public bool ShowFoliaPendoloSettings => FoliaLyricMode == "pendolo" && IsFoliaAudioResponseCustom;
    public bool IsFoliaMetaphorMode => FoliaLyricMode == "metaphor";
    public bool IsFoliaNebbiaMode => FoliaLyricMode == "nebbia";
    public bool IsFoliaWenflashMode => FoliaLyricMode == "wenflash";
    public bool HasFoliaModeSettings => IsFoliaFumeMode || IsFoliaTemperaMode || IsFoliaLumiereMode ||
        IsFoliaSonnetMode || IsFoliaDioramaMode || ShowFoliaPendoloSettings || IsFoliaMetaphorMode ||
        IsFoliaNebbiaMode || IsFoliaWenflashMode;

    public bool CanAdjustFoliaLumiereScenery => !FoliaLumiereTextOnly;

    private void NotifyFoliaModeSettings()
    {
        OnPropertyChanged(nameof(IsFoliaFumeMode));
        OnPropertyChanged(nameof(IsFoliaTemperaMode));
        OnPropertyChanged(nameof(IsFoliaLumiereMode));
        OnPropertyChanged(nameof(IsFoliaSonnetMode));
        OnPropertyChanged(nameof(IsFoliaDioramaMode));
        OnPropertyChanged(nameof(ShowFoliaPendoloSettings));
        OnPropertyChanged(nameof(IsFoliaMetaphorMode));
        OnPropertyChanged(nameof(IsFoliaNebbiaMode));
        OnPropertyChanged(nameof(IsFoliaWenflashMode));
        OnPropertyChanged(nameof(HasFoliaModeSettings));
        NotifyFoliaCameraOptions();
    }

    private void NotifyFoliaAudioSettings()
    {
        OnPropertyChanged(nameof(FoliaAudioResponseIndex));
        OnPropertyChanged(nameof(IsFoliaAudioResponseCustom));
        OnPropertyChanged(nameof(CanAdjustFoliaStageAudio));
        OnPropertyChanged(nameof(ShowFoliaPendoloSettings));
        OnPropertyChanged(nameof(HasFoliaModeSettings));
    }

    private void NotifyFoliaCameraOptions()
    {
        OnPropertyChanged(nameof(ShowFoliaTemperaCameraSettings));
        OnPropertyChanged(nameof(ShowFoliaSonnetCameraSettings));
    }

    public bool FoliaCoverBackground
    {
        get => _settings.FoliaCoverBackground;
        set => _settings.FoliaCoverBackground = value;
    }
    public string FoliaBackground
    {
        get => _settings.FoliaBackground;
        set => _settings.FoliaBackground = value;
    }

    public int FoliaBackgroundIndex
    {
        get => FoliaSettings.IndexOf(FoliaSettings.BackgroundModes, _settings.FoliaBackground);
        set { if (_isInitialized && (uint)value < (uint)FoliaSettings.BackgroundModes.Length) FoliaBackground = FoliaSettings.BackgroundModes[value]; }
    }

    public string FoliaImageEffect
    {
        get => _settings.FoliaImageEffect;
        set => _settings.FoliaImageEffect = value;
    }

    public int FoliaImageEffectIndex
    {
        get => FoliaSettings.IndexOf(FoliaSettings.ImageEffects, _settings.FoliaImageEffect);
        set { if (_isInitialized && (uint)value < (uint)FoliaSettings.ImageEffects.Length) FoliaImageEffect = FoliaSettings.ImageEffects[value]; }
    }
    public bool IsFoliaImageBackground => _settings.FoliaBackground == "nomand";
    public bool FoliaWenflashMonochrome
    {
        get => _settings.FoliaWenflashMonochrome;
        set => _settings.FoliaWenflashMonochrome = value;
    }
    public bool FoliaWenflashLetterbox
    {
        get => _settings.FoliaWenflashLetterbox;
        set => _settings.FoliaWenflashLetterbox = value;
    }
    public double FoliaFontScale
    {
        get => _settings.FoliaFontScale * 100;
        set { if (double.IsFinite(value)) _settings.FoliaFontScale = (float)value / 100; }
    }
    public string FoliaFontFamily
    {
        get => _settings.FoliaFontFamily;
        set => _settings.FoliaFontFamily = value;
    }
    public double FoliaFontWeight
    {
        get => _settings.FoliaFontWeight;
        set { if (double.IsFinite(value)) _settings.FoliaFontWeight = (int)Math.Clamp(value, 100, 900); }
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetBackgroundMg
    {
        get => _settings.FoliaSonnetBackgroundMg;
        set => _settings.FoliaSonnetBackgroundMg = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetFixedGeometry
    {
        get => _settings.FoliaSonnetFixedGeometry;
        set => _settings.FoliaSonnetFixedGeometry = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetDecorations
    {
        get => _settings.FoliaSonnetDecorations;
        set => _settings.FoliaSonnetDecorations = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetGuides
    {
        get => _settings.FoliaSonnetGuides;
        set => _settings.FoliaSonnetGuides = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetFrame
    {
        get => _settings.FoliaSonnetFrame;
        set => _settings.FoliaSonnetFrame = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetTransitions
    {
        get => _settings.FoliaSonnetTransitions;
        set => _settings.FoliaSonnetTransitions = value;
    }
    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public bool FoliaSonnetPostProcess
    {
        get => _settings.FoliaSonnetPostProcess;
        set => _settings.FoliaSonnetPostProcess = value;
    }
    private static readonly string[] FoliaMachiScenes = ["auto", "konbini", "station", "kowloon", "cruise"];
    private static readonly string[] FoliaMachiTimesOfDay = ["auto", "cycle", "day", "dusk", "night"];
    private static readonly string[] FoliaMachiWeathers = ["auto", "clear", "rain", "snow", "fog"];

    /// <summary>Gets or sets the corresponding native renderer switch.</summary>
    public string FoliaMachiScene
    {
        get => _settings.FoliaMachiScene;
        set { if (value != null) _settings.FoliaMachiScene = value; }
    }

    public int FoliaMachiSceneIndex
    {
        get => Array.IndexOf(FoliaMachiScenes, _settings.FoliaMachiScene);
        set { if (_isInitialized && (uint)value < (uint)FoliaMachiScenes.Length) FoliaMachiScene = FoliaMachiScenes[value]; }
    }

    public string FoliaMachiTimeOfDay
    {
        get => _settings.FoliaMachiTimeOfDay;
        set { if (value != null) _settings.FoliaMachiTimeOfDay = value; }
    }

    public int FoliaMachiTimeOfDayIndex
    {
        get => Array.IndexOf(FoliaMachiTimesOfDay, _settings.FoliaMachiTimeOfDay);
        set { if (_isInitialized && (uint)value < (uint)FoliaMachiTimesOfDay.Length) FoliaMachiTimeOfDay = FoliaMachiTimesOfDay[value]; }
    }

    public string FoliaMachiWeather
    {
        get => _settings.FoliaMachiWeather;
        set { if (value != null) _settings.FoliaMachiWeather = value; }
    }

    public int FoliaMachiWeatherIndex
    {
        get => Array.IndexOf(FoliaMachiWeathers, _settings.FoliaMachiWeather);
        set { if (_isInitialized && (uint)value < (uint)FoliaMachiWeathers.Length) FoliaMachiWeather = FoliaMachiWeathers[value]; }
    }

    public int FoliaMachiDenoiserIndex
    {
        get => _settings.FoliaMachiDenoiser switch { "nrd" => 1, "dlss-rr" => 2, "none" => 3, _ => 0 };
        set
        {
            if (_isInitialized && value is >= 0 and <= 3)
                _settings.FoliaMachiDenoiser = value switch { 1 => "nrd", 2 => "dlss-rr", 3 => "none", _ => "auto" };
        }
    }

    public bool FoliaMachiChromaticAberration
    {
        get => _settings.FoliaMachiChromaticAberration;
        set => _settings.FoliaMachiChromaticAberration = value;
    }

    public double FoliaMachiSamplesPerPixel
    {
        get => _settings.FoliaMachiSamplesPerPixel;
        set { if (_isInitialized && double.IsFinite(value)) _settings.FoliaMachiSamplesPerPixel = (int)Math.Round(value); }
    }

    public double FoliaMachiMaxBounces
    {
        get => _settings.FoliaMachiMaxBounces;
        set { if (_isInitialized && double.IsFinite(value)) _settings.FoliaMachiMaxBounces = (int)Math.Round(value); }
    }

    public bool FoliaMachiDepthOfField
    {
        get => _settings.FoliaMachiDepthOfField;
        set => _settings.FoliaMachiDepthOfField = value;
    }

    public bool FoliaMachiBloom
    {
        get => _settings.FoliaMachiBloom;
        set => _settings.FoliaMachiBloom = value;
    }

    public double FoliaMachiNeonStrength
    {
        get => _settings.FoliaMachiNeonStrength;
        set => _settings.FoliaMachiNeonStrength = (float)value;
    }

    public bool FoliaMachiGpuQualityOverride
    {
        get => _settings.FoliaMachiGpuQualityOverride;
        set { if (_isInitialized) _settings.FoliaMachiGpuQualityOverride = value; }
    }

    private const int MachiAutoAntiAliasingIndex = 6;

    public int FoliaMachiAntiAliasingIndex
    {
        get => _settings.EffectiveFoliaMachiGpuQuality.AntiAliasing is GpuQualitySettings.AutoSuperResolution
            ? MachiAutoAntiAliasingIndex : GetGpuAntiAliasingIndex(_settings.EffectiveFoliaMachiGpuQuality.AntiAliasing);
        set
        {
            if (_isInitialized && FoliaMachiGpuQualityOverride && value is >= 0 and <= MachiAutoAntiAliasingIndex)
                _settings.FoliaMachiGpuQuality = _settings.FoliaMachiGpuQuality with
                {
                    AntiAliasing = value == MachiAutoAntiAliasingIndex
                        ? GpuQualitySettings.AutoSuperResolution : GetGpuAntiAliasingMode(value)
                };
        }
    }

    private bool IsMachiDlssSelected => _settings.EffectiveFoliaMachiGpuQuality.AntiAliasing is "dlss" ||
        (_settings.EffectiveFoliaMachiGpuQuality.AntiAliasing is GpuQualitySettings.AutoSuperResolution && GpuDlssAvailable);

    public bool FoliaMachiDlssPresetEnabled => FoliaMachiGpuQualityOverride && IsMachiDlssSelected;

    public int FoliaMachiDlssPresetIndex
    {
        get => _settings.FoliaMachiDlssPreset is { } preset ? GetDlssPresetIndex(preset) + 1 : 0;
        set
        {
            if (_isInitialized && FoliaMachiDlssPresetEnabled && value is >= 0 and <= 4)
                _settings.FoliaMachiDlssPreset = value == 0 ? null : GetDlssPreset(value - 1);
        }
    }

    public double FoliaMachiRenderScale
    {
        get => _settings.EffectiveFoliaMachiGpuQuality.RenderScalePercent;
        set
        {
            if (_isInitialized && FoliaMachiGpuQualityOverride && double.IsFinite(value))
                _settings.FoliaMachiGpuQuality = _settings.FoliaMachiGpuQuality with { RenderScalePercent = (int)Math.Clamp(Math.Round(value), 1, 100) };
        }
    }

    public string FoliaMachiRenderScaleLabel => $"{FoliaMachiRenderScale}%";

    private void NotifyFoliaMachiQuality()
    {
        bool initialized = _isInitialized;
        _isInitialized = false;
        OnPropertyChanged(nameof(FoliaMachiGpuQualityOverride));
        OnPropertyChanged(nameof(FoliaMachiAntiAliasingIndex));
        NotifyFoliaMachiDlssPreset();
        OnPropertyChanged(nameof(FoliaMachiRenderScale));
        OnPropertyChanged(nameof(FoliaMachiRenderScaleLabel));
        _isInitialized = initialized;
    }

    private void NotifyFoliaMachiDlssPreset()
    {
        OnPropertyChanged(nameof(FoliaMachiDlssPresetIndex));
        OnPropertyChanged(nameof(FoliaMachiDlssPresetEnabled));
        OnPropertyChanged(nameof(GpuDlssSelected));
    }

    public bool FoliaMachiMotion
    {
        get => _settings.FoliaMachiMotion;
        set => _settings.FoliaMachiMotion = value;
    }

    public double FoliaMachiFocalLengthMm
    {
        get => _settings.FoliaMachiFocalLengthMm;
        set { if (_isInitialized && double.IsFinite(value)) _settings.FoliaMachiFocalLengthMm = (int)Math.Round(value); }
    }

    public bool MachiAvailable => _owner.Reconstruction.HardwareRaytracing != false;

    public string MachiRendererStatus
    {
        get
        {
            var status = _owner.Reconstruction.Status;
            string? upscaler = status.Active switch
            {
                Rendering.ReconstructionMode.Dlss => "DLSS Super Resolution",
                Rendering.ReconstructionMode.Fsr => "FSR",
                Rendering.ReconstructionMode.XeSS => "XeSS",
                _ => null
            };
            string key = !MachiAvailable ? "MachiRequiresDxr" : !_owner.Reconstruction.Known ? "MachiCapabilityPending" :
                !status.HardwareRaytracing ? "MachiRequiresDxr" : status.Machi switch
                {
                    Rendering.MachiRenderStatus.Nrd when status.UnsupportedScale => "GpuReconstructionScaleUnsupported",
                    Rendering.MachiRenderStatus.Nrd when status.Requested != status.Active => "GpuReconstructionFallback",
                    Rendering.MachiRenderStatus.Nrd => "MachiNrdActive",
                    Rendering.MachiRenderStatus.NrdSuperResolution => "MachiNrdSuperResolutionActive",
                    Rendering.MachiRenderStatus.Raw when status.UnsupportedScale => "MachiRawScaleUnsupported",
                    Rendering.MachiRenderStatus.Raw when status.Requested != status.Active => "MachiRawFallback",
                    Rendering.MachiRenderStatus.Raw => "MachiRawActive",
                    Rendering.MachiRenderStatus.RawSuperResolution => "MachiRawSuperResolutionActive",
                    Rendering.MachiRenderStatus.RayReconstruction => "MachiRrActive",
                    Rendering.MachiRenderStatus.NrdFallback when upscaler != null => "MachiRrFallbackSuperResolution",
                    Rendering.MachiRenderStatus.NrdFallback => "MachiRrFallback",
                    Rendering.MachiRenderStatus.Unavailable => "MachiStageFailed",
                    _ => "MachiDxrAvailable"
                };
            string message = new ResourceLoader().GetString(key);
            return upscaler == null ? message : string.Format(CultureInfo.CurrentCulture, message, upscaler);
        }
    }

    public bool FoliaMetaphorNegative
    {
        get => _settings.FoliaMetaphorNegative;
        set => _settings.FoliaMetaphorNegative = value;
    }

    public bool FoliaRealtimeMotion
    {
        get => _settings.FoliaRealtimeMotion;
        set => _settings.FoliaRealtimeMotion = value;
    }
    /// <summary>Gets or sets the response strength shown by the settings control.</summary>
    public double FoliaSonnetMotionStrength
    {
        get => _settings.FoliaSonnetMotionStrength;
        set => _settings.FoliaSonnetMotionStrength = (float)value;
    }
    /// <summary>Gets or sets the response strength shown by the settings control.</summary>
    public double FoliaDioramaMotionStrength
    {
        get => _settings.FoliaDioramaMotionStrength;
        set => _settings.FoliaDioramaMotionStrength = (float)value;
    }
    /// <summary>Gets or sets the response strength shown by the settings control.</summary>
    public double FoliaPendoloMotionStrength
    {
        get => _settings.FoliaPendoloMotionStrength;
        set => _settings.FoliaPendoloMotionStrength = (float)value;
    }

    public string FoliaLyricsStatus => new ResourceLoader().GetString(_owner.FoliaPlayback.Status switch
    {
        LyricsPlaybackStatus.ReadyManual => "ManualReady",
        LyricsPlaybackStatus.Loading => "FoliaStatusloading",
        LyricsPlaybackStatus.ReadyOriginalSound => "FoliaStatusReadyOriginalSound",
        LyricsPlaybackStatus.ReadyCache => "FoliaStatusReadyCache",
        LyricsPlaybackStatus.ReadyOnline => "FoliaStatusReadyOnline",
        LyricsPlaybackStatus.ReadyPreview => "FoliaStatusReadyPreview",
        LyricsPlaybackStatus.Missing => "FoliaStatusmissing",
        LyricsPlaybackStatus.Failed => "FoliaStatusfailed",
        _ => "FoliaStatuswaiting"
    });

    private bool CanRetryFoliaLyrics => HasSong && !FoliaPlaybackService.PreviewEnabled &&
                                      _owner.FoliaPlayback.Status != LyricsPlaybackStatus.Loading;

    [RelayCommand(CanExecute = nameof(CanRetryFoliaLyrics))]
    private void RetryFoliaLyrics() => _owner.FoliaPlayback.Retry();

    private void OnFoliaStatusChanged()
    {
        if (_disposed) return;
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(OnFoliaStatusChanged);
            return;
        }
        OnPropertyChanged(nameof(HasSong));
        OnPropertyChanged(nameof(OffsetSeconds));
        OnPropertyChanged(nameof(FoliaLyricsStatus));
        RetryFoliaLyricsCommand.NotifyCanExecuteChanged();
    }

    private void NotifyFoliaSettings()
    {
        NotifyFoliaThemeSettings();
        NotifyFoliaTuningSettings();
        NotifyFoliaModeSettings();
        NotifyFoliaAudioSettings();
        OnPropertyChanged(nameof(FoliaCameraMotionIndex));
        OnPropertyChanged(nameof(CanAdjustFoliaLumiereScenery));
        OnPropertyChanged(nameof(FoliaSonnetBackgroundMg));
        OnPropertyChanged(nameof(FoliaSonnetFixedGeometry));
        OnPropertyChanged(nameof(FoliaSonnetDecorations));
        OnPropertyChanged(nameof(FoliaSonnetGuides));
        OnPropertyChanged(nameof(FoliaSonnetFrame));
        OnPropertyChanged(nameof(FoliaSonnetTransitions));
        OnPropertyChanged(nameof(FoliaSonnetPostProcess));
        OnPropertyChanged(nameof(FoliaMachiTimeOfDay));
        OnPropertyChanged(nameof(FoliaMachiTimeOfDayIndex));
        OnPropertyChanged(nameof(FoliaMachiWeather));
        OnPropertyChanged(nameof(FoliaMachiWeatherIndex));
        OnPropertyChanged(nameof(FoliaMachiScene));
        OnPropertyChanged(nameof(FoliaMachiSceneIndex));
        OnPropertyChanged(nameof(FoliaMachiMotion));
        OnPropertyChanged(nameof(FoliaMachiFocalLengthMm));
        OnPropertyChanged(nameof(FoliaMachiDenoiserIndex));
        OnPropertyChanged(nameof(FoliaMachiSamplesPerPixel));
        OnPropertyChanged(nameof(FoliaMachiMaxBounces));
        OnPropertyChanged(nameof(FoliaMachiChromaticAberration));
        OnPropertyChanged(nameof(FoliaMachiDepthOfField));
        OnPropertyChanged(nameof(FoliaMachiBloom));
        OnPropertyChanged(nameof(FoliaMachiNeonStrength));
        OnPropertyChanged(nameof(MachiAvailable));
        OnPropertyChanged(nameof(MachiRendererStatus));
        OnPropertyChanged(nameof(FoliaMetaphorNegative));
        OnPropertyChanged(nameof(FoliaNebbiaBehind));
        OnPropertyChanged(nameof(FoliaNebbiaBehindIndex));
        OnPropertyChanged(nameof(FoliaNebbiaGlass));
        OnPropertyChanged(nameof(FoliaNebbiaGlassIndex));
        OnPropertyChanged(nameof(FoliaWenflashMonochrome));
        OnPropertyChanged(nameof(FoliaWenflashLetterbox));
        OnPropertyChanged(nameof(FoliaRealtimeMotion));
        OnPropertyChanged(nameof(FoliaSonnetMotionStrength));
        OnPropertyChanged(nameof(FoliaDioramaMotionStrength));
        OnPropertyChanged(nameof(FoliaPendoloMotionStrength));
        OnPropertyChanged(nameof(FoliaLyricMode));
        OnPropertyChanged(nameof(FoliaLyricModeIndex));
        OnPropertyChanged(nameof(FoliaCoverBackground));
        OnPropertyChanged(nameof(FoliaBackground));
        OnPropertyChanged(nameof(FoliaBackgroundIndex));
        OnPropertyChanged(nameof(FoliaImageEffect));
        OnPropertyChanged(nameof(FoliaImageEffectIndex));
        OnPropertyChanged(nameof(IsFoliaImageBackground));
        OnPropertyChanged(nameof(FoliaFontScale));
        OnPropertyChanged(nameof(FoliaFontFamily));
        OnPropertyChanged(nameof(SelectedFoliaFont));
        OnPropertyChanged(nameof(FoliaFontWeight));
    }
}
