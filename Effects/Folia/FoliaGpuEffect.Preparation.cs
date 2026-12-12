using WinExSpectrumTest.Service;
using System;
using System.Numerics;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private readonly FoliaScenePreparation _preparation;
    private FoliaSceneUpload? _upload, _activeScene;
    private FoliaSceneRequest _requested, _activeRequest;
    private bool _hasRequest, _hasScene, _scenePreparationFailed, _lyricsVisible;
    private static readonly byte[] EmptyCover = [14, 17, 24, 255];

    private FoliaSceneRequest DesiredScene(FoliaSong song)
    {
        float dpi = _size.PixelsPerDip;
        string mode = _settings.FoliaLyricMode;
        int weight = _settings.FoliaFontWeight;
        if (mode == FoliaSettings.WenflashMode && weight == 300)
            weight = 700;
        Vector3[]? stagePalette = null;
        if (mode == FoliaSettings.WenflashMode && _activeRequest.Mode == mode
            && _wenflash is { HasLyrics: true } wenflash && FoliaSong.SameTrack(_activeRequest.Song, song))
        {
            // Zilux2's lookupCover refreshes the shared photograph independently of the
            // published lyric scene. Freeze only a palette that has actually been presented.
            stagePalette = _activeRequest.WenflashPalette;
            if (stagePalette == null && !FoliaSong.SameSourceCoverImage(_activeRequest.Song, song))
                stagePalette = wenflash.Palette;
        }
        return new(song, _settings.FoliaFontFamily, weight,
            mode, _settings.FoliaBackground, _size.OutputWidth / dpi,
            _size.OutputHeight / dpi, _settings.FoliaFontScale, _settings.FoliaTemperaDecor, _settings.FoliaResolvedTheme,
            SubtitleFamily: _settings.SubtitleFontFamily, ImageEffectIndex: FoliaSettings.IndexOf(FoliaSettings.ImageEffects, _settings.FoliaImageEffect),
            WenflashPalette: stagePalette);
    }

    private bool ShowsSong(FoliaSong current) => _hasScene && current.Title.Length != 0
        && FoliaSong.SameTrack(_activeRequest.Song, current);

    private bool ChangesSceneTopology(in FoliaSceneRequest request) =>
        !_hasScene || _activeRequest.Mode != request.Mode || _activeRequest.Background != request.Background
        || !request.MatchesImageEffect(_activeRequest);

    private bool CanCommitLyricScene(in FoliaSceneRequest request)
    {
        if (!_hasScene || _activeRequest.Mode != request.Mode) return true;
        switch (request.Mode)
        {
            case FoliaSettings.WenflashMode:
                if (_wenflashExitOpacity > 0) return false;
                break;
            case FoliaSettings.OverprintMode:
                if (_overprintOpacity > 0 && !ShowsSong(request.Song)) return false;
                break;
            default:
                return true;
        }
        // Keep the live background until the incoming track has content or lookup finishes.
        return ChangesSceneTopology(request) || !request.Song.LyricsPending || request.Song.Lines.Length != 0
            || request.Song.CoverWidth > 0 || ShowsSong(request.Song);
    }

    private void RequestScene(in FoliaSceneRequest request)
    {
        if (_hasRequest && _requested.Matches(request))
            return;
        _scenePreparationFailed = false;
        if (_hasScene && _hasRequest && _requested.Matches(_activeRequest) && request.MatchesPlanViewport(_activeRequest)
            && request.Matches(_activeRequest with { Width = request.Width, Height = request.Height, Scale = request.Scale }))
        {
            // The painter computes the complete layout for this viewport. Keep the
            // prepared text and discard only poses expressed in old viewport coordinates.
            _requested = _activeRequest = request;
            _glowWords.ResetLayout();
            return;
        }
        _requested = request;
        _hasRequest = true;
        if (_upload != null && !_upload.CanRetainFor(request))
        {
            _upload.Dispose();
            _upload = null;
        }
        RequestBackgroundTransition(request);
        _preparation.Request(request with { PrepareBackgroundTransition = _transitionPending });
    }

    private bool UpdatePreparedScene(in FoliaSceneRequest request)
    {
        _glyphAtlas.FinishFrame();
        RequestScene(request);
        bool textChanged = false;
        var ready = _preparation.TakeReady();
        if (ready != null)
        {
            bool isCurrent = ready.Request.Matches(request);
            if (!isCurrent || ready.Error != null)
            {
                if (isCurrent && ready.Error != null)
                {
                    App.WriteCrashLog("Folia scene preparation", ready.Error.Message, ready.Error);
                    _scenePreparationFailed = true;
                    _upload?.Dispose();
                    _upload = null;
                }
                _preparation.Retire(ready);
            }
            else if (_upload != null && _upload.Scene.Request.Matches(ready.Request)) _preparation.Retire(ready);
            else
            {
                try
                {
                    var next = new FoliaSceneUpload(ready, _atlas!, _song!, _modeAtlasSource, _glyphAtlas, _preparation);
                    if (_upload is { } previous)
                    {
                        next.ReuseImagesFrom(previous);
                        previous.Dispose();
                    }
                    _upload = next;
                }
                catch (global::System.Exception caughtException) { AppLog.Caught(caughtException); _preparation.Retire(ready); throw; }
            }
        }
        var candidate = _upload != null && _upload.Scene.Request.Matches(request) ? _upload : null;
        if (candidate is { Complete: false })
            try { candidate.Advance(_device, EmptyCover, firstScene: !_hasScene || _atlas!.Lines.Length == 0); }
            catch (Exception error) when (_glyphStore.GpuEnabled || error is FoliaCpuGlyphsRequiredException)
            {
                // Allocation / generator setup failure is recoverable. The observed CPU
                // worker generates the missing tiles; the render thread never runs msdfgen.
                if (error is not FoliaCpuGlyphsRequiredException) App.WriteCrashLog("Folia glyph upload; using CPU fallback", error.Message, error);
                _glyphStore.SetGpuEnabled(false);
                candidate.Dispose();
                candidate = _upload = null;
                _hasRequest = false;
            }
        if (_glyphVersion != _glyphAtlas.Version)
        {
            _glyphVersion = _glyphAtlas.Version;
            Descriptors();
        }
        // A mode or background replacement still commits on the reset frame. Lyric and
        // artwork updates within a stage use local rejection and can commit immediately.
        bool canCommit = candidate is { Complete: true }
            && (!_temporal || _frame.Reset || !ChangesSceneTopology(request))
            && CanCommitLyricScene(request);
        if (canCommit && _transitionPending)
        {
            _transitionPending = false;
            if (!_wenflashMonochrome && !(request.Mode == FoliaSettings.WenflashMode && _wenflashOptions.Monochrome)
                && BackgroundChanges(candidate!.Scene))
                CaptureBackgroundTransition();
        }
        if (canCommit && !_captureBackground)
        {
            var upload = candidate!;
            var scene = upload.Scene;
            var atlas = scene.Atlas!;
            var plan = scene.Plan!;
            textChanged = !ReferenceEquals(_atlas, atlas);
            InstallImage(upload.Glyphs);
            InstallImage(upload.Cover);
            InstallImage(upload.ModeAtlas);
            if (atlas.IsShared)
            {
                ReleaseImage(0);
                if (upload.ModeAtlasSource is not FoliaAssets.EmojiAtlas)
                    ReleaseImage(5);
            }
            if (textChanged) _preparation.Retire(atlas.DetachDistancePixels());
            _modeAtlasSource = upload.ModeAtlasSource;
            _atlas = atlas;
            _song = scene.Song;
            _lumiere = plan.Lumiere;
            _cadenza = plan.Cadenza;
            _glowWords = plan.GlowWords;
            _partita = plan.Partita;
            _sonnet = plan.Sonnet;
            _diorama = plan.Diorama;
            _fume = plan.Fume;
            _tilt = plan.Tilt;
            if (_hasScene && _activeRequest.Mode == "pendolo" && request.Mode == "pendolo")
                plan.Pendolo.ContinueClockFrom(_pendolo);
            _pendolo = plan.Pendolo;
            _tempera = plan.Tempera;
            _monet = plan.Monet;
            _hanabi = plan.Hanabi;
            _metaphor = plan.Metaphor;
            _nebbia = plan.Nebbia;
            _wenflash = plan.Wenflash;
            _latent.SetPalette(request.Song, scene.Colors);
            _activeRequest = request;
            CommitBackgroundTransition();
            _hasScene = true;
            Descriptors();
            _activeScene?.Dispose();
            _activeScene = upload;
            _upload = null;
        }
        // Keep running the committed background during handoff. Its lyrics and metadata
        // belong to the old track as soon as SMTC confirms a different track.
        _lyricsVisible = ShowsSong(request.Song);
        return textChanged;
    }
}
