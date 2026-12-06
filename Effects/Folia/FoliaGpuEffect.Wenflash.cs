using System;
using System.Numerics;
using System.Threading;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    // Zilux2's shared app background uses the two fixed DOM layers in this order.
    private static ReadOnlySpan<uint> WenflashFallbackPairs =>
    [0x8b7bff, 0x2b6bff, 0xff6ea9, 0x7c5cff, 0x5df2ff, 0x1e3bff, 0xffb86b, 0xff5c8a,
     0x9dff9c, 0x1f9d8b, 0xffd166, 0xf26d3d, 0xc4a7ff, 0x5b4bff, 0x7bdff2, 0x2d6cdf];

    private ID3D12PipelineState? _wenflashSprites, _wenflashGlow, _wenflashCoverHorizontal, _wenflashCoverVertical, _wenflashComposite;
    private ID3D12Resource? _wenflashBackgroundA, _wenflashBackgroundB, _wenflashBlurScratch;
    private ID3D12Resource? _wenflashArtwork;
    private string? _wenflashTrackKey;
    private uint _wenflashTrackSeed;
    private int _wenflashCoverSlot, _wenflashCoverWidth, _wenflashCoverHeight;
    private bool _wenflashCoverDirty, _wenflashCoverHasLetter, _wenflashHasPreviousCover, _wenflashHasGlow;
    private double _wenflashCoverChangedAt;

    private void PrepareWenflashPipelines(CancellationToken token)
    {
        _wenflashSprites ??= Pipeline("Stage", "WenflashSpriteVS", "WenflashSpritePS", sprites: true, preparation: token);
        _wenflashGlow ??= StagePipeline("Stage", "WenflashGlowVS", "WenflashGlowPS", token,
            new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One), Format.R16G16B16A16_Float);
        _wenflashCoverHorizontal ??= Pipeline("Wenflash", "Fullscreen", "WenflashCoverHorizontalPS", preparation: token);
        _wenflashCoverVertical ??= Pipeline("Wenflash", "Fullscreen", "WenflashCoverVerticalPS", preparation: token);
        _wenflashComposite ??= Pipeline("Wenflash", "Fullscreen", "WenflashCompositePS", preparation: token);
    }

    private void PrepareWenflashTargets()
    {
        _stageRtv = _device.CreateDescriptorHeap(new(DescriptorHeapType.RenderTargetView, 3));
        _wenflashCoverWidth = Math.Max(1, (_size.Width + 3) / 4);
        _wenflashCoverHeight = Math.Max(1, (_size.Height + 3) / 4);
        _wenflashBackgroundA = StageTarget(Format.R16G16B16A16_Float, _wenflashCoverWidth, _wenflashCoverHeight, 0);
        _wenflashBackgroundB = StageTarget(Format.R16G16B16A16_Float, _wenflashCoverWidth, _wenflashCoverHeight, 1);
        _wenflashBlurScratch = StageTarget(Format.R16G16B16A16_Float, _wenflashCoverWidth, _wenflashCoverHeight, 2);
    }

    private void ReleaseWenflashTargets()
    {
        GpuGraphics.DisposeResource(_wenflashBackgroundA);
        GpuGraphics.DisposeResource(_wenflashBackgroundB);
        GpuGraphics.DisposeResource(_wenflashBlurScratch);
        _wenflashBackgroundA = _wenflashBackgroundB = _wenflashBlurScratch = _wenflashArtwork = null;
        _wenflashTrackKey = null;
        _wenflashCoverDirty = _wenflashHasPreviousCover = false;
    }

    private void DisposeWenflashPipelines()
    {
        GpuGraphics.DisposeResource(_wenflashSprites);
        GpuGraphics.DisposeResource(_wenflashGlow);
        GpuGraphics.DisposeResource(_wenflashCoverHorizontal);
        GpuGraphics.DisposeResource(_wenflashCoverVertical);
        GpuGraphics.DisposeResource(_wenflashComposite);
    }

    private static ReadOnlySpan<char> WenflashArtworkIdentity(ReadOnlySpan<char> key)
    {
        // Zilux2 keys the shared cover by source:id, but hashes only id for its
        // placeholder artwork. Native SMTC keys use source plus a newline and
        // have no provider track identifier, so use that stable native key.
        int prefix = key.IndexOf(':');
        if (prefix > 0 && prefix < key.Length - 1 && !key.Contains('\n'))
            return key[(prefix + 1)..];
        return key;
    }

    private static Vector3 WenflashRgb(uint color) => new Vector3((color >> 16) & 255, (color >> 8) & 255, color & 255) / 255;

    private void PrepareWenflashFrame(FoliaSong song, ReadOnlySpan<FoliaInstance> foreground)
    {
        _wenflashHasGlow = false;
        foreach (ref readonly var instance in foreground)
        {
            if (instance.Shape.X != 0 || instance.Transform.W <= 0) continue;
            _wenflashHasGlow = true;
            break;
        }
        // The stage letterbox and print filters composite above the shared page backdrop.
        // Fresh Zilux2 uses its light page base, with an independent dark base when selected.
        bool dark = _settings.elementTheme == Microsoft.UI.Xaml.ElementTheme.Dark;
        var page = dark ? WenflashRgb(0x0c0e13) : Vector3.One;
        _data[6] = new(page, 0);
        _data[26] = default;
        var title = _atlas!.Title;
        string trackKey = song.TrackKey.Length != 0 ? song.TrackKey : song.Title;
        if (trackKey.Length == 0)
        {
            _wenflashTrackKey = null;
            _wenflashArtwork = null;
            _wenflashCoverDirty = _wenflashHasPreviousCover = false;
            return;
        }

        bool hasArtwork = song.CoverWidth > 0 && song.CoverHeight > 0 && song.CoverRgba.Length > 0;
        var artwork = hasArtwork ? _textures[1] : null;
        if (dark)
            _data[6] = new(WenflashRgb(0x08090c), 0);
        bool hasLetter = !hasArtwork && title.Length > 0;
        if (_wenflashTrackKey != trackKey || !ReferenceEquals(_wenflashArtwork, artwork) || _wenflashCoverHasLetter != hasLetter)
        {
            _wenflashHasPreviousCover = _wenflashTrackKey != null;
            _wenflashCoverSlot = _wenflashHasPreviousCover ? 1 - _wenflashCoverSlot : 0;
            _wenflashCoverChangedAt = _backgroundTime;
            _wenflashTrackKey = trackKey;
            _wenflashTrackSeed = FoliaShotTimeline.Seed(trackKey);
            _wenflashArtwork = artwork;
            _wenflashCoverHasLetter = hasLetter;
            _wenflashCoverDirty = true;
        }

        float amount = _wenflashHasPreviousCover ? WenflashCoverFade((float)((_backgroundTime - _wenflashCoverChangedAt) / .8)) : 1;
        _data[26] = new((_wenflashTrackSeed % 10000) / 10000f,
            _wenflashCoverSlot == 0 ? amount : 1 - amount, _wenflashCoverSlot == 1 ? amount : 1 - amount, 0);
        _data[6].W = hasArtwork ? 1 : 0;
        if (hasArtwork || !_wenflashCoverDirty)
            return;

        var artworkId = song.TrackKey.Length != 0 ? WenflashArtworkIdentity(trackKey) : trackKey.AsSpan();
        int pair = 2 * (int)(FoliaShotTimeline.Seed(artworkId) % 8);
        _data[10] = new(WenflashRgb(WenflashFallbackPairs[pair]), 0);
        _data[11] = new(WenflashRgb(WenflashFallbackPairs[pair + 1]), 0);
        if (hasLetter)
        {
            var glyph = title[0].Glyph;
            const float emInCover = 96f / 256;
            Vector2 size = new Vector2(glyph.Width, glyph.Height) * emInCover;
            _data[10].W = 1;
            _data[11].W = glyph.Page;
            _data[12] = new(glyph.U, glyph.V, glyph.Uw, glyph.Vh);
            // SVG text-anchor="middle" uses half the advance. The y coordinate
            // uses the font's middle baseline, independent of the glyph ink box.
            _data[13] = new(.5f + (glyph.BearingX - glyph.Advance * .5f) * emInCover,
                136f / 256 + glyph.CanvasCenterY * emInCover - size.Y * .5f, size.X, size.Y);
        }
    }

    private static float WenflashCoverFade(float progress)
    {
        // App theme --ease is cubic-bezier(.16, .84, .24, 1). Invert its x axis.
        if (progress <= 0 || progress >= 1) return Math.Clamp(progress, 0, 1);
        float low = 0, high = 1;
        for (int i = 0; i < 12; i++)
        {
            float t = (low + high) * .5f, inverse = 1 - t;
            float x = 3 * inverse * inverse * t * .16f + 3 * inverse * t * t * .24f + t * t * t;
            if (x < progress) low = t;
            else high = t;
        }
        float time = (low + high) * .5f, complement = 1 - time;
        return 3 * complement * complement * time * .84f + 3 * complement * time * time + time * time * time;
    }

    private void RecordWenflash(ID3D12GraphicsCommandList commands)
    {
        if (_wenflashCoverDirty)
        {
            var background = _wenflashCoverSlot == 0 ? _wenflashBackgroundA! : _wenflashBackgroundB!;
            commands.RSSetViewport(0, 0, _wenflashCoverWidth, _wenflashCoverHeight, 0, 1);
            commands.RSSetScissorRect(_wenflashCoverWidth, _wenflashCoverHeight);
            commands.ResourceBarrierTransition(_wenflashBlurScratch!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            RecordFullStage(commands, NativeRtv(2), _wenflashCoverHorizontal!);
            commands.ResourceBarrierTransition(_wenflashBlurScratch!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
            commands.ResourceBarrierTransition(background, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            RecordFullStage(commands, NativeRtv(_wenflashCoverSlot), _wenflashCoverVertical!, 3);
            commands.ResourceBarrierTransition(background, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
            SetFoliaState(commands);
            _wenflashCoverDirty = false;
        }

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
        RecordFullStage(commands, Rtv(0), _wenflashComposite!, 1);
        commands.ResourceBarrierTransition(stage, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
}
