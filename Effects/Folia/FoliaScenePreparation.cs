using WinExSpectrumTest.Service;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaSceneRequest(FoliaSong Song, string Family, int Weight,
    string Mode, string Background, float Width, float Height, float Scale, bool TemperaDecor = true, FoliaThemeSettings? Theme = null,
    string MachiScene = "auto", string? MachiIdleScene = null, string SubtitleFamily = LyricSubtitleLayout.DefaultFontFamily,
    int ImageEffectIndex = 0, bool PrepareBackgroundTransition = false, Vector3[]? WenflashPalette = null)
{
    internal bool Matches(in FoliaSceneRequest other) => ReferenceEquals(Song, other.Song)
        && Family == other.Family && Weight == other.Weight && SubtitleFamily == other.SubtitleFamily
        && Mode == other.Mode && Background == other.Background
        && Width == other.Width && Height == other.Height && Scale == other.Scale
        && MatchesImageEffect(other)
        && (Mode != "machi" || MachiScene == other.MachiScene && MachiIdleScene == other.MachiIdleScene)
        && (Mode != "tempera" || TemperaDecor == other.TemperaDecor)
        && ReferenceEquals(WenflashPalette, other.WenflashPalette)
        && (Theme ?? FoliaThemeSettings.Default) == (other.Theme ?? FoliaThemeSettings.Default);

    internal bool MatchesImageEffect(in FoliaSceneRequest other) => Background != "nomand" || ImageEffectIndex == other.ImageEffectIndex;

    internal static bool SameText(FoliaSong a, FoliaSong b) => a.Title == b.Title && a.Artist == b.Artist
        && ReferenceEquals(a.Lines, b.Lines);

    internal bool MatchesPlanViewport(in FoliaSceneRequest other) => Mode switch
    {
        "classic" or "cappella" or "claddagh" or "diorama" => true,
        "partita" => Height == other.Height || HasSamePartitaRows(Height, other.Height),
        "tilt" => Width == other.Width && Scale == other.Scale,
        "metaphor" => Width == other.Width && Height == other.Height,
        _ => Width == other.Width && Height == other.Height && Scale == other.Scale
    };

    private static bool HasSamePartitaRows(float first, float second)
    {
        // Partita's planner only uses the height to decide how many rows it may split.
        // Include the JSON float round-trip interval near the JavaScript threshold.
        float lower = float.BitDecrement(Math.Min(first, second));
        float upper = float.BitIncrement(Math.Max(first, second));
        return Math.Max(1d, Math.Floor(lower * .65 / 100)) == Math.Max(1d, Math.Floor(upper * .65 / 100));
    }

    internal string ResolveMachiScene() => MachiIdleScene ?? FoliaMachi.ResolveSceneId(MachiScene, Song);
}

/// <summary>Prepared off-thread, then transferred exclusively to the render worker. No GPU resources.</summary>
internal sealed class FoliaModePlan
{
    internal FoliaLumiere Lumiere { get; } = new();
    internal FoliaCadenza Cadenza { get; } = new();
    internal FoliaGlowWords GlowWords { get; } = new();
    internal FoliaPartita Partita { get; } = new();
    internal FoliaSonnet Sonnet { get; } = new();
    internal FoliaDiorama Diorama { get; } = new();
    internal FoliaFume Fume { get; } = new();
    internal FoliaTilt Tilt { get; } = new();
    internal FoliaPendolo Pendolo { get; } = new();
    internal FoliaTempera Tempera { get; } = new();
    internal FoliaMonet Monet { get; } = new();
    internal FoliaHanabi? Hanabi { get; }
    internal FoliaMetaphor? Metaphor { get; }
    internal FoliaNebbia? Nebbia { get; }
    internal WenflashLyricStage? Wenflash { get; }
    internal FoliaMachi? Machi { get; }
    internal FoliaMachi.Plan? MachiPlan { get; }

