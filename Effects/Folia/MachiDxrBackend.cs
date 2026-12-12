using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D12;
using Vortice.DXGI;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct MachiDxrFrame(MachiCamera Camera, Vector3 Sky, Vector3 SunDirection,
    Vector3 SunRadiance, float Wetness, float DeltaSeconds, bool ResetHistory, bool RequestRayReconstruction)
{
    internal Vector3 MoonDirection { get; init; }
    internal Vector3 MoonRadiance { get; init; }
    internal Vector3? SkyBottom { get; init; }
    internal float Artificial { get; init; } = 1;
    internal float SnowCover { get; init; }
    internal float Mist { get; init; }
    internal float Haze { get; init; }
    internal Vector3? HemiSky { get; init; }
    internal Vector3? HemiGround { get; init; }
    internal Vector3 CityGlow { get; init; }
    internal Vector3 Puddles { get; init; }
    internal float PuddleFill { get; init; }
    internal float RainTime { get; init; }
    internal Matrix4x4 RainShelters { get; init; }
    internal float AmbientTime { get; init; }
    internal float Rain { get; init; }
    internal bool NoVacancy { get; init; }
    internal bool SpectrumEnabled { get; init; }
    internal bool NeonPeakEnabled { get; init; }
    internal float SteadyBoardDiffuseLimit { get; init; }
    internal Vector4 CruiseNeonColorShift { get; init; }
    internal int SamplesPerPixel { get; init; } = 1;
    internal int MaxBounces { get; init; } = 8;
    internal float? Headlights { get; init; }
    internal Vector4 OceanParams { get; init; }
    internal FoliaMachi.CruiseSea Sea { get; init; }
    internal Vector4 CruiseEndSpectrum { get; init; }
    internal MachiSpectrumLevels Spectrum { get; init; }
    internal float KowloonWindowLoudness { get; init; }
}

