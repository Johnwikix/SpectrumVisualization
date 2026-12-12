using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.ApplicationModel;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Services.Lyrics;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    private readonly ResourceLoader _strings = new();
    private string _lastCompatible = "aurora-ring";
    private string _audioStatus = "", _startupStatus = "";
    private string _playerName = "";
    private string? _captureStatusKey, _displayedDevice, _displayedPlayer;

    public bool OnlineLyricsEnabled { get => _settings.OnlineLyricsEnabled; set => _settings.OnlineLyricsEnabled = value; }
    public bool ShowLyricsTranslation { get => _settings.ShowLyricsTranslation; set => _settings.ShowLyricsTranslation = value; }
    public bool ReduceWhenSilent { get => _settings.ReduceWhenSilent; set => _settings.ReduceWhenSilent = value; }
    public bool ReduceOnBattery { get => _settings.ReduceOnBattery; set => _settings.ReduceOnBattery = value; }
    public bool PauseWhenCovered { get => _settings.PauseWhenCovered; set => _settings.PauseWhenCovered = value; }
    public bool HasSong => _owner.FoliaPlayback.CurrentKey.Length > 0;
    public double OffsetSeconds
    {
        get => _owner.FoliaPlayback.Offset / 1000d;
        set
        {
            if (double.IsFinite(value) && HasSong)
                _owner.FoliaPlayback.Offset = (int)Math.Round(Math.Clamp(value, -30, 30) * 10) * 100;
        }
    }

    public string AudioStatus { get => _audioStatus; private set => SetProperty(ref _audioStatus, value); }
    public string PlayerName { get => _playerName; private set => SetProperty(ref _playerName, value); }
    public string StartupStatus { get => _startupStatus; private set => SetProperty(ref _startupStatus, value); }
    public bool Demo => _analyzer.Demo;
    private bool _displayedDemo;
    public Microsoft.UI.Xaml.Visibility NotApplied(bool active) => active
        ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    private bool _applyingQuality;
    public int QualityIndex
    {
        get
        {
            if (!_settings.FoliaMachiGpuQualityOverride) return 3;
            var values = (_settings.RefreshRate, _settings.GpuRenderScalePercent,
                _settings.FoliaMachiGpuQuality.RenderScalePercent, _settings.FoliaMachiSamplesPerPixel, _settings.FoliaMachiMaxBounces);
            return values switch
            {
                (30, 75, 50, 1, 3) => 0,
                (60, 100, 67, 1, 8) => 1,
                (60, 100, 100, 2, 10) => 2,
                _ => 3
            };
        }
        set
        {
            if (_applyingQuality || !_isInitialized || value is < 0 or > 2 || value == QualityIndex) return;
            var (rate, scale, dxrScale, samples, bounces) = value switch
            {
                0 => (30, 75, 50, 1, 3),
                1 => (60, 100, 67, 1, 8),
                _ => (60, 100, 100, 2, 10)
            };
            _applyingQuality = true;
            try
            {
                RefreshRate = rate;
                _settings.GpuRenderScalePercent = scale;
                _settings.FoliaMachiGpuQuality = _settings.FoliaMachiGpuQuality with { RenderScalePercent = dxrScale };
                _settings.FoliaMachiGpuQualityOverride = true;
                _settings.FoliaMachiSamplesPerPixel = samples;
                _settings.FoliaMachiMaxBounces = bounces;
            }
            finally
            {
                _applyingQuality = false;
                OnPropertyChanged(nameof(QualityIndex));
            }
        }
    }

    public bool SpectrumHidden => !IsDrawPlainSpectrum && !IsDrawRoundSpectrum;

    [RelayCommand]
    private void RestoreSpectrum() => IsDrawRoundSpectrum = true;

    public bool AuroraActive => VisualEffect == "aurora-ring";
    public bool SonicActive => VisualEffect == "sonic-topography";
    public bool FoliaActive => VisualEffect == "folia";
    public bool RayscapeActive => VisualEffect == "rayscape";

    private void NotifyActiveEffect()
    {
        if (!RayscapeActive) _lastCompatible = VisualEffect;
        OnPropertyChanged(nameof(AuroraActive));
        OnPropertyChanged(nameof(SonicActive));
        OnPropertyChanged(nameof(FoliaActive));
        OnPropertyChanged(nameof(RayscapeActive));
    }

    private void UpdateDxrSupport()
    {
        if (!_owner.Reconstruction.Known) return;
        if (!RayscapeActive) return;
        if (MachiAvailable)
        {
            if (_settings.PendingEffectFallback is not null)
            {
                _settings.PendingEffectFallback = null;
                _owner.WindowsManager.SaveWindowSettings(_owner);
            }
            return;
        }
        // Leave the GPU status callback before requesting a different renderer.
        _dispatcher.TryEnqueue(() =>
        {
            if (_disposed || App.IsExiting || MachiAvailable || !RayscapeActive) return;
            VisualEffect = _lastCompatible;
            _owner.WindowsManager.ShowTrayWarning(_owner.Title, _strings.GetString("DxrRestored"));
        });
    }

    private bool AudioUnused => FoliaActive && _settings.FoliaAudioResponse == Model.FoliaAudioResponse.Off;

    internal float ReadAudioMeter() =>
        _disposed || _owner.IsPaused || AudioUnused || _analyzer.Reconnecting || SampleRate == 0
            ? 0 : _analyzer.ReadMeterLevel();

    internal void RefreshAudio()
    {
        if (_disposed) return;
        bool paused = _owner.IsPaused;
        bool off = AudioUnused;
        bool demo = Demo;
        string key = paused ? "CapturePaused" : off ? "CaptureUnused" : demo ? "CaptureDemo" :
            _analyzer.Reconnecting ? "CaptureRetrying" : SampleRate == 0 ? "CaptureStarting" :
            _analyzer.ReadMeterLevel() > 0 ? "CaptureActive" : "CaptureQuiet";
        string device = paused || off || demo ? "" : _analyzer.DeviceName;
        if (_captureStatusKey != key || _displayedDevice != device)
        {
            _captureStatusKey = key;
            _displayedDevice = device;
            string status = _strings.GetString(key);
            AudioStatus = device.Length == 0 ? status : $"{status} · {device}";
        }

        string? player = demo ? null : App.MediaInfoService.CurrentSourceAppId ?? "";
        if (_displayedPlayer != player)
        {
            _displayedPlayer = player;
            PlayerName = player switch
            {
                null => "",
                "" => _strings.GetString("NoMedia"),
                _ => DisplayPlayer(player)
            };
        }
        if (_displayedDemo != demo)
        {
            _displayedDemo = demo;
            OnPropertyChanged(nameof(Demo));
        }
    }

    internal static string DisplayPlayer(string id)
    {
        if (MediaSourceIdentity.IsOriginalSound(id)) return "Sincerus";
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return System.IO.Path.GetFileNameWithoutExtension(id);
        int publisher = id.LastIndexOf('_');
        return publisher > 0 && id.Contains('!') ? id[..publisher] : id;
    }

    [RelayCommand]
    private void ActivateEffect(string id) => VisualEffect = id;

    [RelayCommand]
    private void ReconnectAudio() => _analyzer.Reconnect();

    [RelayCommand]
    private void ToggleDemo() => _owner.WindowsManager.SetDemo(!Demo);

    internal string? DeviceId => _analyzer.DeviceId;
    internal void SelectDevice(string? id) => _analyzer.SelectDevice(id);

    internal async Task UpdateStartupAsync(bool toggle)
    {
        try
        {
            var task = await StartupTask.GetAsync("LightRhymesStartup");
            if (_disposed) return;
            if (toggle)
            {
                if (task.State == StartupTaskState.Enabled) task.Disable();
                else if (task.State == StartupTaskState.Disabled) await task.RequestEnableAsync();
                else await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:startupapps"));
            }
            StartupStatus = _strings.GetString(task.State switch
            {
                StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy => "StartupOn",
                StartupTaskState.Disabled => "StartupOff",
                _ => "StartupManaged"
            });
        }
        catch (Exception error)
        {
            AppLog.Caught(error);
            StartupStatus = _strings.GetString("StartupUnavailable");
        }
    }

    [RelayCommand]
    private Task ToggleStartupAsync() => UpdateStartupAsync(true);

    internal async Task ChooseLyricsAsync(string key, LyricsContent? content)
    {
        if (_disposed || key != _owner.FoliaPlayback.CurrentKey || key.Length == 0) return;
        await Task.Run(() => SongLyrics.SaveAsync(_settings.WindowId, key, content));
        if (!_disposed && key == _owner.FoliaPlayback.CurrentKey) _owner.FoliaPlayback.RefreshOptions();
    }

    internal bool ApplyScene(SaveSetting scene)
    {
        if (_disposed || App.IsExiting || !_owner.WindowsManager.IsOpen(_owner) ||
            (scene.VisualEffect == "rayscape" && !MachiAvailable)) return false;
        if (Array.IndexOf(SonicThemes, scene.SonicTheme) < 0) scene.SonicTheme = SonicThemes[0];
        DataJsonService.ApplyEffectSettings(_settings, scene, scene.VisualEffect);
        VisualEffect = scene.VisualEffect;
        ReloadSettings();
        return true;
    }

    internal string CachePath => LyricsDiskCache.GetFolder(_settings);
}
