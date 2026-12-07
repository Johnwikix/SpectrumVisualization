using System;
using System.Numerics;
using System.Threading;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects.Folia;

// The values are shared with the stage shaders, independently of the settings menu order.
internal enum FoliaNativeStage { None, Hanabi, Metaphor, Nebbia, Wenflash = 5 }

internal sealed unsafe partial class FoliaGpuEffect
{
    private FoliaHanabi? _hanabi;
    private FoliaMetaphor? _metaphor;
    private FoliaNebbia? _nebbia;
    private WenflashLyricStage? _wenflash;
    private FoliaNativeStage _nativeStage, _targetStage;
    private ID3D12PipelineState? _hanabiSky, _inkField, _inkDevelop, _windowMask, _windowScene;
    private ID3D12Resource? _inkTint, _windowTexture;
    private ID3D12Resource? _lyricPaperMask;
    private ID3D12PipelineState? _windowFogPipeline;
    private ID3D12Resource? _windowFog;
    private ID3D12DescriptorHeap? _stageRtv;
    private int _windowWidth, _windowHeight, _nativeForegroundCount, _metaphorShot = -1;
    private int _windowFogWidth, _windowFogHeight;
    private float _hanabiBloom;
    private bool _negativeInk;
    private int _nebbiaWindowSetting;
    private double _nebbiaTime;

    internal static FoliaNativeStage NativeStage(ReadOnlySpan<char> mode) => mode switch
    {
        "hanabi" => FoliaNativeStage.Hanabi,
        "metaphor" => FoliaNativeStage.Metaphor,
        "nebbia" => FoliaNativeStage.Nebbia,
        FoliaSettings.WenflashMode => FoliaNativeStage.Wenflash,
        _ => FoliaNativeStage.None
    };

    private int NebbiaWindowSetting()
    {
        int behind = _settings.FoliaNebbiaBehind switch { "aquarium" => 1, "backdrop" => 2, _ => 0 };
        int glass = _settings.FoliaNebbiaGlass switch { "dew" => 1, "snow" => 2, _ => 0 };
        return behind + glass * 3;
    }

    private FoliaNativeStage ActiveNativeStage() =>
        _hasScene ? NativeStage(_activeRequest.Mode) : FoliaNativeStage.None;

    private static bool UsesSharedBackground(FoliaNativeStage stage) =>
        stage is FoliaNativeStage.None or FoliaNativeStage.Wenflash;

