using WinExSpectrumTest.Service;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Services.Lyrics;

namespace WinExSpectrumTest.Services;

internal enum LyricsPlaybackStatus { Waiting, Loading, ReadyOriginalSound, ReadyCache, ReadyOnline, ReadyPreview, Missing, Failed }

/// <summary>Active-effect scoped player/cache/network lookup. I/O, parsing and cover decoding stay off render / UI threads.</summary>
internal sealed class FoliaPlaybackService
{
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NetworkRetryDelay = TimeSpan.FromSeconds(2);
    private readonly MediaInfoService _media;
    private readonly AppSettings _settings;
    private readonly OriginalSoundLyricsSource _playerLyrics;
    private readonly LyricsOnlineSearch _onlineLyrics;
    private readonly Func<IRandomAccessStreamReference?, CancellationToken, Task<(byte[] Bytes, int Width, int Height)>> _decodeCover;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _coverDecodeGate = new(1, 1);
    private readonly HashSet<Task> _operations = [];
    private CancellationTokenSource? _request;
    private LyricsTrack? _missWithoutDuration;
    private CancellationTokenSource? _coverRequest;
    private IRandomAccessStreamReference? _thumbnail;
    private long _coverVersion;
    private bool _active, _stopped;
    private bool _decodeCoverEnabled = true;
    private long _version;
    private string _trackKey = "";
    private (string? Title, string? Artist, string? Album, string? Source) _trackIdentity;
    private string _songKey = "";
    private LyricsPlaybackStatus _status = LyricsPlaybackStatus.Waiting;
    internal FoliaPlaybackState State { get; } = new();
    internal LyricsPlaybackStatus Status { get { lock (_gate) return _status; } }
    internal bool IsActive { get { lock (_gate) return _active && !_stopped; } }
    internal event Action? Changed;
    internal static bool PreviewEnabled => Environment.GetEnvironmentVariable("SPECTRUM_FOLIA_PREVIEW") == "1";

    internal FoliaPlaybackService(MediaInfoService media, AppSettings settings, OriginalSoundLyricsSource? playerLyrics = null, LyricsOnlineSearch? onlineLyrics = null,
        Func<IRandomAccessStreamReference?, CancellationToken, Task<(byte[] Bytes, int Width, int Height)>>? decodeCover = null)
    {
        _media = media;
        _settings = settings;
        _playerLyrics = playerLyrics ?? new();
        _onlineLyrics = onlineLyrics ?? new();
        _decodeCover = decodeCover ?? DecodeCoverAsync;
    }

    internal void SetActive(bool active, bool decodeCover = true)
    {
        bool requestCurrent = false;
        lock (_gate)
        {
            if (_stopped) return;
            bool nextDecodeCover = active && decodeCover;
            if (_active == active)
            {
                if (!active || _decodeCoverEnabled == nextDecodeCover) return;
                _decodeCoverEnabled = nextDecodeCover;
                if (nextDecodeCover)
                {
                    if (!PreviewEnabled && State.Song.Title.Length != 0 && State.Song.CoverWidth == 0)
                        RequestCover(_media.CurrentTrack.Thumbnail, _version);
                }
                else
                {
                    CancelCoverLocked();
                    ClearCoverLocked();
                }
                return;
            }
            _active = active;
            _decodeCoverEnabled = nextDecodeCover;
            if (active)
            {
                if (PreviewEnabled)
                {
                    State.Publish(FoliaSong.Preview());
                    State.SetClock(17.6, 64, false);
                    _status = LyricsPlaybackStatus.ReadyPreview;
                }
                else
                {
                    if (!nextDecodeCover) ClearCoverLocked();
                    _media.MediaTextChanged += OnMediaChanged;
                    _media.PlaybackChanged += OnPlaybackChanged;
                    _media.TimelineChanged += OnTimelineChanged;
                    State.SetClock(_media.Clock);
                    requestCurrent = true;
                }
            }
            else
            {
                _media.MediaTextChanged -= OnMediaChanged;
                _media.PlaybackChanged -= OnPlaybackChanged;
                _media.TimelineChanged -= OnTimelineChanged;
                _request?.Cancel();
                _missWithoutDuration = null;
                CancelCoverLocked();
                _version++;
                _trackKey = ""; // Re-read player preferences and lyrics when this effect is activated again.
            }
        }
        if (requestCurrent) RequestCurrent(false);
        Changed?.Invoke();
    }

