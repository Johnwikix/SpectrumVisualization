using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Manager;

namespace WinExSpectrumTest.Services.Lyrics;

internal sealed record PlayerLyricsResult(LyricsContent? Content, bool AllowOnline = true, bool ShowTranslation = true,
    int OffsetMs = 0, bool AllowCache = true, bool AwaitingDuration = false);

/// <summary>Reads the player's published on-disk contract without constructing any of its services.</summary>
internal sealed class OriginalSoundLyricsSource
{
    private const string ActiveDatabase = "MusicDatabase.song-v1.db";
    private const string LegacyDatabase = "MusicDatabase.db";
    private readonly string _documentsRoot;
    private readonly string _packagesRoot;

    internal OriginalSoundLyricsSource(string? documentsRoot = null, string? packagesRoot = null)
    {
        _documentsRoot = documentsRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OriginalSoundPlayer");
        _packagesRoot = packagesRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
    }

    internal async Task<PlayerLyricsResult> ReadAsync(LyricsTrack track, string sourceId, CancellationToken token)
    {
        if (!MediaSourceIdentity.IsOriginalSound(sourceId)) return new(null);
        string? packageFolder = null;
        int separator = sourceId.IndexOf('!');
        if (separator > 0)
        {
            string family = sourceId[..separator];
            if (family.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
                packageFolder = Path.Combine(_packagesRoot, family, "LocalState");
        }
        string settingsPath = Path.Combine(_documentsRoot, "Settings", "Settings.json");
        if (!File.Exists(settingsPath) && packageFolder is not null) settingsPath = Path.Combine(packageFolder, "Settings.json");
        var preferences = new OriginalSoundPreferences();
        try
        {
            if (File.Exists(settingsPath))
                preferences = JsonSerializer.Deserialize(await LyricsTextFile.ReadAsync(settingsPath, token).ConfigureAwait(false),
                    SettingsJsonContext.Default.OriginalSoundPreferences) ?? preferences;
        }
        catch (Exception ex) when (IsReadFailure(ex) || ex is JsonException)
        {
            App.WriteCrashLog("OriginalSound lyrics settings (read-only)", ex.Message, ex);
            // Never guess a priority or re-enable online searches after a torn/locked settings read.
            return new(null, AllowOnline: false);
        }

        var fallback = new PlayerLyricsResult(null, preferences.IsAutoLyricsEnabled, preferences.IsLyricsTranslationEnabled);
        string? databasePath = LocateDatabase(packageFolder);
        if (databasePath is null) return fallback;
        StoredTrack? stored;
        bool awaitingDuration;
        try { (stored, awaitingDuration) = await ReadTrackAsync(databasePath, track, token).ConfigureAwait(false); }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            App.WriteCrashLog("OriginalSound lyrics database (read-only)", ex.Message, ex);
            return fallback;
        }
        if (stored is null) return awaitingDuration ? fallback with { AwaitingDuration = true } : fallback;
        var result = fallback with { AllowOnline = preferences.IsAutoLyricsEnabled && !stored.UserEdited,
            AllowCache = !stored.UserEdited, OffsetMs = stored.OffsetMs };
        foreach (string source in SourceOrder(preferences))
        {
            token.ThrowIfCancellationRequested();
            switch (source)
            {
                case "database":
                    // Parsing begins after closing the transaction, which keeps the SQLite reader lock short.
                    if (IsUsable(stored.Content, track.Duration)) return result with { Content = stored.Content };
                    if (IsUsable(stored.LegacyFallback, track.Duration)) return result with { Content = stored.LegacyFallback };
                    break;
                case "file" when !stored.Remote:
                    try
                    {
                        var local = await ReadLocalAsync(stored.Path, preferences.LocalLyricsFormatOrder, track.Duration, token).ConfigureAwait(false);
                        if (local is not null) return result with { Content = local };
                    }
                    catch (Exception ex) when (IsReadFailure(ex)) { App.WriteCrashLog("OriginalSound sidecar path", ex.Message, ex); }
                    break;
                case "online" when !stored.UserEdited || IsUsable(stored.Content, track.Duration):
                    if (IsUsable(stored.AutomaticOnline, track.Duration)) return result with { Content = stored.AutomaticOnline };
                    break;
            }
        }
        return result;
    }