    private void PrepareNativePipelines(FoliaNativeStage stage, CancellationToken token)
    {
        switch (stage)
        {
            case FoliaNativeStage.Hanabi:
                _hanabiSky ??= Pipeline("LyricMaterials", "Fullscreen", "HanabiSkyPS", preparation: token);
                break;
            case FoliaNativeStage.Metaphor:
                _inkField ??= StagePipeline("Stage", "SpriteVS", "InkFieldPS", token, new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One),
                    Format.R16G16B16A16_Float, Format.R16G16B16A16_Float, depth: false, version: 11);
                _inkDevelop ??= Pipeline("LyricMaterials", "Fullscreen", "InkDevelopPS", preparation: token);
                break;
            case FoliaNativeStage.Nebbia:
                var maximum = new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One);
                maximum.RenderTarget[0].BlendOperation = BlendOperation.Max;
                maximum.RenderTarget[0].BlendOperationAlpha = BlendOperation.Max;
                _windowMask ??= StagePipeline("Stage", "SpriteVS", "WindowMaskPS", token, maximum, Format.R8G8B8A8_UNorm);
                _windowScene ??= Pipeline("LyricMaterials", "Fullscreen", "NebbiaPS", preparation: token);
                _windowFogPipeline ??= Pipeline("LyricMaterials", "Fullscreen", "NebbiaFogPS", preparation: token);
                break;
            case FoliaNativeStage.Wenflash:
                PrepareWenflashPipelines(token);
                break;
        }
    }

    private void PrepareStageTargets(FoliaNativeStage stage, bool allowSharedLyricMask)
    {
        bool wenflashMask = stage == FoliaNativeStage.Wenflash && _hdrOutput && !_wenflashOptions.Monochrome;
        bool lyricMask = _hdrOutput && (stage == FoliaNativeStage.Hanabi || stage == FoliaNativeStage.None && allowSharedLyricMask);
        if (stage == _targetStage && wenflashMask == (_wenflashTextMask != null) && lyricMask == (_lyricPaperMask != null))
            return;
        ReleaseStageTargets();
        switch (stage)
        {
            case FoliaNativeStage.Metaphor:
                _stageRtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 1));
                _inkTint = StageTarget(Format.R16G16B16A16_Float, _size.Width, _size.Height, 0);
                break;
            case FoliaNativeStage.Nebbia:
                _stageRtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 2));
                _windowWidth = Math.Max(1, (_size.Width + 1) / 2);
                _windowHeight = Math.Max(1, (_size.Height + 1) / 2);
                _windowTexture = StageTarget(Format.R8G8B8A8_UNorm, _windowWidth, _windowHeight, 0);
                _windowFogWidth = 2 * Math.Max(1, (_size.Width + 3) / 4);
                _windowFogHeight = Math.Max(1, (_size.Height + 3) / 4);
                _windowFog = StageTarget(Format.R16G16B16A16_Float, _windowFogWidth, _windowFogHeight, 1);
                break;
            case FoliaNativeStage.Wenflash when wenflashMask:
                _stageRtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 1));
                _wenflashTextMask = StageTarget(Format.R8_UNorm, _size.Width, _size.Height, 0,
                    new ClearValue(Format.R8_UNorm, default(Color4)));
                break;
        }
        if (lyricMask)
        {
            var clear = new ClearValue(Format.R8_UNorm, default(Color4));
            _lyricPaperMask = Texture(Format.R8_UNorm, ResourceStates.PixelShaderResource, ResourceFlags.AllowRenderTarget, clear);
            _device.CreateRenderTargetView(_lyricPaperMask, null, Rtv(6));
        }
        _targetStage = stage;
        Descriptors();
    }

    private ID3D12PipelineState StagePipeline(string file, string vs, string ps, CancellationToken token, in BlendDescription blend,
        Format color, Format geometry = Format.Unknown, bool depth = true, int version = 10)
    {
        token.ThrowIfCancellationRequested();
        string source = FoliaShaderLibrary.Background(file);
        bool multipleTargets = geometry != Format.Unknown;
        bool mesh = multipleTargets && depth;
        var description = new GraphicsPipelineStateDescription
        {
            RootSignature = _root,
            VertexShader = ShaderCompiler.Compile(source, vs, "vs_5_0"),
            PixelShader = ShaderCompiler.Compile(source, ps, "ps_5_0"),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = multipleTargets ? [color, geometry] : [color],
            DepthStencilFormat = mesh ? Format.D32_Float : Format.Unknown,
            BlendState = blend,
            SampleDescription = new(1, 0),
            SampleMask = uint.MaxValue,
            RasterizerState = new() { CullMode = CullMode.None, FillMode = FillMode.Solid },
            DepthStencilState = new() { DepthEnable = mesh, DepthWriteMask = DepthWriteMask.All, DepthFunc = ComparisonFunction.LessEqual, StencilEnable = false }
        };
        token.ThrowIfCancellationRequested();
        return GpuPipelineCache.CreateBackgroundGraphics(_device, description,
            $"Folia/{_rootLayoutKey}/v{version}/{file}/{vs}/{ps}/{color}/{geometry}/{mesh}", _pipelineGeneration);
    }

    private CpuDescriptorHandle NativeRtv(int slot) => _stageRtv!.GetCPUDescriptorHandleForHeapStart() + slot * _rtvStride;

    private ID3D12Resource StageTarget(Format format, int width, int height, int index, ClearValue? clear = null)
    {
        var resource = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)width, (uint)height, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget), ResourceStates.PixelShaderResource, clear);
        _device.CreateRenderTargetView(resource, null, NativeRtv(index));
        return resource;
    }

    private void ReleaseStageTargets()
    {
        GpuGraphics.DisposeResource(_windowTexture);
        GpuGraphics.DisposeResource(_windowFog);
        _windowFog = null;
        GpuGraphics.DisposeResource(_inkTint);
        _inkTint = null;
        GpuGraphics.DisposeResource(_wenflashTextMask);
        _wenflashTextMask = null;
        GpuGraphics.DisposeResource(_lyricPaperMask);
        _lyricPaperMask = null;
        GpuGraphics.DisposeResource(_stageRtv);
        _windowTexture = null;
        _stageRtv = null;
        _targetStage = FoliaNativeStage.None;
    }

    private void DisposeNativeStages()
    {
        ReleaseStageTargets();
        GpuGraphics.DisposeResource(_hanabiSky);
        GpuGraphics.DisposeResource(_inkField);
        GpuGraphics.DisposeResource(_inkDevelop);
        GpuGraphics.DisposeResource(_windowMask);
        GpuGraphics.DisposeResource(_windowScene);
        GpuGraphics.DisposeResource(_windowFogPipeline);
        DisposeWenflashPipelines();
        _hanabi = null;
        _metaphor = null;
        _nebbia = null;
        _wenflash = null;
    }

    private int WriteNativeStage(Span<FoliaInstance> instances, double position, float width, float height, float scale,
        int anchor, in FoliaMotionFrame motion, bool reset, int? subtitleFontSize, float bottomInset = 0)
    {
        var atlas = _atlas!;
        var painter = new FoliaPainter(instances, width, height, bottomInset);
        _negativeInk = _settings.FoliaMetaphorNegative;
        _data[38] = new((float)_nativeStage, motion.OnsetAmount, motion.LowAmount, _negativeInk ? 1 : 0);
        _data[39] = default;
        _metaphorShot = -1;
        switch (_nativeStage)
        {
            case FoliaNativeStage.Hanabi:
                if (_lyricsVisible)
                    _hanabi!.Write(ref painter, position, motion);
                _hanabiBloom = _lyricsVisible ? _hanabi!.Bloom(position) : .36f;
                break;
            case FoliaNativeStage.Metaphor:
                Vector4 development = default;
                if (_lyricsVisible)
                    _metaphorShot = _metaphor!.Write(ref painter, position, scale, motion, out development);
                _data[39] = development;
                var inkPalette = _metaphor!.Palette(development.W > .5f, _negativeInk);
                _data[4] = new(inkPalette.Paper, 1);
                _data[5] = new(inkPalette.Ink, 1);
                _data[6] = new(inkPalette.Tone, 1);
                _data[7] = new(inkPalette.Accent, 1);
                break;
            case FoliaNativeStage.Nebbia:
                Vector2 focus = _nebbia!.Write(ref painter, atlas, position, anchor, _nebbiaWindowSetting >= 6, out float radius, out float intensity);
                _data[38].Y = radius;
                _data[38].Z = intensity;
                _data[38].W = _nebbiaWindowSetting;
                _data[39] = new(focus, (float)_nebbiaTime, 0);
                break;
            case FoliaNativeStage.Wenflash:
                _data[38] = new((float)_nativeStage, 0, 0, 0);
                bool exiting = !_lyricsVisible && _wenflashExitOpacity > 0;
                if (exiting)
                {
                    position = _wenflashExitPosition;
                    anchor = FoliaLyricLayout.FindLine(atlas.Lines, position);
                }
                _wenflash!.Write(ref painter, position, _lyricsVisible || exiting, reset && !exiting, out var composition);
                if (_lyricsVisible) _data[39] = composition;
                break;
        }
        // Subtitle sprites follow the native foreground and draw after its compositing pass.
        _nativeForegroundCount = painter.Count;
        if (_nativeStage == FoliaNativeStage.Hanabi && _lyricsVisible)
            _hanabi!.WriteCredits(ref painter, position);
        if (anchor >= 0 && subtitleFontSize is int size)
        {
            Vector3 textColor = _nativeStage == FoliaNativeStage.Metaphor
                ? new(_data[5].X, _data[5].Y, _data[5].Z) : new(.91f, .92f, .97f);
            FoliaLyricLayout.Subtitle(ref painter, atlas, atlas.Timeline.FindActive(anchor, position), textColor, textColor, size);
        }
        if (_nativeStage == FoliaNativeStage.Wenflash && _wenflashInkOpacity < 1)
            painter.FadeFrom(0, _wenflashInkOpacity);
        return painter.Count;
    }

    private void RecordNativeStage(ID3D12GraphicsCommandList commands)
    {
        switch (_nativeStage)
        {
            case FoliaNativeStage.Hanabi:
                commands.ResourceBarrierTransition(_textures[4]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                RecordFullStage(commands, Rtv(1), _hanabiSky!);
                commands.ResourceBarrierTransition(_textures[4]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                var bloomTarget = _bloom!.Begin(commands);
                DrawRange(commands, bloomTarget, 0, _nativeForegroundCount);
                _bloom.Apply(commands, _textures[3]!, Rtv(0), false, _hanabiBloom, hanabiScreen: true,
                    preserveHighlights: _hdrOutput);
                break;
            case FoliaNativeStage.Metaphor:
                var field = Rtv(1);
                commands.ResourceBarrierTransition(_textures[4]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                commands.ClearRenderTargetView(field, new Color4(0, 0, 0, 0));
                var tint = NativeRtv(0);
                commands.ResourceBarrierTransition(_inkTint!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                commands.ClearRenderTargetView(tint, new Color4(0, 0, 0, 0));
                var targets = stackalloc CpuDescriptorHandle[2] { field, tint };
                Bind(commands, 0);
                commands.OMSetRenderTargets(2, targets, false, null);
                commands.SetPipelineState(_inkField!);
                SetInstanceOffset(commands, 0);
                commands.DrawInstanced(6, (uint)_nativeForegroundCount, 0, 0);
                commands.ResourceBarrierTransition(_inkTint!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                commands.ResourceBarrierTransition(_textures[4]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                RecordFullStage(commands, Rtv(0), _inkDevelop!, 1);
                commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                break;
            case FoliaNativeStage.Nebbia:
                if (_nebbiaWindowSetting % 3 == 2)
                {
                    RecordSharedBackground(commands);
                    CopyScratch(commands, 3, 4, ResourceStates.PixelShaderResource);
                }
                else
                {
                    commands.ResourceBarrierTransition(_windowFog!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                    commands.RSSetViewport(0, 0, _windowFogWidth, _windowFogHeight, 0, 1);
                    commands.RSSetScissorRect(_windowFogWidth, _windowFogHeight);
                    RecordFullStage(commands, NativeRtv(1), _windowFogPipeline!);
                    commands.ResourceBarrierTransition(_windowFog!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                }
                var mask = NativeRtv(0);
                commands.ResourceBarrierTransition(_windowTexture!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                commands.ClearRenderTargetView(mask, new Color4(0, 0, 0, 0));
                commands.RSSetViewport(0, 0, _windowWidth, _windowHeight, 0, 1);
                commands.RSSetScissorRect(_windowWidth, _windowHeight);
                RecordNativeInstances(commands, mask, _windowMask!);
                commands.ResourceBarrierTransition(_windowTexture!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                SetFoliaState(commands);
                commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
                RecordFullStage(commands, Rtv(0), _windowScene!, 1);
                commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
                break;
            case FoliaNativeStage.Wenflash:
                RecordWenflash(commands);
                break;
        }
        // The common output expects the stage root bindings even if bloom used a private heap.
        SetFoliaState(commands);
        if (_count > _nativeForegroundCount)
        {
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            DrawRange(commands, Rtv(0), _backgroundCount + _nativeForegroundCount, _count - _nativeForegroundCount);
            commands.ResourceBarrierTransition(_textures[3]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
    }

    private void RecordNativeInstances(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target, ID3D12PipelineState pipeline)
    {
        commands.OMSetRenderTargets(target);
        RecordNativeDraw(commands, pipeline);
    }

    private void RecordNativeDraw(ID3D12GraphicsCommandList commands, ID3D12PipelineState pipeline)
    {
        Bind(commands, 0);
        commands.SetPipelineState(pipeline);
        SetInstanceOffset(commands, (uint)_backgroundCount);
        commands.DrawInstanced(6, (uint)_nativeForegroundCount, 0, 0);
    }

    private void RecordFullStage(ID3D12GraphicsCommandList commands, CpuDescriptorHandle target, ID3D12PipelineState pipeline, int table = 0)
    {
        Bind(commands, table);
        commands.OMSetRenderTargets(target);
        commands.SetPipelineState(pipeline);
        commands.DrawInstanced(3, 1, 0, 0);
    }
}