    internal FoliaModePlan(FoliaTextAtlas atlas, in FoliaSceneRequest request, CancellationToken token, FoliaMachi? machi = null)
    {
        switch (request.Mode)
        {
            case "hanabi": Hanabi = new(atlas, request, token); break;
            case "metaphor": Metaphor = new(atlas, request, token); break;
            case "nebbia": Nebbia = new(atlas, request, token); break;
            case FoliaSettings.WenflashMode: Wenflash = new(atlas, request, token); break;
            case "monet": Monet.Prepare(atlas, request, token); break;
            case "pendolo": Pendolo.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token, request.Song.Palette); break;
            case "machi":
                string sceneId = request.ResolveMachiScene();
                Machi = machi ?? FoliaMachi.Load(sceneId, token);
                MachiPlan = FoliaMachi.Prepare(atlas, request.Song, sceneId, token);
                break;
        }
        if (atlas.Lines.Length != 0)
            switch (request.Mode)
            {
                case "lumiere": Lumiere.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
                case "cadenza": Cadenza.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
                case "partita": Partita.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
                case "tempera": Tempera.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token, request.Song.Palette, request.TemperaDecor); break;
                case "fume": Fume.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
                case "diorama": Diorama.Prepare(atlas, token, request.Song.Palette); break;
                case "tilt": Tilt.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
                case "sonnet": Sonnet.Prepare(atlas, request.Width, request.Height, request.Scale, request.Family, request.Weight, token); break;
            }
        token.ThrowIfCancellationRequested();
        if (atlas.Lines.Length != 0 && request.Mode is ("classic" or "partita" or "tilt" or "cappella"))
            GlowWords.Prepare(atlas, request.Mode, token);
        if (request.Mode == "cappella") _ = FoliaAssets.Emojis;
    }
}

internal sealed class FoliaPreparedScene(FoliaSceneRequest request, FoliaTextAtlas? atlas,
    FoliaModePlan? plan, Vector3[] colors, Exception? error = null, FoliaSong? renderedSong = null) : IDisposable
{
    internal FoliaSceneRequest Request { get; } = request;
    internal FoliaTextAtlas? Atlas { get; } = atlas;
    internal FoliaModePlan? Plan { get; } = plan;
    internal Vector3[] Colors { get; } = colors;
    internal Exception? Error { get; } = error;
    internal FoliaSong Song { get; } = renderedSong ?? request.Song;
    private FoliaTextAtlas? _owner = atlas?.Retain();
    public void Dispose() => Interlocked.Exchange(ref _owner, null)?.ReleaseLease();
}

/// <summary>One cancellable preparation worker with a single latest request. Active render state is never mutated here.</summary>
internal sealed class FoliaScenePreparation : IDisposable
{
    private readonly FoliaCpuCacheLease _cacheLease = new();
    internal FoliaGlyphStore Store { get; }
    private readonly bool _ownsStore;
    private readonly Action<FoliaSceneRequest, CancellationToken>? _preparePipelines;
    internal FoliaScenePreparation(FoliaGlyphStore? store = null, Action<FoliaSceneRequest, CancellationToken>? preparePipelines = null)
    {
        Store = store ?? new();
        _ownsStore = store == null;
        _preparePipelines = preparePipelines;
    }
    private readonly object _gate = new();
    private FoliaSceneRequest? _pending;
    private FoliaSceneRequest? _working;
    private FoliaPreparedScene? _ready;
    private readonly Queue<IDisposable> _retired = new();
    private CancellationTokenSource? _cancellation;
    private Task? _cancelCallbacks;
    private Task? _work;
    private bool _running, _stopped;
    private FoliaTextAtlas? _atlas;
    private FoliaSceneRequest _atlasRequest, _planRequest, _italicRequest;
    private bool _hasItalicRequest;
    private FoliaModePlan? _plan;
    private FoliaMachi? _machiGeometry;
    private (byte[]? Pixels, int Width, int Height) _cover;
    private Vector3[] _colors = [];
    private readonly FoliaThemeResolver _themes = new();

    internal bool HasReady => Volatile.Read(ref _ready) != null;
    internal FoliaPreparedScene? TakeReady() => Interlocked.Exchange(ref _ready, null);
    internal FoliaMachi? MachiGeometry => Volatile.Read(ref _machiGeometry);

