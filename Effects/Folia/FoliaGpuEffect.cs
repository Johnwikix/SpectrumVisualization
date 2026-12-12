using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Single-slot native stage. The host completes the preceding frame before PrepareFrame.
/// GPU resources and mapped memory are owned exclusively by its render worker.</summary>
internal sealed unsafe partial class FoliaGpuEffect : IGpuVisualizerEffect, ITemporalGpuEffect, IBottomInsetAwareGpuEffect
{
    private readonly FoliaPlaybackState playback;
    private readonly AppSettings _settings;
    private readonly bool _forceCpuGlyphs;
    private readonly FoliaGlyphStore _glyphStore;
    private FoliaGpuGlyphAtlas _glyphAtlas = null!;
    private int _glyphVersion;
    internal FoliaGpuEffect(FoliaPlaybackState playback, AppSettings settings, bool forceCpuGlyphs = false)
    {
        this.playback = playback;
        _settings = settings;
        _forceCpuGlyphs = forceCpuGlyphs;
        _glyphStore = new();
        _preparation = new(_glyphStore, PrepareScenePipelines);
    }
    internal const string EffectId = "folia";
    private const int Capacity = 32768;
    private ID3D12Device _device = null!;
    private SpectrumAnalyzer _analyzer = null!;
    private ID3D12RootSignature _root = null!;
    private string _rootLayoutKey = null!;
    private long _pipelineGeneration;
    private ID3D12DescriptorHeap _srv = null!, _rtv = null!, _dsv = null!;
    private ID3D12Resource _constants = null!, _instances = null!;
    // Root CBV addresses in the shared upload buffer must be 256-byte aligned.
    private const int LightConstantsOffset = 768;
    private const int ClockConstantsOffset = LightConstantsOffset + 4608;
    private Vector4* _lightData;
    private FoliaLumiere _lumiere = new();
    private FoliaCadenza _cadenza = new();
    private FoliaGlowWords _glowWords = new();
    private FoliaPartita _partita = new();
    private FoliaSonnet _sonnet = new();
    private FoliaDiorama _diorama = new();
    private FoliaFume _fume = new();
    private FoliaTilt _tilt = new();
    private FoliaPendolo _pendolo = new();
    private FoliaTempera _tempera = new();
    private FoliaMonet _monet = new();
    private int _stageGraphicsCount;
    private ID3D12PipelineState? _clockwork;
    private ID3D12Resource? _clockVertices;
    private Vector4* _clockTransforms;
    private float[]? _clockMesh;

    private FoliaBloom? _bloom;
    private FoliaBloom.Pipelines? _bloomPipelines;
    private ID3D12PipelineState? _lightField;
    private ID3D12PipelineState _vignette = null!;
    private ID3D12PipelineState? _sora;
    private ID3D12PipelineState? _print;
    private ID3D12PipelineState? _sonnetComposite;
    private readonly FoliaRealtimeMotion _realtimeMotion = new();
    private FoliaAudioResponse _lastAudioResponse = FoliaAudioResponse.Standard, _sampledAudioResponse;
    private string _lastMode = "", _lastBackground = "";
    private bool _lastCoverBackground;
    private int? _lastSubtitleFontSize;
    private const double TrackPauseGraceSeconds = .25;
    private double _secondsSincePlaying = TrackPauseGraceSeconds;
    private double _lastPosition, _stagePosition;
    private FoliaSceneRequest? _sampledRequest;
    private MediaPlaybackClock? _sampledClock;
    private double _sampledPosition;
    public bool ResetHistoryRequested
    {
        get
        {
            var sample = playback.Current;
            var request = DesiredScene(sample.Song);
            _sampledRequest = request;
            _sampledClock = sample.Clock;
            _sampledPosition = SamplePlaybackPosition(request, sample.Clock);
            _sampledWenflashOptions = ReadWenflashOptions();
            _sampledAudioResponse = _settings.FoliaAudioResponse;
            bool metaphorCut = false;
            if (_nativeStage == FoliaNativeStage.Metaphor)
            {
                int shot = ShowsSong(request.Song) ? _metaphor!.ShotAt(_sampledPosition) : -1;
                metaphorCut = _negativeInk != _settings.FoliaMetaphorNegative
                    || _metaphorShot >= 0 && shot >= 0 && shot != _metaphorShot;
            }
            return _hdrOutputChanged
                || _upload is { Complete: true } upload && upload.Scene.Request.Matches(request) && ChangesSceneTopology(request)
                || _lastCoverBackground != _settings.FoliaCoverBackground
                || AudioStopped(_sampledAudioResponse)
                || WenflashHistoryCut(request, _sampledPosition, WenflashPlaybackStopped(request, _sampledPosition, sample.Clock))
                || _nativeStage == FoliaNativeStage.Nebbia && NebbiaWindowSetting() != _nebbiaWindowSetting
                || metaphorCut;
        }
    }

    private bool AudioStopped(FoliaAudioResponse response) => response == FoliaAudioResponse.Off && _lastAudioResponse != FoliaAudioResponse.Off;

    private readonly Vector4[] _data = new Vector4[41]; // Frame cbuffer in Shared.hlsl
    private Vector4* _mappedFrame;
    private FoliaInstance* _mapped;
    private FoliaInstance[] _prepared = null!;
    private readonly ID3D12PipelineState?[] _backgrounds = new ID3D12PipelineState?[8];
    private ID3D12PipelineState _copy = null!, _sprites = null!, _lyricCoverage = null!;
    private ID3D12PipelineState? _screenSprites;
    private ID3D12PipelineState? _temporalCopy;
    private readonly ID3D12Resource?[] _textures = new ID3D12Resource?[7];
    private readonly ID3D12Resource?[] _uploads = new ID3D12Resource?[6];
    private readonly bool[] _pending = new bool[6];
    private ID3D12Resource? _depth, _motion, _reactive;
    private int _srvStride, _rtvStride, _count, _backgroundCount;
    private readonly FoliaBackgroundGeometry _geometry = new();
    private readonly FoliaMonetDrift _monetDrift = new();
    private readonly FoliaLatent _latent = new();
    private ID3D12Resource? _latentTarget;
    private ID3D12PipelineState? _latentComposite;
    private double _backgroundTime, _lineAmbient;
    private int _lineIndex = int.MinValue;
    private GpuRenderSize _size;
    private bool _sizeTargetsReady;
    private bool _temporal, _depthReadable, _hdrOutput, _hdrOutputChanged, _disposed;
    private TemporalFrame _frame;
    private FoliaTextAtlas? _atlas;
    private FoliaSong? _song;
    private object? _modeAtlasSource;
    private double _animation;
    public TemporalCamera Camera => new(.1f, 100, MathF.PI / 3);
    public ID3D12Resource Depth => _depth!;
    public ID3D12Resource Motion => _motion!;
    public ID3D12Resource Reactive => _reactive!;
    public bool CanPresentFrame => _hasScene || _scenePreparationFailed;
    public bool UsesSceneHighlights => true;
    private float _hdrPeakToWhite = 1;
    public void SetHdrOutput(bool hdr, float whiteNits = 200, float peakNits = 1000)
    {
        float peakToWhite = hdr ? peakNits / whiteNits : 1;
        _hdrOutputChanged |= _hdrOutput != hdr || _hdrPeakToWhite != peakToWhite;
        _hdrOutput = hdr;
        _hdrPeakToWhite = peakToWhite;
    }

