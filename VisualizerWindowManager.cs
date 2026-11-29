using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Graphics;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Control;
using WinExSpectrumTest.Helper;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.View;
using WinUIEx;

namespace WinExSpectrumTest;

/// <summary>Owns the visualizer windows and their settings editors on the application UI thread.</summary>
internal sealed class VisualizerWindowManager
{
    private readonly DispatcherQueue _dispatcher;
    private readonly SpectrumAnalyzer _analyzer;
    private readonly VisualizerDisplays _displays;
    private readonly List<MainWindow> _windows = [];
    private readonly Dictionary<MainWindow, SettingWindow> _settingsWindows = [];
    private readonly Dictionary<MainWindow, VisualizerDisplay> _closingWallpapers = [];
    private readonly SemaphoreSlim _sessionChanges = new(1);
    private MainWindow? _activeWindow;
    private NotifyIconControl? _tray;
    private Window? _trayHost;

    internal VisualizerWindowManager(DispatcherQueue dispatcher, SpectrumAnalyzer analyzer)
    {
        _dispatcher = dispatcher;
        _analyzer = analyzer;
        _displays = new VisualizerDisplays(dispatcher);
        OpenWindows = _windows.AsReadOnly();
    }

    internal IReadOnlyList<MainWindow> OpenWindows { get; }
    internal IReadOnlyList<VisualizerDisplay> Displays => _displays.Items;
    internal MainWindow? ActiveWindow => _activeWindow ?? _windows.FirstOrDefault();
    internal event EventHandler? WindowsChanged;
    internal event EventHandler? DisplaysChanged;
    internal event EventHandler? ActiveWindowChanged;

    internal async Task RestoreAsync(IReadOnlyList<AppSettings> settings)
    {
        _displays.Changed += OnDisplaysChanged;
        _displays.Start();
        _tray = new NotifyIconControl(this);
        // Keep the tray's XAML alive even after its last visualizer is hidden or closed.
        _trayHost = new Window { Content = _tray };
        _trayHost.AppWindow.IsShownInSwitchers = false;
        _tray.InitializeTray();

        foreach (AppSettings profile in settings)
        {
            if (App.IsExiting) return;
            try { await OpenAsync(profile, activate: false); }
            catch (Exception error) { AppLog.Caught(error, $"Could not restore visualizer {profile.WindowId}."); }
        }

        if (App.IsExiting) return;
        if (_windows.Count == 0)
            throw new InvalidOperationException("No visualizer window could be restored.");
        var active = _windows.FirstOrDefault(window => !window.Settings.WallpaperEnabled && !window.Settings.IsLocked)
            ?? _windows[0];
        MarkActive(active);
        if (!active.Settings.WallpaperEnabled && !active.Settings.IsLocked)
            active.Activate();
    }

    internal async Task<MainWindow?> CreateWindowAsync(string? targetDisplayId = null)
    {
        await _sessionChanges.WaitAsync();
        try
        {
            if (App.IsExiting || (targetDisplayId is not null && _displays.Find(targetDisplayId) is null)) return null;

            var settings = new AppSettings { TargetDisplayId = targetDisplayId };
            if (!await DataJsonService.AddWindowAsync(settings)) return null;
            if (App.IsExiting) return null;
            try { return await OpenAsync(settings, activate: true); }
            catch (Exception error)
            {
                AppLog.Caught(error, $"Could not create visualizer {settings.WindowId}.");
                await DataJsonService.RemoveWindowAsync(settings);
                return null;
            }
        }
        finally { _sessionChanges.Release(); }
    }

    private async Task<MainWindow> OpenAsync(AppSettings settings, bool activate)
    {
        var window = new MainWindow(settings, this, _analyzer);
        try
        {
            window.InitializeWindow(_analyzer);
            window.RestoreWindowPlacement();
            _windows.Add(window);
            UpdateWindowTitles();
            window.ShowInitial(activate);
            if (activate) MarkActive(window);
            WindowsChanged?.Invoke(this, EventArgs.Empty);
            return window;
        }
        catch
        {
            _windows.Remove(window);
            if (_activeWindow == window) _activeWindow = null;
            await CloseOwnedWindowAsync(window);
            throw;
        }
    }

    internal async void RequestClose(MainWindow window)
    {
        try
        {
            await _sessionChanges.WaitAsync();
            try
            {
                if (App.IsExiting || !_windows.Contains(window)) return;
                if (window.Settings.IsRunningBackend)
                {
                    window.HideWidget();
                    return;
                }

                if (_windows.Count == 1)
                {
                    App.Current_Exit();
                    return;
                }

                if (!await RemoveAsync(window)) ShowSettings(window);
            }
            finally { _sessionChanges.Release(); }
        }
        catch (Exception error) { AppLog.Caught(error, "Could not close the visualizer window."); }
    }