    private string? LocateDatabase(string? packageFolder)
    {
        string folder = Path.Combine(_documentsRoot, "DataBase");
        // Match the player's migration order. A retained legacy database may contain stale edits and offsets.
        return Find(ActiveDatabase) ?? Find(LegacyDatabase);

        string? Find(string name)
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(path)) return path;
            if (packageFolder is null) return null;
            path = Path.Combine(packageFolder, name);
            return File.Exists(path) ? path : null;
        }
    }

    private static List<string> SourceOrder(OriginalSoundPreferences preferences)
    {
        var order = new List<string>(3);
        foreach (string configured in (preferences.LyricsSourceOrder ?? "").Split(',', StringSplitOptions.TrimEntries))
        {
            string source = configured.ToLowerInvariant();
            if (source is ("file" or "database" or "online") && !order.Contains(source)) order.Add(source);
        }
        // FeiNiu and other remote sources use the player's transport. Consume its available disk data.
        string[] defaults = preferences.PreferDatabaseLyrics ? ["database", "file", "online"] : ["file", "database", "online"];
        foreach (string source in defaults)
            if (!order.Contains(source)) order.Add(source);
        return order;
    }

    private sealed record StoredTrack(string Path, bool Remote, LyricsContent? Content, bool UserEdited, int OffsetMs,
        LyricsContent? LegacyFallback, LyricsContent? AutomaticOnline, bool Shared);

    private readonly record struct TrackVersion(string Id, string Path, string? SourceId, int OffsetMs, long DurationTicks, string? SongId)
    {
        internal bool Remote => SourceId is not (null or "0");
    }

    private readonly record struct LibraryMirror(string LocalPath, long Length, string? RemoteSourceId, string? RemoteSongId);

    private static async Task<(StoredTrack? Track, bool AwaitingDuration)> ReadTrackAsync(string path, LyricsTrack track, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var stored = ReadTrack(path, track, token, out bool awaitingDuration, out var mirrors);
                if (stored is not null && mirrors is not null)
                    foreach (var mirror in mirrors)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!Path.IsPathFullyQualified(mirror.LocalPath) || new FileInfo(mirror.LocalPath).Length != mirror.Length)
                            return (null, awaitingDuration);
                    }
                return (stored, awaitingDuration);
            }
            catch (ReadOnlyLyricsDatabase.BusyException) when (attempt < 2)
            {
                // A player commit can briefly hold the database exclusively. The failed
                // read has disposed its connection before waiting off the rendering thread.
                await Task.Delay(attempt == 0 ? 100 : 300, token).ConfigureAwait(false);
            }
        }
    }

    private static StoredTrack? ReadTrack(string path, LyricsTrack track, CancellationToken token, out bool awaitingDuration,
        out List<LibraryMirror>? mirrors)
    {
        awaitingDuration = false;
        mirrors = null;
        // Artist/album are validated in managed code (SQLite NOCASE only folds ASCII).
        // A missing artist cannot safely identify a library track by title alone.
        if (string.IsNullOrWhiteSpace(track.Artist)) return null;
        using var database = new ReadOnlyLyricsDatabase(path);
        database.Query("BEGIN", token);
        bool grouped = database.HasTable("Song", token);
        string sql = grouped
            ? "SELECT Id,Path,Author,Album,SourceId,LyricsOffsetMs,Duration,SongId FROM Music WHERE trim(Title)=? COLLATE NOCASE LIMIT 65"
            : "SELECT Id,Path,Author,Album,SourceId,LyricsOffsetMs FROM Music WHERE trim(Title)=? COLLATE NOCASE LIMIT 65";
        var candidates = database.Query(sql, token, track.Title.Trim());
        if (candidates.Count > 64) return null;
        var matches = new List<TrackVersion>();
        string artist = LyricsTrack.NormalizeArtists(track.Artist), album = LyricsTrack.Normalize(track.Album);
        foreach (var row in candidates)
        {
            if (LyricsTrack.NormalizeArtists(row[2] ?? "") != artist) continue;
            if (album.Length != 0 && LyricsTrack.Normalize(row[3] ?? "") != album) continue;
            matches.Add(new(row[0]!, row[1] ?? "", row[4], int.TryParse(row[5], out int offset) ? offset : 0,
                grouped && long.TryParse(row[6], out long ticks) ? ticks : 0, grouped ? row[7] : null));
        }
        if (matches.Count == 0) return null;
        if (matches.Count == 1) return ReadVersion(database, matches[0], grouped, token);
        if (!grouped) return null;
        awaitingDuration = track.Duration <= 0;
        if (track.Duration is not (> 0 and < long.MaxValue / (double)TimeSpan.TicksPerSecond)) return null;

        // OriginalSound publishes full ticks at track start, then whole milliseconds during playback.
        long duration = (long)Math.Round(track.Duration * TimeSpan.TicksPerSecond);
        matches.RemoveAll(version => version.DurationTicks > 0 && Math.Abs(version.DurationTicks - duration) >= TimeSpan.TicksPerMillisecond);
        if (matches.Count == 0) return null;
        if (matches.Count == 1) return ReadVersion(database, matches[0], grouped, token);
        if (duration % TimeSpan.TicksPerMillisecond != 0)
        {
            TrackVersion? exact = null;
            foreach (var version in matches)
            {
                if (version.DurationTicks != duration) continue;
                if (exact is not null) { exact = null; break; }
                exact = version;
            }
            if (exact is { } versionMatch) return ReadVersion(database, versionMatch, grouped, token);
        }
        return ReadAgreedLyrics(database, matches, token, out mirrors);
    }

    private static StoredTrack? ReadAgreedLyrics(ReadOnlyLyricsDatabase database, List<TrackVersion> matches, CancellationToken token,
        out List<LibraryMirror>? mirrors)
    {
        mirrors = null;
        StoredTrack? common = null;
        TrackVersion? sharedVersion = null;
        var missing = new List<TrackVersion>();
        int offset = matches[0].OffsetMs;
        foreach (var version in matches)
        {
            if (version.OffsetMs != offset) return null;
            var stored = ReadVersion(database, version, grouped: true, token);
            if (stored.Content is null && !stored.UserEdited && stored.LegacyFallback is null && stored.AutomaticOnline is null)
            {
                missing.Add(version);
                continue;
            }
            // An ambiguous file identity cannot select a specific sidecar. Compare both lyric texts
            // and the player's fallback policy, including a user edit that explicitly clears lyrics.
            if (common is not null && (common.Content != stored.Content || common.UserEdited != stored.UserEdited
                || common.LegacyFallback != stored.LegacyFallback || common.AutomaticOnline != stored.AutomaticOnline)) return null;
            common = stored;
            if (stored.Shared && (sharedVersion is null || sharedVersion.Value.Remote)) sharedVersion = version;
        }
        if (common is null) return null;
        if (missing.Count > 0)
        {
            // A copy with no lyric record may use the same recording's shared lyrics.
            // A version override or an explicit user edit has narrower ownership.
            if (common.UserEdited || sharedVersion is not { } owner) return null;
            foreach (var version in missing)
            {
                if (owner.SongId is not (null or "0") && owner.SongId == version.SongId) continue;
                if (ReadLibraryMirror(database, owner, version, token) is not { } mirror) return null;
                mirrors ??= [];
                if (mirrors.Exists(other => other.RemoteSourceId == mirror.RemoteSourceId && other.RemoteSongId != mirror.RemoteSongId)) return null;
                mirrors.Add(mirror);
            }
        }
        return common with { Path = "", Remote = true };
    }

    private static LibraryMirror? ReadLibraryMirror(ReadOnlyLyricsDatabase database, TrackVersion first, TrackVersion second, CancellationToken token)
    {
        if (first.Remote == second.Remote || !database.HasTable("VersionMatch", token)
            || !database.HasTable("SongAutoLink", token) || !database.HasTable("RemoteTrack", token)) return null;
        var local = first.Remote ? second : first;
        var remote = first.Remote ? first : second;
        // Match the player's own alias evidence: its normalized key, album slot, audio
        // format and the remote catalog's size for the local copy. Read file attributes only.
        const string sql = """
            SELECT v.MatchKey,m.TrackNumber,m.DiskNumber,lower(m.Extension),m.SampleRate,m.BitDepth,m.Channel,r.Length
            FROM Music m JOIN VersionMatch v ON m.Id=v.MusicId
            JOIN SongAutoLink a ON a.SongId=m.SongId AND a.IsExcluded=0
            JOIN Song s ON s.Id=m.SongId AND s.MergedIntoSongId IS NULL
            LEFT JOIN RemoteTrack r ON r.MusicId=m.Id AND r.SourceId=m.SourceId
            WHERE m.Id=? AND m.IsMissing=0 AND m.IsDetached=0 AND coalesce(m.IsCueContainer,0)=0 AND m.CueSheetId IS NULL
                AND (m.SourceId=0 OR r.Missing=0)
            LIMIT 1
            """;
        try
        {
            var localIdentity = database.Query(sql, token, local.Id);
            var remoteIdentity = database.Query(sql, token, remote.Id);
            if (localIdentity.Count != 1 || remoteIdentity.Count != 1) return null;
            var identity = localIdentity[0];
            if (string.IsNullOrEmpty(identity[0]) || !int.TryParse(identity[1], out int trackNumber) || trackNumber <= 0
                || string.IsNullOrEmpty(identity[3]) || !int.TryParse(identity[4], out int sampleRate) || sampleRate <= 0
                || !int.TryParse(identity[5], out int bitDepth) || bitDepth <= 0
                || !identity.AsSpan(0, 7).SequenceEqual(remoteIdentity[0].AsSpan(0, 7))
                || !long.TryParse(remoteIdentity[0][7], out long length) || length <= 0) return null;
            // The caller checks the local file length after releasing the SQLite snapshot.
            return new(local.Path, length, remote.SourceId, remote.SongId);
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            App.WriteCrashLog("OriginalSound mirrored track identification (read-only)", ex.Message, ex);
            return null;
        }
    }

    private static StoredTrack ReadVersion(ReadOnlyLyricsDatabase database, TrackVersion version, bool grouped, CancellationToken token)
    {
        string musicId = version.Id;
        string legacyMusicId = musicId;
        LyricsContent? content = null;
        LyricsContent? legacyFallback = null;
        string? sourceKind = null;
        bool userEdited = false, authoritative = false;
        bool shared = false;
        var selected = grouped ? ReadSongLyrics(database, musicId, token, ref legacyMusicId, out shared) : null;
        if (selected is not null)
        {
            authoritative = true;
            content = new(selected[0] ?? "", selected[1]);
            sourceKind = selected[2];
            userEdited = sourceKind == "User";
        }
        if (!authoritative && database.HasTable("MusicLyricsV2", token))
        {
            var rows = database.Query("SELECT Lyrics,TranslatedLyrics,SourceKind,SchemaVersion FROM MusicLyricsV2 WHERE MusicId=? LIMIT 1", token, legacyMusicId);
            if (rows.Count > 0)
            {
                authoritative = true; // Even an explicitly cleared row supersedes legacy lyrics.
                if (rows[0][3] == "2")
                {
                    content = new(rows[0][0] ?? "", rows[0][1]);
                    sourceKind = rows[0][2];
                    userEdited = sourceKind == "User";
                }
                else userEdited = true; // Unknown schema must not resurrect obsolete data.
            }
        }
        if (!authoritative && database.HasTable("MusicLyrics", token))
        {
            var rows = database.Query("SELECT Krc,TKrc,Lyrics,TranslatedLyrics FROM MusicLyrics WHERE MusicId=? LIMIT 1", token, legacyMusicId);
            if (rows.Count > 0)
            {
                content = new(rows[0][0] ?? "", rows[0][1]);
                legacyFallback = new(rows[0][2] ?? "", rows[0][3]);
            }
        }
        LyricsContent? automatic = null;
        if (grouped && (!userEdited || !string.IsNullOrWhiteSpace(content?.Original)))
        {
            // A legacy automatic result occupies the online slot in the new schema. A changed
            // path invalidates that cache. Source-specific caches require the player's transport.
            if (sourceKind == "AutomaticOnline") { automatic = content; content = null; }
            else if (sourceKind == "FeiNiu") content = null;
            try
            {
                if (database.HasTable("AutomaticLyrics", token))
                {
                    var rows = database.Query("SELECT Lyrics,TranslatedLyrics,TrackPath FROM AutomaticLyrics WHERE MusicId=? AND SourceKind='AutomaticOnline' LIMIT 1",
                        token, musicId);
                    if (rows.Count > 0) automatic = rows[0][2] == version.Path ? new(rows[0][0] ?? "", rows[0][1]) : null;
                }
            }
            catch (Exception ex) when (IsReadFailure(ex)) { App.WriteCrashLog("OriginalSound automatic lyrics cache (read-only)", ex.Message, ex); }
        }
        return new(version.Path, version.Remote, content, userEdited, version.OffsetMs, legacyFallback, automatic, shared && content is not null);
    }

    private static string?[]? ReadSongLyrics(ReadOnlyLyricsDatabase database, string musicId, CancellationToken token,
        ref string legacyMusicId, out bool sharedLyrics)
    {
        sharedLyrics = false;
        if (database.HasTable("VersionLyricsOverride", token))
        {
            var version = database.Query("SELECT Lyrics,TranslatedLyrics,SourceKind FROM VersionLyricsOverride WHERE MusicId=? LIMIT 1", token, musicId);
            if (version.Count > 0) return version[0];
        }
        var songs = database.Query("SELECT s.Id,s.LyricsSourceMusicId FROM Song s JOIN Music m ON m.SongId=s.Id WHERE m.Id=? LIMIT 1", token, musicId);
        if (songs.Count == 0) return null;
        if (database.HasTable("SongLyrics", token))
        {
            var shared = database.Query("SELECT Lyrics,TranslatedLyrics,SourceKind FROM SongLyrics WHERE SongId=? LIMIT 1", token, songs[0][0]!);
            if (shared.Count > 0)
            {
                sharedLyrics = true;
                return shared[0];
            }
        }
        if (songs[0][1] is { Length: > 0 } source && source != "0") legacyMusicId = source;
        return null;
    }

    private static async Task<LyricsContent?> ReadLocalAsync(string path, string? order, double duration, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path)) return null;
        string? directory = Path.GetDirectoryName(path);
        if (directory is null) return null;
        string stem = Path.GetFileNameWithoutExtension(path);
        var extensions = new List<string>(4);
        foreach (string item in (order ?? "").Split(','))
        {
            string extension = item.Trim().TrimStart('.').ToLowerInvariant();
            if (extension is "krc" or "qrc" or "lrc" or "ttml" && !extensions.Contains(extension)) extensions.Add(extension);
        }
        foreach (string extension in new[] { "krc", "qrc", "lrc", "ttml" })
            if (!extensions.Contains(extension)) extensions.Add(extension);
        foreach (string extension in extensions)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string file = Path.ChangeExtension(path, extension);
                if (!File.Exists(file)) continue;
                string original = LyricsTextFile.UnwrapQrc(await LyricsTextFile.ReadAsync(file, token).ConfigureAwait(false));
                if (!IsUsable(new(original, null), duration)) continue;
                var translations = new List<string> { "lrc" };
                if (!translations.Contains(extension)) translations.Add(extension);
                foreach (string ext in extensions) if (!translations.Contains(ext)) translations.Add(ext);
                foreach (string ext in translations)
                {
                    string translatedFile = Path.Combine(directory, stem + "_Translated." + ext);
                    if (!File.Exists(translatedFile)) continue;
                    try
                    {
                        string translation = LyricsTextFile.UnwrapQrc(await LyricsTextFile.ReadAsync(translatedFile, token).ConfigureAwait(false));
                        if (IsUsable(new(translation, null), duration)) return new(original, translation);
                    }
                    catch (Exception ex) when (IsReadFailure(ex)) { App.WriteCrashLog("OriginalSound translation read", ex.Message, ex); }
                }
                return new(original, null);
            }
            catch (Exception ex) when (IsReadFailure(ex)) { App.WriteCrashLog("OriginalSound sidecar read", ex.Message, ex); }
        }
        return null;
    }

    internal static bool IsUsable(LyricsContent? content, double duration) => content is not null &&
        content.Original is { Length: <= LyricsTextFile.MaxBytes } && FoliaSong.Parse(content.Original, content.Translation, duration).Length > 0;

    private static bool IsReadFailure(Exception error) => error is IOException or UnauthorizedAccessException or FormatException
        or System.Xml.XmlException or OverflowException or ArgumentException;
}
