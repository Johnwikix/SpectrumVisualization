using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Backdrop;
using WinExSpectrumTest.Control;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.Services;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.Canvas;

/// <summary>UI owner of mutually exclusive Win2D Aurora and native D3D12 Sonic hosts.</summary>
public sealed partial class CanvasPanel : UserControl
{
    public RenderDebugViewModel DebugOverlay { get; } = new();
    private AppSettings _settings = null!;
    private nint _hwnd;
    private SpectrumAnalyzer _analyzer = null!;
    private IDisposable? _captureLease;
    private FoliaPlaybackService _foliaPlayback = null!;
    private HdrStatus _hdrStatus = null!;
    private ReconstructionAvailability _reconstruction = null!;
    private WallpaperBackdropSurface? _backdropSurface;
    private RenderDiagnostics _diagnostics = null!;
    private AuroraRingEffect? _aurora;
    private GpuPanel? _gpu;
    private EffectDescriptor? _activeGpuEffect;
    private SonicMediaViewModel? _media;
    private SonicMediaCard? _card;
    private LyricSubtitleViewModel? _sonicLyrics;
    private LyricSubtitleOverlay? _sonicLyricsOverlay;
    private int _wallpaperBottomInsetPixels;
    private XamlRoot? _root;
    private bool _loaded;
    private volatile bool _disposed;
    private volatile bool _suspended;
    private volatile bool _drawAurora;
    private string _requestedId = EffectRegistry.DefaultEffectId;
    private string? _activeId;
    private Task? _switchTask;
    private Task? _stopTask;
    private bool _switching;
    private bool CanRender => !_disposed && !_suspended && !_switching && (_root?.IsHostVisible ?? true);