    internal async Task<bool> CloseWindowAsync(MainWindow window)
    {
        await _sessionChanges.WaitAsync();
        try
        {
            if (App.IsExiting || _windows.Count <= 1 || !_windows.Contains(window)) return false;
            return await RemoveAsync(window);
        }
        finally { _sessionChanges.Release(); }
    }

    private async Task<bool> RemoveAsync(MainWindow window)
    {
        window.RememberWindowPlacement();
        if (!await DataJsonService.SaveSettingAsync(window.Settings)) return false;
        if (!await DataJsonService.RemoveWindowAsync(window.Settings)) return false;

        if (window.WallpaperDisplay is { } wallpaper) _closingWallpapers.Add(window, wallpaper);
        _windows.Remove(window);
        if (_activeWindow == window) _activeWindow = null;
        // Remove the closing window from settings and tray commands before yielding to its in-flight frame.
        RunCleanup(UpdateWindowTitles, "Window titles refresh");
        RunCleanup(() => WindowsChanged?.Invoke(this, EventArgs.Empty), "Window list change notification");
        // Keep the display reserved until the old renderer has stopped and its desktop child is detached.
        try { await CloseOwnedWindowAsync(window); }
        finally { _closingWallpapers.Remove(window); }
        ReconcileDisplays();
        return true;
    }

    internal void MarkActive(MainWindow window)
    {
        if (!_windows.Contains(window)) return;
        bool changed = ActiveWindow != window;
        _activeWindow = window;
        if (changed) ActiveWindowChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void ShowFromActivation()
    {
        if (ActiveWindow is { } window) ShowWindow(window);
    }

    internal void ShowWindow(MainWindow window)
    {
        if (App.IsExiting || !_windows.Contains(window)) return;
        MarkActive(window);
        window.ShowFromActivation();
    }

    internal void ShowSettings(MainWindow window)
    {
        if (App.IsExiting || !_windows.Contains(window)) return;
        MarkActive(window);
        if (!_settingsWindows.TryGetValue(window, out var editor))
        {
            editor = new SettingWindow(window.ViewModel, this);
            _settingsWindows.Add(window, editor);
            editor.Closed += (_, _) => _settingsWindows.Remove(window);
            if (window.CurrentDisplay is { } display && display.WorkArea.Width > 0 && display.WorkArea.Height > 0)
                PlaceSettingsEditor(editor, display.WorkArea);
        }

        editor.Restore();
        editor.Activate();
        WindowHelper.SetForegroundWindow(editor);
    }

    private void PlaceSettingsEditor(SettingWindow editor, RectInt32 work)
    {
        var appWindow = editor.AppWindow;
        var size = appWindow.Size;
        appWindow.Move(new PointInt32(
            work.X + Math.Max(0, (work.Width - size.Width) / 2),
            work.Y + Math.Max(0, (work.Height - size.Height) / 2)));

        // Read the actual bounds after the move, which can change the window's DPI.
        var position = appWindow.Position;
        size = appWindow.Size;
        int bottom = position.Y + size.Height;
        int right = position.X + size.Width;
        int maxY = work.Y + work.Height - size.Height;
        if (position.Y >= maxY || position.Y < work.Y || position.X < work.X || right > work.X + work.Width)
            return;

        int y = position.Y;
        foreach (SettingWindow otherEditor in _settingsWindows.Values)
        {
            if (otherEditor == editor) continue;
            var other = otherEditor.AppWindow;
            if (other.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Restored }) continue;
            var otherPosition = other.Position;
            var otherSize = other.Size;
            if (otherPosition.X < position.X || otherPosition.Y < position.Y ||
                otherPosition.X + otherSize.Width > right || otherPosition.Y + otherSize.Height > bottom)
                continue;

            // Leave the covered window's caption reachable without moving that window.
            int captionHeight = Math.Max(48, other.TitleBar.Height);
            y = Math.Max(y, Math.Min(maxY, otherPosition.Y + captionHeight));
        }
        if (y != position.Y) appWindow.Move(new PointInt32(position.X, y));
    }

