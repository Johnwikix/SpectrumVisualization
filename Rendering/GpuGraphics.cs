using WinExSpectrumTest.Service;
using ComputeSharp;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Rendering;

/// <summary>
/// All methods run on one render thread. Buffered effects overlap scene work with ordered
/// reconstruction on a separate queue. A frame slot is reused only after its final consumer.
/// </summary>
internal sealed unsafe partial class GpuGraphics : IDisposable
{
    private const Format OutputFormat = Format.R10G10B10A2_UNorm;
    private readonly Action<nint, int, int> _bind;
    private readonly Action<MachiFrameStatus>? _publishMachiFrameStatus;
    private GraphicsDevice _compute = null!;
    private GpuDeviceLease? _deviceLease;
    private ID3D12Device _device = null!;
    private ID3D12CommandQueue _queue = null!;
    private ID3D12CommandAllocator _allocator = null!;
    private ID3D12GraphicsCommandList _commands = null!;
    private readonly ID3D12CommandList[] _submission = new ID3D12CommandList[1];
    private ID3D12Fence _fence = null!;
    private readonly AutoResetEvent _gpuDone = new(false);
    private ulong _fenceValue;
    private IDXGISwapChain3 _swapChain = null!;
    private IDXGIFactory6 _factory = null!;
    private ID3D12DescriptorHeap _rtvs = null!;
    private ID3D12DescriptorHeap _srvs = null!;
    private int _rtvStride;
    private int _srvStride;
    private readonly ID3D12Resource?[] _backBuffers = new ID3D12Resource?[2];
    private ID3D12Resource? _primaryScene;
    private ID3D12Resource? _scene => _frameIndex == 0 ? _primaryScene : _secondScene;
    private ID3D12Resource? _antialias;
    private ID3D12Resource? _reconstructed;
    private TemporalReconstruction? _temporal;
    private SmaaPass? _smaaPass;
    private SmaaPass? _smaa => _activeMode == ReconstructionMode.Smaa ? _smaaPass : null;
    private ReconstructionMode _activeMode;
    private uint _capabilities;
    private bool _unsupportedScale;
    private Func<IGpuVisualizerEffect> _effectFactory;
    private readonly bool _hardwareRaytracing;
    private readonly uint _adapterVendorId;
    private bool _stageOwnsReconstruction;
    private MachiDenoisingMode _machiDenoising;
    private ReconstructionMode _machiRequestedMode;
    private GpuRenderSize _machiRenderSize;
    private bool StageOwnsReconstruction => _effect is IMachiRenderEffect { UsesMachiReconstruction: true };
    internal ReconstructionStatus Reconstruction
    {
        get
        {
            var machi = _effect as IMachiRenderEffect;
            var machiStatus = machi?.MachiStatus ?? MachiRenderStatus.Idle;
            if (!_stageOwnsReconstruction || machi == null)
                return new(_capabilities, _options.Mode, _activeMode, _unsupportedScale, _hardwareRaytracing, machiStatus);
            var active = machiStatus == MachiRenderStatus.RayReconstruction ? ReconstructionMode.Off
                : machi.MachiSuperResolution >= ReconstructionMode.XeSS ? machi.MachiSuperResolution : _activeMode;
            return new(_capabilities, _machiRequestedMode, active, machi.MachiUnsupportedScale, _hardwareRaytracing, machiStatus);
        }
    }
    private ColorOutputPipelines _pipelines = null!;
    private IGpuVisualizerEffect _effect = null!;
    private readonly SpectrumAnalyzer _analyzer;
    private GpuSceneOptions _options;
    private GpuRenderSize _size;
    private bool _attached;
    private bool _hasPresentedEffectFrame;
    private bool _hdr;
    private bool _disposed;
    private bool _resized;
    private readonly bool _deferReconstructionByEffect;
    private bool _reconstructionDeferred;
    private bool _reconstructionDirty;
    private bool _capabilitiesKnown;
    public int Width { get; private set; }
    public int Height { get; private set; }
    internal GpuSceneOptions SceneOptions => _options;
    internal bool ReconstructionDeferred => _reconstructionDeferred;
    internal GpuRenderSize RenderSize => _stageOwnsReconstruction &&
        _effect is IMachiRenderEffect { MachiStatus: not MachiRenderStatus.Idle and not MachiRenderStatus.Unavailable }
        ? _machiRenderSize : _size;
    private bool _captureTimings;
    internal bool CaptureTimings
    {
        get => _captureTimings;
        set
        {
            if (_captureTimings == value) return;
            _captureTimings = value;
            _aaAcceptPending = false;
            LastAntialiasMilliseconds = null;
            if (value) _aaNextSampleAt = 0;
        }
    }
    internal bool LastFrameRendered { get; private set; }
    internal double LastPresentMilliseconds { get; private set; }
    internal double LastGpuWaitMilliseconds { get; private set; }

