using WinExSpectrumTest.Service;
using System;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private readonly FoliaScenePreparation _preparation;
    private FoliaSceneUpload? _upload, _activeScene;
    private FoliaSceneRequest _requested, _activeRequest;
    private bool _hasRequest, _hasScene, _lyricsVisible;
    private static readonly byte[] EmptyCover = [14, 17, 24, 255];

    private FoliaSceneRequest DesiredScene(FoliaSong song)
    {
        float dpi = _size.PixelsPerDip;
        string mode = _settings.FoliaLyricMode;
        return new(song, _settings.FoliaFontFamily, _settings.FoliaFontWeight,
            mode, _settings.FoliaBackground, _size.OutputWidth / dpi,
            _size.OutputHeight / dpi, _settings.FoliaFontScale, _settings.FoliaTemperaDecor, _settings.FoliaResolvedTheme, "auto", null,
            _settings.SubtitleFontFamily);
    }

    private bool ShowsSong(FoliaSong current) => _hasScene && current.Title.Length != 0
        && FoliaSong.SameTrack(_activeRequest.Song, current);

    private bool ChangesSceneTopology(in FoliaSceneRequest request) =>
        !_hasScene || _activeRequest.Mode != request.Mode || _activeRequest.Background != request.Background;

    private bool UpdatePreparedScene(in FoliaSceneRequest request)
    {
        _glyphAtlas.FinishFrame();
        if (!_hasRequest || !_requested.Matches(request))
        {
            _requested = request;
            _hasRequest = true;
            if (_upload != null && !_upload.CanRetainFor(request))
            {
                _upload.Dispose();
                _upload = null;
            }
            RequestBackgroundTransition(request);
            _preparation.Request(request);
        }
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
            try { candidate.Advance(_device, EmptyCover); }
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
            && (!_temporal || _frame.Reset || !ChangesSceneTopology(request));
        if (canCommit && _transitionPending)
        {
            _transitionPending = false;
            if (BackgroundChanges(candidate!.Scene))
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