    internal void Request(in FoliaSceneRequest request)
    {
        lock (_gate)
        {
            if (_stopped) return;
            _pending = request;
            if (request.Mode != "machi") Volatile.Write(ref _machiGeometry, null);
            // Late album art must not cancel/restart expensive glyph preparation for the same text.
            if (_working is not { } working || !FoliaSceneRequest.SameText(working.Song, request.Song)
                || working.Family != request.Family || working.Weight != request.Weight || working.SubtitleFamily != request.SubtitleFamily || working.Mode != request.Mode
                || !request.MatchesPlanViewport(working)
                || !request.MatchesImageEffect(working)
                || request.Mode == "machi" && (working.MachiScene != request.MachiScene || working.MachiIdleScene != request.MachiIdleScene)
                || working.Background != request.Background || working.Theme != request.Theme
                || request.Mode == "tempera" && working.TemperaDecor != request.TemperaDecor)
                CancelWorker();
            if (Interlocked.Exchange(ref _ready, null) is { } replaced)
                _retired.Enqueue(replaced);
            StartWorker();
        }
    }

    internal void Retire(IDisposable? resource)
    {
        if (resource == null) return;
        lock (_gate)
        {
            if (!_stopped)
            {
                _retired.Enqueue(resource);
                StartWorker();
                return;
            }
        }
        resource.Dispose();
    }

    // A token may have callbacks registered by Parallel.For. Mark cancellation now
    // and run its callbacks off the render thread.
    private void CancelWorker()
    {
        if (_cancellation is { IsCancellationRequested: false } cancellation)
            _cancelCallbacks = cancellation.CancelAsync();
    }

    // Called only under _gate. Final atlas leases can decommit pixels or wait for the
    // glyph store, so both pixel buffers and obsolete scenes retire on the CPU worker.
    private void StartWorker()
    {
        if (_running) return;
        _running = true;
        _work = Task.Run(RunWorker);
    }