    // Called with _gate held.
    private void CancelCoverLocked()
    {
        _coverRequest?.Cancel();
        _coverVersion++;
        _thumbnail = null;
    }

    // Called with _gate held. Releases large decoded cover bytes while retaining parsed lyrics.
    private void ClearCoverLocked()
    {
        var song = State.Song;
        if (song.CoverRgba.Length == 0 && song.DisplayCoverRgba == null && song.CoverWidth == 0 && song.CoverHeight == 0)
            return;
        State.Publish(song with
        {
            CoverRgba = [],
            CoverWidth = 0,
            CoverHeight = 0,
            CoverColors = null,
            DisplayCoverRgba = null,
            Palette = FoliaSong.Empty.Palette
        });
    }

    // Pausing rendering retains the current song. Only an explicit effect change drops
    // its decoded cover and lyrics; cancelled operations are already invalidated by SetActive.
    internal void ReleaseSong()
    {
        lock (_gate)
        {
            if (_active) return;
            _thumbnail = null;
            _trackKey = _songKey = "";
            _status = LyricsPlaybackStatus.Waiting;
            State.Publish(FoliaSong.Empty);
            State.SetClock(0, 0, false);
        }
        Changed?.Invoke();
    }

    internal void Retry() => RequestCurrent(true);
    private void OnMediaChanged(string? title, string? artist, IRandomAccessStreamReference? thumbnail) => RequestCurrent(false);
    private void OnPlaybackChanged(bool playing)
    {
        lock (_gate)
        {
            if (!_active || _stopped) return;
            State.SetClock(_media.Clock);
        }
    }
    private void OnTimelineChanged(TimeSpan position, TimeSpan duration)
    {
        bool retrying;
        lock (_gate)
        {
            if (!_active || _stopped) return;
            State.SetClock(_media.Clock);
            retrying = RetryWithKnownDuration();
            var song = State.Song;
            if (song.Title.Length != 0 && !song.LyricsPending && song.Duration <= 0 && duration > TimeSpan.Zero)
                State.Publish(CompleteDuration(song, duration.TotalSeconds));
        }
        if (retrying) Changed?.Invoke();
    }

    private void RequestCurrent(bool retry)
    {
        lock (_gate)
        {
            if (!_active || _stopped || PreviewEnabled) return;
            var snapshot = _media.CurrentTrack;
            var identity = (snapshot.Title, snapshot.Artist, snapshot.Album, snapshot.SourceAppId);
            if (!retry && _trackKey.Length != 0 && _trackIdentity == identity)
            {
                if (_decodeCoverEnabled && State.Song.Title.Length != 0) RequestCover(snapshot.Thumbnail, _version);
                return;
            }
            _trackIdentity = identity;
            string title = snapshot.Title?.Trim() ?? "";
            string artist = snapshot.Artist?.Trim() ?? "";
            var track = new LyricsTrack(title, artist, snapshot.Album?.Trim() ?? "", _media.Clock.Duration);
            string sourceId = snapshot.SourceAppId ?? "";
            string key = sourceId + "\n" + track.CacheKey;
            if (!retry && key == _trackKey)
            {
                if (_decodeCoverEnabled && title.Length != 0) RequestCover(snapshot.Thumbnail, _version);
                return;
            }
            _trackKey = key;
            _request?.Cancel();
            _missWithoutDuration = null;
            long version = ++_version;
            if (_songKey != key)
                State.SetClock(_media.Clock);
            // Re-entering the effect / retrying the same song retains its decoded cover and published lyrics.
            State.Publish(title.Length == 0 ? FoliaSong.Empty : (_songKey == key ? State.Song : FoliaSong.Empty) with
            {
                TrackKey = key, Title = title, Artist = artist, LyricsPending = true, Duration = track.Duration
            });
            _songKey = key;
            CancelCoverLocked();
            _status = title.Length == 0 ? LyricsPlaybackStatus.Waiting : LyricsPlaybackStatus.Loading;
            if (title.Length != 0)
            {
                if (_decodeCoverEnabled) RequestCover(snapshot.Thumbnail, version);
                StartLookup(track, sourceId, retry, version);
            }
        }
        Changed?.Invoke();
    }

