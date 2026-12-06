using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Rendering;

internal readonly record struct GpuRenderSettings(int Width, int Height, bool Active, bool Hdr, float WhiteNits, float PeakNits,
    float FramesPerSecond, EffectDescriptor Effect, GpuSceneOptions Scene, bool VerticalSyncEnabled = false);

/// <summary>Owns the GPU host and active effect on one explicitly started worker.</summary>
internal sealed class GpuRenderer
{
    private static readonly long ResizeSettleTicks = Stopwatch.Frequency * 36 / 1000;
    private static readonly long ScaleSettleTicks = Stopwatch.Frequency * 32 / 1000;
    private const double PendingFramePollRate = 120;

    private readonly SpectrumAnalyzer _analyzer;
    private readonly RenderDebugStatistics _debug;
    private readonly nint _hwnd;
    private readonly Action<nint, int, int> _bind;
    private readonly Action<HdrOutputMode> _publish;
    private readonly Action<ReconstructionStatus> _publishReconstruction;
    private readonly Action<EffectDescriptor, MachiFrameStatus>? _publishMachiStatus;
    private readonly GpuShaderWarmup _warmup;
    private readonly RenderDiagnostics _diagnostics;
    private ReconstructionStatus? _lastReconstruction;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private GpuRenderSettings _settings;
    private long _scaleChangedAt;
    private long _machiScaleChangedAt;
    private long _sizeChangedAt;
    private bool _stopping;
    private HdrOutputMode? _lastStatus;
    private EffectDescriptor? _statusEffect;
    private MachiFrameStatus _lastMachiStatus;
    private TaskCompletionSource? _paused;

    public GpuRenderer(SpectrumAnalyzer analyzer, nint hwnd, Action<nint, int, int> bind, Action<HdrOutputMode> publish, GpuRenderSettings settings,
        Action<ReconstructionStatus> publishReconstruction, RenderDebugStatistics debug,
        GpuShaderWarmup warmup, RenderDiagnostics diagnostics, Action<EffectDescriptor, MachiFrameStatus>? publishMachiFrameStatus = null)
    {
        _analyzer = analyzer;
        _debug = debug;
        _hwnd = hwnd;
        _bind = bind;
        _publish = publish;
        _publishReconstruction = publishReconstruction;
        _publishMachiStatus = publishMachiFrameStatus;
        _warmup = warmup;
        _diagnostics = diagnostics;
        _settings = settings;
    }

    public void Start()
    {
        ShaderCacheMaintenance.Rebuilt += OnShaderCacheRebuilt;
        try { new Thread(Run) { IsBackground = true, Name = "Spectrum D3D12" }.Start(); }
        catch (global::System.Exception caughtException)
        {
            AppLog.Caught(caughtException);
            ShaderCacheMaintenance.Rebuilt -= OnShaderCacheRebuilt;
            lock (_gate)
            {
                _stopping = true;
                _wake.Dispose();
            }
            _stopped.TrySetResult();
            throw;
        }
    }

    private void OnShaderCacheRebuilt()
    {
        lock (_gate) if (!_stopping) _wake.Set();
    }

    public void Configure(GpuRenderSettings settings)
    {
        lock (_gate)
        {
            if (_stopping) return;
            if (_settings.Scene.RenderScalePercent != settings.Scene.RenderScalePercent)
                _scaleChangedAt = Stopwatch.GetTimestamp();
            if (_settings.Scene.MachiQuality.RenderScalePercent != settings.Scene.MachiQuality.RenderScalePercent)
                _machiScaleChangedAt = Stopwatch.GetTimestamp();
            if (_settings.Width != settings.Width || _settings.Height != settings.Height)
                _sizeChangedAt = Stopwatch.GetTimestamp();
            _settings = settings;
            _wake.Set();
        }
    }

    public Task StopAsync()
    {
        lock (_gate)
        {
            if (!_stopping)
            {
                _stopping = true;
                _wake.Set();
            }
        }
        return _stopped.Task;
    }

    public Task PauseAsync()
    {
        lock (_gate)
        {
            if (_stopping) return _stopped.Task;
            _settings = _settings with { Active = false };
            _paused ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _wake.Set();
            return _paused.Task;
        }
    }

    private void Publish(HdrOutputMode mode)
    {
        if (_lastStatus == mode) return;
        _lastStatus = mode;
        _publish(mode);
    }

    private void BeginEffect(EffectDescriptor effect)
    {
        _statusEffect = effect;
        _lastMachiStatus = MachiFrameStatus.None;
        PublishMachiStatus(MachiFrameStatus.Loading);
    }

    private void PublishMachiStatus(MachiFrameStatus status)
    {
        if (_statusEffect == null || _lastMachiStatus == status) return;
        _lastMachiStatus = status;
        _publishMachiStatus?.Invoke(_statusEffect, status);
    }