    private void RunWorker()
    {
        while (true)
        {
            FoliaSceneRequest request = default;
            CancellationTokenSource? cancellation = null;
            IDisposable? retired;
            lock (_gate)
            {
                if (!_retired.TryDequeue(out retired))
                {
                    if (_stopped || _pending is not { } next)
                    {
                        _running = false;
                        return;
                    }
                    request = next;
                    _working = request;
                    _pending = null;
                    cancellation = _cancellation = new CancellationTokenSource();
                }
            }
            if (retired != null)
            {
                try { retired.Dispose(); }
                catch (Exception error) { AppLog.Caught(error); }
                continue;
            }
            var token = cancellation!.Token;
            var requested = request;
            try
            {
                // Requests already coalesce into _pending, and obsolete work is cancellable.
                // An isolated mode/background change must not pay a debounce interval.
                token.ThrowIfCancellationRequested();
                _preparePipelines?.Invoke(request, token);
                string? sceneId = request.Mode == "machi" ? request.ResolveMachiScene() : null;
                FoliaMachi? machi = null;
                if (sceneId != null)
                {
                    machi = FoliaMachi.Load(sceneId, token);
                    // DXR can build its scene resources while this worker prepares the glyphs.
                    lock (_gate)
                    {
                        token.ThrowIfCancellationRequested();
                        Volatile.Write(ref _machiGeometry, machi);
                    }
                }
                var theme = request.Theme ?? FoliaThemeSettings.Default;
                request = request with
                {
                    Song = request.Mode == FoliaSettings.WenflashMode
                        ? request.Song with { DisplayCoverRgba = null, IsLightTheme = theme.Variant == "light" }
                        : _themes.Resolve(request.Song, theme, token)
                };
                // Shared stages have no track text to rasterize before lyrics arrive,
                // except for Monet's own cover layout. Reuse the empty atlas across
                // those notifications instead of queuing title glyphs that never draw.
                var atlasRequest = request.Song.Lines.Length == 0 && request.Mode is not
                    ("monet" or "machi" or "hanabi" or "metaphor" or "nebbia" or FoliaSettings.WenflashMode)
                    ? request with { Song = FoliaSong.Empty } : request;
                if (_atlas == null || _atlasRequest.Family != atlasRequest.Family || _atlasRequest.Weight != atlasRequest.Weight
                    || _atlasRequest.SubtitleFamily != atlasRequest.SubtitleFamily
                    || request.Mode == "machi" && !_atlas.HasMachiCard
                    || (request.Mode is "hanabi" or "metaphor") && _atlas.NativeDecor != request.Mode
                    || !FoliaSceneRequest.SameText(_atlasRequest.Song, atlasRequest.Song)
                    || !ReferenceEquals(_atlasRequest.Song.KeywordRanges, atlasRequest.Song.KeywordRanges))
                    ReplaceAtlas(CreateAtlas(atlasRequest, token), atlasRequest);
                if (request.Mode == "tilt" && request.Song.Lines.Length != 0) PrepareTiltGlyphs(request, token);
                _atlasRequest = atlasRequest;
                if (_hasItalicRequest) _italicRequest = _italicRequest with { Song = request.Song };
                if (_atlas.IsShared) Store.PrepareCpuTiles(_atlas.SharedGlyphs, token);
                if (_plan == null || _planRequest.Mode != request.Mode || !request.MatchesPlanViewport(_planRequest)
                    || (request.Mode is "hanabi" or "metaphor" or "machi") && _planRequest.Song.Duration != request.Song.Duration
                    || (request.Mode is "tempera" or "pendolo" or "hanabi" or "metaphor" || request.Mode == "diorama" && request.Song.KeywordRanges.Length > 0)
                        && !ReferenceEquals(_planRequest.Song.Palette, request.Song.Palette)
                    || request.Mode == "machi" && (_planRequest.MachiScene != request.MachiScene || _planRequest.MachiIdleScene != request.MachiIdleScene
                        || !ReferenceEquals(_planRequest.Song.CoverRgba, request.Song.CoverRgba)
                        || !ReferenceEquals(_planRequest.Song.CoverColors, request.Song.CoverColors)
                        || _planRequest.Song.CoverWidth != request.Song.CoverWidth || _planRequest.Song.CoverHeight != request.Song.CoverHeight
                        || _planRequest.Song.IsLightTheme != request.Song.IsLightTheme || !ReferenceEquals(_planRequest.Song.Palette, request.Song.Palette))
                    || request.Mode == "tempera" && _planRequest.TemperaDecor != request.TemperaDecor
                    || request.Mode == FoliaSettings.WenflashMode
                        && (!FoliaSong.SameTrack(_planRequest.Song, request.Song)
                            || (request.WenflashPalette != null
                                ? !ReferenceEquals(_plan.Wenflash?.Palette, request.WenflashPalette)
                                : _planRequest.WenflashPalette != null || !FoliaSong.SameCoverImage(_planRequest.Song, request.Song))
                            || _planRequest.Song.IsLightTheme != request.Song.IsLightTheme)
                    || request.Mode == "monet" && (_planRequest.Song.CoverWidth > 0) != (request.Song.CoverWidth > 0))
                {
                    var plan = new FoliaModePlan(_atlas, request, token, machi);
                    token.ThrowIfCancellationRequested();
                    _plan = plan;
                }
                // These keys describe the retained atlas/plan, but need not retain a
                // superseded full-resolution cover after metadata-only scene updates.
                _planRequest = request;
                var cover = (request.Song.CoverRgba, request.Song.CoverWidth, request.Song.CoverHeight);
                if (request.Background == "latent" && _cover != cover)
                {
                    var colors = FoliaLatent.Extract(request.Song, token);
                    token.ThrowIfCancellationRequested();
                    _colors = colors;
                    _cover = cover;
                }
                if (request.Background != "latent")
                {
                    _cover = default;
                    _colors = [];
                }
                var result = new FoliaPreparedScene(requested, _atlas, _plan, _colors, renderedSong: request.Song);
                lock (_gate)
                    if (!_stopped && !token.IsCancellationRequested)
                        Interlocked.Exchange(ref _ready, result)?.Dispose();
                    else result.Dispose();
            }
            catch (Exception caughtException) when (token.IsCancellationRequested) { AppLog.Caught(caughtException); }
            catch (Exception error)
            {
                AppLog.Caught(error);
                lock (_gate)
                    if (!_stopped && !token.IsCancellationRequested)
                        Interlocked.Exchange(ref _ready, new(requested, null, null, [], error))?.Dispose();
            }
            finally
            {
                Task? callbacks;
                lock (_gate)
                {
                    callbacks = _cancelCallbacks;
                    _cancelCallbacks = null;
                    _cancellation = null;
                    _working = null;
                }
                try { callbacks?.GetAwaiter().GetResult(); }
                catch (Exception error) { AppLog.Caught(error); }
                finally { cancellation.Dispose(); }
            }
        }
    }