    public CanvasPanel()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        RenderHost.SizeChanged += OnSizeChanged;
    }

    internal void Initialize(AppSettings settings, nint hwnd, SpectrumAnalyzer analyzer,
        FoliaPlaybackService foliaPlayback, HdrStatus hdrStatus, ReconstructionAvailability reconstruction,
        WallpaperBackdropSurface? backdropSurface = null)
    {
        _settings = settings;
        _hwnd = hwnd;
        _analyzer = analyzer;
        _foliaPlayback = foliaPlayback;
        _hdrStatus = hdrStatus;
        _reconstruction = reconstruction;
        _backdropSurface = backdropSurface;
        _diagnostics = new RenderDiagnostics(settings.WindowId);
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (_disposed || _loaded) return;
        _loaded = true;
        _root = XamlRoot;
        if (_root != null) _root.Changed += OnRootChanged;
        _settings.Changed += OnSettingsChanged;
        UpdateCaptureActivity();
        ChangeRefreshRate();
        RequestEffect(_settings.VisualEffect);
    }

    public void LoadEffect(string id)
    {
        if (_disposed) return;
        string requested = EffectRegistry.Resolve(id).Id;
        if (_settings.VisualEffect != requested)
        {
            _settings.VisualEffect = requested;
            _ = DataJsonService.SaveSettingAsync(_settings);
        }
        RequestEffect(requested);
    }

    private void RequestEffect(string id)
    {
        _requestedId = EffectRegistry.Resolve(id).Id;
        if (!_loaded) return;
        if (_switchTask == null || _switchTask.IsCompleted) _switchTask = ApplyRequestedEffectAsync();
    }

    public void SwitchEffect(int direction)
    {
        var catalog = EffectRegistry.GetCatalog();
        string current = _settings.VisualEffect;
        int index = Math.Max(0, Array.FindIndex(catalog, item => item.Id == current));
        int step = direction < 0 ? -1 : 1;
        bool skipRayscape = _reconstruction.Known && !_reconstruction.Status.HardwareRaytracing;
        for (int offset = 1; offset <= catalog.Length; offset++)
        {
            string candidate = catalog[(index + step * offset % catalog.Length + catalog.Length) % catalog.Length].Id;
            if (skipRayscape && candidate == Effects.Rayscape.RayscapeGpuEffect.EffectId) continue;
            LoadEffect(candidate);
            return;
        }
    }

    private async Task ApplyRequestedEffectAsync()
    {
        try
        {
            while (!_disposed && _activeId != _requestedId)
            {
                _switching = true;
                DebugOverlay.SetActive(false);
                _drawAurora = false;
                SpectrumCanvasControl.Paused = true;
                _aurora?.SetActive(false);
                _media?.SetActive(false);
                _sonicLyrics?.SetActive(false);
                _foliaPlayback.SetActive(false);
                // Paused does not mean an in-flight Draw has completed.
                await SpectrumCanvasControl.RunOnGameLoopThreadAsync(static () => { });
                if (_gpu != null) await _gpu.PauseAsync();
                if (_disposed) return;
                string id = _requestedId;
                var descriptor = EffectRegistry.Resolve(id);
                if (_activeId != null && id != _activeId && !EffectUsesLyrics(id))
                    _foliaPlayback.ReleaseSong();
                if (descriptor.Host == EffectHost.Gpu)
                {
                    ReleaseAuroraEffect();
                    EnsureGpuHost();
                    _activeGpuEffect = EffectRegistry.BindGpu(id, _settings, _foliaPlayback.State);
                    SpectrumCanvasControl.Visibility = Visibility.Collapsed;
                    _gpu!.Visibility = Visibility.Visible;
                    _card!.Visibility = descriptor.UsesMedia ? Visibility.Visible : Visibility.Collapsed;
                    _sonicLyricsOverlay!.Visibility = id == Effects.Sonic.SonicTopographyEffect.EffectId && _settings.SonicLyricsEnabled
                        ? Visibility.Visible : Visibility.Collapsed;
                    _activeId = id;
                    _hdrStatus.Set(_gpu.LastOutputMode);
                }
                else
                {
                    // A hidden host still owns its swap chain, reconstruction context and
                    // effect resources. Stop it after the frame barrier instead of caching
                    // an entire inactive renderer alongside the Win2D effect.
                    await ReleaseGpuHostAsync();
                    if (_disposed) return;
                    if (_requestedId != id) continue;
                    if (_aurora == null)
                    {
                        var effect = new AuroraRingEffect();
                        try
                        {
                            effect.Initialize(new VisualizerServices
                            {
                                Control = SpectrumCanvasControl,
                                Analyzer = _analyzer,
                                Media = App.MediaInfoService,
                                Settings = _settings,
                                Playback = _foliaPlayback.State,
                                BackdropSurface = _backdropSurface,
                                WindowHandle = _hwnd
                            });
                            effect.SetBottomInsetPixels(_wallpaperBottomInsetPixels);
                            effect.OnResize((float)RenderHost.ActualWidth, (float)RenderHost.ActualHeight);
                            _aurora = effect;
                        }
                        catch (global::System.Exception caughtException) { AppLog.Caught(caughtException); effect.Dispose(); throw; }
                    }
                    SpectrumCanvasControl.Visibility = Visibility.Visible;
                    _activeId = id;
                    _hdrStatus.Set(HdrOutputMode.Unsupported);
                }
                _switching = false;
                ApplyActivity();
            }
        }
        catch (Exception ex)
        {
            App.WriteCrashLog("Effect switch", ex.Message, ex);
            _hdrStatus.Set(HdrOutputMode.Failed);
        }
        finally
        {
            _switching = false;
        }
    }

    private void EnsureGpuHost()
    {
        if (_gpu != null) return;
        _gpu = new GpuPanel(DebugOverlay.Statistics, _reconstruction, _diagnostics);
        _gpu.OutputChanged += OnGpuOutputChanged;
        RenderHost.Children.Add(_gpu);
        _media = new SonicMediaViewModel(App.MediaInfoService, DispatcherQueue);
        _card = new SonicMediaCard(_media)
        {
            Margin = new Thickness(16, 24, 30, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top
        };
        RenderHost.Children.Add(_card);
        _sonicLyrics = new LyricSubtitleViewModel(_foliaPlayback.State, _settings, DispatcherQueue);
        _sonicLyricsOverlay = new LyricSubtitleOverlay(_sonicLyrics)
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = Visibility.Collapsed
        };
        RenderHost.Children.Add(_sonicLyricsOverlay);
        UpdateSonicLyricsLayout();
    }

    // Only called after the Win2D callback barrier. Pausing/minimizing keeps the
    // active effect; changing hosts releases its native resources and subscriptions.
    private void ReleaseAuroraEffect()
    {
        _backdropSurface?.ReleaseGpuResources();
        var effect = _aurora;
        _aurora = null;
        if (effect == null) return;
        _activeId = null;
        try { effect.Dispose(); }
        catch (Exception ex) { App.WriteCrashLog("Aurora shutdown", ex.Message, ex); }
    }

    private async Task ReleaseGpuHostAsync()
    {
        var gpu = _gpu;
        var media = _media;
        var card = _card;
        var sonicLyrics = _sonicLyrics;
        var sonicLyricsOverlay = _sonicLyricsOverlay;
        _gpu = null;
        _activeGpuEffect = null;
        _media = null;
        _card = null;
        _sonicLyrics = null;
        _sonicLyricsOverlay = null;
        if (gpu != null)
        {
            // Clear the active identity before awaiting: a rapid return to the same
            // effect must create a new host after this one has finished stopping.
            _activeId = null;
            gpu.OutputChanged -= OnGpuOutputChanged;
            gpu.Visibility = Visibility.Collapsed;
            try { await gpu.StopAsync(); }
            catch (Exception ex) { App.WriteCrashLog("GPU host shutdown", ex.Message, ex); }
            finally { RemoveHostElement(gpu); }
        }
        if (media != null)
        {
            try { await media.StopAsync(); }
            catch (Exception ex) { App.WriteCrashLog("Artwork shutdown", ex.Message, ex); }
        }
        if (card != null) RemoveHostElement(card);
        if (sonicLyrics != null)
        {
            try { sonicLyrics.Dispose(); }
            catch (Exception ex) { App.WriteCrashLog("Subtitle overlay shutdown", ex.Message, ex); }
        }
        if (sonicLyricsOverlay != null) RemoveHostElement(sonicLyricsOverlay);
    }

    private void RemoveHostElement(UIElement element)
    {
        try { RenderHost.Children.Remove(element); }
        catch (Exception ex) { App.WriteCrashLog("Render host removal", ex.Message, ex); }
    }

    private void OnGpuOutputChanged(HdrOutputMode mode)
    {
        if (!_disposed && EffectRegistry.Resolve(_activeId).Host == EffectHost.Gpu) _hdrStatus.Set(mode);
    }

    private double CurrentDpiScale()
    {
        double dpi = XamlRoot?.RasterizationScale ?? 1;
        return double.IsFinite(dpi) && dpi > 0 ? dpi : 1;
    }

    internal void SetWallpaperBottomInsetPixels(int pixels)
    {
        if (_disposed) return;
        pixels = Math.Max(0, pixels);
        if (_wallpaperBottomInsetPixels == pixels) return;
        _wallpaperBottomInsetPixels = pixels;
        _aurora?.SetBottomInsetPixels(pixels);
        ConfigureGpu();
        UpdateSonicLyricsLayout();
    }

    private void UpdateSonicLyricsLayout()
    {
        if (_sonicLyrics == null || _disposed) return;
        double dpi = CurrentDpiScale();
        _sonicLyrics.UpdateLayout(RenderHost.ActualWidth, RenderHost.ActualHeight, _wallpaperBottomInsetPixels / dpi);
    }

    private bool EffectUsesLyrics(string? effectId) => effectId switch
    {
        Effects.Folia.FoliaGpuEffect.EffectId => true,
        Effects.Rayscape.RayscapeGpuEffect.EffectId => true,
        AuroraRingEffect.EffectId => _settings.AuroraLyricsEnabled,
        Effects.Sonic.SonicTopographyEffect.EffectId => _settings.SonicLyricsEnabled,
        _ => false
    };

    private void ConfigureGpu()
    {
        if (_gpu == null || _activeGpuEffect is not { } effect || _disposed) return;
        double dpi = CurrentDpiScale();
        int width = (int)Math.Clamp(Math.Ceiling(RenderHost.ActualWidth * dpi), 0, 16384);
        int height = (int)Math.Clamp(Math.Ceiling(RenderHost.ActualHeight * dpi), 0, 16384);
        _gpu.Configure(_analyzer, _hwnd, new GpuRenderSettings(width, height,
            effect.Host == EffectHost.Gpu && CanRender,
            _settings.HdrEnabled, _settings.HdrWhiteNits, _settings.HdrPeakNits, _settings.RefreshRate,
            effect, effect.GetSceneOptions(_settings, (float)dpi, _wallpaperBottomInsetPixels)), dpi);
    }

    private void ApplyActivity()
    {
        UpdateCaptureActivity();
        if (!_loaded || _switching || _disposed) return;
        bool aurora = _activeId == AuroraRingEffect.EffectId && CanRender;
        _drawAurora = aurora;
        _aurora?.SetActive(aurora);
        if (aurora) SpectrumCanvasControl.ResetElapsedTime();
        SpectrumCanvasControl.Paused = !aurora;
        ConfigureGpu();
        _media?.SetActive(EffectRegistry.Resolve(_activeId).UsesMedia && CanRender);
        bool decodeCover = _activeId is Effects.Folia.FoliaGpuEffect.EffectId or Effects.Rayscape.RayscapeGpuEffect.EffectId;
        bool sonicLyrics = _activeId == Effects.Sonic.SonicTopographyEffect.EffectId && _settings.SonicLyricsEnabled;
        bool usesLyrics = EffectUsesLyrics(_activeId);
        _foliaPlayback.SetActive(usesLyrics && CanRender, decodeCover: decodeCover);
        if (!usesLyrics) _foliaPlayback.ReleaseSong();
        if (_sonicLyricsOverlay != null) _sonicLyricsOverlay.Visibility = sonicLyrics ? Visibility.Visible : Visibility.Collapsed;
        _sonicLyrics?.SetActive(sonicLyrics && CanRender);
        UpdateSonicLyricsLayout();
        UpdateDebugOverlay();
    }

    private void UpdateCaptureActivity()
    {
        if (_loaded && !_disposed && !_suspended && (_root?.IsHostVisible ?? true) && !FoliaPlaybackService.PreviewEnabled)
        {
            _captureLease ??= _analyzer.AcquireCapture();
            return;
        }
        _captureLease?.Dispose();
        _captureLease = null;
    }

    private void UpdateDebugOverlay() => DebugOverlay.SetActive(_loaded && CanRender && _activeId != null && _settings.ShowDebugOverlay);

    public void SetRenderingSuspended(bool suspended)
    {
        if (_disposed || _suspended == suspended) return;
        _suspended = suspended;
        ApplyActivity();
        _diagnostics.RecordRenderSuspension(suspended);
    }

    public void ChangeRefreshRate()
    {
        if (_disposed) return;
        float rate = _settings.RefreshRate;
        SpectrumCanvasControl.IsFixedTimeStep = rate != 0;
        if (rate != 0) SpectrumCanvasControl.TargetElapsedTime = TimeSpan.FromSeconds(1d / rate);
        ConfigureGpu();
    }

    private void OnSettingsChanged(string name)
    {
        if (_disposed) return;
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(() => OnSettingsChanged(name));
            return;
        }
        if (name == nameof(AppSettings.VisualEffect)) { RequestEffect(_settings.VisualEffect); return; }
        if (name == nameof(AppSettings.ShowDebugOverlay)) { UpdateDebugOverlay(); return; }
        if (name is nameof(AppSettings.AuroraLyricsEnabled) or nameof(AppSettings.SonicLyricsEnabled)) { ApplyActivity(); return; }
        if (name == nameof(AppSettings.RefreshRate)) { ChangeRefreshRate(); return; }
        if (name is nameof(AppSettings.FoliaMachiGpuQualityOverride) or nameof(AppSettings.FoliaMachiGpuQuality)
            or nameof(AppSettings.FoliaMachiDenoiser))
        {
            if (_activeId == Effects.Rayscape.RayscapeGpuEffect.EffectId) ConfigureGpu();
            return;
        }
        if (name is nameof(AppSettings.HdrEnabled) or nameof(AppSettings.HdrWhiteNits) or nameof(AppSettings.HdrPeakNits)
            or nameof(AppSettings.GpuQuality) or nameof(AppSettings.SonicGridSize)) ConfigureGpu();
    }
    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        ConfigureGpu();
        UpdateSonicLyricsLayout();
    }
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => ApplyActivity();

    private void SpectrumCanvasControl_CreateResources(CanvasAnimatedControl sender, Microsoft.Graphics.Canvas.UI.CanvasCreateResourcesEventArgs args)
    {
        if (args.Reason == Microsoft.Graphics.Canvas.UI.CanvasCreateResourcesReason.DpiChanged) return;
        _backdropSurface?.ReleaseGpuResources();
    }

    private void SpectrumCanvasControl_Update(ICanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
    {
        if (!_drawAurora || _disposed || _suspended) return;
        try { _aurora?.Update(args.Timing.ElapsedTime.TotalSeconds); }
        catch (Exception ex) { App.WriteCrashLog("Aurora update", ex.Message, ex); }
    }

    private void SpectrumCanvasControl_Draw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        if (!_drawAurora || _disposed || _suspended) return;
        try
        {
            bool debugEnabled = DebugOverlay.Statistics.Enabled;
            long started = debugEnabled ? Stopwatch.GetTimestamp() : 0;
            float width = (float)sender.Size.Width;
            float height = (float)sender.Size.Height;
            _backdropSurface?.Draw(args.DrawingSession, width, height);
            _aurora?.Draw(args.DrawingSession, width, height);
            if (debugEnabled)
                DebugOverlay.Statistics.Record(new RenderDebugFrame(false, false,
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds, 0, 0, default,
                    ReconstructionMode.Off, null, false, false, _settings.RefreshRate));
            _diagnostics.RecordFrame(AuroraRingEffect.EffectId, _analyzer.PublicationCount);
        }
        catch (Exception ex) { App.WriteCrashLog("Aurora draw", ex.Message, ex); }
    }

    public Task StopAsync() => _stopTask ??= StopCoreAsync();
    private async Task StopCoreAsync()
    {
        _disposed = true;
        UpdateCaptureActivity();
        _sonicLyrics?.SetActive(false);
        _foliaPlayback.SetActive(false);
        DebugOverlay.Dispose();
        _drawAurora = false;
        SpectrumCanvasControl.Paused = true;
        _aurora?.SetActive(false);
        Loaded -= OnLoaded;
        RenderHost.SizeChanged -= OnSizeChanged;
        if (_root != null) _root.Changed -= OnRootChanged;
        _settings.Changed -= OnSettingsChanged;
        Task stopPlayback = _foliaPlayback.StopAsync();
        if (_switchTask != null) await _switchTask;
        await ReleaseGpuHostAsync();
        try { await SpectrumCanvasControl.RunOnGameLoopThreadAsync(static () => { }); }
        catch (TaskCanceledException caughtException2) { AppLog.Caught(caughtException2); }
        catch (Exception ex) { App.WriteCrashLog("Aurora drain", ex.Message, ex); }
        ReleaseAuroraEffect();
        SpectrumCanvasControl.RemoveFromVisualTree();
        await stopPlayback;
    }
}