    internal void RenameWindow(MainWindow window, string name)
    {
        if (App.IsExiting || !_windows.Contains(window)) return;
        window.Settings.WindowName = name.Trim();
        UpdateWindowTitles();
        SaveWindowSettings(window);
        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateWindowTitles()
    {
        foreach (MainWindow window in _windows) window.UpdateWindowTitle();
    }

    internal bool MoveWindowToDisplay(MainWindow window, string? targetDisplayId)
    {
        if (App.IsExiting || !_windows.Contains(window)) return false;
        var target = targetDisplayId is null ? window.CurrentDisplay : _displays.Find(targetDisplayId);
        if (targetDisplayId is not null && target is null) return false;
        if (window.Settings.WallpaperEnabled && target is not null && !CanUseWallpaperDisplay(window, target)) return false;

        window.SetDisplayPreference(targetDisplayId, target);
        ReconcileDisplays();
        SaveWindowSettings(window);
        WindowsChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    internal async void SaveWindowSettings(MainWindow window)
    {
        try
        {
            if (await DataJsonService.SaveSettingAsync(window.Settings) || App.IsExiting) return;
            var resources = new ResourceLoader();
            ShowTrayWarning(window.Title, resources.GetString("WindowSaveError"));
        }
        catch (Exception error) { AppLog.Caught(error, "Could not save the visualizer settings."); }
    }

    internal VisualizerDisplay? PreferredDisplay(MainWindow window) => _displays.Find(window.Settings.TargetDisplayId);
    internal VisualizerDisplay? DisplayFor(DisplayArea? area) => _displays.Find(area);
    internal VisualizerDisplay? DisplayById(string id) => _displays.Find(id);
    internal VisualizerDisplay? PrimaryDisplay => _displays.Primary;

    internal bool CanUseWallpaperDisplay(MainWindow window, VisualizerDisplay display) =>
        !_closingWallpapers.Values.Any(closing => SameDisplay(closing, display)) &&
        !_windows.Any(other => other != window && other.WallpaperDisplay is { } occupied && SameDisplay(occupied, display));

    private static bool SameDisplay(VisualizerDisplay first, VisualizerDisplay second) =>
        first.RuntimeId == second.RuntimeId || string.Equals(first.Id, second.Id, StringComparison.OrdinalIgnoreCase);

    internal void ShowTrayWarning(string title, string message)
    {
        try { _tray?.NotifyIcon.ShowNotification(title, message, H.NotifyIcon.Core.NotificationIcon.Warning); }
        catch (Exception error) { AppLog.Caught(error, "Could not show the wallpaper notification."); }
    }

    internal void OnWallpaperDisabled() => ReconcileDisplays();

    private void OnDisplaysChanged(object? sender, EventArgs args)
    {
        ReconcileDisplays();
        DisplaysChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ReconcileDisplays()
    {
        if (App.IsExiting) return;
        // Detach misplaced wallpapers before granting the newly available display to another window.
        foreach (MainWindow window in _windows) Reconcile(window, detachOnly: true);
        foreach (MainWindow window in _windows) Reconcile(window, detachOnly: false);
    }

    private static void Reconcile(MainWindow window, bool detachOnly)
    {
        try { window.ReconcileDisplay(detachOnly); }
        catch (Exception error) { AppLog.Caught(error, $"Could not reconcile display for {window.Settings.WindowId}."); }
    }

    internal async Task StopAsync()
    {
        await _sessionChanges.WaitAsync();
        try
        {
            _displays.Changed -= OnDisplaysChanged;
            RunCleanup(_displays.Dispose, "Display watcher shutdown");
            foreach (MainWindow window in _windows)
            {
                RunCleanup(window.RememberWindowPlacement, "Window placement shutdown");
                RunCleanup(() => DataJsonService.SaveSettingNow(window.Settings), "Window settings shutdown");
            }
            await Task.WhenAll(_windows.Select(CloseOwnedWindowAsync));
            _windows.Clear();
            _activeWindow = null;
            if (_tray is not null) RunCleanup(_tray.Dispose, "Tray icon shutdown");
            if (_trayHost is not null) RunCleanup(_trayHost.Close, "Tray host shutdown");
            _tray = null;
            _trayHost = null;
        }
        finally { _sessionChanges.Release(); }
    }

    private async Task CloseOwnedWindowAsync(MainWindow window)
    {
        RunCleanup(window.PrepareToClose, "Visualizer event shutdown");
        if (_settingsWindows.Remove(window, out var editor)) RunCleanup(editor.Close, "Settings window shutdown");
        try { await window.StopRenderingAsync(); }
        catch (Exception error) { AppLog.Caught(error, "Visualizer render shutdown"); }
        RunCleanup(window.ReleaseWindowResources, "Visualizer resource shutdown");
        RunCleanup(window.Close, "Visualizer window shutdown");
    }

    private static void RunCleanup(Action cleanup, string operation)
    {
        try { cleanup(); }
        catch (Exception error) { AppLog.Caught(error, operation); }
    }
}
