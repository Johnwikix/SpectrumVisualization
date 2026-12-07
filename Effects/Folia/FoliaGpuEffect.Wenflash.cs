using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private const float WenflashHandoffSeconds = .16f;
    private const double WenflashRestartSeconds = .06;
    private const double WenflashClockCorrectionSeconds = .08;
    private static readonly Vector4 WenflashIdleComposition = new(0, .125f, .75f, .05f);
    private static readonly Color4 WenflashPaper = new(0, 0, 0, 1);
    private ID3D12PipelineState? _wenflashSprites, _wenflashMaskedSprites, _wenflashGlow, _wenflashPrint;
    private ID3D12Resource? _wenflashTextMask;
    private bool _wenflashHasGlow, _wenflashMonochrome, _wenflashChangingTrack;
    private float _wenflashInversion, _wenflashInkOpacity, _wenflashExitOpacity;
    private double _wenflashExitPosition;
    private long _wenflashLastFrame, _wenflashClockJumpSince, _wenflashLastStoppedFrame;
    private enum WenflashMatte { None, Idle, Lyrics }
    private WenflashMatte _wenflashMatteStyle;
    private Vector2 _wenflashMatte, _wenflashMatteFrom;
    private float _wenflashMatteProgress = 1;
    private (bool Monochrome, bool Letterbox) _wenflashOptions, _sampledWenflashOptions;

    private (bool Monochrome, bool Letterbox) ReadWenflashOptions() =>
        (_settings.FoliaWenflashMonochrome, _settings.FoliaWenflashLetterbox);

    private bool WenflashHistoryCut(in FoliaSceneRequest request, double position, bool stopped)
    {
        if (_nativeStage != FoliaNativeStage.Wenflash) return false;
        if (_sampledWenflashOptions != _wenflashOptions) return true;
        if (!_sampledWenflashOptions.Monochrome || stopped || !ShowsSong(request.Song)
            || _wenflashChangingTrack && !WenflashSeek(request, position)) return false;

        var stage = _wenflash!;
        if (_upload is { Complete: true } next && next.Scene.Request.Matches(request)
            && request.Mode == FoliaSettings.WenflashMode)
            stage = next.Scene.Plan!.Wenflash!;
        return _wenflashInversion != (stage.IsInverted(position) ? 1 : 0);
    }

    private static float WenflashHandoffStep(double elapsed) => (float)Math.Clamp(elapsed / WenflashHandoffSeconds, 0, 1);

    private bool WenflashPlaybackStopped(in FoliaSceneRequest request, double position, MediaPlaybackClock clock)
    {
        if (clock.Stopped) return true;
        if (_wenflashLastStoppedFrame == 0 || !ShowsSong(request.Song)) return false;
        // A brief stop can precede the next track's opening clock and its metadata.
        long now = Stopwatch.GetTimestamp();
        return clock.MediaPropertiesPending(now, WenflashHandoffSeconds)
            || clock.Playing && position <= .25
            && Stopwatch.GetElapsedTime(_wenflashLastStoppedFrame, now).TotalSeconds < WenflashRestartSeconds;
    }

    private bool WenflashSeek(in FoliaSceneRequest request, double position) =>
        _lyricsVisible && _wenflash!.HasLyrics && ShowsSong(request.Song) && Math.Abs(position - _lastPosition) > .5;

    private double SamplePlaybackPosition(in FoliaSceneRequest request, MediaPlaybackClock clock)
    {
        long now = Stopwatch.GetTimestamp();
        double position = clock.At(now);
        if (_nativeStage == FoliaNativeStage.Wenflash && _wenflashLastFrame != 0
            && Stopwatch.GetElapsedTime(_wenflashLastFrame, now).TotalSeconds <= .25)
        {
            double retreat = _lastPosition - position;
            // A small correction of a running SMTC clock may cross an entrance or exit.
            // Hold the presented instant until forward playback catches up to it.
            if (clock.Playing && clock.Rate >= 0 && _lyricsVisible && ShowsSong(request.Song)
                && retreat is > 0 and <= WenflashClockCorrectionSeconds)
            {
                _wenflashClockJumpSince = 0;
                return _lastPosition;
            }
            // A running clock can restart before SMTC reports a new track. Give an
            // otherwise empty opening frame a short chance to get its track identity.
            bool seek = WenflashSeek(request, position);
            bool restart = seek && clock.Playing && position <= .25 && retreat >= 1
                && _nativeForegroundCount != 0 && !_wenflash!.HasStarted(position);
            bool awaitingTrack = seek && clock.MediaPropertiesPending(now, WenflashHandoffSeconds);
            if (restart || awaitingTrack)
            {
                if (_wenflashClockJumpSince == 0) _wenflashClockJumpSince = now;
                double age = Stopwatch.GetElapsedTime(_wenflashClockJumpSince, now).TotalSeconds;
                if (age < (awaitingTrack ? WenflashHandoffSeconds : WenflashRestartSeconds))
                    return _lastPosition;
            }
        }
        _wenflashClockJumpSince = 0;
        return position;
    }

    private bool WenflashTimelineSeek(in FoliaSceneRequest request, double position, MediaPlaybackClock clock, double elapsed)
    {
        if (!WenflashSeek(request, position)) return false;
        // Ordinary playback may advance more than half a second during a long frame.
        double advance = position - _lastPosition;
        return !clock.Playing || elapsed <= .25 || Math.Abs(advance - elapsed * clock.Rate) > .15;
    }

    private void BeginWenflashFrame(in FoliaSceneRequest request, float step, bool stopped)
    {
        if (_nativeStage != FoliaNativeStage.Wenflash) return;
        long now = Stopwatch.GetTimestamp();
        bool stale = _wenflashLastFrame != 0 && Stopwatch.GetElapsedTime(_wenflashLastFrame, now).TotalSeconds > .25;
        _wenflashLastFrame = now;
        bool showsSong = ShowsSong(request.Song);
        if (showsSong && !stopped)
        {
            _wenflashExitOpacity = 0;
            return;
        }

        if (_lyricsVisible)
        {
            _wenflashChangingTrack = true;
            BeginWenflashMatteTransition();
            if (_count != 0)
            {
                _wenflashExitOpacity = _wenflashInkOpacity;
                _wenflashExitPosition = _stagePosition;
            }
        }
        else if (!showsSong && request.Song.Title.Length != 0)
            _wenflashChangingTrack = true;

        // A renderer resumed from a hidden window skips any old lyric outro.
        _wenflashExitOpacity = stale ? 0 : Math.Max(0, _wenflashExitOpacity - step);
    }

    private bool CanCommitWenflashScene(in FoliaSceneRequest request)
    {
        if (_nativeStage != FoliaNativeStage.Wenflash || request.Mode != FoliaSettings.WenflashMode) return true;
        if (_wenflashExitOpacity > 0) return false;
        if (ChangesSceneTopology(request)) return true;
        // Keep the live background until the incoming track has content or lookup finishes.
        return !request.Song.LyricsPending || request.Song.Lines.Length != 0 || request.Song.CoverWidth > 0 || ShowsSong(request.Song);
    }

    private bool WenflashSettledWithoutLyrics(in FoliaSceneRequest request)
    {
        if (request.Song.Title.Length == 0) return true;
        if (request.Song.LyricsPending) return false;
        return request.Song.Lines.Length == 0 || _scenePreparationFailed && (!_lyricsVisible || !_wenflash!.HasLyrics)
            || _lyricsVisible && ReferenceEquals(_activeRequest.Song.Lines, request.Song.Lines) && !_wenflash!.HasLyrics;
    }

    private bool SampleWenflashPolarity(double position, bool noLyrics, bool seek, float step)
    {
        bool native = _nativeStage == FoliaNativeStage.Wenflash;
        bool monochrome = native && _wenflashOptions.Monochrome;
        var stage = native && _lyricsVisible ? _wenflash : null;
        float target = stage?.IsInverted(position) == true ? 1 : 0;
        float previous = _wenflashInversion;
        if (monochrome && !_wenflashMonochrome)
        {
            // A shared-background snapshot must never outlive the drawing that supplies it.
            _captureBackground = _holdBackground = false;
            _backgroundAlpha = 0;
        }
        if (!native)
        {
            _wenflashChangingTrack = false;
            _wenflashExitOpacity = _wenflashInkOpacity = 0;
            _wenflashLastFrame = _wenflashClockJumpSince = 0;
            _wenflashMatte = default;
            _wenflashMatteStyle = WenflashMatte.None;
        }
        // Hold the paper through lookup and the intro. Only a resolved empty stage or
        // an incoming lyric shot supplies a new paper color during a track handoff.
        if (seek) _wenflashChangingTrack = false;
        if (!monochrome || !_wenflashMonochrome || !_wenflashChangingTrack)
            _wenflashInversion = monochrome ? target : 0;
        if (_wenflashChangingTrack && _wenflashExitOpacity == 0 && (noLyrics || stage?.HasStarted(position) == true))
        {
            if (monochrome && _wenflashMonochrome)
                _wenflashInversion = Math.Clamp(target, previous - step, previous + step);
            if (!monochrome || _wenflashInversion == target)
                _wenflashChangingTrack = false;
        }
        bool cut = monochrome != _wenflashMonochrome || _wenflashInversion != previous;
        _wenflashMonochrome = monochrome;
        return cut;
    }

    private void PrepareWenflashPipelines(CancellationToken token)
    {
        _wenflashSprites ??= Pipeline("Stage", "WenflashSpriteVS", "WenflashSpritePS", sprites: true, preparation: token);
        _wenflashMaskedSprites ??= StagePipeline("Stage", "WenflashSpriteVS", "WenflashMaskedSpritePS", token,
            BlendDescription.AlphaBlend, Format.R16G16B16A16_Float, Format.R8G8_UNorm, depth: false, version: 15);
        _wenflashGlow ??= StagePipeline("Stage", "WenflashGlowVS", "WenflashGlowPS", token,
            new BlendDescription(Blend.One, Blend.One, Blend.One, Blend.One), Format.R16G16B16A16_Float, version: 11);
        _wenflashPrint ??= StagePipeline("Wenflash", "Fullscreen", "WenflashPrintPS", token,
            BlendDescription.AlphaBlend, Format.R16G16B16A16_Float, version: 15);
    }

    private void DisposeWenflashPipelines()
    {
        GpuGraphics.DisposeResource(_wenflashSprites);
        GpuGraphics.DisposeResource(_wenflashMaskedSprites);
        GpuGraphics.DisposeResource(_wenflashGlow);
        GpuGraphics.DisposeResource(_wenflashPrint);
    }

    private void BeginWenflashMatteTransition()
    {
        _wenflashMatteFrom = _wenflashMatte;
        _wenflashMatteProgress = 0;
    }

    private void PrepareWenflashFrame(ReadOnlySpan<FoliaInstance> foreground, bool noLyrics, float step)
    {
        _data[26].Y = _wenflashMonochrome ? 1 : 0;
        _data[26].Z = _wenflashInversion;
        _data[40].Z = _wenflashTextMask != null && !foreground.IsEmpty ? 1 : 0;
        var composition = _data[39];
        var style = composition.Y > 0 ? WenflashMatte.Lyrics : noLyrics ? WenflashMatte.None : WenflashMatte.Idle;
        if (style != _wenflashMatteStyle)
        {
            BeginWenflashMatteTransition();
            _wenflashMatteStyle = style;
        }
        if (style != WenflashMatte.Lyrics)
        {
            composition = WenflashIdleComposition;
            if (style == WenflashMatte.None) composition.Y = 0;
        }
        _wenflashMatteProgress = Math.Min(1, _wenflashMatteProgress + step);
        float progress = _wenflashMatteProgress;
        float blend = progress * progress * (3 - 2 * progress);
        _wenflashMatte = new(composition.X, composition.Y);
        if (progress < 1)
        {
            // The two edges are symmetric around the center, so interpolate modulo pi.
            float angle = _wenflashMatteFrom.X + MathF.IEEERemainder(composition.X - _wenflashMatteFrom.X, MathF.PI);
            _wenflashMatte = new(float.Lerp(_wenflashMatteFrom.X, angle, blend), float.Lerp(_wenflashMatteFrom.Y, composition.Y, blend));
        }
        _data[39] = new(_wenflashMatte.X, _wenflashOptions.Letterbox ? _wenflashMatte.Y : 0, composition.Z, composition.W);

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
        if (!_wenflashMonochrome)
            RecordSharedBackground(commands);

        bool hasPrint = _nativeForegroundCount != 0 || _data[39].Y > 0;
        if (!hasPrint && !_wenflashMonochrome) return;
        if (hasPrint)
        {
            var ink = _textures[4]!;
            var inkTarget = Rtv(1);
            commands.ResourceBarrierTransition(ink, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            commands.ClearRenderTargetView(inkTarget, new Color4(0, 0, 0, 0));
            if (_wenflashHasGlow)
                RecordNativeInstances(commands, inkTarget, _wenflashGlow!);
            if (_data[40].Z > 0)
                RecordWenflashMaskedSprites(commands, inkTarget);
            else if (_nativeForegroundCount != 0)
                RecordNativeInstances(commands, inkTarget, _wenflashSprites!);
            commands.ResourceBarrierTransition(ink, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }

        var stage = _textures[3]!;
        commands.ResourceBarrierTransition(stage, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        if (_wenflashMonochrome)
            commands.ClearRenderTargetView(Rtv(0), WenflashPaper);
        if (hasPrint)
            RecordFullStage(commands, Rtv(0), _wenflashPrint!, 1);
        commands.ResourceBarrierTransition(stage, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }

    private void RecordWenflashMaskedSprites(ID3D12GraphicsCommandList commands, CpuDescriptorHandle inkTarget)
    {
        var mask = _wenflashTextMask!;
        var maskTarget = NativeRtv(0);
        commands.ResourceBarrierTransition(mask, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        commands.ClearRenderTargetView(maskTarget, new Color4(0, 0, 0, 0));
        CpuDescriptorHandle* targets = stackalloc CpuDescriptorHandle[2] { inkTarget, maskTarget };
        commands.OMSetRenderTargets(2, targets, false, null);
        RecordNativeDraw(commands, _wenflashMaskedSprites!);
        commands.ResourceBarrierTransition(mask, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }
}