    private void Run()
    {
        GpuGraphics? graphics = null;
        GpuFramePacer? pacer = null;
        EffectDescriptor? activeEffect = null;
        long previous = Stopwatch.GetTimestamp();
        long displayChecked = 0;
        DisplayOutput display = default;
        bool? previousRequest = null;
        bool hdr = false;
        long shaderGeneration = ShaderCacheMaintenance.Generation;
        try
        {
            pacer = new GpuFramePacer(_wake);
            while (true)
            {
                GpuRenderSettings settings;
                long scaleChangedAt;
                long machiScaleChangedAt;
                long sizeChangedAt;
                TaskCompletionSource? pauseRequest;
                lock (_gate)
                {
                    if (_stopping) break;
                    settings = _settings;
                    scaleChangedAt = _scaleChangedAt;
                    machiScaleChangedAt = _machiScaleChangedAt;
                    sizeChangedAt = _sizeChangedAt;
                    pauseRequest = _paused;
                    _paused = null;
                }
                // A pause is a GPU barrier even if a newer Configure already resumed rendering.
                // Acknowledge only after both queues release all in-flight frame resources.
                if (pauseRequest != null)
                {
                    try
                    {
                        graphics?.Drain();
                        pauseRequest.TrySetResult();
                    }
                    catch (Exception ex)
                    {
                        AppLog.Caught(ex);
                        pauseRequest.TrySetException(ex);
                        throw;
                    }
                }
                if (!settings.Active || settings.Width <= 0 || settings.Height <= 0)
                {
                    if (pauseRequest == null) graphics?.Drain();
                    graphics?.ResetHistory();
                    _wake.WaitOne();
                    previous = Stopwatch.GetTimestamp();
                    pacer.Reset();
                    displayChecked = 0;
                    continue;
                }
                long nextRebuild = long.MaxValue;
                bool needsFramePoll;
                try
                {
                    long currentGeneration = ShaderCacheMaintenance.Generation;
                    if (currentGeneration != shaderGeneration)
                    {
                        // Dispose drains the queues on this worker; no GPU wait or thread join occurs on the UI thread.
                        graphics?.Dispose();
                        graphics = null;
                        activeEffect = null;
                        _lastReconstruction = null;
                        shaderGeneration = currentGeneration;
                    }
                    if (graphics == null)
                    {
                        BeginEffect(settings.Effect);
                        Publish(HdrOutputMode.Starting);
                        _warmup.RequestRendererHandoff();
                        graphics = new GpuGraphics(_analyzer, _bind, settings.Width, settings.Height,
                            settings.Effect.CreateGpu!, settings.Scene, deferReconstruction: true, publishMachiFrameStatus: PublishMachiStatus);
                        activeEffect = settings.Effect;
                        pacer.Reset();
                        previous = Stopwatch.GetTimestamp();
                        displayChecked = 0;
                        previousRequest = null;
                        // Construction can span UI changes or a pause request.
                        continue;
                    }
                    long now = Stopwatch.GetTimestamp();
                    var scene = settings.Scene;
                    bool changeEffect = !ReferenceEquals(activeEffect, settings.Effect);
                    if (changeEffect)
                    {
                        BeginEffect(settings.Effect);
                        graphics.ChangeEffect(settings.Effect.CreateGpu!, settings.Width, settings.Height, scene);
                        activeEffect = settings.Effect;
                        _lastReconstruction = null;
                    }
                    else
                    {
                        var current = graphics.SceneOptions;
                        long settledAt = 0;
                        if (settings.Width != graphics.Width || settings.Height != graphics.Height)
                            settledAt = sizeChangedAt + ResizeSettleTicks;
                        if (scene.RenderScalePercent != current.RenderScalePercent)
                            settledAt = Math.Max(settledAt, scaleChangedAt + ScaleSettleTicks);
                        int machiScale = scene.MachiQuality.RenderScalePercent;
                        int currentMachiScale = current.MachiQuality.RenderScalePercent;
                        if (machiScale > 0 && currentMachiScale > 0 && machiScale != currentMachiScale)
                            settledAt = Math.Max(settledAt, machiScaleChangedAt + ScaleSettleTicks);

                        // Keep the previous scene while a drag is active. Apply the latest
                        // dimensions and reconstruction options at the same resource boundary.
                        if (settledAt > now) nextRebuild = settledAt;
                        else graphics.Resize(settings.Width, settings.Height, scene);
                    }
                    if (nextRebuild == long.MaxValue && graphics.CompleteWarmup(_warmup))
                    {
                        _warmup.ReleaseDeviceCache();
                        // A fresh device may need a synchronous probe. Read any changes that
                        // arrived during it before creating the selected reconstruction feature.
                        continue;
                    }
                    bool probeDisplay = settings.Hdr && (displayChecked == 0 || Environment.TickCount64 - displayChecked >= 500);
                    if (probeDisplay)
                    {
                        display = graphics.QueryDisplay(_hwnd);
                        displayChecked = Environment.TickCount64;
                    }
                    else if (!settings.Hdr) displayChecked = 0;
                    bool requested = settings.Hdr && display.HdrEnabled;
                    if (probeDisplay || previousRequest != requested)
                    {
                        hdr = graphics.SetHdr(requested);
                        previousRequest = requested;
                    }
                    Publish(!settings.Hdr ? HdrOutputMode.Disabled : hdr ? HdrOutputMode.Active : HdrOutputMode.Unavailable);
                    if (graphics.VerticalSyncEnabled != settings.VerticalSyncEnabled)
                    {
                        graphics.VerticalSyncEnabled = settings.VerticalSyncEnabled;
                        pacer.Reset();
                    }
                    if (!graphics.WaitForPresentationSlot(_wake, nextRebuild)) continue;

                    now = Stopwatch.GetTimestamp();
                    double elapsed = Stopwatch.GetElapsedTime(previous, now).TotalSeconds;
                    previous = now;
                    bool debugEnabled = _debug.Enabled;
                    graphics.CaptureTimings = debugEnabled;
                    long renderStarted = debugEnabled ? Stopwatch.GetTimestamp() : 0;
                    bool submitted = graphics.Render(elapsed, settings.WhiteNits, settings.PeakNits);
                    bool frameRendered = graphics.LastFrameRendered;
                    needsFramePoll = !frameRendered || settings.VerticalSyncEnabled && !submitted;
                    if (submitted) _diagnostics.RecordFrame(activeEffect?.Id, _analyzer.PublicationCount);
                    var reconstruction = graphics.Reconstruction;
                    if (debugEnabled && frameRendered)
                        _debug.Record(new RenderDebugFrame(true, submitted,
                            Math.Max(0, Stopwatch.GetElapsedTime(renderStarted).TotalMilliseconds
                                - graphics.LastPresentMilliseconds - graphics.LastGpuWaitMilliseconds),
                            graphics.LastPresentMilliseconds, graphics.LastGpuWaitMilliseconds, graphics.RenderSize,
                            reconstruction.Active, settings.Scene.DlssPreset, hdr, graphics.PresentAllowsTearing, settings.FramesPerSecond,
                            graphics.LastAntialiasMilliseconds, reconstruction.Machi == MachiRenderStatus.RayReconstruction,
                            graphics.VerticalSyncEnabled));
                    if (!graphics.ReconstructionDeferred && _lastReconstruction != reconstruction)
                    {
                        _lastReconstruction = reconstruction;
                        _publishReconstruction(reconstruction);
                    }
                }
                catch (Exception ex)
                {
                    PublishMachiStatus(MachiFrameStatus.Failed);
                    Publish(HdrOutputMode.Failed);
                    App.WriteCrashLog("GPU renderer", ex.Message, ex);
                    try { graphics?.Dispose(); }
                    catch (Exception cleanup) { App.WriteCrashLog("GPU recovery", cleanup.Message, cleanup); }
                    graphics = null;
                    // A retained warmup lease must not pin a removed device through recovery.
                    _warmup.ReleaseDeviceCache();
                    _lastReconstruction = null;
                    // Device recreation owns recovery. A settings change or shutdown wakes this backoff.
                    _wake.WaitOne(2000);
                    previous = Stopwatch.GetTimestamp();
                    pacer.Reset();
                    continue;
                }
                double fps = Model.FrameRateSettings.Normalize(settings.FramesPerSecond);
                // Bound polling for pending uploads or synchronized presents rejected by DXGI
                // even when the application's frame-rate limit is disabled.
                pacer.Wait(fps == 0 && needsFramePoll ? PendingFramePollRate : fps, nextRebuild);
            }
        }
        catch (Exception ex)
        {
            App.WriteCrashLog("GPU worker", ex.Message, ex);
            PublishMachiStatus(MachiFrameStatus.Failed);
            Publish(HdrOutputMode.Failed);
        }
        finally
        {
            ShaderCacheMaintenance.Rebuilt -= OnShaderCacheRebuilt;
            pacer?.Dispose();
            try { graphics?.Dispose(); }
            catch (Exception ex) { App.WriteCrashLog("GPU shutdown", ex.Message, ex); }
            // Configure/Stop are serialized with disposal of the wake handle.
            lock (_gate)
            {
                _stopping = true;
                _paused?.TrySetResult();
                _wake.Dispose();
            }
            _stopped.TrySetResult();
        }
    }
}