    public void Initialize(in GpuEffectServices services)
    {
        _device = services.Device;
        _analyzer = services.Analyzer;
        _pipelineGeneration = GpuPipelineCache.Generation;
        _glyphAtlas = new(_device, _glyphStore, _forceCpuGlyphs);
        _srvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
        _rtvStride = (int)_device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);
        _srv = _device.CreateDescriptorHeap(new(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView, 36, DescriptorHeapFlags.ShaderVisible));
        _rtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 7));
        _dsv = _device.CreateDescriptorHeap(new(DescriptorHeapType.DepthStencilView, 1));
        _constants = _device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None,
            ResourceDescription.Buffer(ClockConstantsOffset + 768), ResourceStates.GenericRead);
        byte* constants = _constants.Map<byte>(0);
        _mappedFrame = (Vector4*)constants;
        _lightData = (Vector4*)(constants + LightConstantsOffset);
        _clockTransforms = (Vector4*)(constants + ClockConstantsOffset);
        _instances = _device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None, ResourceDescription.Buffer((ulong)(Capacity * sizeof(FoliaInstance))), ResourceStates.GenericRead);
        _mapped = _instances.Map<FoliaInstance>(0);
        _prepared = new FoliaInstance[Capacity];
        _root = GpuPipelineCache.CreateRootSignature(_device, new RootSignatureDescription1(RootSignatureFlags.None,
            [new RootParameter1(RootParameterType.ConstantBufferView,new RootDescriptor1(0,0),ShaderVisibility.All),
             new RootParameter1(new RootDescriptorTable1([new DescriptorRange1(DescriptorRangeType.ShaderResourceView,5,0,0,0,DescriptorRangeFlags.None),new DescriptorRange1(DescriptorRangeType.ShaderResourceView,1,6,0,6,DescriptorRangeFlags.None),new DescriptorRange1(DescriptorRangeType.ShaderResourceView,1,8,0,7,DescriptorRangeFlags.None),new DescriptorRange1(DescriptorRangeType.ShaderResourceView,1,9,0,5,DescriptorRangeFlags.None),new DescriptorRange1(DescriptorRangeType.ShaderResourceView,1,10,0,8,DescriptorRangeFlags.None)]),ShaderVisibility.Pixel),
             new RootParameter1(RootParameterType.ConstantBufferView,new RootDescriptor1(1,0),ShaderVisibility.All),
             new RootParameter1(new RootConstants(2,0,1),ShaderVisibility.Vertex),
             new RootParameter1(RootParameterType.ShaderResourceView,new RootDescriptor1(5,0),ShaderVisibility.All),
             new RootParameter1(RootParameterType.ConstantBufferView,new RootDescriptor1(3,0),ShaderVisibility.Vertex),
             new RootParameter1(RootParameterType.ShaderResourceView,new RootDescriptor1(7,0),ShaderVisibility.Vertex)],
            [Sampler(0, TextureAddressMode.Clamp), Sampler(1, TextureAddressMode.Wrap)]), out _rootLayoutKey);
        var initialSize = services.InitialSize;
        if (initialSize.OutputWidth > 0 && initialSize.OutputHeight > 0)
        {
            _size = initialSize;
            RequestScene(DesiredScene(playback.Song));
        }
        _backgrounds[0] = Pipeline("Stage", "Fullscreen", "PS");
        _copy = Pipeline("Stage", "Fullscreen", "CopyPS");
        _sprites = Pipeline("Stage", "SpriteVS", "SpritePS", sprites: true);
        _lyricCoverage = Pipeline("Stage", "LyricCoverageVS", "LyricCoveragePS", sprites: true, target: Format.R8_UNorm);
        _vignette = Pipeline("Stage", "Fullscreen", "VignettePS", sprites: true);
        SetImage(2, 128, 128, FoliaAssets.Noise(), Format.B8G8R8A8_UNorm);
        _atlas = FoliaTextAtlas.Placeholder;
        _song = FoliaSong.Empty;
        SetImage(0, 1, 1, _atlas.Pixels, Format.R16G16B16A16_Float);
        SetImage(1, 1, 1, EmptyCover, Format.R8G8B8A8_UNorm);
        SetImage(5, 1, 1, _atlas.ShadowPixels, Format.R8_UNorm);
        _modeAtlasSource = _atlas;
    }

    // The preparation worker publishes the ready scene only after these immutable
    // PSOs are available. The render worker retains the previous scene while it waits.
    private void PrepareScenePipelines(FoliaSceneRequest request, CancellationToken token)
    {
        var stage = NativeStage(request.Mode);
        PrepareModePipelines(request.Mode, token);
        PrepareNativePipelines(stage, token);
        if (request.Mode is "lumiere" or "hanabi")
            _bloomPipelines ??= new(_device, _pipelineGeneration, token);
        // Nebbia can switch to the configured shared backdrop without preparing a new lyric plan.
        if (UsesSharedBackground(stage) || stage == FoliaNativeStage.Nebbia)
            PrepareBackgroundPipelines(request.Background, request.ImageEffectIndex, token);
        if (request.PrepareBackgroundTransition)
            PrepareBackgroundTransitionPipelines(token);
    }

    private void PrepareModePipelines(string mode, CancellationToken token)
    {
        switch (mode)
        {
            case "pendolo":
                _clockwork ??= Pipeline("Stage", "ClockworkVS", "ClockworkPS", sprites: true, preparation: token);
                break;
            case "sonnet":
                _screenSprites ??= Pipeline("Stage", "SpriteVS", "SpritePS", sprites: true, screen: true, preparation: token);
                _sonnetComposite ??= Pipeline("Sonnet", "Fullscreen", "PS", sprites: true, preparation: token);
                break;
            case "tempera":
                _print ??= Pipeline("Print", "Fullscreen", "PS", preparation: token);
                break;
            case "lumiere":
                PrepareLumiereLightPipelines(token);
                break;
        }
    }

    private void PrepareBackgroundPipelines(string background, int imageEffect, CancellationToken token)
    {
        switch (background)
        {
            case "latent":
                _backgrounds[1] ??= Pipeline("mesh-gradient", "Fullscreen", "PS", preparation: token);
                _backgrounds[2] ??= Pipeline("dithering", "Fullscreen", "PS", preparation: token);
                _latentComposite ??= Pipeline("Stage", "Fullscreen", "LatentCompositePS", preparation: token);
                break;
            case "nomand":
                string shader = imageEffect == 0 ? "image-dithering" : FoliaSettings.ImageEffects[imageEffect];
                _backgrounds[3 + imageEffect] ??= Pipeline(shader, "Fullscreen", "PS", preparation: token);
                break;
            case "sora":
                _sora ??= Pipeline("Sora", "VS", "PS", sprites: true, preparation: token);
                break;
        }
    }

    private static StaticSamplerDescription Sampler(uint index, TextureAddressMode address) => new(index, Filter.MinMagMipLinear, address, address, address, 0, 0, ComparisonFunction.Never, StaticBorderColor.TransparentBlack, 0, float.MaxValue, ShaderVisibility.All, 0);
    private ID3D12PipelineState Pipeline(string file, string vs, string ps, bool sprites = false, bool temporal = false,
        bool screen = false, CancellationToken? preparation = null, Format target = Format.R16G16B16A16_Float)
    {
        preparation?.ThrowIfCancellationRequested();
        string shader = FoliaShaderLibrary.Background(file);
        int pipelineVersion = ps switch
        {
            "CopyPS" or "TemporalPS" => 18,
            "SpritePS" => 13,
            "WenflashSpritePS" => 14,
            _ => file == "Print" ? 16 : ps is "NebbiaPS" or "InkDevelopPS" ? 13 : 11
        };
        var description = new GraphicsPipelineStateDescription
        {
            RootSignature = _root,
            VertexShader = ShaderCompiler.Compile(shader, vs, "vs_5_0"),
            PixelShader = ShaderCompiler.Compile(shader, ps, "ps_5_0"),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = temporal ? [Format.R16G16B16A16_Float, Format.R16G16_Float, Format.R8_UNorm] : [target],
            DepthStencilFormat = temporal ? Format.D32_Float : Format.Unknown,
            SampleDescription = new(1, 0),
            SampleMask = uint.MaxValue,
            BlendState = screen ? new BlendDescription(Blend.One, Blend.InverseSourceColor, Blend.One, Blend.InverseSourceAlpha) : sprites ? BlendDescription.AlphaBlend : BlendDescription.Opaque,
            RasterizerState = new() { CullMode = CullMode.None, FillMode = FillMode.Solid },
            DepthStencilState = new() { DepthEnable = temporal, DepthWriteMask = DepthWriteMask.All, DepthFunc = ComparisonFunction.Always, StencilEnable = false }
        };
        string layout = $"Folia/{_rootLayoutKey}/v{pipelineVersion}/{file}/{vs}/{ps}/{sprites}/{temporal}/{screen}";
        preparation?.ThrowIfCancellationRequested();
        return preparation.HasValue
            ? GpuPipelineCache.CreateBackgroundGraphics(_device, description, layout, _pipelineGeneration)
            : GpuPipelineCache.Create(_device, description, layout);
    }

    public void ConfigureTemporal(bool enabled)
    {
        if (enabled && _temporalCopy == null)
            _temporalCopy = Pipeline("Stage", "Fullscreen", "TemporalPS", temporal: true);
        _temporal = enabled;
    }
    public void SetTemporalFrame(in TemporalFrame frame) => _frame = frame;
    public void SetBottomInsetPixels(int bottomInsetPixels) => _size = _size with { BottomInsetPixels = Math.Max(0, bottomInsetPixels) };

    public void Resize(in GpuRenderSize size)
    {
        bool renderSizeChanged = !_sizeTargetsReady || size.Width != _size.Width || size.Height != _size.Height;
        bool layoutSizeChanged = size.OutputWidth != _size.OutputWidth || size.OutputHeight != _size.OutputHeight
            || size.PixelsPerDip != _size.PixelsPerDip;
        bool hasTemporalTargets = _depth != null && _motion != null && _reactive != null && _textures[6] != null;
        bool updateTemporalTargets = renderSizeChanged || _temporal != hasTemporalTargets;
        // A retry at this size must rebuild resources if any allocation below fails.
        _sizeTargetsReady = false;
        _size = size;
        if (layoutSizeChanged)
            ResetBackgroundTransition();
        RequestScene(DesiredScene(playback.Song));
        if (renderSizeChanged)
        {
            ReleaseStageTargets();
            GpuGraphics.DisposeResource(_textures[3]);
            const Format stageFormat = Format.R16G16B16A16_Float;
            _textures[3] = Texture(stageFormat, ResourceStates.PixelShaderResource, ResourceFlags.AllowRenderTarget,
                new ClearValue(stageFormat, WenflashPaper));
            _device.CreateRenderTargetView(_textures[3]!, null, Rtv(0));
            if (_textures[4] != null)
            {
                GpuGraphics.DisposeResource(_textures[4]);
                _textures[4] = null;
                CreateStageLayer();
            }
            _bloom?.Resize(size.Width, size.Height, _textures[4]!);
            if (_latentTarget != null)
                ResizeLatent();
        }
        if (updateTemporalTargets)
            ResizeTemporalTargets(size);
        if (renderSizeChanged || layoutSizeChanged || updateTemporalTargets)
            Descriptors();
        _sizeTargetsReady = true;
    }

    private void ResizeTemporalTargets(in GpuRenderSize size)
    {
        GpuGraphics.DisposeResource(_depth);
        GpuGraphics.DisposeResource(_motion);
        GpuGraphics.DisposeResource(_reactive);
        _depth = null;
        _motion = null;
        _reactive = null;
        _depthReadable = false;
        GpuGraphics.DisposeResource(_textures[6]);
        _textures[6] = _temporal ? Texture(Format.R16G16B16A16_Float, ResourceStates.PixelShaderResource, ResourceFlags.None) : null;
        if (_temporal)
        {
            _depth = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None, ResourceDescription.Texture2D(Format.D32_Float, (uint)size.Width, (uint)size.Height, 1, 1, 1, 0, ResourceFlags.AllowDepthStencil), ResourceStates.DepthWrite, new ClearValue(Format.D32_Float, 1, 0));
            _device.CreateDepthStencilView(_depth, null, _dsv.GetCPUDescriptorHandleForHeapStart());
            _motion = Texture(Format.R16G16_Float, ResourceStates.NonPixelShaderResource, ResourceFlags.AllowRenderTarget);
            _reactive = Texture(Format.R8_UNorm, ResourceStates.NonPixelShaderResource, ResourceFlags.AllowRenderTarget);
            _device.CreateRenderTargetView(_motion, null, Rtv(2));
            _device.CreateRenderTargetView(_reactive, null, Rtv(3));
        }
    }
    private ID3D12Resource Texture(Format format, ResourceStates state, ResourceFlags flags, ClearValue? clearValue = null) =>
        _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)_size.Width, (uint)_size.Height, 1, 1, 1, 0, flags), state, clearValue);
    private CpuDescriptorHandle Rtv(int slot) => _rtv.GetCPUDescriptorHandleForHeapStart() + slot * _rtvStride;
    private void CreateStageLayer()
    {
        const Format format = Format.R16G16B16A16_Float;
        // The transparent sprite and ink passes clear this layer before drawing.
        var transparent = new ClearValue(format, new Vortice.Mathematics.Color4(0, 0, 0, 0));
        _textures[4] = Texture(format, ResourceStates.PixelShaderResource, ResourceFlags.AllowRenderTarget, transparent);
        _device.CreateRenderTargetView(_textures[4]!, null, Rtv(1));
    }

    public void PrepareFrame(double elapsedSeconds, int detail)
    {
        bool hdrOutputChanged = _hdrOutputChanged;
        _hdrOutputChanged = false;
        if (hdrOutputChanged)
            DiscardBackgroundSnapshot();
        AdvanceBackgroundTransition(elapsedSeconds);
        for (int i = 0; i < _uploads.Length; i++)
            if (!_pending[i])
            {
                GpuGraphics.DisposeResource(_uploads[i]);
                _uploads[i] = null;
            }
        bool showedSong = _lyricsVisible;
        var previousScene = _activeScene;
        var sample = playback.Current;
        var request = _sampledRequest ?? DesiredScene(sample.Song);
        _wenflashOptions = _sampledRequest.HasValue ? _sampledWenflashOptions : ReadWenflashOptions();
        var audioResponse = _sampledRequest.HasValue ? _sampledAudioResponse : _settings.FoliaAudioResponse;
        var response = new FoliaAudioProfile(audioResponse);
        bool audioStopped = AudioStopped(audioResponse);
        if (audioStopped)
            DiscardBackgroundSnapshot();
        _sampledRequest = null;
        // Use the same song and clock samples as the pre-frame hard-cut check.
        var clock = _sampledClock ?? sample.Clock;
        double position = _sampledClock != null ? _sampledPosition : SamplePlaybackPosition(request, clock);
        _sampledClock = null;
        float wenflashStep = WenflashHandoffStep(elapsedSeconds);
        bool wenflashStopped = WenflashPlaybackStopped(request, position, clock);
        bool wenflashSeek = _nativeStage == FoliaNativeStage.Wenflash && !wenflashStopped
            && WenflashTimelineSeek(request, position, clock, elapsedSeconds);
        BeginWenflashFrame(request, wenflashStep, wenflashStopped, restart: wenflashSeek && position <= WenflashOpeningSeconds);
        BeginOverprintFrame(request, elapsedSeconds, clock.Stopped);
        bool songChanged = UpdatePreparedScene(request);
        var song = _song!;
        _nativeStage = ActiveNativeStage();
        PrepareStageTargets(_nativeStage, !song.IsLightTheme || _activeRequest.Mode is "tempera" or "lumiere");
        bool native = _nativeStage != FoliaNativeStage.None;
        bool nebbia = _nativeStage == FoliaNativeStage.Nebbia;
        if (nebbia)
            _nebbiaWindowSetting = NebbiaWindowSetting();
        bool windowBackdrop = nebbia && _nebbiaWindowSetting % 3 == 2;
        bool sharedBackground = UsesSharedBackground(_nativeStage);
        string mode = _hasScene ? _activeRequest.Mode : "classic";
        string backgroundMode = _hasScene && (sharedBackground || windowBackdrop) ? _activeRequest.Background : "common";
        float fontScale = _hasScene ? _activeRequest.Scale : 1;
        bool wenflash = _nativeStage == FoliaNativeStage.Wenflash;
        if (wenflash && wenflashStopped)
        {
            if (clock.Stopped) _wenflashLastStoppedFrame = Stopwatch.GetTimestamp();
            _lyricsVisible = false;
        }
        else _wenflashLastStoppedFrame = 0;
        if (mode != FoliaSettings.OverprintMode)
            _overprintOpacity = 0;
        else if (clock.Stopped)
            _lyricsVisible = false;
        bool wenflashNoLyrics = wenflash && (wenflashStopped || WenflashSettledWithoutLyrics(request));
        bool wenflashCut = SampleWenflashPolarity(position, wenflashNoLyrics, wenflashSeek, wenflashStep);
        if (wenflash)
            _wenflashInkOpacity = _lyricsVisible && _wenflash!.HasStarted(position)
                ? Math.Min(1, _wenflashInkOpacity + wenflashStep) : _wenflashExitOpacity;
        double delta = Math.Clamp(elapsedSeconds, 0, .1);
        _secondsSincePlaying = clock.Playing ? 0 : Math.Min(TrackPauseGraceSeconds, _secondsSincePlaying + Math.Max(0, elapsedSeconds));
        bool awaitingTrack = !_lyricsVisible || request.Song.LyricsPending && request.Song.Lines.Length == 0;
        // SMTC can briefly report stopped while the next song and its timeline arrive.
        bool ambientPlaying = clock.Playing || awaitingTrack && _secondsSincePlaying < TrackPauseGraceSeconds;
        bool modeChanged = _lastMode != mode;
        bool backgroundChanged = _lastBackground != backgroundMode;
        int imageEffectIndex = _hasScene ? _activeRequest.ImageEffectIndex : 0;
        int modeIndex = FoliaSettings.IndexOf(FoliaSettings.LyricModes, mode);
        int? subtitleFontSize = _settings.BottomSubtitleEnabled && (native || FoliaLyricLayout.UsesBottomSubtitle(modeIndex))
            ? _settings.SubtitleFontSize : null;
        bool seek = Math.Abs(position - _lastPosition) > .5;
        bool motionReset = songChanged || modeChanged || seek || elapsedSeconds > .25;
        bool localHistoryCut = showedSong != _lyricsVisible || !ReferenceEquals(previousScene, _activeScene)
            || _lyricsVisible && seek
            || (_lyricsVisible || wenflash && _wenflashExitOpacity > 0 || _overprintOpacity > 0)
                && _lastSubtitleFontSize != subtitleFontSize;
        _lastSubtitleFontSize = subtitleFontSize;
        using var audio = response.Enabled ? _analyzer.ReadFrame() : default;
        ReadOnlySpan<float> features = response.Enabled ? audio.CurrentFeatures : default;
        bool realtimeMotion = response.Enabled && (!response.IsCustom || _settings.FoliaRealtimeMotion);
        var motion = _realtimeMotion.Update(features, elapsedSeconds,
            realtimeMotion && (native && _nativeStage != FoliaNativeStage.Wenflash
                || mode is "sonnet" or "diorama" or "pendolo"), clock.Playing, motionReset);
        if (response.IsCustom)
            motion = mode switch
            {
                "sonnet" => motion.Scale(_settings.FoliaSonnetMotionStrength),
                "diorama" => motion.Scale(_settings.FoliaDioramaMotionStrength),
                "pendolo" => motion.Scale(_settings.FoliaPendoloMotionStrength),
                _ => motion
            };
        else if (motion.Active)
            motion = motion with { ResponseGain = response.Gain };
        _sonnet.Motion = mode == "sonnet" ? motion : default;
        _diorama.SetMotion(mode == "diorama" ? motion : default, motionReset || audioStopped);
        _pendolo.Motion = mode == "pendolo" ? motion : default;
        _lastMode = mode;
        _lastBackground = backgroundMode;
        _lastCoverBackground = _settings.FoliaCoverBackground;
        _lastAudioResponse = audioResponse;
        _lastPosition = position;
        if (_lyricsVisible)
            _stagePosition = position;
        else if (ambientPlaying)
            _stagePosition += delta;
        float energy = response.Enabled ? response.Curve(Math.Clamp(features[FeatureIndex.Energy], 0, 1)) : 0;
        float bass = response.Enabled ? features[FeatureIndex.Bass] : 0;
        _sonnet.SetAudio(features, elapsedSeconds, clock.Playing && mode == "sonnet", response);
        if (backgroundChanged)
        {
            _backgroundTime = 0;
            _animation = 0;
        }
        _backgroundTime += delta;
        if (ambientPlaying)
            _animation += delta;
        int lineIndex = _lyricsVisible ? FoliaLyricLayout.FindLine(_atlas!.Lines, position) : -1;
        if (modeChanged || songChanged || _lineIndex != lineIndex)
            _lineAmbient = 0;
        else
            _lineAmbient += delta;
        _lineIndex = lineIndex;
        // PrepareFrame follows the preceding-frame fence. Exclusive mode resources can
        // be released here instead of retaining the largest visited mode until shutdown.
        bool needsBloom = mode is "lumiere" or "hanabi";
        if (!needsBloom && _bloom != null)
        {
            _bloom.Dispose();
            _bloom = null;
        }
        bool needsLayer = windowBackdrop || _nativeStage is not (FoliaNativeStage.None or FoliaNativeStage.Nebbia)
            || mode is "sonnet" or "tempera" or "lumiere" || backgroundMode == "latent";
        if (needsLayer && _textures[4] == null)
        {
            CreateStageLayer();
            Descriptors();
        }
        else if (!needsLayer && _textures[4] != null)
        {
            GpuGraphics.DisposeResource(_textures[4]);
            _textures[4] = null;
            Descriptors();
        }
        if (needsBloom && _bloom == null)
        {
            _bloom = new FoliaBloom(_device, _bloomPipelines!);
            _bloom.Resize(_size.Width, _size.Height, _textures[4]!);
        }
        if (backgroundMode != "latent" && _latentTarget != null)
        {
            GpuGraphics.DisposeResource(_latentTarget);
            _latentTarget = null;
        }
        if (mode != "pendolo" && _clockVertices != null)
        {
            GpuGraphics.DisposeResource(_clockVertices);
            _clockVertices = null;
            _clockMesh = null;
        }
        _data[0] = new(_size.Width, _size.Height, _size.OutputWidth, _size.OutputHeight);
        _data[1] = new(backgroundMode is "monet" or "nomand" ? (float)_backgroundTime : (float)_animation, (float)position, energy, (float)elapsedSeconds);
        _data[2] = new(FoliaSettings.IndexOf(FoliaSettings.BackgroundModes, backgroundMode), modeIndex, imageEffectIndex, 1);
        _data[27] = _data[3];
        _data[3] = new(_temporal ? _frame.JitterX : 0, _temporal ? _frame.JitterY : 0,
            _frame.Reset || wenflashCut || audioStopped || hdrOutputChanged ? 1 : 0, localHistoryCut ? 1 : 0);
        _data[40] = new(_hdrOutput ? 1 : 0, _hdrPeakToWhite, 0, 0);
        for (int i = 0; i < 10; i++)
            _data[4 + i] = new(song.Palette[i % song.Palette.Length], 1);
        _data[14] = new(_atlas!.Width, _atlas.Height, song.CoverWidth, song.CoverHeight);
        _data[15] = new(_settings.FoliaCoverBackground ? 1 : 0, FoliaDistanceField.Range, _size.PixelsPerDip, _temporal ? 1 : 0);
        _data[16] = new(_monetDrift.At(_backgroundTime), 0);
        _data[17] = _data[6];
        _data[18] = _data[5];
        _data[19] = _data[6];
        _data[20] = _data[5];
        _data[21] = _data[4];
        _data[22] = _data[7];
        if (backgroundMode == "latent")
        {
            if (_latentTarget == null)
                ResizeLatent();
        }
        _latent.Update(_settings, backgroundMode == "latent", !ambientPlaying, elapsedSeconds, features, response,
            _data.AsSpan(17, 6), out _data[23], out _data[24], out _data[25]);
        // Upload heaps are write-combined. Layout and camera passes read earlier instances;
        // perform those passes in cached CPU memory, then upload once with the SIMD span copy.
        var instances = _prepared.AsSpan();
        float dpi = float.IsFinite(_size.PixelsPerDip) && _size.PixelsPerDip > 0 ? _size.PixelsPerDip : 1f;
        float layoutWidth = _hasScene ? _activeRequest.Width : _size.OutputWidth / dpi;
        float layoutHeight = _hasScene ? _activeRequest.Height : _size.OutputHeight / dpi;
        if (nebbia)
        {
            if (songChanged && _nebbiaTime > 1000)
                _nebbiaTime = 0;
            if (clock.Playing)
                _nebbiaTime = (_nebbiaTime + delta) % 3600;
        }
        bool hasBackgroundGeometry = (sharedBackground || windowBackdrop) && (mode != "fume" || backgroundMode != "common");
        if (audioStopped)
            _geometry.ClearLegacyAudio();
        if (response.IsCustom && hasBackgroundGeometry && ambientPlaying)
            _geometry.SampleLegacyAudio(features);
        bool drawCommonGeometry = hasBackgroundGeometry && backgroundMode == "common" && !_wenflashMonochrome;
        // Loopback audio can play without an SMTC session. A known pause still holds the current size.
        _geometry.UpdateRealtimeAudio(audio, (float)delta, drawCommonGeometry && realtimeMotion,
            playing: clock.Playing || clock.Timestamp == 0, reset: motionReset || backgroundChanged);
        _backgroundCount = drawCommonGeometry
            ? _geometry.Write(instances, song, realtimeMotion, (float)_animation, layoutWidth, layoutHeight, response.Gain)
            : 0;
        if ((int)_data[2].Y == 12)
        {
            _lumiere.Update(_settings, new Span<Vector4>(_lightData, 52), song, _stagePosition, _size.Width, _size.Height, bass, response);
        }
        if ((int)_data[2].Y == 1)
        {
            _cadenza.FrameDelta = (float)elapsedSeconds;
            _cadenza.Energy = clock.Playing ? energy : 0;
        }
        if ((int)_data[2].Y == 3)
        {
            _fume.SetAudio(features, clock.Playing, response);
        }
        if ((int)_data[2].Y == 8)
        {
            _diorama.Energy = energy;
            _diorama.FrameDelta = (float)elapsedSeconds;
            _diorama.SetSurfaceAudio(features, elapsedSeconds, position, clock.Playing, motionReset, response);
            if (modeChanged)
                _diorama.ResetMotion();
        }
        if (mode == "pendolo" && _pendolo.Mesh.Length > 0)
        {
            int active = _atlas.Timeline.FindActive(lineIndex, position);
            _pendolo.Update(elapsedSeconds, position, active, bass, ambientPlaying, lineIndex, _atlas.Lines.Length, response);
            _pendolo.WriteTransforms(new Span<Vector4>(_clockTransforms, 33));
            if (!ReferenceEquals(_clockMesh, _pendolo.Mesh))
            {
                // The preceding-frame fence also permits updating colors in the existing
                // upload buffer when the new mesh fits.
                ulong bytes = (ulong)_pendolo.Mesh.Length * sizeof(float);
                if (_clockVertices == null || _clockVertices.Description.Width < bytes)
                {
                    GpuGraphics.DisposeResource(_clockVertices);
                    _clockVertices = _device.CreateCommittedResource(new HeapProperties(HeapType.Upload), HeapFlags.None,
                        ResourceDescription.Buffer(bytes), ResourceStates.GenericRead);
                }
                _pendolo.Mesh.AsSpan().CopyTo(new Span<float>(_clockVertices.Map<float>(0), _pendolo.Mesh.Length));
                _clockVertices.Unmap(0);
                _clockMesh = _pendolo.Mesh;
            }
        }
        _glowWords.FrameDelta = (float)elapsedSeconds;
        if (_glowWords.Chat is { } chat) chat.Delta = (float)elapsedSeconds;
        _glowWords.Energy = clock.Playing ? energy : 0;
        _monet.FrameDelta = (float)elapsedSeconds;
        _glowWords.Begin(lineIndex, (int)_data[2].Y, position);
        _data[38] = _data[39] = default;
        float bottomInsetDip = _size.BottomInsetPixels / dpi;
        bool stageReset = wenflash ? songChanged || modeChanged || wenflashSeek : motionReset;
        var foreground = instances[_backgroundCount..];
        if (native)
            _count = WriteNativeStage(foreground, _stagePosition, layoutWidth, layoutHeight, fontScale, lineIndex, motion, stageReset, subtitleFontSize, bottomInsetDip);
        else if (mode == FoliaSettings.OverprintMode)
            _count = WriteOverprint(foreground, layoutWidth, layoutHeight, bottomInsetDip, lineIndex, subtitleFontSize, elapsedSeconds);
        else
            _count = FoliaLyricLayout.Write(_settings, foreground, _atlas, song, _stagePosition, (float)_lineAmbient, modeIndex, layoutWidth, layoutHeight, fontScale, _lumiere, _cadenza, _tempera, _sonnet, _diorama, _fume, _tilt, _pendolo, _glowWords, _partita, _monet, subtitleFontSize, _lyricsVisible, lineIndex, bottomInsetDip);
        if (_hdrOutput && (_count != 0 || mode == "lumiere" && _lumiere.HasScene))
        {
            if (_nativeStage is FoliaNativeStage.Metaphor or FoliaNativeStage.Nebbia)
                _data[40].W = 3;
            else if (_lyricPaperMask != null)
                _data[40].W = mode == "lumiere" ? 4 : mode == "tempera" && _settings.FoliaTemperaPostProcess ? 2 : 1;
        }
        if (mode == "sonnet")
        {
            var overlay = new FoliaPainter(instances[(_backgroundCount + _count)..], layoutWidth, layoutHeight, bottomInsetDip);
            _sonnet.WriteOverlay(_settings, ref overlay, song.Palette[1]);
            _count += overlay.Count;
        }
        _data[26] = mode == "sonnet" ? _sonnet.PostProcess : new(_tempera.PostSeed, 0, 0, 0);
        _data[28] = mode == "pendolo" ? new(_pendolo.Motion.OnsetAmount, _pendolo.Motion.LowAmount, 0, 0) : Vector4.Zero;
        _data[29] = new(_settings.FoliaSonnetPostProcess ? 1 : 0, 0, 0, 0);
        WriteTuning();
        _stageGraphicsCount = mode switch { "tempera" => _tempera.GraphicsCount, "sonnet" => _sonnet.GraphicsCount,
            "pendolo" => _pendolo.GraphicsCount, _ => 0 };
        _data[8] = new(mode == "tempera" && _atlas.Lines.Length == 0 ? song.Palette[1] : _tempera.InkColor, 1);
        _data[9] = new(mode == "tempera" && _atlas.Lines.Length == 0 ? song.Palette[0] : _tempera.PaperColor, 1);
        if (wenflash)
            PrepareWenflashFrame(instances.Slice(_backgroundCount, _nativeForegroundCount), wenflashNoLyrics, (float)delta);
        // Assemble and read frame state in cached CPU memory. Write-combined GPU memory is write-only here.
        _data.AsSpan().CopyTo(new Span<Vector4>(_mappedFrame, _data.Length));
        instances[..(_backgroundCount + _count)].CopyTo(new Span<FoliaInstance>(_mapped, Capacity));
    }

    public void RecordScene(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target)
    {
        _glyphAtlas.RecordGrowth(commands);
        if (_upload is { } upload && upload.Scene.Request.Matches(_requested))
            upload.Record(commands);
        UploadImages(commands);
        if (!CanPresentFrame) return;
        SetFoliaState(commands);
        if ((int)_data[2].Y != 11) RecordLyricCoverage(commands);
        if (_nativeStage == FoliaNativeStage.None)
            RecordSharedStage(commands);
        else
            RecordNativeStage(commands);
        RecordStageOutput(commands, target);
    }

    private void RecordSharedBackground(ID3D12GraphicsCommandList commands)
    {
        int background = (int)_data[2].X;
        if (background == 1)
            RenderLatent(commands);
        else
            Background(commands, background == 3 ? 3 + (int)_data[2].Z : 0, 3, 0);
        if (background == 4)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.OMSetRenderTargets(Rtv(0));
            Bind(commands, 0);
            commands.SetPipelineState(_sora!);
            commands.DrawInstanced(6, 150, 0, 0);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        if (_backgroundCount > 0)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.OMSetRenderTargets(Rtv(0));
            Bind(commands, 0);
            commands.SetPipelineState(_sprites);
            SetInstanceOffset(commands, 0);
            commands.DrawInstanced(6, (uint)_backgroundCount, 0, 0);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        if (background == 0)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.OMSetRenderTargets(Rtv(0));
            Bind(commands, 0);
            commands.SetPipelineState(_vignette);
            commands.DrawInstanced(3, 1, 0, 0);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        RecordBackgroundTransition(commands);
    }

    private void RecordSharedStage(ID3D12GraphicsCommandList commands)
    {
        RecordSharedBackground(commands);
        int mode = (int)_data[2].Y;
        if (_count == 0 && mode is not (11 or 12)) return;
        if (mode == 12)
        {
            RenderLumiere(commands);
            return;
        }
        if (mode == 10)
        {
            RenderSonnet(commands);
            return;
        }

        bool tempera = mode == 11;
        if (!tempera || _stageGraphicsCount > 0)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.OMSetRenderTargets(Rtv(0));
            Bind(commands, 0);
            if (mode == 9 && _clockVertices != null)
            {
                DrawSprites(commands, _backgroundCount, _stageGraphicsCount);
                commands.SetPipelineState(_clockwork!);
                commands.SetGraphicsRootConstantBufferView(5, _constants.GPUVirtualAddress + ClockConstantsOffset);
                commands.SetGraphicsRootShaderResourceView(6, _clockVertices.GPUVirtualAddress);
                commands.DrawInstanced((uint)(_clockMesh!.Length / 7), 1, 0, 0);
                DrawSprites(commands, _backgroundCount + _stageGraphicsCount, _count - _stageGraphicsCount);
            }
            else
                DrawSprites(commands, _backgroundCount, tempera ? _stageGraphicsCount : _count);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        if (!tempera) return;

        RecordLyricCoverage(commands);
        // Tempera's inverse ink samples the composed backdrop while drawing into a separate target.
        CopyScratch(commands, 3, 4, ResourceStates.RenderTarget);
        commands.OMSetRenderTargets(Rtv(1));
        Bind(commands, 2);
        DrawSprites(commands, _backgroundCount + _stageGraphicsCount, _count - _stageGraphicsCount);
        commands.ResourceBarrierTransition(_textures[4]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        if (!_settings.FoliaTemperaPostProcess)
            CopyScratch(commands, 4, 3, ResourceStates.PixelShaderResource);
        else
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.OMSetRenderTargets(Rtv(0));
            Bind(commands, 1);
            commands.SetPipelineState(_print!);
            commands.DrawInstanced(3, 1, 0, 0);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
    }

    private void RecordLyricCoverage(ID3D12GraphicsCommandList commands)
    {
        if (_data[40].W <= 0 || _data[40].W == 3) return;
        var mask = _lyricPaperMask!;
        var target = Rtv(6);
        commands.ResourceBarrierTransition(mask, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        commands.ClearRenderTargetView(target, default(Color4));
        commands.OMSetRenderTargets(target);
        // Tempera needs the backdrop here. Table 3 omits the mask SRV while it is the render target.
        Bind(commands, 3);
        commands.SetPipelineState(_lyricCoverage);
        SetInstanceOffset(commands, (uint)_backgroundCount);
        commands.DrawInstanced(6, (uint)_count, 0, 0);
        if (_data[40].W == 4)
        {
            commands.SetPipelineState(_lumiereSpriteCoverage!);
            commands.DrawInstanced(6, (uint)_count, 0, 0);
        }
        commands.ResourceBarrierTransition(mask, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }

    private void RecordStageOutput(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target)
    {
        Bind(commands, 2);
        if (_temporal)
        {
            if (_depthReadable)
                commands.ResourceBarrierTransition(_depth!, ResourceStates.NonPixelShaderResource, ResourceStates.DepthWrite);
            commands.ResourceBarrierTransition(_motion!, ResourceStates.NonPixelShaderResource, ResourceStates.RenderTarget);
            commands.ResourceBarrierTransition(_reactive!, ResourceStates.NonPixelShaderResource, ResourceStates.RenderTarget);
            CpuDescriptorHandle* targets = stackalloc CpuDescriptorHandle[3] { target, Rtv(2), Rtv(3) };
            commands.OMSetRenderTargets(3, targets, false, _dsv.GetCPUDescriptorHandleForHeapStart());
            commands.SetPipelineState(_temporalCopy!);
            commands.DrawInstanced(3, 1, 0, 0);
            commands.ResourceBarrierTransition(_depth!, ResourceStates.DepthWrite, ResourceStates.NonPixelShaderResource);
            _depthReadable = true;
            commands.ResourceBarrierTransition(_motion!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource);
            commands.ResourceBarrierTransition(_reactive!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource);
        }
        else
        {
            commands.OMSetRenderTargets(target);
            commands.SetPipelineState(_copy);
            commands.DrawInstanced(3, 1, 0, 0);
        }
        if (_temporal)
            CopyScratch(commands, 3, 6, ResourceStates.PixelShaderResource);
    }
    private void Bind(ID3D12GraphicsCommandList commands, int table)
    {
        // Texture SRVs belong to pixel shaders; only the immutable upload instance buffer is shared with VS.
        commands.SetGraphicsRootDescriptorTable(1, _srv.GetGPUDescriptorHandleForHeapStart() + table * 9 * _srvStride);
        commands.SetGraphicsRootShaderResourceView(4, _instances.GPUVirtualAddress);
    }
    private void Background(ID3D12GraphicsCommandList commands, int shader, int texture, int table)
    {
        commands.ResourceBarrierTransition(_textures[texture]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        commands.OMSetRenderTargets(Rtv(texture - 3));
        Bind(commands, table);
        commands.SetPipelineState(_backgrounds[shader]!);
        commands.DrawInstanced(3, 1, 0, 0);
        commands.ResourceBarrierTransition(_textures[texture]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
    public void RecordOverlay(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target)
    {
    }
    private void CopyScratch(ID3D12GraphicsCommandList commands, int source, int destination, ResourceStates after)
    {
        commands.ResourceBarrierTransition(_textures[source]!, ResourceStates.PixelShaderResource, ResourceStates.CopySource);
        commands.ResourceBarrierTransition(_textures[destination]!, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
        commands.CopyResource(_textures[destination]!, _textures[source]!);
        commands.ResourceBarrierTransition(_textures[source]!, ResourceStates.CopySource, ResourceStates.PixelShaderResource);
        commands.ResourceBarrierTransition(_textures[destination]!, ResourceStates.CopyDest, after);
    }
    private static void SetInstanceOffset(ID3D12GraphicsCommandList commands, uint offset)
        => commands.SetGraphicsRoot32BitConstants(3, 1, &offset, 0);
    private void DrawSprites(ID3D12GraphicsCommandList commands, int first, int count)
    {
        if (count <= 0) return;
        commands.SetPipelineState(_sprites);
        SetInstanceOffset(commands, (uint)first);
        commands.DrawInstanced(6, (uint)count, 0, 0);
    }
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try { _preparation.Dispose(); }
        catch (Exception error) { App.WriteCrashLog("Folia preparation shutdown", error.Message, error); }
        _upload?.Dispose();
        _activeScene?.Dispose();
        _upload = _activeScene = null;
        _glyphAtlas?.Dispose();
        _glyphStore.Dispose();
        _hasScene = _hasRequest = _scenePreparationFailed = _lyricsVisible = false;
        _atlas = null;
        _song = null;
        _modeAtlasSource = null;
        _requested = _activeRequest = default;
        _prepared = [];
        _lumiere = null!;
        _cadenza = null!;
        _glowWords = null!;
        _partita = null!;
        _sonnet = null!;
        _diorama = null!;
        _fume = null!;
        _tilt = null!;
        _pendolo = null!;
        _clockMesh = null;
        _tempera = null!;
        _monet = null!;
        DisposeNativeStages();
        _latent.SetPalette(FoliaSong.Empty, []);
        foreach (var p in _backgrounds)
            GpuGraphics.DisposeResource(p);
        foreach (var t in _textures)
            GpuGraphics.DisposeResource(t);
        foreach (var u in _uploads)
            GpuGraphics.DisposeResource(u);
        GpuGraphics.DisposeResource(_depth);
        GpuGraphics.DisposeResource(_motion);
        GpuGraphics.DisposeResource(_reactive);
        GpuGraphics.DisposeResource(_copy);
        GpuGraphics.DisposeResource(_sprites);
        GpuGraphics.DisposeResource(_lyricCoverage);
        GpuGraphics.DisposeResource(_screenSprites);
        GpuGraphics.DisposeResource(_temporalCopy);
        GpuGraphics.DisposeResource(_root);
        GpuGraphics.DisposeResource(_srv);
        GpuGraphics.DisposeResource(_rtv);
        GpuGraphics.DisposeResource(_dsv);
        GpuGraphics.DisposeResource(_instances);
        GpuGraphics.DisposeResource(_constants);
        GpuGraphics.DisposeResource(_lightField);
        GpuGraphics.DisposeResource(_lightFieldWithCoverage);
        GpuGraphics.DisposeResource(_lumiereSpriteCoverage);
        _bloom?.Dispose();
        GpuGraphics.DisposeResource(_bloomPipelines);
        GpuGraphics.DisposeResource(_vignette);
        ResetBackgroundTransition();
        GpuGraphics.DisposeResource(_backgroundSnapshot);
        GpuGraphics.DisposeResource(_backgroundBlend);
        GpuGraphics.DisposeResource(_sora);
        GpuGraphics.DisposeResource(_print);
        GpuGraphics.DisposeResource(_sonnetComposite);
        GpuGraphics.DisposeResource(_latentTarget);
        GpuGraphics.DisposeResource(_latentComposite);
        GpuGraphics.DisposeResource(_clockwork);
        GpuGraphics.DisposeResource(_clockVertices);
    }
}