    // Called with _gate held. Each lookup owns its cancellation source until its finally block.
    private void StartLookup(LyricsTrack track, string sourceId, bool retry, long version, bool recovering = false)
    {
        var cancellation = new CancellationTokenSource();
        _request = cancellation;
        TrackOperation(Task.Run(() => ResolveAsync(track, sourceId, retry, version, cancellation, recovering)));
    }

    private bool RetryWithKnownDuration()
    {
        double duration = State.Clock.Duration;
        if (_missWithoutDuration is not { } track || duration <= 0) return false;
        _missWithoutDuration = null;
        State.Publish(State.Song with { LyricsPending = true, Duration = duration });
        _status = LyricsPlaybackStatus.Loading;
        _request?.Cancel();
        StartLookup(track with { Duration = duration }, _trackIdentity.Source ?? "", false, _version);
        return true;
    }

    private static FoliaSong CompleteDuration(FoliaSong song, double duration)
    {
        // Parse normally holds the last row until track end. A late duration must
        // give it the same display interval without changing its sung syllables.
        var lines = song.Lines;
        if (duration > 0 && lines.Length > 0 && lines[^1].End < duration)
        {
            lines = [.. lines];
            double lastStart = lines[^1].Start;
            for (int i = lines.Length - 1; i >= 0 && lines[i].Start == lastStart; --i)
                if (lines[i].End < duration) lines[i] = lines[i] with { End = duration };
        }
        return song with { Lines = lines, Duration = duration };
    }