    private FoliaTextAtlas CreateAtlas(in FoliaSceneRequest request, CancellationToken token, IReadOnlySet<string>? italics = null)
    {
        FoliaTextAtlas atlas;
        string nativeDecor = request.Mode is "hanabi" or "metaphor" ? request.Mode : "";
        try { atlas = new(request.Song, request.Family, request.Weight, token, italics != null, Store, italics,
            includeMachi: request.Mode == "machi", nativeDecor: nativeDecor,
            subtitleFamily: request.SubtitleFamily, subtitleWeight: LyricSubtitleLayout.DefaultFontWeight); }
        catch (Exception error) when (IsCapacityFailure(error))
        {
            AppLog.Caught(error);
            // A large live pair cannot evict the visible scene. Keep the private CPU
            // capacity fallback, with the same selected italic glyphs as the shared atlas.
            atlas = new(request.Song, request.Family, request.Weight, token, italics != null, italicCharacters: italics,
                includeMachi: request.Mode == "machi", nativeDecor: nativeDecor,
                subtitleFamily: request.SubtitleFamily, subtitleWeight: LyricSubtitleLayout.DefaultFontWeight);
        }
        if (token.IsCancellationRequested)
        {
            atlas.Dispose();
            token.ThrowIfCancellationRequested();
        }
        return atlas;
    }

    [MemberNotNull(nameof(_atlas))]
    private void ReplaceAtlas(FoliaTextAtlas atlas, in FoliaSceneRequest request)
    {
        var previous = _atlas;
        _atlas = atlas;
        _atlasRequest = request;
        _plan = null;
        _hasItalicRequest = false;
        _italicRequest = default;
        previous?.Dispose();
    }

    private void PrepareTiltGlyphs(in FoliaSceneRequest request, CancellationToken token)
    {
        if (_hasItalicRequest && FoliaSceneRequest.SameText(_italicRequest.Song, request.Song)
            && _italicRequest.Family == request.Family && _italicRequest.Weight == request.Weight
            && request.MatchesPlanViewport(_italicRequest))
            return;
        // Tilt's segmentation uses normal metrics. Plan it before requesting italic
        // outlines, so titles, translations and upright segments never delay the switch.
        var tilt = new FoliaTilt();
        tilt.Prepare(_atlas!, request.Width, request.Height, request.Scale, request.Family, request.Weight, token);
        var required = tilt.RequiredItalicCharacters(_atlas!);
        token.ThrowIfCancellationRequested();
        if (!_atlas!.HasItalicGlyphs(required)) ReplaceAtlas(CreateAtlas(request, token, required), request);
        _italicRequest = request;
        _hasItalicRequest = true;
    }

    public void Dispose()
    {
        Task? work;
        lock (_gate)
        {
            _stopped = true;
            _pending = null;
            CancelWorker();
            work = _work;
        }
        // The owning render worker calls this after its frame barrier. CPU preparation never
        // dispatches to UI or waits for rendering, so joining here has no circular dependency.
        work?.GetAwaiter().GetResult();
        _machiGeometry = null;
        Interlocked.Exchange(ref _ready, null)?.Dispose();
        _atlas?.Dispose();
        _atlas = null;
        _plan = null;
        _cover = default;
        _themes.Clear();
        _colors = [];
        _atlasRequest = _planRequest = _italicRequest = default;
        _hasItalicRequest = false;
        _work = null;
        if (_ownsStore) Store.Dispose();
        _cacheLease.Dispose();
    }

    private static bool IsCapacityFailure(Exception error)
    {
        if (error is FoliaAtlasCapacityException) return true;
        if (error is not AggregateException aggregate) return false;
        foreach (var inner in aggregate.InnerExceptions) if (!IsCapacityFailure(inner)) return false;
        return aggregate.InnerExceptions.Count > 0;
    }
}