/// <summary>Records Machi path tracing and reconstruction on the caller's ordered direct queue.</summary>
internal sealed unsafe partial class MachiDxrBackend : IDisposable
{
    private const int FrameSlots = 2;
    private const int TraceOutputs = (int)MachiDxrSignal.Count;
    private const int ResolveDenoiserInputs = 15;
    private const int ResolveStart = TraceOutputs + 2;
    private const int ResolveScaledSource = ResolveStart + ResolveDenoiserInputs;
    private const int ResolveRawSource = ResolveScaledSource + 1;
    private const int ResolveProxy = ResolveRawSource + 1;
    private const int ResolveOutput = ResolveProxy + 1;
    private const int DescriptorsPerFrame = ResolveOutput + 1;
    private const int ConstantsStride = 3 * 256; // CBV addresses are 256-byte aligned.
    // Values are shared with ShadeScene's TraceGuideMode.
    private enum TraceGuides { Nrd, Raw, RawWithMotion, RayReconstruction, NrdWithSuperResolution }
    private enum ShadowSource : uint { None, Sun, Moon }
    private const Format HdrFormat = Format.R16G16B16A16_Float;
    private const ResourceStates Read = ResourceStates.NonPixelShaderResource;
    private const ResourceStates Write = ResourceStates.UnorderedAccess;
    private static Format SignalFormat(int index) => (MachiDxrSignal)index switch
    {
        MachiDxrSignal.Penumbra => Format.R16_Float,
        MachiDxrSignal.ShadowTranslucency => Format.R8G8B8A8_UNorm,
        var signal => MachiDxrShaders.SignalComponents(signal) switch
        {
            1 => Format.R32_Float,
            2 => Format.R16G16_Float,
            _ => HdrFormat
        }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Constants
    {
        public Matrix4x4 RayBasis, ViewProjection, PreviousViewProjection, View;
        public Vector4 SkyWetness, SunDirectionFrame, SunRadianceFar, SizeJitter, Lighting, SkyBottom, AnalyticLightControl;
        public Vector4 HemiSkyRain, HemiGroundTime, CityGlow, Puddles;
        public Matrix4x4 RainShelters;
        public uint SamplesPerPixel, MaxBounces;
        public float PixelWidthAtUnitDepth;
        public uint NeonPeakEnabled;
        public Vector4 CruiseNeonColorShift;
        public float HeadlightIntensity;
        public Vector2 ShadingSize;
        public float KowloonWindowLoudness;
        public Vector4 OceanParams;
        public Vector4 CruiseEndSpectrum;
        public MachiSpectrumLevels Spectrum;
        public Vector4 MoonDirection, MoonRadiance;
        public ShadowSource ShadowLight;
        public uint DirectionalNrd, RestirMode, LightSampleCount;
        public Vector2 PreviousRayJitter;
    }

    private int _width, _height;
    private readonly int _stride;
    private readonly ID3D12Device5 _device;
    private readonly List<IDisposable> _owned = [];
    private readonly ID3D12Resource[] _signals = new ID3D12Resource[TraceOutputs];
    private readonly ID3D12Resource[] _denoised = new ID3D12Resource[6];
    private readonly ID3D12GraphicsCommandList4?[] _commandLists = new ID3D12GraphicsCommandList4?[FrameSlots];
    private readonly nint[] _commandPointers = new nint[FrameSlots];
    private readonly nint[] _outputs = new nint[FrameSlots], _lyrics = new nint[FrameSlots];
    private readonly nint[] _nrd = new nint[3];
    private nint _shadow;
    private ID3D12Resource? _shadowMask;
    private ShadowSource _previousShadow;
    private Vector3 _previousLightDirection;
    internal int ShadowResult { get; private set; }
    private readonly bool[] _nrdBound = new bool[FrameSlots];
    private bool _preferRayReconstruction;
    private GpuRenderSize _renderSize;
    private ReconstructionMode _superResolutionMode;
    // Bind the NRD layout to the configured mode. SR can fail after its resources were created.
    // Keep the selected RELAX layout even if temporal upscaling falls back for this frame.
    private bool DirectionalNrd => _superResolutionMode >= ReconstructionMode.XeSS;
    private string _preset = "k";
    private readonly ID3D12DescriptorHeap _descriptors;
    private TracePipeline? _tracePipeline;
    private readonly ID3D12RootSignature _resolveRoot;
    private readonly ID3D12PipelineState _resolve, _resolveRaw, _resolveScale;
    private ID3D12Resource? _resolveInput;
    private ID3D12Resource? _primaryHits, _reservoirs;
    private uint _lightSampleCount;
    private bool _reservoirsValid;
    private float _reservoirLightScale;
    private readonly ID3D12Resource _constantBuffer;
    private DispatchRaysDescription _dispatch;
    private byte* _mapped;
    private MachiCamera _previous;
    private Vector2 _previousJitter;
    private bool _sceneBuilt, _historyValid, _sizeReady, _disposed;
    private bool _denoiserAttempted;
    private uint _frameIndex;
    private int _previousSamplesPerPixel, _previousMaxBounces;
    private bool _previousSpectrumEnabled;

    internal bool DenoiserAvailable { get; private set; }
    internal bool DenoisingDisabled { get; private set; }
    internal bool TraceReady => _tracePipeline != null;
    internal bool RayReconstructionAvailable { get; private set; }
    internal bool RayReconstructionActive { get; private set; }
    internal ID3D12Resource SurfaceDepth => Signal(MachiDxrSignal.Depth);
    internal ID3D12Resource NeonPeak => Signal(MachiDxrSignal.NeonPeak);
    internal Vector2 SurfaceDepthUvOffset => RayReconstructionActive || SuperResolutionActive >= ReconstructionMode.XeSS
        ? new(-_previousJitter.X / _width, -_previousJitter.Y / _height) : Vector2.Zero;
    private ID3D12Resource Signal(MachiDxrSignal slot) => _signals[(int)slot];

    internal MachiDxrBackend(ID3D12Device device, int width, int height,
        ReadOnlySpan<FoliaMachi.Vertex> vertices, ReadOnlySpan<uint> indices,
        ReadOnlySpan<byte> signPixels = default, int signWidth = 0, int signHeight = 0,
        int staticIndexCount = 0, ReadOnlySpan<FoliaMachi.Actor> actors = default, bool preferRayReconstruction = false,
        ReadOnlySpan<FoliaMachi.Light> lights = default, int outputWidth = 0, int outputHeight = 0,
        ReconstructionMode superResolutionMode = ReconstructionMode.Off, string preset = "k", bool disableDenoising = false,
        TracePipeline? tracePipeline = null, ReadOnlySpan<FoliaMachi.DynamicLight> dynamicLights = default)
    {
        _device = device.QueryInterface<ID3D12Device5>();
        try
        {
            _stride = (int)device.GetDescriptorHandleIncrementSize(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
            _descriptors = Keep(device.CreateDescriptorHeap(new(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView,
                FrameSlots * DescriptorsPerFrame, DescriptorHeapFlags.ShaderVisible)));
            _tracePipeline = tracePipeline;
            _dispatch = tracePipeline?.Dispatch ?? default;
            _resolveRoot = Keep(device.CreateRootSignature(new RootSignatureDescription1(RootSignatureFlags.None,
                [Table(DescriptorRangeType.ShaderResourceView, ResolveDenoiserInputs, 0),
                    Table(DescriptorRangeType.ShaderResourceView, 1, ResolveDenoiserInputs),
                    Table(DescriptorRangeType.ShaderResourceView, 1, ResolveDenoiserInputs + 1),
                    Table(DescriptorRangeType.UnorderedAccessView, 1, 0),
                    new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All)])));
            string resolveShader = MachiDxrShaders.Resolve;
            _resolve = ResolvePipeline("Resolve");
            _resolveRaw = ResolvePipeline("ResolveRaw");
            _resolveScale = ResolvePipeline("ResolveScale");
            ID3D12PipelineState ResolvePipeline(string entry) => Keep(GpuPipelineCache.Create(device, new ComputePipelineStateDescription
            {
                RootSignature = _resolveRoot,
                ComputeShader = ShaderCompiler.Compile(resolveShader, entry, "cs_6_0")
            }, "Machi/Resolve/root-v10/celestial-v2/" + entry));
            _constantBuffer = Buffer(FrameSlots * 2 * ConstantsStride);
            _mapped = _constantBuffer.Map<byte>(0);
            ReplaceScene(vertices, indices, signPixels, signWidth, signHeight, staticIndexCount, actors, lights, dynamicLights);
            Resize(new(outputWidth > 0 ? outputWidth : width, outputHeight > 0 ? outputHeight : height, width, height),
                superResolutionMode, preset, preferRayReconstruction, disableDenoising);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // The effect owns the borrowed pipeline. Scene resources and SDKs are prepared
    // on the render worker while the separate pipeline build is still running.
    internal void InstallTracePipeline(TracePipeline pipeline)
    {
        if (pipeline.UsesInlineTraversal)
        {
            _primaryHits ??= CreatePrimaryHits();
            CreateInlineEmitterBuffers();
        }
        _dispatch = pipeline.Dispatch;
        _dispatch.Width = (uint)_width;
        _dispatch.Height = (uint)_height;
        _tracePipeline = pipeline;
    }

    private ID3D12Resource CreatePrimaryHits()
    {
        // TracePrimary writes one hit per pixel, then two sets of 3 uint4s per
        // light sample. Each thread prepares at most one point in the tail.
        ulong pixels = (ulong)_width * (uint)_height;
        _lightSampleCount = DenoisingDisabled ? 0 : (uint)Math.Min(32768UL, pixels / 2);
        ulong bytes = checked(pixels * 16 + 2 * _lightSampleCount * 48);
        return CreateBuffer(bytes, HeapType.Default, Write, ResourceFlags.AllowUnorderedAccess);
    }

    /// <summary>Recreates screen-space resources after the caller drains the queue. Scene acceleration structures survive.</summary>
    internal void Resize(int width, int height) =>
        Resize(new(width, height, width, height), _superResolutionMode, _preset, _preferRayReconstruction, DenoisingDisabled);

    internal void Resize(in GpuRenderSize size, ReconstructionMode mode, string preset, bool preferRayReconstruction, bool disableDenoising = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int width = size.Width, height = size.Height;
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (_renderSize == size && _superResolutionMode == mode && _preset == preset &&
            _preferRayReconstruction == preferRayReconstruction && DenoisingDisabled == disableDenoising && _sizeReady) return;

        bool reuseTraceTargets = _sizeReady && _width == width && _height == height && DenoisingDisabled == disableDenoising;
        bool outputChanged = _renderSize.OutputWidth != size.OutputWidth || _renderSize.OutputHeight != size.OutputHeight;
        bool rayReconstructionChanged = _preferRayReconstruction != preferRayReconstruction;
        bool rayReconstructionSupported = RayReconstructionAvailable;
        // The stage dispatches NRD, reconstruction and graphics postprocessing
        // on one list. Its SDK context must be recreated when trace targets change.
        bool reuseSuperResolution = reuseTraceTargets && !outputChanged && !rayReconstructionChanged &&
            !_superResolutionFailed && _superResolution?.TryReconfigure(mode, preset, size) == true;
        if (!reuseTraceTargets) ReleaseSizeResources();
        else
        {
            if (DirectionalNrd != (mode >= ReconstructionMode.XeSS)) ReleaseDenoisers();
            if (!reuseSuperResolution) DisposeSuperResolution();
            if (outputChanged || rayReconstructionChanged || !RayReconstructionAvailable)
            {
                DisposeRayReconstruction();
                RayReconstructionAvailable = RayReconstructionActive = _rayReconstructionChecked = false;
                RayReconstructionResult = 0;
            }
        }
        _renderSize = size;
        _superResolutionMode = mode;
        _preset = preset;
        _preferRayReconstruction = preferRayReconstruction;
        DenoisingDisabled = disableDenoising;
        _width = width;
        _height = height;
        _dispatch.Width = (uint)width;
        _dispatch.Height = (uint)height;
        _sizeReady = false;
        ResetHistory();
        _frameIndex = 0;
        Array.Clear(_outputs);
        Array.Clear(_lyrics);
        Array.Clear(_nrdBound);
        try
        {
            if (_tracePipeline?.UsesInlineTraversal == true) _primaryHits ??= CreatePrimaryHits();
            for (int i = 0; i < _signals.Length; i++)
            {
                var signal = (MachiDxrSignal)i;
                if (AllocateTraceSignal(signal, mode) ||
                    (_rayReconstruction != 0 && WritesTraceSignal(TraceGuides.RayReconstruction, signal)) ||
                    (!disableDenoising && reuseSuperResolution &&
                        signal is MachiDxrSignal.ReconstructionDepth or MachiDxrSignal.ReconstructionMotion))
                {
                    _signals[i] ??= Texture(SignalFormat(i));
                }
                else
                {
                    GpuGraphics.DisposeResource(_signals[i]);
                    _signals[i] = null!;
                }
            }
            if (width != size.OutputWidth || height != size.OutputHeight || mode >= ReconstructionMode.XeSS)
                _resolveInput ??= Texture(HdrFormat);
            else
            {
                GpuGraphics.DisposeResource(_resolveInput);
                _resolveInput = null;
            }
            for (int slot = 0; slot < FrameSlots; slot++)
            {
                for (int i = 0; i < TraceOutputs; i++)
                    BindTraceOutput(slot, i);
                BindResolveInputs(slot);
                var noisy = Signal(MachiDxrSignal.Noisy);
                _device.CreateShaderResourceView(_resolveInput ?? noisy, null, Cpu(slot, ResolveScaledSource));
                _device.CreateShaderResourceView(noisy, null, Cpu(slot, ResolveRawSource));
                if (_resolveInput != null)
                    _device.CreateUnorderedAccessView(_resolveInput, null, null, Cpu(slot, ResolveProxy));
            }
            if (!DenoisingDisabled)
            {
                if (_preferRayReconstruction && !_rayReconstructionChecked)
                {
                    if (rayReconstructionSupported && _width >= 32 && _height >= 32)
                        _rayReconstructionChecked = RayReconstructionAvailable = true;
                    else InitializeRayReconstruction();
                }
                if ((!_preferRayReconstruction || !RayReconstructionAvailable) && !DenoiserAvailable)
                {
                    if (_denoiserAttempted) ReleaseDenoisers();
                    InitializeDenoisers();
                    if (DenoiserAvailable) InitializeShadows();
                }
            }
            if (!DenoisingDisabled && _reservoirs == null && DenoiserAvailable)
            {
                // Two disjoint frame regions, one 48-byte RestirRecord per 2x2 tile.
                ulong tiles = ((ulong)width + 1) / 2 * (((ulong)height + 1) / 2);
                try
                {
                    _reservoirs = CreateBuffer(tiles * 2 * 48, HeapType.Default, Write, ResourceFlags.AllowUnorderedAccess);
                }
                catch (SharpGen.Runtime.SharpGenException error) when (error.HResult == unchecked((int)0x8007000E))
                {
                    // The classic estimator needs no reservoir storage.
                    Service.AppLog.Caught(error);
                }
            }
            _sizeReady = true;
        }
        catch
        {
            ReleaseSizeResources();
            throw;
        }
    }

    private bool AllocateTraceSignal(MachiDxrSignal signal, ReconstructionMode mode)
    {
        if (signal is MachiDxrSignal.DiffuseSh or MachiDxrSignal.SpecularSh)
            return !DenoisingDisabled && DirectionalNrd;
        if (signal is MachiDxrSignal.Unshadowed or MachiDxrSignal.Penumbra or MachiDxrSignal.ShadowTranslucency)
            return _shadow != 0;
        var guides = !DenoisingDisabled ? TraceGuides.Nrd
            : mode >= ReconstructionMode.XeSS ? TraceGuides.RawWithMotion : TraceGuides.Raw;
        return WritesTraceSignal(guides, signal);
    }

    private void BindResolveInputs(int slot)
    {
        ReadOnlySpan<MachiDxrSignal> inputs = [
            MachiDxrSignal.Diffuse, MachiDxrSignal.DiffuseSh, MachiDxrSignal.Specular, MachiDxrSignal.SpecularSh,
            MachiDxrSignal.DiffuseFactor, MachiDxrSignal.SpecularFactor, MachiDxrSignal.Deterministic,
            MachiDxrSignal.Reflection, MachiDxrSignal.Transmission, MachiDxrSignal.ViewZ,
            MachiDxrSignal.ReflectionZ, MachiDxrSignal.TransmissionZ, MachiDxrSignal.Normal,
            MachiDxrSignal.Unshadowed, MachiDxrSignal.ShadowTranslucency];
        for (int i = 0; i < inputs.Length; i++)
        {
            var signal = inputs[i];
            var descriptor = Cpu(slot, ResolveStart + i);
            if (_signals[(int)signal] is { } resource)
                _device.CreateShaderResourceView(resource, null, descriptor);
            else
                _device.CreateShaderResourceView(null, new ShaderResourceViewDescription
                {
                    Format = SignalFormat((int)signal), ViewDimension = ShaderResourceViewDimension.Texture2D,
                    Shader4ComponentMapping = ShaderComponentMapping.Default,
                    Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
                }, descriptor);
        }
    }

    private void ReleaseSizeResources()
    {
        _sizeReady = false;
        DisposeRayReconstruction();
        DisposeSuperResolution();
        ReleaseDenoisers();
        _reservoirs?.Dispose();
        _reservoirs = null;
        _reservoirsValid = false;
        _primaryHits?.Dispose();
        _primaryHits = null;
        _lightSampleCount = 0;
        _resolveInput?.Dispose();
        _resolveInput = null;
        foreach (var signal in _signals) signal?.Dispose();
        Array.Clear(_signals);
        RayReconstructionAvailable = false;
        RayReconstructionActive = false;
        _rayReconstructionChecked = false;
        RayReconstructionResult = 0;
    }

    internal void ResetHistory()
    {
        _historyValid = false;
        _jitterIndex = 0;
    }

    private void InitializeDenoisers()
    {
        _denoiserAttempted = true;
        try
        {
            for (int i = 0; i < _denoised.Length; i++)
            {
                if (!DirectionalNrd && i is 1 or 3) continue;
                _denoised[i] = Texture(HdrFormat);
            }
            DenoiserResult = DirectionalNrd
                ? NativeNrd.CreatePbr(_device.NativePointer, (uint)_width, (uint)_height, out _nrd[0])
                : NativeNrd.CreatePbrRadiance(_device.NativePointer, (uint)_width, (uint)_height, out _nrd[0]);
            if (DenoiserResult == 0)
                DenoiserResult = NativeNrd.CreateOpticalPair(_device.NativePointer, (uint)_width, (uint)_height, out _nrd[1], out _nrd[2]);
            DenoiserAvailable = DenoiserResult == 0;
        }
        catch (DllNotFoundException exception) { DenoiserResult = exception.HResult; }
        catch (EntryPointNotFoundException exception) { DenoiserResult = exception.HResult; }
        catch (SharpGen.Runtime.SharpGenException exception) { DenoiserResult = exception.HResult; }
        if (!DenoiserAvailable)
        {
            DestroyDenoisers();
            foreach (var texture in _denoised) texture?.Dispose();
            Array.Clear(_denoised);
        }
    }

    // A failed RR dispatch already references the trace descriptor table. Defer new UAVs
    // until the next frame and keep this frame's celestial lighting in the combined pass.
    private void InitializeShadows()
    {
        try
        {
            ShadowResult = NativeNrd.CreateShadow(_device.NativePointer, (uint)_width, (uint)_height, out _shadow);
            if (ShadowResult != 0) return;
            EnsureTraceOutput(MachiDxrSignal.Unshadowed);
            EnsureTraceOutput(MachiDxrSignal.Penumbra);
            EnsureTraceOutput(MachiDxrSignal.ShadowTranslucency);
            _shadowMask = Texture(Format.R8G8B8A8_UNorm);
            Array.Clear(_nrdBound);
        }
        catch (EntryPointNotFoundException exception) { ShadowResult = exception.HResult; }
        catch (SharpGen.Runtime.SharpGenException exception) { ShadowResult = exception.HResult; }
        if (ShadowResult != 0) ReleaseShadows();
    }

    // The caller has drained the previous frame and has not yet bound the trace table.
    private void ReleaseShadows()
    {
        if (_shadow == 0) return;
        NativeNrd.Destroy(_shadow);
        _shadow = 0;
        _shadowMask?.Dispose();
        _shadowMask = null;
        ReadOnlySpan<MachiDxrSignal> inputs = [
            MachiDxrSignal.Unshadowed, MachiDxrSignal.Penumbra, MachiDxrSignal.ShadowTranslucency];
        foreach (var signal in inputs)
        {
            int i = (int)signal;
            _signals[i]?.Dispose();
            _signals[i] = null!;
            for (int slot = 0; slot < FrameSlots; slot++) BindTraceOutput(slot, i);
        }
        for (int slot = 0; slot < FrameSlots; slot++) BindResolveInputs(slot);
        Array.Clear(_nrdBound);
    }

    private ShadowSource SelectShadow(in MachiDxrFrame frame)
    {
        if (_shadow == 0 || ShadowResult != 0) return ShadowSource.None;
        float sun = frame.SunRadiance.LengthSquared(), moon = frame.MoonRadiance.LengthSquared();
        if (sun == 0 && moon == 0) return ShadowSource.None;
        return sun >= moon ? ShadowSource.Sun : ShadowSource.Moon;
    }

    private void ReleaseDenoisers()
    {
        ReleaseShadows();
        _previousShadow = ShadowSource.None;
        ShadowResult = 0;
        DestroyDenoisers();
        foreach (var texture in _denoised) texture?.Dispose();
        Array.Clear(_denoised);
        Array.Clear(_nrdBound);
        DenoiserAvailable = _denoiserAttempted = false;
        DenoiserResult = 0;
    }

    private T Keep<T>(T item) where T : IDisposable
    {
        _owned.Add(item);
        return item;
    }
    private ID3D12Resource Buffer(ulong size, HeapType heap = HeapType.Upload, ResourceStates state = ResourceStates.GenericRead,
        ResourceFlags flags = ResourceFlags.None) =>
        Keep(CreateBuffer(size, heap, state, flags));

    private ID3D12Resource CreateBuffer(ulong size, HeapType heap, ResourceStates state, ResourceFlags flags) =>
        _device.CreateCommittedResource(new HeapProperties(heap), HeapFlags.None, ResourceDescription.Buffer(size, flags), state);

    private ID3D12Resource Texture(Format format) =>
        _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)_width, (uint)_height, 1, 1, 1, 0, ResourceFlags.AllowUnorderedAccess), Read);

