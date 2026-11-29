using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Rendering;

internal readonly record struct GpuRenderSettings(int Width, int Height, bool Active, bool Hdr, float WhiteNits, float PeakNits,
    float FramesPerSecond, EffectDescriptor Effect, GpuSceneOptions Scene);

/// <summary>Owns the GPU host and active effect on one explicitly started worker.</summary>
internal sealed class GpuRenderer
{
    private readonly SpectrumAnalyzer _analyzer;
    private readonly RenderDebugStatistics _debug;
    private readonly nint _hwnd;
    private readonly Action<nint, int, int> _bind;
    private readonly Action<HdrOutputMode> _publish;
    private readonly Action<ReconstructionStatus> _publishReconstruction;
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
    private TaskCompletionSource? _paused;

    public GpuRenderer(SpectrumAnalyzer analyzer, nint hwnd, Action<nint, int, int> bind, Action<HdrOutputMode> publish, GpuRenderSettings settings,
        Action<ReconstructionStatus> publishReconstruction, RenderDebugStatistics debug,
        GpuShaderWarmup warmup, RenderDiagnostics diagnostics)
    {
        _analyzer = analyzer;
        _debug = debug;
        _hwnd = hwnd;
        _bind = bind;
        _publish = publish;
        _publishReconstruction = publishReconstruction;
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
                _scaleChangedAt = Environment.TickCount64;
            if (_settings.Scene.MachiQuality.RenderScalePercent != settings.Scene.MachiQuality.RenderScalePercent)
                _machiScaleChangedAt = Environment.TickCount64;
            if (_settings.Width != settings.Width || _settings.Height != settings.Height)
                _sizeChangedAt = Environment.TickCount64;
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

    private void Run()
    {
        GpuGraphics? graphics = null;
        GpuFramePacer? pacer = null;
        string? activeEffect = null;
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
                        Publish(HdrOutputMode.Starting);
                        _warmup.RequestRendererHandoff();
                        // Bind and submit the first scene before creating an SDK feature. Vendor contexts
                        // must also wait for warmup's device-wide NGX initialization/shutdown.
                        graphics = new GpuGraphics(_analyzer, _bind, settings.Width, settings.Height,
                            settings.Effect.CreateGpu!, settings.Scene, deferReconstruction: true);
                        activeEffect = settings.Effect.Id;
                        pacer.Reset();
                        previous = Stopwatch.GetTimestamp();
                        displayChecked = 0;
                        previousRequest = null;
                        // Construction and binding can span UI changes or a pause request.
                        continue;
                    }
                    bool reconstructionReady = graphics.LastFrameRendered && _warmup.IsReady;
                    if (reconstructionReady && graphics.CompleteWarmup(_warmup))
                    {
                        _warmup.ReleaseDeviceCache();
                        // A fresh device may need a synchronous probe. Read current resize, scale
                        // and pause state again before rebuilding resources for the selected mode.
                        continue;
                    }
                    // Keep rendering while a slider is moving; only the latest scale is applied.
                    var scene = Environment.TickCount64 - scaleChangedAt < 150
                        ? settings.Scene with { RenderScalePercent = graphics.RenderScalePercent }
                        : settings.Scene;
                    if (activeEffect == settings.Effect.Id && graphics.MachiRenderScalePercent > 0 &&
                        scene.MachiQuality.RenderScalePercent > 0 && Environment.TickCount64 - machiScaleChangedAt < 150)
                    {
                        scene = scene with
                        {
                            MachiQuality = scene.MachiQuality with { RenderScalePercent = graphics.MachiRenderScalePercent }
                        };
                    }
                    bool resizing = Environment.TickCount64 - sizeChangedAt < 180;
                    // XAML scales the existing surface during a drag. Rebuild once dimensions settle,
                    // applying pending SR options in the same resource transaction.
                    graphics.Resize(resizing ? graphics.Width : settings.Width,
                        resizing ? graphics.Height : settings.Height, scene);
                    if (activeEffect != settings.Effect.Id)
                    {
                        graphics.ChangeEffect(settings.Effect.CreateGpu!);
                        activeEffect = settings.Effect.Id;
                    }
                    bool probeDisplay = Environment.TickCount64 - displayChecked >= 500;
                    if (probeDisplay)
                    {
                        display = graphics.QueryDisplay(_hwnd);
                        displayChecked = Environment.TickCount64;
                    }
                    bool requested = settings.Hdr && display.HdrEnabled;
                    if (probeDisplay || previousRequest != requested)
                    {
                        hdr = graphics.SetHdr(requested);
                        previousRequest = requested;
                    }
                    Publish(!settings.Hdr ? HdrOutputMode.Disabled : hdr ? HdrOutputMode.Active : HdrOutputMode.Unavailable);
                    long now = Stopwatch.GetTimestamp();
                    double elapsed = Stopwatch.GetElapsedTime(previous, now).TotalSeconds;
                    previous = now;
                    bool debugEnabled = _debug.Enabled;
                    graphics.CaptureTimings = debugEnabled;
                    long renderStarted = debugEnabled ? Stopwatch.GetTimestamp() : 0;
                    bool submitted = graphics.Render(elapsed, settings.WhiteNits, settings.PeakNits);
                    if (submitted) _diagnostics.RecordFrame(activeEffect, _analyzer.PublicationCount);
                    if (debugEnabled && graphics.LastFrameRendered)
                        _debug.Record(new RenderDebugFrame(true, submitted,
                            Math.Max(0, Stopwatch.GetElapsedTime(renderStarted).TotalMilliseconds
                                - graphics.LastPresentMilliseconds - graphics.LastGpuWaitMilliseconds),
                            graphics.LastPresentMilliseconds, graphics.LastGpuWaitMilliseconds, graphics.RenderSize,
                            graphics.Reconstruction.Active, settings.Scene.DlssPreset, hdr, graphics.AllowsTearing, settings.FramesPerSecond,
                            graphics.LastAntialiasMilliseconds));
                    if (reconstructionReady && _lastReconstruction != graphics.Reconstruction)
                    {
                        _lastReconstruction = graphics.Reconstruction;
                        _publishReconstruction(graphics.Reconstruction);
                    }
                }
                catch (Exception ex)
                {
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
                pacer.Wait(fps);
            }
        }
        catch (Exception ex)
        {
            App.WriteCrashLog("GPU worker", ex.Message, ex);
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
