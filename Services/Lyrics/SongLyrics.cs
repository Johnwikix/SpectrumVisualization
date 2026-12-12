using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Manager;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Services.Lyrics;

// Explicit user choices live outside the disposable provider cache, keyed by window and track.
internal static class SongLyrics
{
    private static string FileFor(Guid windowId, string key)
    {
        if (key.Length == 0) throw new ArgumentException(nameof(key));
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LightRhymes", "MyLyrics", windowId.ToString("N"), id + ".json");
    }

    internal static async Task<LyricsContent?> ReadAsync(Guid id, string key, CancellationToken token)
    {
        try
        {
            string file = FileFor(id, key);
            if (!File.Exists(file)) return null;
            await using var stream = File.OpenRead(file);
            return await JsonSerializer.DeserializeAsync(stream, SettingsJsonContext.Default.LyricsContent, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            AppLog.Caught(ex);
            return null;
        }
    }

    internal static async Task SaveAsync(Guid id, string key, LyricsContent? content)
    {
        string file = FileFor(id, key);
        if (content is null)
        {
            File.Delete(file);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = File.Create(temp))
                await JsonSerializer.SerializeAsync(stream, content, SettingsJsonContext.Default.LyricsContent).ConfigureAwait(false);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
