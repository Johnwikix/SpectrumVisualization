using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Backdrop;
using WinExSpectrumTest.Control;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Effects.Rayscape;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.Services;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.Canvas;

/// <summary>UI owner of mutually exclusive Win2D and native D3D12 hosts.</summary>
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
    private CanvasAnimatedControl? _auroraCanvas;
    private AuroraRingEffect? _aurora;
    private GpuPanel? _gpu;
    private EffectDescriptor? _activeGpuEffect;
    private MachiFrameStatus _machiFrameStatus;
    private DispatcherQueueTimer? _machiLoadingTimer;
    private SonicMediaViewModel? _media;
    private SonicMediaCard? _card;
    private LyricSubtitleViewModel? _sonicLyrics;
    private LyricSubtitleOverlay? _sonicLyricsOverlay;
    private int _wallpaperBottomInsetPixels;
    private XamlRoot? _root;
    private double _observedDpiScale;
    private bool _observedVisibility;
    private bool _loaded;
    private volatile bool _disposed;
    private volatile bool _suspended;
    private bool _hostSuspended, _policySuspended, _reduceRate;
    internal bool IsSuspended => _suspended;
    private float EffectiveRate => _reduceRate && (_settings.RefreshRate == 0 || _settings.RefreshRate > 30)
        ? 30 : _settings.RefreshRate;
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
        if (_root != null)
        {
            _observedVisibility = _root.IsHostVisible;
            _observedDpiScale = CurrentDpiScale();
            _root.Changed += OnRootChanged;
        }
        _settings.Changed += OnSettingsChanged;
        UpdateCaptureActivity();
        RequestEffect(_settings.VisualEffect);
    }

    public void LoadEffect(string id)
    {
        if (_disposed) return;
        string requested = EffectRegistry.Resolve(id).Id;
        if (_settings.VisualEffect != requested)
        {
            bool raytracing = requested == Effects.Rayscape.RayscapeGpuEffect.EffectId;
            if (raytracing && _reconstruction.HardwareRaytracing == false) return;
            _settings.PendingEffectFallback = raytracing && _reconstruction.HardwareRaytracing is null
                ? _settings.VisualEffect : null;
            _settings.VisualEffect = requested;
            _ = DataJsonService.SaveSettingAsync(_settings);
        }
        RequestEffect(requested);
    }

    private void RequestEffect(string id)
    {
        _requestedId = EffectRegistry.Resolve(id).Id;
        if (!_loaded || _disposed || _activeId == _requestedId || _switchTask is { IsCompleted: false }) return;

        // The first activation can run synchronously. Publish the task before
        // XAML or settings callbacks can reenter and request another switch.
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _switchTask = completed.Task;
        _ = ApplyRequestedEffectAsync(completed);
    }

    public void SwitchEffect(int direction)
    {
        var catalog = EffectRegistry.GetCatalog();
        string current = _settings.VisualEffect;
        int index = Math.Max(0, Array.FindIndex(catalog, item => item.Id == current));
        int step = direction < 0 ? -1 : 1;
        bool skipRayscape = _reconstruction.HardwareRaytracing == false;
        for (int offset = 1; offset <= catalog.Length; offset++)
        {
            string candidate = catalog[(index + step * offset % catalog.Length + catalog.Length) % catalog.Length].Id;
            if (skipRayscape && candidate == Effects.Rayscape.RayscapeGpuEffect.EffectId) continue;
            LoadEffect(candidate);
            return;
        }
    }

    private async Task ApplyRequestedEffectAsync(TaskCompletionSource completed)
    {
        string attempted = _requestedId;
        try
        {
            while (!_disposed && _activeId != _requestedId)
            {
                attempted = _requestedId;
                _switching = true;
                UpdateMachiFrameStatus();
                DebugOverlay.SetActive(false);
                PauseAurora();
                _media?.SetActive(false);
                _sonicLyrics?.SetActive(false);
                _foliaPlayback.SetActive(false);
                await DrainAuroraAsync();
                if (_disposed) return;
                // GPU-to-GPU switches keep the host. Leaving it for Aurora drains
                // the worker in StopAsync instead of pausing and then stopping it.
                if (_gpu != null && EffectRegistry.Resolve(_requestedId).Host == EffectHost.Gpu)
                    await _gpu.PauseAsync();
                if (_disposed) return;
                string id = attempted = _requestedId;
                var descriptor = EffectRegistry.Resolve(id);
                if (descriptor.Host == EffectHost.Gpu)
                {
                    ReleaseAuroraHost();
                    EnsureGpuHost();
                    if (_activeId != id)
                    {
                        _activeGpuEffect = EffectRegistry.BindGpu(id, _settings, _foliaPlayback.State);
                        _machiFrameStatus = MachiFrameStatus.None;
                    }
                    _activeId = id;
                    _hdrStatus.Set(_gpu!.LastOutputMode);
                }
                else
                {
                    // A hidden host still owns its swap chain, reconstruction context and
                    // effect resources. Stop it after the frame barrier instead of caching
                    // an entire inactive renderer alongside the Win2D effect.
                    await ReleaseGpuHostAsync();
                    if (_disposed) return;
                    if (_requestedId != id) continue;
                    EnsureAuroraHost();
                    _activeId = id;
                    _hdrStatus.Set(HdrOutputMode.Unsupported);
                }
                _switching = false;
                ApplyActivity();
            }
        }
        catch (Exception ex)
        {
            _activeId = null;
            if (!EffectNeedsAudioCapture) UpdateCaptureActivity();
            App.WriteCrashLog("Effect switch", ex.Message, ex);
            _hdrStatus.Set(HdrOutputMode.Failed);
        }
        finally
        {
            _switching = false;
            completed.SetResult();
            if (!_disposed && attempted != _requestedId) RequestEffect(_requestedId);
        }
    }

    private void EnsureAuroraHost()
    {
        if (_auroraCanvas != null) return;

        var canvas = new CanvasAnimatedControl { Paused = true, SyncInterval = 1 };
        canvas.CreateResources += SpectrumCanvasControl_CreateResources;
        canvas.Update += SpectrumCanvasControl_Update;
        canvas.Draw += SpectrumCanvasControl_Draw;
        var effect = new AuroraRingEffect();
        _auroraCanvas = canvas;
        _aurora = effect;
        try
        {
            ApplyAuroraRefreshRate(canvas);
            effect.Initialize(new VisualizerServices
            {
                Control = canvas,
                Analyzer = _analyzer,
                Media = App.MediaInfoService,
                Settings = _settings,
                Playback = _foliaPlayback.State,
                BackdropSurface = _backdropSurface,
                WindowHandle = _hwnd
            });
            effect.SetBottomInsetPixels(_wallpaperBottomInsetPixels);
            effect.OnResize((float)RenderHost.ActualWidth, (float)RenderHost.ActualHeight);
            RenderHost.Children.Insert(0, canvas);
        }
        catch
        {
            ReleaseAuroraHost();
            throw;
        }
    }

    private void EnsureGpuHost()
    {
        if (_gpu != null) return;
        var gpu = new GpuPanel(DebugOverlay.Statistics, _reconstruction, _diagnostics);
        RenderHost.Children.Insert(0, gpu);
        gpu.OutputChanged += OnGpuOutputChanged;
        gpu.MachiFrameStatusChanged += OnMachiFrameStatusChanged;
        _gpu = gpu;
    }

    private void EnsureMediaCard()
    {
        if (_card != null) return;
        _media ??= new SonicMediaViewModel(App.MediaInfoService, DispatcherQueue);
        var card = new SonicMediaCard(_media)
        {
            Margin = new Thickness(16, 24, 30, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top
        };
        RenderHost.Children.Insert(1, card);
        _card = card;
    }

    private void EnsureSonicLyricsOverlay()
    {
        if (_sonicLyricsOverlay != null) return;
        _sonicLyrics ??= new LyricSubtitleViewModel(_foliaPlayback.State, _settings, DispatcherQueue);
        var overlay = new LyricSubtitleOverlay(_sonicLyrics)
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Visibility = Visibility.Collapsed
        };
        RenderHost.Children.Add(overlay);
        _sonicLyricsOverlay = overlay;
    }

    private void PauseAurora()
    {
        _drawAurora = false;
        if (_auroraCanvas != null) _auroraCanvas.Paused = true;
        _aurora?.SetActive(false);
    }

    private async Task DrainAuroraAsync()
    {
        if (_auroraCanvas is not { } canvas) return;
        // Win2D cancels callbacks when the control was never loaded or its game
        // loop has stopped on unload. A paused, loaded control still needs the barrier.
        try { await canvas.RunOnGameLoopThreadAsync(static () => { }); }
        catch (TaskCanceledException) { }
    }

    // The game-loop callback completes before an attached effect is released.
    private void ReleaseAuroraHost()
    {
        var canvas = _auroraCanvas;
        if (canvas == null) return;
        _auroraCanvas = null;
        var effect = _aurora;
        _aurora = null;
        _activeId = null;
        try { _backdropSurface?.ReleaseGpuResources(); }
        catch (Exception ex) { App.WriteCrashLog("Aurora backdrop shutdown", ex.Message, ex); }
        try { effect?.Dispose(); }
        catch (Exception ex) { App.WriteCrashLog("Aurora shutdown", ex.Message, ex); }
        canvas.CreateResources -= SpectrumCanvasControl_CreateResources;
        canvas.Update -= SpectrumCanvasControl_Update;
        canvas.Draw -= SpectrumCanvasControl_Draw;
        try { canvas.RemoveFromVisualTree(); }
        catch (Exception ex)
        {
            App.WriteCrashLog("Aurora host removal", ex.Message, ex);
        }
        // Win2D does not yet know its XAML parent if it never raised Loaded.
        RemoveHostElement(canvas);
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
        _machiFrameStatus = MachiFrameStatus.None;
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
            gpu.MachiFrameStatusChanged -= OnMachiFrameStatusChanged;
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

    private bool CanShowMachiStatus => _loaded && CanRender && _activeId == RayscapeGpuEffect.EffectId;

    private void OnMachiFrameStatusChanged(MachiFrameStatus status)
    {
        _machiFrameStatus = status;
        UpdateMachiFrameStatus();
    }

    private void UpdateMachiFrameStatus()
    {
        if (CanShowMachiStatus && _machiFrameStatus == MachiFrameStatus.Loading)
        {
            if (MachiLoadingRing.IsActive) return;
            MachiStatusCard.Visibility = Visibility.Collapsed;
            if (_machiLoadingTimer == null)
            {
                _machiLoadingTimer = DispatcherQueue.CreateTimer();
                _machiLoadingTimer.IsRepeating = false;
                _machiLoadingTimer.Interval = TimeSpan.FromMilliseconds(300);
                _machiLoadingTimer.Tick += OnMachiLoadingDelay;
            }
            if (!_machiLoadingTimer.IsRunning) _machiLoadingTimer.Start();
            return;
        }

        _machiLoadingTimer?.Stop();
        string? message = CanShowMachiStatus ? _machiFrameStatus switch
        {
            MachiFrameStatus.Unsupported => "MachiRequiresDxr",
            MachiFrameStatus.Failed => "MachiFrameFailed",
            _ => null
        } : null;
        ShowMachiStatus(message);
    }

    private void OnMachiLoadingDelay(DispatcherQueueTimer sender, object args)
    {
        if (CanShowMachiStatus && _machiFrameStatus == MachiFrameStatus.Loading)
            ShowMachiStatus("MachiFrameLoading", loading: true);
    }

    private void ShowMachiStatus(string? message, bool loading = false)
    {
        MachiLoadingRing.IsActive = loading;
        MachiLoadingRing.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        MachiStatusCard.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        if (message != null) MachiStatusText.Text = new ResourceLoader().GetString(message);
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
        if (_sonicLyrics == null || _disposed || _activeId != Effects.Sonic.SonicTopographyEffect.EffectId) return;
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
            _settings.HdrEnabled, _settings.HdrWhiteNits, _settings.HdrPeakNits, EffectiveRate,
            effect, effect.GetSceneOptions(_settings, (float)dpi, _wallpaperBottomInsetPixels), _settings.VerticalSyncEnabled), dpi);
    }

    private void ApplyActivity()
    {
        UpdateCaptureActivity();
        if (!_loaded || _switching || _disposed) return;
        bool render = CanRender;
        bool aurora = _activeId == AuroraRingEffect.EffectId && render;
        if (_auroraCanvas != null && _drawAurora != aurora)
        {
            _drawAurora = aurora;
            _aurora?.SetActive(aurora);
            if (aurora) _auroraCanvas.ResetElapsedTime();
            _auroraCanvas.Paused = !aurora;
        }
        ConfigureGpu();
        bool usesMedia = EffectRegistry.Resolve(_activeId).UsesMedia;
        if (usesMedia && render) EnsureMediaCard();
        if (_card != null) _card.Visibility = usesMedia ? Visibility.Visible : Visibility.Collapsed;
        _media?.SetActive(usesMedia && render);
        bool decodeCover = _activeId is Effects.Folia.FoliaGpuEffect.EffectId or Effects.Rayscape.RayscapeGpuEffect.EffectId;
        bool bottomSubtitle = _settings.BottomSubtitleEnabled;
        bool sonicLyrics = _activeId == Effects.Sonic.SonicTopographyEffect.EffectId && bottomSubtitle && _settings.SonicLyricsEnabled;
        bool usesLyrics = EffectUsesLyrics(_activeId);
        // The stage effects still need playback with their subtitle overlays hidden.
        _foliaPlayback.SetActive(usesLyrics && render && (decodeCover || bottomSubtitle), decodeCover: decodeCover);
        if (!usesLyrics) _foliaPlayback.ReleaseSong();
        if (sonicLyrics && render) EnsureSonicLyricsOverlay();
        if (_sonicLyricsOverlay != null) _sonicLyricsOverlay.Visibility = sonicLyrics ? Visibility.Visible : Visibility.Collapsed;
        UpdateSonicLyricsLayout();
        _sonicLyrics?.SetActive(sonicLyrics && render);
        UpdateDebugOverlay();
        UpdateMachiFrameStatus();
    }

    private bool EffectNeedsAudioCapture => (_activeId ?? _settings.VisualEffect) != Effects.Folia.FoliaGpuEffect.EffectId
        || _settings.FoliaAudioResponse != FoliaAudioResponse.Off;

    private void UpdateCaptureActivity()
    {
        if (_loaded && !_disposed && !_suspended && (_root?.IsHostVisible ?? true) && !FoliaPlaybackService.PreviewEnabled
            && EffectNeedsAudioCapture)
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
        _hostSuspended = suspended;
        UpdateSuspension();
    }

    internal void ApplyPolicy(bool paused, bool reduce)
    {
        if (_disposed) return;
        _policySuspended = paused;
        UpdateSuspension();
        if (_reduceRate == reduce) return;
        _reduceRate = reduce;
        ChangeRefreshRate();
    }

    private void UpdateSuspension()
    {
        bool suspended = _hostSuspended || _policySuspended;
        if (_disposed || _suspended == suspended) return;
        _suspended = suspended;
        ApplyActivity();
        _diagnostics.RecordRenderSuspension(suspended);
    }

    public void ChangeRefreshRate()
    {
        if (_disposed) return;
        if (_auroraCanvas != null) ApplyAuroraRefreshRate(_auroraCanvas);
        ConfigureGpu();
    }

    private void ApplyAuroraRefreshRate(CanvasAnimatedControl canvas)
    {
        float rate = EffectiveRate;
        canvas.IsFixedTimeStep = rate != 0;
        if (rate != 0) canvas.TargetElapsedTime = TimeSpan.FromSeconds(1d / rate);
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
        if (name == nameof(AppSettings.FoliaAudioResponse)) { UpdateCaptureActivity(); return; }
        if (name == nameof(AppSettings.ShowDebugOverlay)) { UpdateDebugOverlay(); return; }
        if (name is nameof(AppSettings.BottomSubtitleEnabled) or nameof(AppSettings.AuroraLyricsEnabled) or nameof(AppSettings.SonicLyricsEnabled))
        {
            ApplyActivity();
            return;
        }
        if (name == nameof(AppSettings.RefreshRate)) { ChangeRefreshRate(); return; }
        if (name is nameof(AppSettings.FoliaMachiGpuQualityOverride) or nameof(AppSettings.FoliaMachiGpuQuality)
            or nameof(AppSettings.FoliaMachiDlssPreset) or nameof(AppSettings.FoliaMachiDenoiser))
        {
            if (_activeId == Effects.Rayscape.RayscapeGpuEffect.EffectId) ConfigureGpu();
            return;
        }
        if (name is nameof(AppSettings.HdrEnabled) or nameof(AppSettings.HdrWhiteNits) or nameof(AppSettings.HdrPeakNits)
            or nameof(AppSettings.GpuQuality) or nameof(AppSettings.SonicGridSize) or nameof(AppSettings.VerticalSyncEnabled)) ConfigureGpu();
    }
    private void OnSizeChanged(object sender, SizeChangedEventArgs args)
    {
        ConfigureGpu();
        UpdateSonicLyricsLayout();
    }
    private void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        bool visible = sender.IsHostVisible;
        double dpi = CurrentDpiScale();
        bool visibilityChanged = visible != _observedVisibility;
        bool dpiChanged = dpi != _observedDpiScale;
        _observedVisibility = visible;
        _observedDpiScale = dpi;
        if (visibilityChanged) ApplyActivity();
        else if (dpiChanged)
        {
            ConfigureGpu();
            UpdateSonicLyricsLayout();
        }
    }

    private void SpectrumCanvasControl_CreateResources(CanvasAnimatedControl sender, Microsoft.Graphics.Canvas.UI.CanvasCreateResourcesEventArgs args)
    {
        if (!ReferenceEquals(sender, _auroraCanvas)
            || args.Reason == Microsoft.Graphics.Canvas.UI.CanvasCreateResourcesReason.DpiChanged) return;
        if (args.Reason == Microsoft.Graphics.Canvas.UI.CanvasCreateResourcesReason.NewDevice)
            _aurora?.InvalidateDeviceResources();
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
                    ReconstructionMode.Off, null, false, false, _settings.RefreshRate, VerticalSync: true));
            _diagnostics.RecordFrame(AuroraRingEffect.EffectId, _analyzer.PublicationCount);
        }
        catch (Exception ex) { App.WriteCrashLog("Aurora draw", ex.Message, ex); }
    }

    public Task StopAsync() => _stopTask ??= StopCoreAsync();
    private async Task StopCoreAsync()
    {
        _disposed = true;
        UpdateMachiFrameStatus();
        if (_machiLoadingTimer != null) _machiLoadingTimer.Tick -= OnMachiLoadingDelay;
        UpdateCaptureActivity();
        _sonicLyrics?.SetActive(false);
        _foliaPlayback.SetActive(false);
        DebugOverlay.Dispose();
        PauseAurora();
        Loaded -= OnLoaded;
        RenderHost.SizeChanged -= OnSizeChanged;
        if (_root != null) _root.Changed -= OnRootChanged;
        _settings.Changed -= OnSettingsChanged;
        Task stopPlayback = _foliaPlayback.StopAsync();
        if (_switchTask != null) await _switchTask;
        await ReleaseGpuHostAsync();
        try { await DrainAuroraAsync(); }
        catch (Exception ex) { App.WriteCrashLog("Aurora drain", ex.Message, ex); }
        ReleaseAuroraHost();
        await stopPlayback;
    }
}
