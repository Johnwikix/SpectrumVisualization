using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Manager;

/// <summary>Persists each window separately and records which windows should reopen.</summary>
internal sealed class SettingManager
{
    // A stable migration ID lets startup retry after writing the profile but before publishing the session.
    private static readonly Guid InitialWindowId = new("6a6db90e-7bb9-4470-a879-9fb41a96a8c2");
    private readonly string _profilesDirectory;
    private readonly string _legacyPath;
    private readonly string _sessionPath;
    private readonly Lock _queueGate = new();
    private Task _pendingOperation = Task.CompletedTask;
    private Guid? _recoveryWindowId;

    internal SettingManager(string directory, string legacyFile = "appsettings.json", string profilesFolder = "Windows")
    {
        _legacyPath = Path.Combine(directory, legacyFile);
        _profilesDirectory = Path.Combine(directory, profilesFolder);
        _sessionPath = Path.Combine(_profilesDirectory, "session.json");
    }

    private string ShortcutsPath => Path.Combine(_profilesDirectory, "shortcuts.json");

    internal Task<ShortcutSettings> LoadShortcutsAsync() => Enqueue(() =>
    {
        try { return ReadWithBackup(ShortcutsPath, SettingsJsonContext.Default.ShortcutSettings) ?? new ShortcutSettings(); }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            AppLog.Caught(ex, "Loading global shortcuts");
            return new ShortcutSettings();
        }
    });

    internal Task<bool> SaveShortcutsAsync(ShortcutSettings settings) =>
        Enqueue(() => TryWrite(() => WriteAtomic(ShortcutsPath, settings, SettingsJsonContext.Default.ShortcutSettings)));

    internal Task<IReadOnlyList<StoredWindowSettings>> LoadWindowsAsync() => Enqueue(LoadWindows);

    internal Task<StoredWindowSettings?> LastRemovedAsync() => Enqueue<StoredWindowSettings?>(() =>
    {
        var session = ReadSession();
        foreach (Guid id in session.Removed)
            if (ReadProfile(id) is { } profile) return new StoredWindowSettings(id, profile);
        return null;
    });

    internal Task<bool> AddWindowAsync(Guid windowId, SaveSetting settings) =>
        Enqueue(() => TryWrite(() => EnrollWindow(windowId, settings)));

    internal Task<bool> RemoveWindowAsync(Guid windowId) => Enqueue(() =>
    {
        try
        {
            if (_recoveryWindowId == windowId)
            {
                _recoveryWindowId = null;
                return true;
            }
            var session = ReadSession();
            var windowIds = session.WindowIds;
            if (!windowIds.Contains(windowId)) return true;
            if (windowIds.Length == 1) return false;
            WriteSession(windowIds.Where(id => id != windowId).ToArray(), [windowId, .. session.Removed]);
            return true;
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            AppLog.Caught(ex);
            return false;
        }
    });

    internal Task<bool> SaveSettingsAsync(Guid windowId, SaveSetting settings) => Enqueue(() => TryWrite(() =>
    {
        // A window opened during a read failure can become restorable once the session
        // can be read again. Other saves never change the session membership.
        if (_recoveryWindowId == windowId)
            EnrollWindow(windowId, settings);
        else
            WriteProfile(windowId, settings);
    }));

    internal bool SaveSettingsNow(Guid windowId, SaveSetting settings) =>
        SaveSettingsAsync(windowId, settings).GetAwaiter().GetResult();

    private void EnrollWindow(Guid windowId, SaveSetting settings)
    {
        var session = ReadSession();
        var windowIds = session.WindowIds;
        if (windowIds.Length == 0 && windowId != InitialWindowId)
        {
            // A share or access error may have interrupted first-run migration.
            // Preserve any recovered legacy settings as their own window.
            if (ReadProfile(InitialWindowId) is not null)
            {
                windowIds = [InitialWindowId];
            }
            else if (ReadWithBackup(_legacyPath, SettingsJsonContext.Default.SaveSetting) is { } legacy)
            {
                WriteProfile(InitialWindowId, legacy);
                windowIds = [InitialWindowId];
            }
        }

        WriteProfile(windowId, settings);
        if (!windowIds.Contains(windowId))
            WriteSession([.. windowIds, windowId], session.Removed);
        if (_recoveryWindowId == windowId)
            _recoveryWindowId = null;
    }

    private Task<T> Enqueue<T>(Func<T> operation)
    {
        // File operations run in call order, including when shutdown blocks for the final snapshot.
        // Running on the default scheduler lets shutdown wait without holding the UI context.
        lock (_queueGate)
        {
            Task<T> queued = _pendingOperation.ContinueWith(_ => operation(), CancellationToken.None,
                TaskContinuationOptions.None, TaskScheduler.Default);
            _pendingOperation = queued;
            return queued;
        }
    }

    private IReadOnlyList<StoredWindowSettings> LoadWindows()
    {
        try
        {
            var windowIds = ReadSession().WindowIds;
            if (windowIds.Length != 0)
            {
                var windows = new List<StoredWindowSettings>(windowIds.Length);
                foreach (Guid windowId in windowIds)
                {
                    try { windows.Add(new StoredWindowSettings(windowId, ReadProfile(windowId) ?? new SaveSetting())); }
                    catch (Exception ex) when (IsStorageFailure(ex)) { AppLog.Caught(ex); }
                }
                if (windows.Count != 0) return windows;
                return CreateRecoveryWindow();
            }

            var existing = ReadProfile(InitialWindowId)
                ?? ReadWithBackup(_legacyPath, SettingsJsonContext.Default.SaveSetting);
            SaveSetting settings = existing ?? new SaveSetting();

            TryWrite(() =>
            {
                WriteProfile(InitialWindowId, settings);
                WriteSession([InitialWindowId]);
            });
            return new[] { new StoredWindowSettings(InitialWindowId, settings, existing is null) };
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            AppLog.Caught(ex);
            return CreateRecoveryWindow();
        }
    }

    private StoredWindowSettings[] CreateRecoveryWindow()
    {
        Guid windowId = _recoveryWindowId ??= Guid.NewGuid();
        return [new StoredWindowSettings(windowId, new SaveSetting())];
    }

    private WindowSession ReadSession()
    {
        var typeInfo = SettingsJsonContext.Default.WindowSession;
        var session = NormalizeSession(ReadFile(_sessionPath, typeInfo, out bool hasSession));
        if (session.WindowIds.Length > 0) return session;
        session = NormalizeSession(ReadFile(_sessionPath + ".bak", typeInfo, out bool hasBackup));
        if (session.WindowIds.Length > 0 || (!hasSession && !hasBackup)) return session;
        throw new JsonException("The window session and its backup contain no usable window identifiers.");
    }

    private static WindowSession NormalizeSession(WindowSession? session)
    {
        var ids = session?.WindowIds?.Where(id => id != Guid.Empty).Distinct().ToArray() ?? [];
        return new WindowSession
        {
            WindowIds = ids,
            Removed = session?.Removed?.Where(id => id != Guid.Empty).Except(ids).ToArray() ?? []
        };
    }

    private string GetProfilePath(Guid windowId) => Path.Combine(_profilesDirectory, $"{windowId:N}.json");

    private SaveSetting? ReadProfile(Guid windowId) =>
        ReadWithBackup(GetProfilePath(windowId), SettingsJsonContext.Default.SaveSetting);

    private void WriteProfile(Guid windowId, SaveSetting settings) =>
        WriteAtomic(GetProfilePath(windowId), settings, SettingsJsonContext.Default.SaveSetting);

    private void WriteSession(Guid[] windowIds, Guid[]? removed = null) =>
        WriteAtomic(_sessionPath, new WindowSession
        {
            WindowIds = windowIds,
            Removed = removed?.Except(windowIds).ToArray() ?? []
        }, SettingsJsonContext.Default.WindowSession);

    private static T? ReadWithBackup<T>(string path, JsonTypeInfo<T> typeInfo) where T : class =>
        ReadFile(path, typeInfo, out _) ?? ReadFile(path + ".bak", typeInfo, out _);

    private static T? ReadFile<T>(string path, JsonTypeInfo<T> typeInfo, out bool exists) where T : class
    {
        exists = true;
        try
        {
            using var file = File.OpenRead(path);
            return JsonSerializer.Deserialize(file, typeInfo);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            exists = false;
            return null;
        }
        catch (JsonException ex)
        {
            AppLog.Caught(ex);
            return null;
        }
    }

    private static void WriteAtomic<T>(string path, T settings, JsonTypeInfo<T> typeInfo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, settings, typeInfo);
            if (File.Exists(path))
                File.Replace(temporary, path, path + ".bak", ignoreMetadataErrors: true);
            else
                File.Move(temporary, path);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (IsStorageFailure(ex)) { AppLog.Caught(ex); }
        }
    }

    private static bool TryWrite(Action operation)
    {
        try
        {
            operation();
            return true;
        }
        catch (Exception ex) when (IsStorageFailure(ex))
        {
            AppLog.Caught(ex);
            return false;
        }
    }

    private static bool IsStorageFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException;
}
