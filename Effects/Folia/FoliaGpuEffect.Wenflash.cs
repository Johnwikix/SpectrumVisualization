using System;
using System.Threading;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private ID3D12PipelineState? _wenflashSprites, _wenflashGlow, _wenflashPrint;
    private bool _wenflashHasGlow;
    private (bool Monochrome, bool Letterbox) _wenflashOptions, _sampledWenflashOptions;

    private (bool Monochrome, bool Letterbox) ReadWenflashOptions() =>
        (_settings.FoliaWenflashMonochrome, _settings.FoliaWenflashLetterbox);

    private void PrepareWenflashPipelines(CancellationToken token)
    {
        _wenflashSprites ??= Pipeline("Stage", "WenflashSpriteVS", "WenflashSpritePS", sprites: true, preparation: token);
        _wenflashGlow ??= StagePipeline("Stage", "WenflashGlowVS", "WenflashGlowPS", token,
            new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One), Format.R16G16B16A16_Float);
        _wenflashPrint ??= StagePipeline("Wenflash", "Fullscreen", "WenflashPrintPS", token,
            BlendDescription.AlphaBlend, Format.R16G16B16A16_Float, version: 11);
    }

    private void DisposeWenflashPipelines()
    {
        GpuGraphics.DisposeResource(_wenflashSprites);
        GpuGraphics.DisposeResource(_wenflashGlow);
        GpuGraphics.DisposeResource(_wenflashPrint);
    }

    private void PrepareWenflashFrame(ReadOnlySpan<FoliaInstance> foreground)
    {
        _data[26].Y = _wenflashOptions.Monochrome ? 1 : 0;
        if (!_wenflashOptions.Letterbox)
            _data[39].Y = 0;

        _wenflashHasGlow = false;
        foreach (ref readonly var instance in foreground)
        {
            if (instance.Shape.X != 0 || instance.Transform.W <= 0) continue;
            _wenflashHasGlow = true;
            break;
        }
    }

    private void RecordWenflash(ID3D12GraphicsCommandList commands)
    {
        // Latent also uses the layer texture. Its backdrop must finish before the ink pass clears it.
        RecordSharedBackground(commands);
        if (_nativeForegroundCount == 0 && _data[39].Y <= 0)
            return;

        var ink = _textures[4]!;
        var inkTarget = Rtv(1);
        commands.ResourceBarrierTransition(ink, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        commands.ClearRenderTargetView(inkTarget, new Color4(0, 0, 0, 0));
        if (_wenflashHasGlow)
            RecordNativeInstances(commands, inkTarget, _wenflashGlow!);
        if (_nativeForegroundCount != 0)
            RecordNativeInstances(commands, inkTarget, _wenflashSprites!);
        commands.ResourceBarrierTransition(ink, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);

        var stage = _textures[3]!;
        commands.ResourceBarrierTransition(stage, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        RecordFullStage(commands, Rtv(0), _wenflashPrint!, 1);
        commands.ResourceBarrierTransition(stage, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
}
