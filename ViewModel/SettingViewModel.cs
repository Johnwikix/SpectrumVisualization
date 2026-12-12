using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.UI;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.ViewModel
{
    public partial class SettingViewModel : ObservableObject, IDisposable
    {
        private readonly MainWindow _owner;
        private readonly AppSettings _settings;
        private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
        private readonly DispatcherQueueTimer _settingsSaveTimer;
        private bool _isInitialized;
        private bool _disposed;

        public bool HdrEnabled
        {
            get => _settings.HdrEnabled;
            set => _settings.HdrEnabled = value;
        }
        public double HdrWhiteNits
        {
            get => _settings.HdrWhiteNits;
            set => _settings.HdrWhiteNits = (float)value;
        }
        public double HdrPeakNits
        {
            get => _settings.HdrPeakNits;
            set => _settings.HdrPeakNits = (float)value;
        }
        public string HdrWhiteLabel => $"{_settings.HdrWhiteNits:0} nit";
        public string HdrPeakLabel => $"{_settings.HdrPeakNits:0} nit";
        public string HdrStatusText => new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString(
            _owner.HdrStatus.Mode switch
            {
                WinExSpectrumTest.Rendering.HdrOutputMode.Unsupported => "HdrStatusUnsupported",
                WinExSpectrumTest.Rendering.HdrOutputMode.Starting => "HdrStatusStarting",
                WinExSpectrumTest.Rendering.HdrOutputMode.Active => "HdrStatusActive",
                WinExSpectrumTest.Rendering.HdrOutputMode.Unavailable => "HdrStatusUnavailable",
                WinExSpectrumTest.Rendering.HdrOutputMode.Failed => "HdrStatusFailed",
                _ => "HdrStatusDisabled"
            });
        private void OnHdrStatusChanged()
        {
            if (_disposed) return;
            if (!_dispatcher.HasThreadAccess)
            {
                _dispatcher.TryEnqueue(OnHdrStatusChanged);
                return;
            }
            OnPropertyChanged(nameof(HdrStatusText));
        }

        private float _rotationSpeed = 10.0f;
        public float RotationSpeed
        {
            get => _rotationSpeed;
            set
            {
                if (SetProperty(ref _rotationSpeed, value)) {
                    if (_isInitialized)
                    {
                        _settings.RotationSpeed = value;
                    }
                }
            }
        }
        private float _coverOpacity = 100.0f;
        public float CoverOpacity
        {
            get => _coverOpacity;
            set
            {
                if (SetProperty(ref _coverOpacity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.CoverOpacity = value / 100;
                    }
                }
            }
        }
        private float _spectrumOpacity = 100.0f;
        public float SpectrumOpacity
        {
            get => _spectrumOpacity;
            set
            {
                if (SetProperty(ref _spectrumOpacity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SpectrumOpacity = value / 100;
                    }
                }
            }
        }
        private float _fontOpacity = 100.0f;
        public float FontOpacity
        {
            get => _fontOpacity;
            set
            {
                if (SetProperty(ref _fontOpacity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.FontOpacity = value / 100;
                    }
                }
            }
        }

        private float _fontShadow = 40.0f;
        public float FontShadow
        {
            get => _fontShadow;
            set
            {
                if (SetProperty(ref _fontShadow, value))
                {
                    if (_isInitialized)
                    {
                        _settings.FontShadow = value;
                    }
                }
            }
        }
        private float _smoothingFactor = 95f;
        public float SmoothingFactor
        {
            get => _smoothingFactor;
            set
            {
                if (SetProperty(ref _smoothingFactor, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SmoothingFactor = value / 100;
                    }
                }
            }
        }
        private bool _isDrawPlainSpectrum = false;
        public bool IsDrawPlainSpectrum
        {
            get => _isDrawPlainSpectrum;
            set
            {
                if (SetProperty(ref _isDrawPlainSpectrum, value))
                {
                    OnPropertyChanged(nameof(SpectrumHidden));
                    if (_isInitialized)
                    {
                        _settings.IsDrawPlainSpectrum = value;
                    }
                }
            }
        }
        private bool _isDrawRoundSpectrum = true;
        public bool IsDrawRoundSpectrum
        {
            get => _isDrawRoundSpectrum;
            set
            {
                if (SetProperty(ref _isDrawRoundSpectrum, value))
                {
                    OnPropertyChanged(nameof(SpectrumHidden));
                    if (_isInitialized)
                    {
                        _settings.IsDrawRoundSpectrum = value;
                    }
                }
            }
        }

        private float _sensitivity = 10.0f;
        public float Sensitivity
        {
            get => _sensitivity;
            set
            {
                if (SetProperty(ref _sensitivity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.Sensitivity = value;
                    }
                }
            }
        }
        public int PowCoe
        {
            get => field;
            set
            {
                if (SetProperty(ref field, value))
                {
                    if (_isInitialized)
                    {
                        _settings.PowCoe = value;
                    }
                }
            }
        } = 100;
        private string _backdropType = "TransparentAcrylic";
        public string BackdropType
        {
            get => _backdropType;
            set
            {
                if (SetProperty(ref _backdropType, value))
                {
                    if (_isInitialized)
                    {
                        _settings.AppStyle = value;
                    }
                }
            }
        }
        private bool _isColorPickerVisible = false;
        public bool IsColorPickerVisible
        {
            get => _isColorPickerVisible;
            set => SetProperty(ref _isColorPickerVisible, value);
        }
        private Color _customColor = Color.FromArgb(255, 128, 128, 128);
        public Color CustomColor
        {
            get => _customColor;
            set
            {
                if (SetProperty(ref _customColor, value))
                {
                    if (_isInitialized)
                    {
                        _settings.CustomColorAlpha = value.A;
                        _settings.CustomColorRed = value.R;
                        _settings.CustomColorGreen = value.G;
                        _settings.CustomColorBlue = value.B;
                        _owner.SetCustomAppStyle();
                    }
                }
            }
        }
        private float _customOpacity = 50f;
        public float CustomOpacity
        {
            get => _customOpacity;
            set
            {
                if (SetProperty(ref _customOpacity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.CustomAcrylicOpacity = value / 100;
                        _owner.SetCustomAppStyle();
                    }
                }
            }
        }
        private bool _isUpdateBackDrop = false;
        public bool IsUpdateBackDrop
        {
            get => _isUpdateBackDrop;
            set
            {
                if (SetProperty(ref _isUpdateBackDrop, value))
                {
                    if (_isInitialized)
                    {
                        _settings.IsUpdateBackDrop = value;
                    }
                }
            }
        }
        public bool ShowDebugOverlay
        {
            get => _settings.ShowDebugOverlay;
            set { if (_isInitialized) _settings.ShowDebugOverlay = value; }
        }
        public bool VerticalSyncEnabled
        {
            get => _settings.VerticalSyncEnabled;
            set { if (_isInitialized) _settings.VerticalSyncEnabled = value; }
        }
        public bool UsePreciseLocation
        {
            get => _settings.UsePreciseLocation;
            set { if (_isInitialized) _settings.UsePreciseLocation = value; }
        }

        public string UsePreciseLocationDescription
        {
            get
            {
                var resources = new ResourceLoader();
                string description = resources.GetString("PreciseLocationDescription");
                if (!UsePreciseLocation) return description;

                string status = MachiLocationService.Shared.Current is { } observer
                    ? string.Format(CultureInfo.CurrentCulture, resources.GetString("PreciseLocationCurrent"),
                        observer.Latitude, observer.Longitude)
                    : resources.GetString("PreciseLocationPending");
                return description + "\n" + status;
            }
        }

        private void OnMachiPositionChanged()
        {
            if (!_disposed && UsePreciseLocation) OnPropertyChanged(nameof(UsePreciseLocationDescription));
        }
        private float _refreshRate = 60.0f;
        private float[] _refreshRates = [];
        public string[] RefreshRateChoices { get; private set; } = [];
        public int RefreshRateIndex
        {
            get => Array.IndexOf(_refreshRates, _refreshRate);
            set
            {
                if (_isInitialized && (uint)value < (uint)_refreshRates.Length)
                    RefreshRate = _refreshRates[value];
            }
        }

        private void EnsureRefreshRateChoice(float rate)
        {
            if (Array.IndexOf(_refreshRates, rate) >= 0) return;
            var presets = FrameRateSettings.Presets;
            bool custom = rate != MathF.Truncate(rate) || !presets.Contains((int)rate);
            _refreshRates = new float[presets.Length + (custom ? 1 : 0)];
            var labels = new string[_refreshRates.Length];
            var resources = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader();
            for (int i = 0; i < presets.Length; i++)
            {
                _refreshRates[i] = presets[i];
                labels[i] = presets[i] == 0 ? resources.GetString("RefreshRateUnlimited") : $"{presets[i]} Hz";
            }
            if (custom)
            {
                _refreshRates[^1] = rate;
                labels[^1] = $"{rate:0.##} Hz";
            }
            RefreshRateChoices = labels;
            OnPropertyChanged(nameof(RefreshRateChoices));
        }

        public float RefreshRate
        {
            get => _refreshRate;
            set
            {
                value = FrameRateSettings.Normalize(value);
                EnsureRefreshRateChoice(value);
                if (SetProperty(ref _refreshRate, value))
                {
                    if (_isInitialized)
                    {
                        _settings.RefreshRate = value;
                    }
                }
                OnPropertyChanged(nameof(RefreshRateIndex));
            }
        }
        private readonly WinExSpectrumTest.Audio.SpectrumAnalyzer _analyzer;
        public int SampleRate => _analyzer.SampleRate;
        private int _barCount = 128;
        public int BarCount
        {
            get => _barCount;
            set
            {
                if (SetProperty(ref _barCount, value))
                {
                    if (_isInitialized)
                    {
                        _settings.BarCount = value;
                    }
                }
            }
        }

        private static readonly string[] VisualEffects = ["aurora-ring", "sonic-topography", "folia", "rayscape"];

        private string _visualEffect = "aurora-ring";
        public string VisualEffect
        {
            get => _visualEffect;
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                if (_isInitialized && value == Effects.Rayscape.RayscapeGpuEffect.EffectId && !MachiAvailable)
                {
                    OnPropertyChanged(nameof(VisualEffectIndex));
                    return;
                }
                if (SetProperty(ref _visualEffect, value))
                {
                    if (_isInitialized)
                    {
                        _owner.SwitchToEffect(value);
                    }
                    OnPropertyChanged(nameof(VisualEffectIndex));
                    // Sonic 参数区仅在 Sonic 页激活时展示，避免误导
                    OnPropertyChanged(nameof(SonicSectionVisibility));
                    NotifySceneSelection();
                    NotifyActiveEffect();
                }
            }
        }

        public int VisualEffectIndex
        {
            get => Array.IndexOf(VisualEffects, _visualEffect);
            set { if (_isInitialized && (uint)value < (uint)VisualEffects.Length) VisualEffect = VisualEffects[value]; }
        }

        /// <summary>Sonic Topography 参数区可见性（仅当前效果为 Sonic 时可见）。</summary>
        public Microsoft.UI.Xaml.Visibility SonicSectionVisibility
            => string.Equals(_visualEffect, "sonic-topography", StringComparison.Ordinal)
                ? Microsoft.UI.Xaml.Visibility.Visible
                : Microsoft.UI.Xaml.Visibility.Collapsed;

        private static readonly string[] SonicThemes =
        [
            "nocturnal", "ocean-deep", "arctic-aurora", "cyber-forest", "golden-hour",
            "ember-fire", "crimson-sunset", "coral-mirage", "neon-tokyo", "minimal-monochrome",
            "teal-depth", "lavender-dream", "cherry-blossom", "copper-forge", "mint-fresh"
        ];

        private string _sonicTheme = "nocturnal";
        public string SonicTheme
        {
            get => _sonicTheme;
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                if (SetProperty(ref _sonicTheme, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicTheme = value;
                    }
                    OnPropertyChanged(nameof(SonicThemeIndex));
                }
            }
        }

        public int SonicThemeIndex
        {
            get => Array.IndexOf(SonicThemes, _sonicTheme);
            set { if (_isInitialized && (uint)value < (uint)SonicThemes.Length) SonicTheme = SonicThemes[value]; }
        }

        private float _sonicAudioIntensity = 1.0f;
        public float SonicAudioIntensity
        {
            get => _sonicAudioIntensity;
            set
            {
                if (SetProperty(ref _sonicAudioIntensity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicAudioIntensity = value / 100f;
                    }
                }
            }
        }

        private float _sonicResponseRange = 1.0f;
        public float SonicResponseRange
        {
            get => _sonicResponseRange;
            set
            {
                if (SetProperty(ref _sonicResponseRange, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicResponseRange = value / 100f;
                    }
                }
            }
        }

        /// <summary>Uses a typed index so NativeAOT does not reflect over ComboBoxItem.Tag.</summary>
        public int GpuAntiAliasingIndex
        {
            get => GetGpuAntiAliasingIndex(_settings.GpuAntiAliasing);
            set
            {
                if (_isInitialized && value is >= 0 and <= 5)
                    _settings.GpuAntiAliasing = GetGpuAntiAliasingMode(value);
            }
        }

        private static int GetGpuAntiAliasingIndex(string mode) =>
            mode switch { "off" => 0, "smaa" => 2, "xess" => 3, "fsr" => 4, "dlss" => 5, _ => 1 };

        private static string GetGpuAntiAliasingMode(int index) =>
            index switch { 0 => "off", 2 => "smaa", 3 => "xess", 4 => "fsr", 5 => "dlss", _ => "fxaa" };

        /// <summary>Gets or sets the explicitly requested DLSS model.</summary>
        public int GpuDlssPresetIndex
        {
            get => GetDlssPresetIndex(_settings.GpuDlssPreset);
            set
            {
                if (_isInitialized && value is >= 0 and <= 3)
                    _settings.GpuDlssPreset = GetDlssPreset(value);
            }
        }

        private static int GetDlssPresetIndex(string preset) => preset switch { "j" => 0, "l" => 2, "m" => 3, _ => 1 };
        private static string GetDlssPreset(int index) => index switch { 0 => "j", 2 => "l", 3 => "m", _ => "k" };

        public bool GpuDlssSelected => _settings.GpuAntiAliasing == "dlss" ||
            (_settings.FoliaMachiDlssPreset is null && IsMachiDlssSelected);
        public bool GpuXeSSAvailable => _owner.Reconstruction.Supports(Rendering.ReconstructionMode.XeSS);
        public bool GpuFsrAvailable => _owner.Reconstruction.Supports(Rendering.ReconstructionMode.Fsr);
        public bool GpuDlssAvailable => _owner.Reconstruction.Supports(Rendering.ReconstructionMode.Dlss);
        public string GpuReconstructionStatus
        {
            get
            {
                if (Effects.EffectRegistry.Resolve(_settings.VisualEffect).Host != Effects.EffectHost.Gpu)
                    return new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString("GpuReconstructionWin2D");
                var status = _owner.Reconstruction.Status;
                if (_settings.VisualEffect == Effects.Rayscape.RayscapeGpuEffect.EffectId)
                    return MachiRendererStatus;
                string key = !_owner.Reconstruction.Known ? "GpuReconstructionPending" :
                    status.UnsupportedScale ? "GpuReconstructionScaleUnsupported" :
                    status.Requested != status.Active ? "GpuReconstructionFallback" : "GpuReconstructionReady";
                return new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString(key);
            }
        }

        private void OnReconstructionChanged()
        {
            if (_disposed) return;
            if (!_dispatcher.HasThreadAccess)
            {
                _dispatcher.TryEnqueue(OnReconstructionChanged);
                return;
            }
            UpdateDxrSupport();
            OnPropertyChanged(nameof(MachiAvailable));
            OnPropertyChanged(nameof(MachiRendererStatus));
            OnPropertyChanged(nameof(GpuXeSSAvailable));
            OnPropertyChanged(nameof(GpuFsrAvailable));
            OnPropertyChanged(nameof(GpuDlssAvailable));
            OnPropertyChanged(nameof(FoliaMachiDlssPresetEnabled));
            OnPropertyChanged(nameof(GpuDlssSelected));
            OnPropertyChanged(nameof(GpuReconstructionStatus));
        }

        /// <summary>Gets or sets the internal resolution percentage selected in the settings view.</summary>
        public double GpuRenderScale
        {
            get => _settings.GpuRenderScalePercent;
            set
            {
                if (_isInitialized && double.IsFinite(value)) _settings.GpuRenderScalePercent = (int)Math.Clamp(Math.Round(value), 1, 100);
            }
        }
        public string GpuRenderScaleLabel => $"{_settings.GpuRenderScalePercent}%";

        private static readonly int[] SonicGridSizes = [80, 120, 160];

        /// <summary>Gets or sets the number of terrain cells per axis.</summary>
        public string SonicGridSize
        {
            get => _settings.SonicGridSize.ToString();
            set
            {
                if (_isInitialized && int.TryParse(value, out int gridSize)) _settings.SonicGridSize = gridSize;
            }
        }

        public int SonicGridSizeIndex
        {
            get => Array.IndexOf(SonicGridSizes, _settings.SonicGridSize);
            set { if (_isInitialized && (uint)value < (uint)SonicGridSizes.Length) _settings.SonicGridSize = SonicGridSizes[value]; }
        }

        private bool _sonicIdleWaveEnabled = true;
        public bool SonicIdleWaveEnabled
        {
            get => _sonicIdleWaveEnabled;
            set
            {
                if (SetProperty(ref _sonicIdleWaveEnabled, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicIdleWaveEnabled = value;
                    }
                }
            }
        }

        private bool _sonicRippleEnabled = true;
        public bool SonicRippleEnabled
        {
            get => _sonicRippleEnabled;
            set
            {
                if (SetProperty(ref _sonicRippleEnabled, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicRippleEnabled = value;
                    }
                }
            }
        }

        private bool _sonicMeteorEnabled = true;
        public bool SonicMeteorEnabled
        {
            get => _sonicMeteorEnabled;
            set
            {
                if (SetProperty(ref _sonicMeteorEnabled, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicMeteorEnabled = value;
                    }
                }
            }
        }

        private bool _sonicAutoRotate = false;
        public bool SonicAutoRotate
        {
            get => _sonicAutoRotate;
            set
            {
                if (SetProperty(ref _sonicAutoRotate, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicAutoRotate = value;
                    }
                }
            }
        }

        private float _sonicRotateSpeed = 10.0f;
        public float SonicRotateSpeed
        {
            get => _sonicRotateSpeed;
            set
            {
                if (SetProperty(ref _sonicRotateSpeed, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicRotateSpeed = value;
                    }
                }
            }
        }

        private bool _sonicPeakColorEnabled = true;
        public bool SonicPeakColorEnabled
        {
            get => _sonicPeakColorEnabled;
            set
            {
                if (SetProperty(ref _sonicPeakColorEnabled, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicPeakColorEnabled = value;
                    }
                }
            }
        }

        private float _sonicPeakIntensity = 1.0f;
        public float SonicPeakIntensity
        {
            get => _sonicPeakIntensity;
            set
            {
                if (SetProperty(ref _sonicPeakIntensity, value))
                {
                    if (_isInitialized)
                    {
                        _settings.SonicPeakIntensity = value / 100f;
                    }
                }
            }
        }

        internal SettingViewModel(WinExSpectrumTest.Audio.SpectrumAnalyzer analyzer, MainWindow owner)
        {
            _owner = owner;
            _settings = owner.Settings;
            _settingsSaveTimer = _dispatcher.CreateTimer();
            _settingsSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            _settingsSaveTimer.IsRepeating = false;
            _analyzer = analyzer;
            ReloadSettings();
            _isInitialized = true;
            _settingsSaveTimer.Tick += OnSaveSettingsTick;
            _settings.Changed += OnSettingsChanged;
            _owner.FoliaPlayback.Changed += OnFoliaStatusChanged;
            _owner.HdrStatus.Changed += OnHdrStatusChanged;
            _owner.Reconstruction.Changed += OnReconstructionChanged;
            _analyzer.SampleRateChanged += OnSampleRateChanged;
            MachiLocationService.Shared.PositionChanged += OnMachiPositionChanged;
        }

        private void OnSampleRateChanged()
        {
            if (_disposed) return;
            if (!_dispatcher.HasThreadAccess)
            {
                _dispatcher.TryEnqueue(OnSampleRateChanged);
                return;
            }
            OnPropertyChanged(nameof(SampleRate));
        }

        private async void OnSaveSettingsTick(DispatcherQueueTimer sender, object args)
        {
            if (!_disposed && !App.IsExiting)
            {
                bool saved = await DataJsonService.SaveSettingAsync(_settings);
                ShowSettingsError(saved ? null : "WindowSaveError");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _settingsSaveTimer.Stop();
            _settingsSaveTimer.Tick -= OnSaveSettingsTick;
            _analyzer.SampleRateChanged -= OnSampleRateChanged;
            _settings.Changed -= OnSettingsChanged;
            _owner.FoliaPlayback.Changed -= OnFoliaStatusChanged;
            _owner.HdrStatus.Changed -= OnHdrStatusChanged;
            _owner.Reconstruction.Changed -= OnReconstructionChanged;
            MachiLocationService.Shared.PositionChanged -= OnMachiPositionChanged;
        }

        private void OnSettingsChanged(string name)
        {
            if (_disposed) return;
            if (!_dispatcher.HasThreadAccess)
            {
                _dispatcher.TryEnqueue(() => OnSettingsChanged(name));
                return;
            }
            if (name is nameof(AppSettings.WindowName) or nameof(AppSettings.TargetDisplayId))
                return;
            // Placement, display selection and wallpaper attachment have their own save boundary.
            if (name != nameof(AppSettings.WallpaperEnabled) && name != nameof(AppSettings.IsLocked))
            {
                _settingsSaveTimer.Stop();
                _settingsSaveTimer.Start();
            }
            if (!_applyingQuality && name is (nameof(AppSettings.RefreshRate) or nameof(AppSettings.GpuQuality) or
                nameof(AppSettings.FoliaMachiGpuQualityOverride) or nameof(AppSettings.FoliaMachiGpuQuality) or
                nameof(AppSettings.FoliaMachiSamplesPerPixel) or nameof(AppSettings.FoliaMachiMaxBounces)))
                OnPropertyChanged(nameof(QualityIndex));
            if (name is nameof(AppSettings.OnlineLyricsEnabled) or nameof(AppSettings.ShowLyricsTranslation))
            {
                _owner.FoliaPlayback.RefreshOptions();
                OnPropertyChanged(name);
                return;
            }
            if (name is nameof(AppSettings.LyricsCacheEnabled) or nameof(AppSettings.LyricsCacheFolder))
            {
                NotifyLyricsSettings();
                return;
            }
            if (name == nameof(AppSettings.BottomSubtitleEnabled))
            {
                OnPropertyChanged(nameof(BottomSubtitleEnabled));
                OnPropertyChanged(nameof(SubtitleOff));
                return;
            }
            if (name == nameof(AppSettings.SubtitleFontFamily))
            {
                OnPropertyChanged(nameof(SelectedSubtitleFont));
                return;
            }
            if (name == nameof(AppSettings.SubtitleFontSize))
            {
                OnPropertyChanged(nameof(SubtitleFontSize));
                OnPropertyChanged(nameof(SubtitleFontSizeLabel));
                return;
            }
            if (name == nameof(AppSettings.RayscapeBoardFontFamily))
            {
                OnPropertyChanged(nameof(SelectedRayscapeBoardFont));
                return;
            }
            if (name == nameof(AppSettings.RayscapeBoardFontWeight))
            {
                OnPropertyChanged(nameof(RayscapeBoardFontWeight));
                return;
            }
            if (name.StartsWith("Folia", StringComparison.Ordinal))
            {
                if (name == nameof(AppSettings.FoliaTheme)) NotifyFoliaThemeSettings();
                if (name is nameof(AppSettings.FoliaMachiGpuQualityOverride) or nameof(AppSettings.FoliaMachiGpuQuality))
                    NotifyFoliaMachiQuality();
                else if (name == nameof(AppSettings.FoliaMachiDlssPreset))
                    NotifyFoliaMachiDlssPreset();
                else if (name == nameof(AppSettings.FoliaMachiDenoiser))
                    OnPropertyChanged(nameof(FoliaMachiDenoiserIndex));
                else if (name == nameof(AppSettings.FoliaAudioResponse))
                    NotifyFoliaAudioSettings();
                else if (name == nameof(AppSettings.FoliaCameraMotion))
                {
                    OnPropertyChanged(nameof(FoliaCameraMotionIndex));
                    NotifyFoliaCameraOptions();
                }
                else
                    OnPropertyChanged(name);
                if (GetFoliaComboIndexProperty(name) is { } indexProperty)
                    OnPropertyChanged(indexProperty);
                if (name is nameof(AppSettings.FoliaMachiGpuQualityOverride) or nameof(AppSettings.FoliaMachiGpuQuality)
                    or nameof(AppSettings.FoliaMachiDenoiser))
                {
                    OnPropertyChanged(nameof(MachiRendererStatus));
                    OnPropertyChanged(nameof(GpuReconstructionStatus));
                }
                if (name == nameof(AppSettings.FoliaBackground))
                    OnPropertyChanged(nameof(IsFoliaImageBackground));
                if (name == nameof(AppSettings.FoliaFontFamily))
                    OnPropertyChanged(nameof(SelectedFoliaFont));
                if (name == nameof(AppSettings.FoliaLyricMode))
                    NotifyFoliaModeSettings();
                else if (name == nameof(AppSettings.FoliaRealtimeMotion))
                    OnPropertyChanged(nameof(CanAdjustFoliaStageAudio));
                else if (name == nameof(AppSettings.FoliaLumiereTextOnly))
                    OnPropertyChanged(nameof(CanAdjustFoliaLumiereScenery));
                if (name is nameof(AppSettings.FoliaLyricMode) or nameof(AppSettings.FoliaMachiScene))
                    NotifySceneSelection();
                return;
            }
            if (name is nameof(AppSettings.HdrEnabled) or nameof(AppSettings.HdrWhiteNits) or nameof(AppSettings.HdrPeakNits))
            {
                OnPropertyChanged(name);
                OnPropertyChanged(nameof(HdrWhiteLabel));
                OnPropertyChanged(nameof(HdrPeakLabel));
                return;
            }
            if (name == nameof(AppSettings.UsePreciseLocation))
            {
                OnPropertyChanged(nameof(UsePreciseLocation));
                OnPropertyChanged(nameof(UsePreciseLocationDescription));
                return;
            }
            if (name is nameof(AppSettings.ShowDebugOverlay) or nameof(AppSettings.VerticalSyncEnabled))
            {
                OnPropertyChanged(name);
                return;
            }
            if (name == nameof(AppSettings.GpuQuality))
            {
                NotifyGpuQuality();
                return;
            }
            if (name == nameof(AppSettings.SonicGridSize))
            {
                OnPropertyChanged(nameof(SonicGridSize));
                OnPropertyChanged(nameof(SonicGridSizeIndex));
                return;
            }
            if (name == nameof(AppSettings.WallpaperEnabled))
            {
                OnPropertyChanged(nameof(WallpaperEnabled));
                return;
            }
            if (name == nameof(AppSettings.IsRunningBackend))
            {
                OnPropertyChanged(nameof(IsRunningBackend));
                return;
            }
            // Two-way bindings have already committed their value. Reload the full editor only
            // when applying an external snapshot, never on each slider tick.
            if (name == nameof(AppSettings.VisualEffect))
            {
                bool initialized = _isInitialized;
                _isInitialized = false;
                VisualEffect = _settings.VisualEffect;
                _isInitialized = initialized;
                NotifySceneSelection();
                NotifyGpuQuality();
            }
            else if (name == nameof(AppSettings.AppStyle))
            {
                BackdropType = _settings.AppStyle;
                IsColorPickerVisible = BackdropType == "CustomAcrylicStyle";
            }
            else OnPropertyChanged(name);
        }

        private void NotifyGpuQuality()
        {
            bool initialized = _isInitialized;
            _isInitialized = false;
            OnPropertyChanged(nameof(GpuAntiAliasingIndex));
            OnPropertyChanged(nameof(GpuRenderScale));
            OnPropertyChanged(nameof(GpuRenderScaleLabel));
            OnPropertyChanged(nameof(GpuDlssPresetIndex));
            OnPropertyChanged(nameof(GpuReconstructionStatus));
            NotifyFoliaMachiQuality();
            _isInitialized = initialized;
        }

        private void ReloadSettings()
        {
            bool initialized = _isInitialized;
            _isInitialized = false;
            RotationSpeed = _settings.RotationSpeed;
            CoverOpacity = _settings.CoverOpacity * 100;
            SpectrumOpacity = _settings.SpectrumOpacity * 100;
            FontOpacity = _settings.FontOpacity * 100;
            FontShadow = _settings.FontShadow;
            SmoothingFactor = _settings.SmoothingFactor * 100;
            IsDrawPlainSpectrum = _settings.IsDrawPlainSpectrum;
            IsDrawRoundSpectrum = _settings.IsDrawRoundSpectrum;
            Sensitivity = _settings.Sensitivity;
            BackdropType = _settings.AppStyle;
            if (BackdropType != "CustomAcrylicStyle")
            {
                IsColorPickerVisible = false;
            }
            else
            {
                IsColorPickerVisible = true;
            }
            CustomOpacity = _settings.CustomAcrylicOpacity * 100;
            CustomColor = Color.FromArgb(_settings.CustomColorAlpha,
                                                 _settings.CustomColorRed,
                                                 _settings.CustomColorGreen,
                                                 _settings.CustomColorBlue);
            IsUpdateBackDrop = _settings.IsUpdateBackDrop;
            RefreshRate = _settings.RefreshRate;
            OnPropertyChanged(nameof(VerticalSyncEnabled));
            OnPropertyChanged(nameof(UsePreciseLocation));
            OnPropertyChanged(nameof(UsePreciseLocationDescription));
            OnPropertyChanged(nameof(ShowDebugOverlay));
            OnPropertyChanged(nameof(SampleRate));
            BarCount = Math.Clamp(_settings.BarCount, 128, 512);
            PowCoe = _settings.PowCoe;
            VisualEffect = _settings.VisualEffect;
            OnPropertyChanged(nameof(VisualEffectIndex));
            NotifyFoliaSettings();
            OnPropertyChanged(nameof(SelectedRayscapeBoardFont));
            OnPropertyChanged(nameof(RayscapeBoardFontWeight));
            NotifyLyricsSettings();
            OnPropertyChanged(nameof(BottomSubtitleEnabled));
            OnPropertyChanged(nameof(SelectedSubtitleFont));
            OnPropertyChanged(nameof(SubtitleFontSize));
            OnPropertyChanged(nameof(SubtitleFontSizeLabel));
            SonicTheme = _settings.SonicTheme;
            OnPropertyChanged(nameof(SonicThemeIndex));
            SonicAudioIntensity = _settings.SonicAudioIntensity * 100f;
            SonicResponseRange = _settings.SonicResponseRange * 100f;
            NotifyGpuQuality();
            OnPropertyChanged(nameof(SonicGridSize));
            OnPropertyChanged(nameof(SonicGridSizeIndex));
            OnPropertyChanged(nameof(WallpaperEnabled));
            OnPropertyChanged(nameof(IsRunningBackend));
            SonicIdleWaveEnabled = _settings.SonicIdleWaveEnabled;
            SonicRippleEnabled = _settings.SonicRippleEnabled;
            SonicMeteorEnabled = _settings.SonicMeteorEnabled;
            SonicAutoRotate = _settings.SonicAutoRotate;
            SonicRotateSpeed = _settings.SonicRotateSpeed;
            SonicPeakColorEnabled = _settings.SonicPeakColorEnabled;
            SonicPeakIntensity = _settings.SonicPeakIntensity * 100f;
            CoverPulseEnabled = _settings.CoverPulseEnabled;
            AuroraLyricsEnabled = _settings.AuroraLyricsEnabled;
            SonicLyricsEnabled = _settings.SonicLyricsEnabled;
            SmtcTextAnimation = _settings.SmtcTextAnimation;
            OnPropertyChanged(nameof(SmtcTextAnimationIndex));
            NotifySceneSelection();
            _isInitialized = initialized;
        }

        private static string? GetFoliaComboIndexProperty(string name) => name switch
        {
            nameof(AppSettings.FoliaLyricMode) => nameof(FoliaLyricModeIndex),
            nameof(AppSettings.FoliaNebbiaBehind) => nameof(FoliaNebbiaBehindIndex),
            nameof(AppSettings.FoliaNebbiaGlass) => nameof(FoliaNebbiaGlassIndex),
            nameof(AppSettings.FoliaBackground) => nameof(FoliaBackgroundIndex),
            nameof(AppSettings.FoliaImageEffect) => nameof(FoliaImageEffectIndex),
            nameof(AppSettings.FoliaMachiScene) => nameof(FoliaMachiSceneIndex),
            nameof(AppSettings.FoliaMachiTimeOfDay) => nameof(FoliaMachiTimeOfDayIndex),
            nameof(AppSettings.FoliaMachiWeather) => nameof(FoliaMachiWeatherIndex),
            _ => null
        };

        private static readonly string[] SmtcTextAnimations =
            ["none", "default", "fade", "wipe", "blur", "elastic", "motion-blur", "pivot", "zoom"];

        private bool _coverPulseEnabled = true;
        private bool _auroraLyricsEnabled = true;
        private bool _sonicLyricsEnabled = true;
        private string _smtcTextAnimation = "none";
        public string SmtcTextAnimation
        {
            get => _smtcTextAnimation;
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                if (SetProperty(ref _smtcTextAnimation, value))
                {
                    if (_isInitialized) _settings.SmtcTextAnimation = value;
                    OnPropertyChanged(nameof(SmtcTextAnimationIndex));
                }
            }
        }

        public int SmtcTextAnimationIndex
        {
            get => Array.IndexOf(SmtcTextAnimations, _smtcTextAnimation);
            set { if (_isInitialized && (uint)value < (uint)SmtcTextAnimations.Length) SmtcTextAnimation = SmtcTextAnimations[value]; }
        }

        public bool CoverPulseEnabled
        {
            get => _coverPulseEnabled;
            set
            {
                if (SetProperty(ref _coverPulseEnabled, value) && _isInitialized)
                    _settings.CoverPulseEnabled = value;
            }
        }

        public bool AuroraLyricsEnabled
        {
            get => _auroraLyricsEnabled;
            set
            {
                if (SetProperty(ref _auroraLyricsEnabled, value) && _isInitialized)
                    _settings.AuroraLyricsEnabled = value;
            }
        }

        public bool SonicLyricsEnabled
        {
            get => _sonicLyricsEnabled;
            set
            {
                if (SetProperty(ref _sonicLyricsEnabled, value) && _isInitialized)
                    _settings.SonicLyricsEnabled = value;
            }
        }

        public static bool IsBackdrop(string current, string option) => current == option;

        [RelayCommand]
        private void ShowSettings() => _owner.ShowSettings();

        public bool WallpaperEnabled => _settings.WallpaperEnabled;

        [RelayCommand]
        private void ToggleWallpaperMode()
        {
            try { _owner.SetWallpaperMode(!_settings.WallpaperEnabled); }
            finally
            {
                // The flyout toggles its check before executing. Republish confirmed state
                // even if attachment failed before AppSettings could raise a change.
                OnPropertyChanged(nameof(WallpaperEnabled));
            }
        }

        [RelayCommand]
        private void NextEffect() => _owner.SwitchEffect(1);

        [RelayCommand]
        private void PreviousEffect() => _owner.SwitchEffect(-1);

        internal bool PersistSettings()
        {
            _settingsSaveTimer.Stop();
            bool saved = DataJsonService.SaveSettingNow(_settings);
            ShowSettingsError(saved ? null : "WindowSaveError");
            return saved;
        }

        [RelayCommand]
        private async Task ResetSettingsAsync()
        {
            // 壁纸模式持有宿主与窗口形态，必须先走正规入口退出；只翻转标志位会让会话状态不一致。
            if (_settings.WallpaperEnabled)
            {
                _owner.SetWallpaperMode(false);
                if (_settings.WallpaperEnabled) return;
            }
            bool saved = await DataJsonService.ResetSettingAsync(_settings);
            if (_disposed || App.IsExiting) return;
            ReloadSettings();
            ShowSettingsError(saved ? null : "WindowSaveError");
            // Changed 事件只刷新绑定值与渲染参数；效果宿主切换和窗口材质/主题需按默认值补发。
            _owner.SwitchToEffect(_settings.VisualEffect);
            _owner.SetAppTheme();
        }

        public async Task SaveSettings()
        {
            await DataJsonService.SaveSettingAsync(_settings);
        }


        [RelayCommand]
        private void ChangeBackdropType(string type)
        {
            try
            {
                switch (type)
                {
                    case "Acrylic":
                        _settings.AppStyle = "Acrylic";
                        IsColorPickerVisible = false;
                        break;
                    case "TransparentAcrylic":
                        _settings.AppStyle = "TransparentAcrylic";
                        IsColorPickerVisible = false;
                        break;
                    case "Mica":
                        _settings.AppStyle = "Mica";
                        IsColorPickerVisible = false;
                        break;
                    case "TransparentTint":
                        _settings.AppStyle = "TransparentTint";
                        IsColorPickerVisible = false;
                        break;
                    case "CustomAcrylicStyle":
                        _settings.AppStyle = "CustomAcrylicStyle";
                        IsColorPickerVisible = true;
                        break;
                }
                _owner.SetAppStyle();
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex);
                Debug.WriteLine($"Error setting backdrop type: {ex.Message}");
            }
        }
    }
}