    private CpuDescriptorHandle Cpu(int slot, int descriptor) =>
        _descriptors.GetCPUDescriptorHandleForHeapStart() + (slot * DescriptorsPerFrame + descriptor) * _stride;
    private GpuDescriptorHandle Gpu(int slot, int descriptor) =>
        _descriptors.GetGPUDescriptorHandleForHeapStart() + (slot * DescriptorsPerFrame + descriptor) * _stride;

    private void BindTraceOutput(int slot, int index)
    {
        if (_signals[index] is { } resource)
            _device.CreateUnorderedAccessView(resource, null, null, Cpu(slot, index));
        else
            _device.CreateUnorderedAccessView(null, null, new UnorderedAccessViewDescription
            {
                ViewDimension = UnorderedAccessViewDimension.Texture2D, Format = SignalFormat(index)
            }, Cpu(slot, index));
    }

    internal void Record(ID3D12GraphicsCommandList commands, ID3D12Resource output, ID3D12Resource lyrics,
        int frameSlot, in MachiDxrFrame frame, ReadOnlySpan<Matrix4x4> actorTransforms = default,
        MachiReconstructionTiming timing = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)frameSlot >= FrameSlots) throw new ArgumentOutOfRangeException(nameof(frameSlot));
        if (_commandPointers[frameSlot] != commands.NativePointer)
        {
            _commandLists[frameSlot]?.Dispose();
            _commandLists[frameSlot] = commands.QueryInterface<ID3D12GraphicsCommandList4>();
            _commandPointers[frameSlot] = commands.NativePointer;
        }
        var list = _commandLists[frameSlot]!;
        RecordGeometry(list, frameSlot, actorTransforms, frame);
        float headlights = frame.Artificial <= 0 ? 0f : Math.Max(0f, frame.Headlights ?? frame.Artificial);
        UpdateAnalyticLights(frameSlot, actorTransforms, headlights);
        bool wasRayReconstruction = RayReconstructionActive;
        bool requestRayReconstruction = !DenoisingDisabled && PrepareRayReconstruction(list, frame.RequestRayReconstruction);
        // The Folia host completes the preceding Machi frame before recording the next.
        if (_shadow != 0 && (requestRayReconstruction || !DenoiserAvailable || ShadowResult != 0))
            ReleaseShadows();
        if (!requestRayReconstruction)
        {
            DisposeRayReconstruction();
            if (!DenoisingDisabled && !_denoiserAttempted) InitializeDenoisers();
            if (DenoiserAvailable && _shadow == 0 && ShadowResult == 0) InitializeShadows();
        }
        bool useNrd = !DenoisingDisabled && DenoiserAvailable;
        bool requestSuperResolution = !requestRayReconstruction && PrepareSuperResolution(list, useNrd);
        var guides = requestRayReconstruction ? TraceGuides.RayReconstruction
            : !useNrd ? (requestSuperResolution ? TraceGuides.RawWithMotion : TraceGuides.Raw)
            : requestSuperResolution ? TraceGuides.NrdWithSuperResolution : TraceGuides.Nrd;

        bool reset = frame.ResetHistory || !_historyValid || frame.DeltaSeconds is <= 0 or > .25f
            || _previousSamplesPerPixel != frame.SamplesPerPixel || _previousMaxBounces != frame.MaxBounces
            || _previousSpectrumEnabled != frame.SpectrumEnabled
            || requestRayReconstruction != wasRayReconstruction
            || requestSuperResolution && SuperResolutionActive != _superResolutionMode;
        bool resample = useNrd && !requestRayReconstruction && _reservoirs != null && frame.SamplesPerPixel is >= 1 and <= 3
            && (_primaryHits == null || _lightSampleCount != 0);
        bool reuseReservoirs = !reset && _reservoirsValid && MathF.Abs(frame.Artificial - _reservoirLightScale) < .1f;
        if (reset) _jitterIndex = 0;
        var temporal = requestRayReconstruction || requestSuperResolution
            ? TemporalReconstruction.Sample(_renderSize, _jitterIndex, reset) : new TemporalFrame(0, 0, reset);
        var jitter = new Vector2(temporal.JitterX, temporal.JitterY);
        var camera = frame.Camera;
        var previous = reset ? camera : _previous;
        Vector3 sun = frame.SunDirection.LengthSquared() > 1e-6f ? Vector3.Normalize(frame.SunDirection) : Vector3.UnitY;
        Vector3 moon = frame.MoonDirection.LengthSquared() > 1e-6f ? Vector3.Normalize(frame.MoonDirection) : Vector3.UnitY;
        int offset = frameSlot * 2 * ConstantsStride;
        // Temporal SR sees different subpixel samples each frame. Filter surface detail at
        // the target pixel footprint while rays, motion and denoising stay on the input grid.
        Vector2 shadingSize = guides == TraceGuides.NrdWithSuperResolution
            ? new(_renderSize.OutputWidth, _renderSize.OutputHeight) : new(_width, _height);
        var constants = new Constants
        {
            RayBasis = camera.RayBasis, ViewProjection = camera.ViewProjection, PreviousViewProjection = previous.ViewProjection,
            View = camera.View, SkyWetness = new(frame.Sky, frame.Wetness), SunDirectionFrame = new(sun, _frameIndex & 0xffff),
            // Ray origins move opposite to the projection shift passed to the SDKs.
            SunRadianceFar = new(frame.SunRadiance, FoliaMachi.Far), SizeJitter = new(_width, _height, -jitter.X, -jitter.Y),
            Lighting = new(_emitterCount, frame.SnowCover, frame.Artificial, requestRayReconstruction ? 1 : 0),
            SkyBottom = new(frame.SkyBottom ?? frame.Sky * .45f, frame.RainTime),
            AnalyticLightControl = new(_analyticCount, _analyticFraction, frame.NoVacancy ? 1 : 0, (int)guides),
            HemiSkyRain = new(frame.HemiSky ?? frame.Sky, frame.Rain),
            HemiGroundTime = new(frame.HemiGround ?? frame.SkyBottom ?? frame.Sky * .45f, frame.AmbientTime),
            CityGlow = new(frame.CityGlow, FoliaMachi.BoardWhiteRadiance * frame.Artificial),
            Puddles = new(frame.Puddles, frame.PuddleFill), RainShelters = frame.RainShelters,
            SamplesPerPixel = (uint)frame.SamplesPerPixel, MaxBounces = (uint)frame.MaxBounces,
            PixelWidthAtUnitDepth = 2 / (camera.Projection.M11 * shadingSize.X),
            CruiseNeonColorShift = frame.SpectrumEnabled ? frame.CruiseNeonColorShift : Vector4.Zero,
            NeonPeakEnabled = frame.NeonPeakEnabled ? 1u : 0u,
            HeadlightIntensity = headlights,
            ShadingSize = shadingSize,
            KowloonWindowLoudness = frame.SpectrumEnabled ? frame.KowloonWindowLoudness : 0,
            OceanParams = frame.OceanParams,
            CruiseEndSpectrum = frame.SpectrumEnabled ? frame.CruiseEndSpectrum : Vector4.Zero,
            Spectrum = frame.SpectrumEnabled ? frame.Spectrum : default,
            MoonDirection = new(moon, 0),
            MoonRadiance = new(frame.MoonRadiance, frame.SteadyBoardDiffuseLimit),
            DirectionalNrd = DirectionalNrd ? 1u : 0u,
            RestirMode = !resample ? 0u : reuseReservoirs ? 2u : 1u,
            LightSampleCount = resample ? _lightSampleCount : 0,
            PreviousRayJitter = _previousJitter,
            ShadowLight = useNrd && !requestRayReconstruction ? SelectShadow(frame) : ShadowSource.None
        };

        if (_lyrics[frameSlot] != lyrics.NativePointer)
        {
            _device.CreateShaderResourceView(lyrics, null, Cpu(frameSlot, TraceOutputs));
            _lyrics[frameSlot] = lyrics.NativePointer;
        }
        if (_outputs[frameSlot] != output.NativePointer)
        {
            _device.CreateUnorderedAccessView(output, null, null, Cpu(frameSlot, ResolveOutput));
            _outputs[frameSlot] = output.NativePointer;
        }
        *(Constants*)(_mapped + offset) = constants;
        RecordTrace(list, frameSlot, offset, guides, constants.ShadowLight, constants.SamplesPerPixel, resample);

        SuperResolutionActive = ReconstructionMode.Off;
        RayReconstructionActive = requestRayReconstruction && TryRayReconstruction(list, camera, output, temporal, frame.DeltaSeconds, timing);
        if (!RayReconstructionActive)
        {
            if (requestRayReconstruction) list.ResourceBarrierUnorderedAccessView(output);
            if (requestRayReconstruction && !_denoiserAttempted) InitializeDenoisers();
            if (requestRayReconstruction && DenoiserAvailable)
            {
                // Preserve this frame's samples, motion and jitter. The first dispatch still reads its CBV.
                constants.AnalyticLightControl.W = (int)TraceGuides.Nrd;
                constants.Lighting.W = 0;
                offset += ConstantsStride;
                *(Constants*)(_mapped + offset) = constants;
                RecordTrace(list, frameSlot, offset, TraceGuides.Nrd, ShadowSource.None, constants.SamplesPerPixel);
            }
            bool denoised = DenoiserAvailable &&
                Denoise(list, frameSlot, camera, previous, reset || wasRayReconstruction, -jitter, frame.DeltaSeconds,
                    constants.SamplesPerPixel, constants.ShadowLight, constants.ShadowLight == ShadowSource.Moon ? moon : sun);
            if (denoised && !_nrdBound[frameSlot])
            {
                for (int i = 0; i < 4; i++)
                    if (_denoised[i] is { } texture)
                        _device.CreateShaderResourceView(texture, null, Cpu(frameSlot, ResolveStart + i));
                _device.CreateShaderResourceView(_denoised[4], null, Cpu(frameSlot, ResolveStart + 7));
                _device.CreateShaderResourceView(_denoised[5], null, Cpu(frameSlot, ResolveStart + 8));
                if (_shadowMask != null)
                {
                    _device.CreateShaderResourceView(Signal(MachiDxrSignal.Unshadowed), null, Cpu(frameSlot, ResolveStart + 13));
                    _device.CreateShaderResourceView(_shadowMask, null, Cpu(frameSlot, ResolveStart + 14));
                }
                _nrdBound[frameSlot] = true;
            }
            bool resolveDirect = _resolveInput == null;
            if (!resolveDirect) list.ResourceBarrierTransition(_resolveInput!, Read, Write);
            Resolve(list, frameSlot, denoised ? _resolve : _resolveRaw,
                resolveDirect ? ResolveOutput : ResolveProxy, _width, _height, offset);
            if (!resolveDirect)
            {
                list.ResourceBarrierTransition(_resolveInput!, Write, Read);
                if (!requestSuperResolution || !TrySuperResolution(list, output, camera, temporal, frame.DeltaSeconds, denoised, timing))
                {
                    if (requestSuperResolution) list.ResourceBarrierUnorderedAccessView(output);
                    Resolve(list, frameSlot, _resolveScale, ResolveOutput, _renderSize.OutputWidth, _renderSize.OutputHeight);
                }
            }
        }
        else if (_denoiserAttempted)
        {
            // The previous frame has completed and this frame only uses RR. Restore
            // the source descriptors before releasing NRD's textures and contexts.
            for (int slot = 0; slot < FrameSlots; slot++)
                if (_nrdBound[slot]) BindResolveInputs(slot);
            ReleaseDenoisers();
        }
        _reservoirsValid = resample;
        _reservoirLightScale = frame.Artificial;
        _historyValid = true;
        _previousSamplesPerPixel = frame.SamplesPerPixel;
        _previousMaxBounces = frame.MaxBounces;
        _previousSpectrumEnabled = frame.SpectrumEnabled;
        _previous = camera;
        _previousJitter = -jitter;
        _jitterIndex++;
        _frameIndex++;
    }

    private void RecordTrace(ID3D12GraphicsCommandList4 list, int frameSlot, int offset,
        TraceGuides guides, ShadowSource shadow, uint samplesPerPixel, bool resample = false)
    {
        var tracePipeline = _tracePipeline!;
        TransitionTraceSignals(list, Read, Write, guides, shadow);
        list.SetDescriptorHeaps(_descriptors);
        list.SetComputeRootSignature(tracePipeline.TraceRoot);
        list.SetComputeRootConstantBufferView(0, _constantBuffer.GPUVirtualAddress + (uint)offset);
        list.SetComputeRootShaderResourceView(1, _tlas.GPUVirtualAddress);
        list.SetComputeRootShaderResourceView(2, _vertices.GPUVirtualAddress);
        list.SetComputeRootShaderResourceView(3, _indices.GPUVirtualAddress);
        list.SetComputeRootDescriptorTable(4, Gpu(frameSlot, 0));
        list.SetComputeRootDescriptorTable(5, Gpu(frameSlot, TraceOutputs));
        list.SetComputeRootShaderResourceView(6, _instanceData.GPUVirtualAddress + (ulong)(frameSlot * _instances.Length * sizeof(InstanceData)));
        list.SetComputeRootShaderResourceView(7, _emitters.GPUVirtualAddress);
        list.SetComputeRootShaderResourceView(8, _emitterPdf.GPUVirtualAddress);
        list.SetComputeRootShaderResourceView(9, _analyticLights.GPUVirtualAddress + (ulong)(frameSlot * _analyticSlotBytes));
        if (resample) list.ResourceBarrierUnorderedAccessView(_reservoirs!);
        // The lib_6_3 ray generator shares this root argument even when reuse is disabled.
        list.SetComputeRootUnorderedAccessView(11, (_reservoirs ?? _tlasScratch).GPUVirtualAddress);
        if (tracePipeline.InlineTrace is { } inline)
        {
            uint x = (uint)(_width + 7) / 8, y = (uint)(_height + 7) / 8;
            list.SetComputeRootUnorderedAccessView(10, _primaryHits!.GPUVirtualAddress);
            list.ResourceBarrierUnorderedAccessView(_primaryHits);
            list.SetPipelineState(inline[0]);
            list.Dispatch(x, y, 1);
            list.ResourceBarrierUnorderedAccessView(_primaryHits);
            for (int i = 1; i < MachiDxrShaders.ResampledPass; i++)
            {
                int pass = resample && i == MachiDxrShaders.SolidPass ? MachiDxrShaders.ResampledPass : i;
                list.SetPipelineState(inline[pass]);
                // ShadeOptical covers a 4x4 tile with four consecutive lanes per pixel at high spp.
                if (i == MachiDxrShaders.OpticalPass && samplesPerPixel >= 4)
                    list.Dispatch(((uint)_width + 3) / 4, ((uint)_height + 3) / 4, 1);
                else
                    list.Dispatch(x, y, 1);
            }
        }
        else
        {
            list.SetPipelineState1(tracePipeline.Trace!);
            list.DispatchRays(_dispatch);
        }
        TransitionTraceSignals(list, Write, Read, guides, shadow);
    }

    private static bool WritesTraceSignal(TraceGuides guides, MachiDxrSignal signal) => signal switch
    {
        MachiDxrSignal.Noisy or MachiDxrSignal.Depth or MachiDxrSignal.NeonPeak => true,
        MachiDxrSignal.ReconstructionDepth or MachiDxrSignal.ReconstructionMotion =>
            guides is TraceGuides.RayReconstruction or TraceGuides.NrdWithSuperResolution,
        MachiDxrSignal.Albedo or MachiDxrSignal.SpecularAlbedo or MachiDxrSignal.LinearNormal or MachiDxrSignal.SpecularDistance =>
            guides == TraceGuides.RayReconstruction,
        MachiDxrSignal.Motion => guides is TraceGuides.Nrd or TraceGuides.NrdWithSuperResolution or TraceGuides.RawWithMotion,
        MachiDxrSignal.ReflectionMotion => guides is TraceGuides.Nrd or TraceGuides.NrdWithSuperResolution or TraceGuides.RayReconstruction,
        _ => guides is TraceGuides.Nrd or TraceGuides.NrdWithSuperResolution
    };

    private void TransitionTraceSignals(ID3D12GraphicsCommandList4 list, ResourceStates before, ResourceStates after,
        TraceGuides guides, ShadowSource shadow)
    {
        Span<ResourceBarrier> barriers = stackalloc ResourceBarrier[TraceOutputs];
        int count = 0;
        // The three optional SIGMA UAVs occupy the tail of the trace table.
        int end = shadow == ShadowSource.None ? (int)MachiDxrSignal.Unshadowed : TraceOutputs;
        for (int i = 0; i < end; i++)
        {
            if (_signals[i] is { } signal && WritesTraceSignal(guides, (MachiDxrSignal)i))
                barriers[count++] = ResourceBarrier.BarrierTransition(signal, before, after);
        }
        list.ResourceBarrier(barriers[..count]);
    }

    private void Resolve(ID3D12GraphicsCommandList4 list, int frameSlot, ID3D12PipelineState pipeline, int output, int width, int height, int offset = 0)
    {
        list.SetDescriptorHeaps(_descriptors);
        list.SetComputeRootSignature(_resolveRoot);
        // The first resolve writes the intermediate as UAV. Bind its SRV only in the scale pass.
        if (pipeline == _resolveScale)
            list.SetComputeRootDescriptorTable(1, Gpu(frameSlot, ResolveScaledSource));
        else if (pipeline == _resolveRaw)
            list.SetComputeRootDescriptorTable(2, Gpu(frameSlot, ResolveRawSource));
        else
        {
            list.SetComputeRootDescriptorTable(0, Gpu(frameSlot, ResolveStart));
            list.SetComputeRootConstantBufferView(4, _constantBuffer.GPUVirtualAddress + (uint)offset);
        }
        list.SetComputeRootDescriptorTable(3, Gpu(frameSlot, output));
        list.SetPipelineState(pipeline);
        list.Dispatch((uint)(width + 7) / 8, (uint)(height + 7) / 8, 1);
    }

    private bool Denoise(ID3D12GraphicsCommandList commands, int slot, in MachiCamera camera, in MachiCamera previous,
        bool reset, Vector2 jitter, float seconds, uint samplesPerPixel, ShadowSource shadow, Vector3 lightDirection)
    {
        // Switching the separated light also changes what the combined RELAX history contains.
        reset |= shadow != _previousShadow;
        _previousShadow = shadow;
        NativeNrd.Frame frame = new()
        {
            WorldToView = camera.View, WorldToViewPrevious = previous.View, ViewToClip = camera.Projection,
            ViewToClipPrevious = previous.Projection,
            Jitter = jitter, PreviousJitter = reset ? jitter : _previousJitter,
            FrameIndex = _frameIndex, FrameSlot = (uint)slot, Reset = reset ? 1u : 0,
            Milliseconds = Math.Clamp(seconds * 1000, .01f, 200), DenoisingRange = FoliaMachi.Far,
            SamplesPerPixel = samplesPerPixel
        };
        frame.NormalRoughness = Signal(MachiDxrSignal.Normal).NativePointer;
        frame.ViewZ = Signal(MachiDxrSignal.ViewZ).NativePointer;
        frame.Motion = Signal(MachiDxrSignal.Motion).NativePointer;
        if (shadow != ShadowSource.None)
        {
            frame.LightDirection = lightDirection;
            frame.Reset = reset || Vector3.Dot(lightDirection, _previousLightDirection) < .999f ? 1u : 0;
            _previousLightDirection = lightDirection;
            frame.Color = Signal(MachiDxrSignal.Penumbra).NativePointer;
            frame.Specular = Signal(MachiDxrSignal.ShadowTranslucency).NativePointer;
            frame.Output = _shadowMask!.NativePointer;
            ShadowResult = NativeNrd.Execute(_shadow, commands.NativePointer, &frame);
            // Noisy retains full lighting. Next frame RELAX takes over the failed shadow pass.
            if (ShadowResult != 0) return false;
            DenoiserDispatchCount += NativeNrd.DispatchCount(_shadow);
            frame.Reset = reset ? 1u : 0;
        }
        frame.Color = Signal(MachiDxrSignal.Diffuse).NativePointer;
        frame.Output = _denoised[0].NativePointer;
        frame.Specular = Signal(MachiDxrSignal.Specular).NativePointer;
        frame.SpecularOutput = _denoised[2].NativePointer;
        if (DirectionalNrd)
        {
            frame.DiffuseSh = Signal(MachiDxrSignal.DiffuseSh).NativePointer;
            frame.DiffuseShOutput = _denoised[1].NativePointer;
            frame.SpecularSh = Signal(MachiDxrSignal.SpecularSh).NativePointer;
            frame.SpecularShOutput = _denoised[3].NativePointer;
        }
        DenoiserResult = NativeNrd.Execute(_nrd[0], commands.NativePointer, &frame);
        if (DenoiserResult != 0)
        {
            DenoiserAvailable = false;
            return false;
        }
        DenoiserDispatchCount += NativeNrd.DispatchCount(_nrd[0]);
        for (int i = 0; i < 2; i++)
        {
            int start = (int)(i == 0 ? MachiDxrSignal.Reflection : MachiDxrSignal.Transmission);
            frame.Color = _signals[start].NativePointer;
            frame.NormalRoughness = _signals[start + 1].NativePointer;
            frame.ViewZ = _signals[start + 2].NativePointer;
            frame.Motion = _signals[start + 3].NativePointer;
            frame.Output = _denoised[4 + i].NativePointer;
            frame.DiffuseSh = frame.DiffuseShOutput = frame.Specular = frame.SpecularOutput = 0;
            frame.SpecularSh = frame.SpecularShOutput = 0;
            DenoiserResult = NativeNrd.Execute(_nrd[1 + i], commands.NativePointer, &frame);
            if (DenoiserResult != 0)
            {
                DenoiserAvailable = false;
                return false;
            }
            DenoiserDispatchCount += NativeNrd.DispatchCount(_nrd[1 + i]);
        }
        return true;
    }

    private void DestroyDenoisers()
    {
        for (int i = 0; i < _nrd.Length; i++)
        {
            if (_nrd[i] == 0) continue;
            NativeNrd.Destroy(_nrd[i]);
            _nrd[i] = 0;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // The caller drains the queue before disposal or replacing scene resources.
        ReleaseSizeResources();
        if (_mapped != null) _constantBuffer.Unmap(0);
        ReleaseScene();
        foreach (var commands in _commandLists) commands?.Dispose();
        for (int i = _owned.Count - 1; i >= 0; i--) _owned[i].Dispose();
        _device.Dispose();
    }
}