    private void TrackOperation(Task task)
    {
        _operations.Add(task);
        _ = task.ContinueWith(static (completed, state) =>
        {
            var owner = (FoliaPlaybackService)state!;
            lock (owner._gate) owner._operations.Remove(completed);
        }, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    // Called under _gate. Same-song thumbnail updates have their own cancellation/epoch and never restart lyrics.
    private void RequestCover(IRandomAccessStreamReference? thumbnail, long version)
    {
        if (ReferenceEquals(_thumbnail, thumbnail)) return;
        _thumbnail = thumbnail;
        _coverRequest?.Cancel();
        var cancellation = new CancellationTokenSource();
        _coverRequest = cancellation;
        long coverVersion = ++_coverVersion;
        TrackOperation(Task.Run(async () =>
        {
            bool decoding = false;
            try
            {
                await _coverDecodeGate.WaitAsync(cancellation.Token).ConfigureAwait(false);
                decoding = true;
                cancellation.CancelAfter(TimeSpan.FromSeconds(5));
                var cover = thumbnail is null ? (Bytes: Array.Empty<byte>(), Width: 0, Height: 0)
                    : await _decodeCover(thumbnail, cancellation.Token).ConfigureAwait(false);
                cancellation.Token.ThrowIfCancellationRequested();
                bool valid = cover.Width > 0 && cover.Height > 0 && (long)cover.Width * cover.Height * 4 == cover.Bytes.Length;
                if (!valid) cover = ([], 0, 0);
                FoliaSong current;
                lock (_gate)
                {
                    if (!_active || !_decodeCoverEnabled || _stopped || version != _version || coverVersion != _coverVersion) return;
                    // SMTC can supply an equivalent stream object repeatedly. Avoid re-extracting
                    // its identical pixels; a failed decode may be retried on the next update.
                    if (!valid) _thumbnail = null;
                    current = State.Song;
                }
                if (current.CoverWidth == cover.Width && current.CoverHeight == cover.Height && current.CoverRgba.AsSpan().SequenceEqual(cover.Bytes)) return;
                // Prepare the cover colors outside the service gate and publish them with the image.
                Vector3[] colors;
                try { colors = FoliaCoverPalette.Extract(cover.Bytes, cover.Width, cover.Height, cancellation.Token); }
                catch (Exception error) when (!cancellation.IsCancellationRequested)
                {
                    App.WriteCrashLog("Folia cover palette; using default theme", error.Message, error);
                    colors = [];
                }
                var palette = FoliaCoverPalette.CreateTheme(colors);
                lock (_gate)
                {
                    if (!_active || !_decodeCoverEnabled || _stopped || version != _version || coverVersion != _coverVersion || cancellation.IsCancellationRequested) return;
                    var song = State.Song;
                    // Theme preparation owns the only composited copy, using the final selected
                    // background. Keeping another full-size copy here would retain unused pixels.
                    State.Publish(song with { CoverRgba = cover.Bytes, CoverWidth = cover.Width, CoverHeight = cover.Height,
                        CoverColors = colors, Palette = palette, DisplayCoverRgba = null });
                }
                Changed?.Invoke();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            catch (Exception ex) { App.WriteCrashLog("Folia cover", ex.Message, ex); }
            finally
            {
                if (decoding) _coverDecodeGate.Release();
                lock (_gate)
                {
                    if (ReferenceEquals(_coverRequest, cancellation))
                    {
                        _coverRequest = null;
                        if (cancellation.IsCancellationRequested) _thumbnail = null;
                    }
                }
                cancellation.Dispose();
            }
        }));
    }

    private async Task ResolveAsync(LyricsTrack track, string sourceId, bool retry, long version,
        CancellationTokenSource cancellation, bool recovering)
    {
        var token = cancellation.Token;
        bool published = false;
        bool searchingOnline = false;
        try
        {
            if (recovering) await Task.Delay(NetworkRetryDelay, token).ConfigureAwait(false);
            cancellation.CancelAfter(LookupTimeout);
            double knownDuration = State.Clock.Duration;
            if (knownDuration > 0) track = track with { Duration = knownDuration };
            var player = await _playerLyrics.ReadAsync(track, sourceId, token).ConfigureAwait(false);
            if (track.Duration <= 0 && player.AwaitingDuration)
            {
                // The media clock can identify the version while the fallback lookup is still in flight.
                lock (_gate)
                {
                    if (!IsCurrentLookup(version, cancellation)) return;
                    _missWithoutDuration = track;
                    if (RetryWithKnownDuration()) return;
                }
            }
            var content = player.Content ?? ((!retry || !player.AllowOnline) && player.AllowCache
                ? await LyricsDiskCache.ReadAsync(_settings, track, token).ConfigureAwait(false) : null);
            var status = LyricsSearchStatus.NoResult;
            if (content is null && player.AllowOnline)
            {
                searchingOnline = true;
                var online = await _onlineLyrics.SearchAsync(track, retry, App.IsChineseLanguage && player.ShowTranslation, token)
                    .ConfigureAwait(false);
                searchingOnline = false;
                content = online.Content;
                status = online.Status;
                if (status == LyricsSearchStatus.NetworkError)
                {
                    RecoverNetworkLookup(track, sourceId, version, cancellation, recovering);
                    return;
                }
            }
            token.ThrowIfCancellationRequested();
            var lines = content is null ? [] : FoliaSong.Parse(content.Original, content.Translation, track.Duration);
            // Online providers (including our cache) supply Chinese translations. Player files/database
            // are user-owned content, so retain their translations regardless of the app language.
            bool showTranslation = player.ShowTranslation && (player.Content is not null || App.IsChineseLanguage);
            // The player's positive offset delays its lyric clock; shift this immutable snapshot equivalently.
            double offset = player.OffsetMs / 1000d;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (offset != 0)
                {
                    for (int w = 0; w < line.Words.Length; w++)
                        line.Words[w] = line.Words[w] with { Start = line.Words[w].Start + offset, End = line.Words[w].End + offset };
                }
                if (offset != 0 || !showTranslation)
                    lines[i] = line with { Start = line.Start + offset, End = line.End + offset, Translation = showTranslation ? line.Translation : "" };
            }
            lock (_gate)
            {
                if (!IsCurrentLookup(version, cancellation)) return;
                if (track.Duration <= 0 && content is null && player.AllowOnline && status == LyricsSearchStatus.NoResult)
                {
                    _missWithoutDuration = track;
                    if (RetryWithKnownDuration()) return;
                }
                var song = State.Song;
                double duration = song.Duration > 0 ? song.Duration : State.Clock.Duration;
                var resolved = song with { Lines = lines, LyricsPending = false, Duration = duration };
                State.Publish(track.Duration <= 0 && duration > 0 ? CompleteDuration(resolved, duration) : resolved);
                _status = (lines.Length, player.Content, status) switch
                {
                    (0, _, _) => LyricsPlaybackStatus.Missing,
                    (_, not null, _) => LyricsPlaybackStatus.ReadyOriginalSound,
                    (_, _, LyricsSearchStatus.Found) => LyricsPlaybackStatus.ReadyOnline,
                    _ => LyricsPlaybackStatus.ReadyCache
                };
                published = true;
            }
            Changed?.Invoke();
            // Persistence must not hold up publication or scene preparation. This operation
            // remains observed by StopAsync and is cancelled when the track is superseded.
            if (content is not null && player.Content is null && status == LyricsSearchStatus.Found)
                await LyricsDiskCache.WriteAsync(_settings, track, content, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Only the current request can recover from a deadline. Replaced and stopped requests are retired.
            if (searchingOnline) RecoverNetworkLookup(track, sourceId, version, cancellation, recovering);
            else if (!published) PublishLookupFailure(version, cancellation);
        }
        catch (Exception ex)
        {
            App.WriteCrashLog("Folia lyrics", ex.Message, ex);
            if (!published) PublishLookupFailure(version, cancellation);
        }
        finally
        {
            lock (_gate) if (ReferenceEquals(_request, cancellation)) _request = null;
            cancellation.Dispose();
        }
    }

    // Called with _gate held. A late-duration lookup can replace a request for the same song version.
    private bool IsCurrentLookup(long version, CancellationTokenSource cancellation) =>
        _active && !_stopped && version == _version && ReferenceEquals(_request, cancellation);

    private void RecoverNetworkLookup(LyricsTrack track, string sourceId, long version,
        CancellationTokenSource cancellation, bool recovering)
    {
        if (recovering)
        {
            PublishLookupFailure(version, cancellation);
            return;
        }
        lock (_gate)
        {
            if (!IsCurrentLookup(version, cancellation)) return;
            // Recheck the player's current preferences and honor provider cooling on the delayed attempt.
            StartLookup(track, sourceId, retry: false, version, recovering: true);
        }
    }

    private void PublishLookupFailure(long version, CancellationTokenSource cancellation)
    {
        lock (_gate)
        {
            if (!IsCurrentLookup(version, cancellation)) return;
            var current = State.Song;
            State.Publish(current with { LyricsPending = false, Duration = current.Duration > 0 ? current.Duration : State.Clock.Duration });
            _status = LyricsPlaybackStatus.Failed;
        }
        Changed?.Invoke();
    }

    private static async Task<(byte[] Bytes, int Width, int Height)> DecodeCoverAsync(IRandomAccessStreamReference? reference, CancellationToken token)
    {
        if (reference == null) return ([], 0, 0);
        try
        {
            using var stream = await reference.OpenReadAsync().AsTask(token).ConfigureAwait(false);
            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(token).ConfigureAwait(false);
            // Foreground album art needs the source detail at high DPI. Limit large
            // images without reducing every cover to a background-sized thumbnail.
            const int maximumCoverDimension = 1536;
            double scale = Math.Min(1, (double)maximumCoverDimension / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
            uint width = Math.Max(1, (uint)(decoder.PixelWidth * scale));
            uint height = Math.Max(1, (uint)(decoder.PixelHeight * scale));
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight,
                new BitmapTransform { ScaledWidth = width, ScaledHeight = height }, ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.ColorManageToSRgb).AsTask(token).ConfigureAwait(false);
            return (pixels.DetachPixelData(), (int)width, (int)height);
        }
        catch (Exception caughtException3) when (!token.IsCancellationRequested) { AppLog.Caught(caughtException3); return ([], 0, 0); }
    }

    internal async Task StopAsync()
    {
        Task[] pending;
        lock (_gate)
        {
            _stopped = true;
            _active = false;
            _status = LyricsPlaybackStatus.Waiting;
            _decodeCoverEnabled = false;
            _media.MediaTextChanged -= OnMediaChanged;
            _media.PlaybackChanged -= OnPlaybackChanged;
            _media.TimelineChanged -= OnTimelineChanged;
            _request?.Cancel();
            _coverRequest?.Cancel();
            _coverVersion++;
            _version++;
            pending = [.. _operations];
        }
        Changed?.Invoke();
        try { await Task.WhenAll(pending).ConfigureAwait(false); }
        finally
        {
            lock (_gate)
            {
                _operations.Clear();
                _missWithoutDuration = null;
                _request = null;
                _coverRequest = null;
                _thumbnail = null;
                _trackKey = "";
                _songKey = "";
                State.Publish(FoliaSong.Empty);
                State.SetClock(0, 0, false);
            }
        }
    }
}