    public GpuGraphics(SpectrumAnalyzer analyzer, Action<nint, int, int> bind, int width, int height,
        Func<IGpuVisualizerEffect> factory, GpuSceneOptions options, bool requestTearing = true,
        bool deferReconstruction = false, Action<MachiFrameStatus>? publishMachiFrameStatus = null)
    {
        _bind = bind;
        _publishMachiFrameStatus = publishMachiFrameStatus;
        _analyzer = analyzer;
        _options = options;
        _effectFactory = factory;
        _deferReconstructionByEffect = _reconstructionDeferred = deferReconstruction;
        try
        {
            _deviceLease = GpuDeviceLease.Acquire();
            _compute = _deviceLease.Device;
            _device = _deviceLease.OpenNativeDevice();
            _factory = DXGI.CreateDXGIFactory2<IDXGIFactory6>(false);
            _effect = factory();
            _hardwareRaytracing = SupportsHardwareRaytracing(_device, _factory, out _adapterVendorId);
            // Effects can start independent work while the host creates its presentation resources.
            InitializeEffect(_effect, width, height, options);
            _queue = _device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));
            _allocator = _device.CreateCommandAllocator(CommandListType.Direct);
            _commands = _device.CreateCommandList<ID3D12GraphicsCommandList>(0, CommandListType.Direct, _allocator, null);
            _maintenanceCommands = _commands;
            _commands.Close();
            _submission[0] = _commands;
            _fence = _device.CreateFence(0, FenceFlags.None);
            _rtvs = _device.CreateDescriptorHeap(new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, 6));
            _srvs = _device.CreateDescriptorHeap(new DescriptorHeapDescription(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 3, DescriptorHeapFlags.ShaderVisible));
            _rtvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);
            _srvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
            _pipelines = new ColorOutputPipelines(_device);
            if (!_reconstructionDeferred) _capabilities = _deviceLease.GetReconstructionCapabilities(_device);
            CreatePresentationSwapChain(width, height, requestTearing);
            CreateBackBufferViews(width, height);
            CreateSceneResources(_options);
        }
        catch (global::System.Exception caughtException)
        {
            AppLog.Caught(caughtException);
            Dispose();
            throw;
        }
    }

    private static bool SupportsHardwareRaytracing(ID3D12Device device, IDXGIFactory6 factory, out uint adapterVendorId)
    {
        adapterVendorId = 0;
        var options = device.CheckFeatureSupport<FeatureDataD3D12Options5>(Vortice.Direct3D12.Feature.Options5);
        if (options.RaytracingTier < RaytracingTier.Tier1_0 ||
            device.CheckHighestShaderModel(ShaderModel.Model6_3) < ShaderModel.Model6_3)
            return false;

        using var adapter = factory.EnumAdapterByLuid<IDXGIAdapter1>(
            System.Runtime.CompilerServices.Unsafe.BitCast<long, Vortice.Luid>(device.AdapterLuid));
        var description = adapter.Description1;
        adapterVendorId = description.VendorId;
        return (description.Flags & AdapterFlags.Software) == 0;
    }

    public void Resize(int width, int height) => Resize(width, height, _options);

    internal void Resize(int width, int height, GpuSceneOptions options)
    {
        if (width == Width && height == Height)
        {
            Configure(options);
            return;
        }
        WaitForGpu();
        ResizeBackBuffers(width, height);
        CreateSceneResources(options);
        _options = options;
    }

    private void ResizeBackBuffers(int width, int height)
    {
        ReleaseBackBuffers();
        // Release every application reference before ResizeBuffers; each resize is followed by a present.
        _swapChain.ResizeBuffers(2, (uint)width, (uint)height, OutputFormat, _swapChainFlags).CheckError();
        var actual = _swapChain.Description1;
        if (actual.Width != width || actual.Height != height)
            throw new InvalidOperationException("The swap chain did not apply its requested size.");
        CreateBackBufferViews(width, height);
        _swapChain.SetColorSpace1(_hdr ? ColorSpaceType.RgbFullG2084NoneP2020 : ColorSpaceType.RgbFullG22NoneP709);
        // Keep the previous composed image until Render submits a complete replacement.
        // Presenting a black clear here caused a flash on every resize event.
        _resized = true;
        _hasPresentedEffectFrame = false;
    }

    private void CreateBackBufferViews(int width, int height)
    {
        Width = width;
        Height = height;
        for (int i = 0; i < 2; i++)
        {
            _backBuffers[i] = _swapChain.GetBuffer<ID3D12Resource>((uint)i);
            _device.CreateRenderTargetView(_backBuffers[i]!, null, Rtv(i));
        }
    }

    public void Configure(GpuSceneOptions options)
    {
        if (_options == options && !_reconstructionDirty) return;
        if (_reconstructionDirty || _options.RenderScalePercent != options.RenderScalePercent || _options.Mode != options.Mode ||
            _options.PixelsPerDip != options.PixelsPerDip || (options.Mode == ReconstructionMode.Dlss && _options.DlssPreset != options.DlssPreset) ||
            (_stageOwnsReconstruction &&
                (_reconstructionDeferred && _options.RequestsMachiSuperResolution != options.RequestsMachiSuperResolution ||
                 _options.ForMachi(_adapterVendorId, _capabilities) != options.ForMachi(_adapterVendorId, _capabilities))))
        {
            WaitForGpu();
            CreateSceneResources(options);
        }
        else if (_options.Detail != options.Detail && _effect is IBufferedGpuEffect)
        {
            WaitForGpu();
            ConfigurePipeline(options.Detail);
            _size = _size with { BottomInsetPixels = options.BottomInsetPixels };
            _effect.Resize(_size);
        }
        else if (_options.BottomInsetPixels != options.BottomInsetPixels)
        {
            _size = _size with { BottomInsetPixels = options.BottomInsetPixels };
            if (_effect is IBottomInsetAwareGpuEffect insetAware)
                insetAware.SetBottomInsetPixels(options.BottomInsetPixels);
        }
        ResetHistory();
        _options = options;
    }

    /// <summary>Returns true when vendor initialization becomes available on the live worker.</summary>
    internal bool CompleteWarmup(GpuShaderWarmup warmup)
    {
        // A DXR scene can start with its selected reconstruction. Keep spatial-first startup for the other effects.
        if (!_reconstructionDeferred || !warmup.IsReady || (!_hasPresentedEffectFrame && !StageOwnsReconstruction)) return false;
        if (!_capabilitiesKnown)
        {
            _capabilities = _deviceLease!.GetReconstructionCapabilities(_device);
            _capabilitiesKnown = true;
        }
        _reconstructionDeferred = false;
        _reconstructionDirty = _effect is IMachiRenderEffect { WaitingForMachiVendorInitialization: true } ||
            !_stageOwnsReconstruction && _options.Mode >= ReconstructionMode.XeSS &&
            (_capabilities & (1u << (int)_options.Mode)) != 0;
        return true;
    }

    public void ChangeEffect(Func<IGpuVisualizerEffect> factory)
        => ChangeEffect(factory, Width, Height, _options);

    internal void ChangeEffect(Func<IGpuVisualizerEffect> factory, int width, int height, GpuSceneOptions options)
    {
        WaitForGpu();
        var previous = _effect;
        bool wasDeferred = _reconstructionDeferred;
        int previousWidth = Width, previousHeight = Height;
        var candidate = factory();
        try
        {
            _reconstructionDeferred = _deferReconstructionByEffect;
            InitializeEffect(candidate, width, height, options);
            _effect = candidate;
            if (width != Width || height != Height) ResizeBackBuffers(width, height);
            CreateSceneResources(options);
        }
        catch
        {
            DisposeResource(candidate);
            _reconstructionDeferred = wasDeferred;
            if (_effect == candidate)
            {
                _effect = previous;
                if (Width != previousWidth || Height != previousHeight) ResizeBackBuffers(previousWidth, previousHeight);
                CreateSceneResources(_options);
                ResetHistory();
            }
            throw;
        }
        _hasPresentedEffectFrame = false;
        _options = options;
        _effectFactory = factory;
        DisposeResource(previous);
        ResetHistory();
    }

    private void InitializeEffect(IGpuVisualizerEffect effect, int width, int height, GpuSceneOptions options)
        => effect.Initialize(new GpuEffectServices(_compute, _device, _analyzer, _hardwareRaytracing)
        {
            InitialSize = CreateRenderSize(width, height, options),
            InitialDetail = options.Detail,
            PublishMachiFrameStatus = _publishMachiFrameStatus
        });

    private static GpuRenderSize CreateRenderSize(int width, int height, GpuSceneOptions options)
        => GpuRenderSize.Create(width, height, options.RenderScalePercent) with
        {
            PixelsPerDip = options.PixelsPerDip,
            BottomInsetPixels = options.BottomInsetPixels
        };

    private void CreateSceneResources(GpuSceneOptions options)
        => CreateSceneResources(options, CreateRenderSize(Width, Height, options));

    private void CreateSceneResources(GpuSceneOptions options, GpuRenderSize size)
    {
        _aaAcceptPending = false;
        _frameIndex = 0;
        _nextFrameIndex = 0;
        _reconstructionDirty = false;
        _stageOwnsReconstruction = StageOwnsReconstruction;
        _activeMode = options.Mode;
        if (_stageOwnsReconstruction && _effect is IMachiRenderEffect machi)
        {
            var quality = options.ForMachi(_adapterVendorId, _capabilities);
            _machiRequestedMode = quality.Mode;
            _machiDenoising = machi.RequestedMachiDenoising;
            _machiRenderSize = GpuRenderSize.Create(Width, Height, quality.RenderScalePercent) with
            {
                PixelsPerDip = options.PixelsPerDip,
                BottomInsetPixels = options.BottomInsetPixels
            };
            var stageMode = !_reconstructionDeferred && (_capabilities & (1u << (int)quality.Mode)) != 0
                ? quality.Mode : ReconstructionMode.Off;
            bool waitForVendor = _reconstructionDeferred &&
                (_machiDenoising == MachiDenoisingMode.RayReconstruction || options.RequestsMachiSuperResolution);
            machi.ConfigureMachi(_machiRenderSize, stageMode, quality.DlssPreset, _machiDenoising, waitForVendor);
            size = new GpuRenderSize(Width, Height, Width, Height) with
            {
                PixelsPerDip = options.PixelsPerDip,
                BottomInsetPixels = options.BottomInsetPixels
            };
            _activeMode = quality.Mode >= ReconstructionMode.XeSS ? ReconstructionMode.Fxaa : quality.Mode;
        }
        else if (_effect is IMachiRenderEffect inactiveMachi)
        {
            inactiveMachi.ConfigureMachi(default, ReconstructionMode.Off, options.DlssPreset, inactiveMachi.RequestedMachiDenoising);
        }
        _unsupportedScale = false;
        ConfigureTemporal(options.DlssPreset, in size);
        if (_activeMode >= ReconstructionMode.XeSS && _temporal == null) _activeMode = ReconstructionMode.Fxaa;

        _pipelines.Prepare(_activeMode);
        SetColorTexture(ref _primaryScene, true, size.Width, size.Height);
        SetColorTexture(ref _secondScene, PipelineEnabled, size.Width, size.Height);
        SetColorTexture(ref _antialias, _activeMode is ReconstructionMode.Fxaa or ReconstructionMode.Smaa, Width, Height);
        SetColorTexture(ref _reconstructed, _temporal != null, Width, Height,
            ResourceFlags.AllowUnorderedAccess | ResourceFlags.AllowRenderTarget);
        if (_activeMode == ReconstructionMode.Smaa)
        {
            if (_smaaPass == null)
            {
                BeginCommands();
                try { _smaaPass = new SmaaPass(_device, _commands); }
                catch
                {
                    _commands.Close();
                    throw;
                }
                Submit();
                WaitForGpu();
                _smaaPass.ReleaseUploads();
            }
            _smaaPass.Resize(_antialias!, Width, Height);
        }
        else _smaaPass?.ReleaseSizeResources();

        if (_effect is ITemporalGpuEffect temporal) temporal.ConfigureTemporal(_temporal != null);
        ConfigurePipeline(options.Detail);
        _effect.Resize(size);
        _size = size;
        _device.CreateRenderTargetView(_scene, null, Rtv(2));
        if (_secondScene != null) _device.CreateRenderTargetView(_secondScene, null, Rtv(5));
        _device.CreateShaderResourceView(_scene, null, _srvs.GetCPUDescriptorHandleForHeapStart());
        if (_antialias != null)
        {
            _device.CreateRenderTargetView(_antialias, null, Rtv(3));
            _device.CreateShaderResourceView(_smaa?.Output ?? _antialias, null, _srvs.GetCPUDescriptorHandleForHeapStart() + _srvStride);
        }
        if (_reconstructed != null)
        {
            _device.CreateRenderTargetView(_reconstructed, null, Rtv(4));
            _device.CreateShaderResourceView(_reconstructed, null, _srvs.GetCPUDescriptorHandleForHeapStart() + 2 * _srvStride);
        }
    }

    private void ConfigureTemporal(string preset, in GpuRenderSize size)
    {
        bool supported = !_reconstructionDeferred && _activeMode >= ReconstructionMode.XeSS && _effect is ITemporalGpuEffect &&
            (_capabilities & (1u << (int)_activeMode)) != 0;
        if (supported && _temporal?.TryReconfigure(_activeMode, preset, size) == true) return;

        DisposeResource(_temporal);
        _temporal = null;
        if (!supported) return;

        // XeSS and FSR initialize without the render queue. DLSS records its own
        // feature initialization and must complete it before the first evaluation.
        bool recordsInitialization = _activeMode == ReconstructionMode.Dlss;
        if (recordsInitialization) BeginCommands();
        try
        {
            _temporal = TemporalReconstruction.Create(_device, recordsInitialization ? _commands : null, _activeMode, preset, size);
        }
        catch (Exception ex)
        {
            // Discard a partially recorded SDK initialization.
            if (recordsInitialization) _commands.Close();
            _unsupportedScale = ex is ReconstructionSizeException;
            if (!_unsupportedScale)
            {
                _capabilities &= ~(1u << (int)_activeMode);
                App.WriteCrashLog("Reconstruction initialization", ex.Message, ex);
            }
        }
        if (recordsInitialization && _temporal != null)
        {
            Submit();
            WaitForGpu(SignalGpu());
        }
    }

    private void SetColorTexture(ref ID3D12Resource? texture, bool needed, int width, int height,
        ResourceFlags flags = ResourceFlags.AllowRenderTarget)
    {
        if (texture != null)
        {
            var current = texture.Description;
            if (needed && current.Width == (ulong)width && current.Height == (uint)height) return;
            DisposeResource(texture);
            texture = null;
        }
        if (needed)
            texture = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
                ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)width, (uint)height, 1, 1, 1, 0, flags),
                ResourceStates.PixelShaderResource);
    }

    public bool SetHdr(bool requested)
    {
        if (_hdr == requested) return _hdr;
        WaitForGpu();
        try
        {
            _swapChain.SetColorSpace1(requested ? ColorSpaceType.RgbFullG2084NoneP2020 : ColorSpaceType.RgbFullG22NoneP709);
        }
        catch (global::System.Exception caughtException4) when (requested) { AppLog.Caught(caughtException4); return _hdr; }
        _hdr = requested;
        return _hdr;
    }

    public DisplayOutput QueryDisplay(nint hwnd)
    {
        if (!GetWindowRect(hwnd, out NativeRect bounds)) return default;
        if (!_factory.IsCurrent)
        {
            _factory.Dispose();
            _factory = DXGI.CreateDXGIFactory2<IDXGIFactory6>(false);
        }
        long bestArea = 0;
        DisplayOutput found = default;
        for (uint ai = 0; _factory.EnumAdapters1(ai, out var adapter).Success; ai++)
        {
            using (adapter)
            for (uint oi = 0; adapter.EnumOutputs(oi, out var output).Success; oi++)
            {
                using (output)
                using (var output6 = output.QueryInterfaceOrNull<IDXGIOutput6>())
                {
                    if (output6 == null) continue;
                    var info = output6.Description1;
                    var r = info.DesktopCoordinates;
                    long area = (long)Math.Max(0, Math.Min(bounds.Right, r.Right) - Math.Max(bounds.Left, r.Left))
                        * Math.Max(0, Math.Min(bounds.Bottom, r.Bottom) - Math.Max(bounds.Top, r.Top));
                    if (area <= bestArea) continue;
                    bestArea = area;
                    found = new DisplayOutput(info.ColorSpace == ColorSpaceType.RgbFullG2084NoneP2020, info.MaxLuminance);
                }
            }
        }
        return found;
    }

    public bool Render(double elapsed, float white, float peak)
    {
        LastFrameRendered = false;
        LastPresentMilliseconds = 0;
        LastGpuWaitMilliseconds = 0;
        _effect.SetHdrOutput(_hdr);
        bool ownsReconstruction = StageOwnsReconstruction;
        if (_reconstructionDirty || _stageOwnsReconstruction != ownsReconstruction ||
            (ownsReconstruction && _effect is IMachiRenderEffect stage && _machiDenoising != stage.RequestedMachiDenoising))
        {
            WaitForGpu();
            CreateSceneResources(_options);
            ResetHistory();
        }
        BeginAntialiasTimingFrame();
        if (_effect is ITemporalGpuEffect { ResetHistoryRequested: true }) _temporal?.Reset();
        if (PipelineEnabled) return RenderPipelined(elapsed, white, peak);
        TemporalFrame frame = _temporal?.BeginFrame(elapsed) ?? default;
        if (_effect is ITemporalGpuEffect temporalEffect) temporalEffect.SetTemporalFrame(frame);
        _effect.PrepareFrame(elapsed, _options.Detail);
        BeginCommands();
        Transition(_scene!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        if (_aaMeasureFrame && _stageOwnsReconstruction && _effect is IMachiRenderEffect timedMachi)
            timedMachi.RecordScene(_commands, Rtv(2), new(_aaQueries));
        else
            _effect.RecordScene(_commands, Rtv(2));
        Transition(_scene!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        if (!_effect.CanPresentFrame)
        {
            // Glyph and image staging reuse their buffers only after these commands complete.
            Submit();
            WaitForGpu(SignalGpu());
            return false;
        }
        if (_temporal != null && !RecordReconstruction(in frame, elapsed)) return false;
        return ComposeAndPresent(white, peak);
    }

    private bool RecordReconstruction(in TemporalFrame frame, double elapsed)
    {
        Transition(_scene!, ResourceStates.PixelShaderResource, ResourceStates.NonPixelShaderResource);
        Transition(_reconstructed!, ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
        BeginAntialiasTiming();
        try { _temporal!.Record(_commands, _scene!, (ITemporalGpuEffect)_effect, _reconstructed!, frame, elapsed); }
        catch (Exception ex)
        {
            _commands.Close();
            App.WriteCrashLog("Reconstruction dispatch", ex.Message, ex);
            _capabilities &= ~(1u << (int)_activeMode);
            // Older slots and a scene submitted before the SDK call may still own effect resources.
            WaitForGpu();
            DisposeResource(_temporal);
            _temporal = null;
            DisposeResource(_effect);
            _effect = _effectFactory();
            _hasPresentedEffectFrame = false;
            _reconstructionDeferred = _deferReconstructionByEffect;
            InitializeEffect(_effect, Width, Height, _options);
            CreateSceneResources(_options);
            return false;
        }
        EndAntialiasTiming();
        Transition(_reconstructed!, ResourceStates.UnorderedAccess, ResourceStates.RenderTarget);
        ((ITemporalGpuEffect)_effect).RecordOverlay(_commands, Rtv(4));
        Transition(_reconstructed!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        Transition(_scene!, ResourceStates.NonPixelShaderResource, ResourceStates.PixelShaderResource);
        return true;
    }

    internal void ResetHistory()
    {
        _temporal?.Reset();
        if (_effect is IMachiRenderEffect machi) machi.ResetMachiHistory();
    }

    private bool ComposeAndPresent(float white, float peak)
    {
        RecordComposition(white, peak);
        Submit();
        ulong rendered = SignalGpu();
        CommitAntialiasTiming(rendered);
        bool presented = PresentFrame();
        long started = CaptureTimings ? Stopwatch.GetTimestamp() : 0;
        WaitForGpu(rendered);
        if (CaptureTimings) LastGpuWaitMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        if (presented && _effect is IMachiRenderEffect machi) machi.MachiFramePresented();
        return presented;
    }

    private void RecordComposition(float white, float peak)
    {
        bool spatial = _antialias != null && (!_stageOwnsReconstruction ||
            _effect is IMachiRenderEffect { MachiStatus: not MachiRenderStatus.RayReconstruction, MachiSuperResolution: < ReconstructionMode.XeSS });
        if (spatial) BeginAntialiasTiming();
        _commands.SetDescriptorHeaps(_srvs);
        _commands.SetGraphicsRootSignature(_pipelines.Root);
        _commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _commands.RSSetViewport(0, 0, Width, Height, 0, 1);
        _commands.RSSetScissorRect(Width, Height);
        var sceneSrv = _srvs.GetGPUDescriptorHandleForHeapStart() + (_temporal != null ? 2 * _srvStride : 0);
        _commands.SetGraphicsRootDescriptorTable(0, sceneSrv);
        bool machiPeak = _hdr && _effect is IMachiRenderEffect { HasMachiNeonPeak: true };
        float highlightMode = _effect.UsesSceneHighlights ? 1 : 0;
        if (machiPeak) highlightMode = 2;
        else if (_hdr && _effect.UsesContinuousHdrHighlights) highlightMode = 3;
        float* constants = stackalloc float[6] { _hdr ? 1 : 0, white, peak, highlightMode,
            1f / Width, 1f / Height };
        _commands.SetGraphicsRoot32BitConstants(1, 6, constants, 0);
        if (spatial)
        {
            Transition(_antialias!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            _commands.OMSetRenderTargets(Rtv(3), null);
            _commands.SetPipelineState(_pipelines.PrepareAntialias);
            _commands.DrawInstanced(3, 1, 0, 0);
            Transition(_antialias!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
            if (_smaa != null)
            {
                _smaa.Record(_commands, _hdr ? MathF.Sqrt(white / peak) : 1);
                EndAntialiasTiming();
                _commands.SetDescriptorHeaps(_srvs);
                _commands.SetGraphicsRootSignature(_pipelines.Root);
                _commands.SetGraphicsRoot32BitConstants(1, 6, constants, 0);
            }
            _commands.SetGraphicsRootDescriptorTable(0, _srvs.GetGPUDescriptorHandleForHeapStart() + _srvStride);
        }
        _commands.SetGraphicsRootDescriptorTable(2, sceneSrv);
        int buffer = (int)_swapChain.CurrentBackBufferIndex;
        Transition(_backBuffers[buffer]!, ResourceStates.Common, ResourceStates.RenderTarget);
        _commands.OMSetRenderTargets(Rtv(buffer), null);
        _commands.SetPipelineState(spatial ? _smaa != null ? _pipelines.PreparedOutput : _pipelines.AntialiasOutput : _pipelines.Output);
        _commands.DrawInstanced(3, 1, 0, 0);
        // FXAA is fused with color encoding in AntialiasOutput; report that whole pass.
        if (spatial && _activeMode == ReconstructionMode.Fxaa) EndAntialiasTiming();
        Transition(_backBuffers[buffer]!, ResourceStates.RenderTarget, ResourceStates.Common);
        ResolveAntialiasTiming();
    }

    private bool PresentFrame()
    {
        long started = CaptureTimings ? Stopwatch.GetTimestamp() : 0;
        var result = _swapChain.Present(PresentationSyncInterval, PresentationFlags(nonblocking: true));
        _presentationSlotReserved = false;
        if (CaptureTimings) LastPresentMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        bool submitted = result.Code != (int)Vortice.DXGI.ResultCode.WasStillDrawing;
        if (submitted) result.CheckError();
        LastFrameRendered = true;
        if (submitted && (!_attached || _resized))
        {
            // The first bind and each resize publish the dimensions of a complete scene.
            _bind(_swapChain.NativePointer, Width, Height);
            _attached = true;
            _resized = false;
        }
        if (submitted) _hasPresentedEffectFrame = true;
        return submitted;
    }

    private CpuDescriptorHandle Rtv(int index) => _rtvs.GetCPUDescriptorHandleForHeapStart() +
        (index == 2 && _frameIndex == 1 ? 5 : index) * _rtvStride;
    private void Transition(ID3D12Resource resource, ResourceStates before, ResourceStates after)
        => _commands.ResourceBarrierTransition(resource, before, after, uint.MaxValue, ResourceBarrierFlags.None);
    private void BeginCommands()
    {
        // Maintenance/readback lists have a single allocator and may access any frame slot.
        if (_sceneFence != null) WaitForFence(_sceneFence, _sceneFenceValue);
        WaitForGpu(_fenceValue);
        _commands = _maintenanceCommands;
        _allocator.Reset();
        _commands.Reset(_allocator, null);
    }
    private void Submit()
    {
        _commands.Close();
        _submission[0] = _commands;
        _queue.ExecuteCommandLists(_submission);
    }
    private ulong SignalGpu()
    {
        ulong value = ++_fenceValue;
        _queue.Signal(_fence, value).CheckError();
        return value;
    }
    private void WaitForGpu()
    {
        ulong post = SignalGpu();
        if (_sceneFence != null)
        {
            ulong scene = ++_sceneFenceValue;
            _sceneQueue!.Signal(_sceneFence, scene).CheckError();
            WaitForFence(_sceneFence, scene);
        }
        WaitForGpu(post);
    }
    private void WaitForGpu(ulong value)
        => WaitForFence(_fence, value);

    private void WaitForFence(ID3D12Fence fence, ulong value)
    {
        if (fence.CompletedValue >= value)
        {
            _device.DeviceRemovedReason.CheckError();
            return;
        }
        fence.SetEventOnCompletion(value, _gpuDone.SafeWaitHandle.DangerousGetHandle()).CheckError();
        while (fence.CompletedValue < value)
        {
            if (!_gpuDone.WaitOne(100)) _device.DeviceRemovedReason.CheckError();
        }
        _device.DeviceRemovedReason.CheckError();
    }

    private void ReleaseBackBuffers()
    {
        for (int i = 0; i < 2; i++)
        {
            DisposeResource(_backBuffers[i]);
            _backBuffers[i] = null;
        }
    }

    private void ReleaseSizeResources()
    {
        ReleaseBackBuffers();
        DisposeResource(_antialias);
        _antialias = null;
        DisposeResource(_temporal);
        _temporal = null;
        DisposeResource(_reconstructed);
        _reconstructed = null;
        DisposeResource(_smaaPass);
        _smaaPass = null;
        DisposeResource(_primaryScene);
        _primaryScene = null;
        DisposeResource(_secondScene);
        _secondScene = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_attached)
        {
            try { _bind(0, Width, Height); } // UI-thread acknowledgement, while the UI remains free to dispatch.
            catch (Exception ex) { App.WriteCrashLog("GPU detach", ex.Message, ex); }
            _attached = false;
        }
        try
        {
            if (_fence != null) WaitForGpu();
        }
        catch (Exception ex) { App.WriteCrashLog("GPU drain", ex.Message, ex); }
        ReleaseSizeResources();
        DisposeAntialiasTiming();
        DisposeResource(_effect);
        DisposeResource(_pipelines);
        DisposePipeline();
        DisposeResource(_maintenanceCommands);
        DisposeResource(_allocator);
        DisposeResource(_rtvs);
        DisposeResource(_srvs);
        DisposeResource(_swapChain);
        DisposeResource(_frameLatencyHandle);
        DisposeResource(_factory);
        DisposeResource(_fence);
        DisposeResource(_queue);
        DisposeResource(_device);
        DisposeResource(_deviceLease);
        _gpuDone.Dispose();
    }

    internal static void DisposeResource(IDisposable? resource)
    {
        try { resource?.Dispose(); }
        catch (Exception ex) { App.WriteCrashLog("GPU resource disposal", ex.Message, ex); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hwnd, out NativeRect bounds);
}

internal readonly record struct DisplayOutput(bool HdrEnabled, float PeakNits);

/// <summary>Configures scene resolution, postprocessing and effect-specific detail at a frame boundary.</summary>
internal readonly record struct GpuSceneOptions(int RenderScalePercent, ReconstructionMode Mode, int Detail, string DlssPreset = "k")
{
    internal float PixelsPerDip { get; init; } = 1;
    internal int BottomInsetPixels { get; init; }
    internal GpuQualitySettings MachiQuality { get; init; }
    internal bool RequestsMachiSuperResolution => MachiQuality.RenderScalePercent > 0
        ? MachiQuality.IsTemporal : Mode >= ReconstructionMode.XeSS;
    internal GpuSceneOptions(int scale, bool antialias, int detail) : this(scale, antialias ? ReconstructionMode.Fxaa : ReconstructionMode.Off, detail) { }

    internal GpuSceneOptions ForMachi(uint vendorId, uint capabilities)
    {
        if (MachiQuality.RenderScalePercent <= 0) return new(RenderScalePercent, Mode, Detail, DlssPreset);
        if (MachiQuality.AntiAliasing != GpuQualitySettings.AutoSuperResolution) return FromQuality(MachiQuality, Detail);

        const uint intelVendorId = 0x8086;
        const uint dlss = 1u << (int)ReconstructionMode.Dlss;
        const uint fsr = 1u << (int)ReconstructionMode.Fsr;
        const uint xess = 1u << (int)ReconstructionMode.XeSS;
        // The SDK reports DLSS support only on compatible NVIDIA adapters.
        var mode = (capabilities & dlss) != 0 ? ReconstructionMode.Dlss
            : vendorId == intelVendorId && (capabilities & xess) != 0 ? ReconstructionMode.XeSS
            : (capabilities & fsr) != 0 ? ReconstructionMode.Fsr
            : (capabilities & xess) != 0 ? ReconstructionMode.XeSS
            : ReconstructionMode.Fxaa;
        return new(MachiQuality.RenderScalePercent, mode, Detail, MachiQuality.DlssPreset);
    }

    internal static GpuSceneOptions FromQuality(GpuQualitySettings quality, int detail)
    {
        var mode = quality.AntiAliasing switch
        {
            "fxaa" => ReconstructionMode.Fxaa, "smaa" => ReconstructionMode.Smaa,
            "xess" => ReconstructionMode.XeSS, "fsr" => ReconstructionMode.Fsr,
            "dlss" => ReconstructionMode.Dlss, _ => ReconstructionMode.Off
        };
        return new(quality.RenderScalePercent, mode, detail, quality.DlssPreset);
    }
}

/// <summary>Immutable render-thread status, marshalled to the UI only when it changes.</summary>
internal readonly record struct ReconstructionStatus(uint Capabilities, ReconstructionMode Requested, ReconstructionMode Active, bool UnsupportedScale = false,
    bool HardwareRaytracing = false, MachiRenderStatus Machi = MachiRenderStatus.Idle);
