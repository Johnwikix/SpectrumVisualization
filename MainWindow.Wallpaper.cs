using System;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Helper;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest;

public sealed partial class MainWindow
{
    private DesktopWallpaperHost? _wallpaperHost;
    private DispatcherQueueTimer? _wallpaperTimer;
    private DispatcherQueueTimer? _wallpaperVisibilityTimer;
    private WallpaperOcclusionDetector? _wallpaperOcclusion;
    private bool _changingWallpaper;
    private bool _restoreLocked, _restoreFullScreen;
    private bool _restoreExtendsContentIntoTitleBar;
    private Thickness _restoreVisualizerMargin;
    private OverlappedPresenterState _restoreWindowState;

    internal VisualizerDisplay? WallpaperDisplay { get; private set; }

    public void SetWallpaperMode(bool enabled)
    {
        if (App.IsExiting || _closing || _changingWallpaper || enabled == Settings.WallpaperEnabled) return;
        if (enabled && GetWallpaperTarget() is { } target && !_windows.CanUseWallpaperDisplay(this, target))
        {
            _windows.ResolveWallpaperConflict(this, target);
            return;
        }

        Settings.WallpaperEnabled = enabled;
        if (enabled)
        {
            if (!TryRestoreRequestedWallpaper(notifyOnError: true) && GetWallpaperTarget() is not null)
                Settings.WallpaperEnabled = false;
        }
        else if (_wallpaperHost is not null)
        {
            if (!TryRestoreWidget())
                Settings.WallpaperEnabled = true;
        }

        RememberWindowPlacement();
        _windows.SaveWindowSettings(this);
        if (!Settings.WallpaperEnabled) _windows.OnWallpaperDisabled();
        else if (enabled && _wallpaperHost is not null) _windows.ShowTrayHint(true);
    }

    internal VisualizerDisplay? WallpaperTarget => GetWallpaperTarget();

    private VisualizerDisplay? GetWallpaperTarget()
    {
        if (Settings.TargetDisplayId is not null) return _windows.PreferredDisplay(this);
        return WallpaperDisplay is { } attached
            ? _windows.DisplayById(attached.Id) ?? _windows.PrimaryDisplay : CurrentDisplay;
    }

    internal void RestoreStartupWallpaper()
    {
        if (App.IsExiting || _closing || !Settings.WallpaperEnabled || _wallpaperHost is not null) return;
        TryRestoreRequestedWallpaper(notifyOnError: true);
    }

    internal void ReconcileDisplay(bool detachOnly)
    {
        if (_closing || _changingWallpaper) return;
        var requestedDisplay = Settings.WallpaperEnabled ? GetWallpaperTarget() : null;
        if (detachOnly)
        {
            if (_wallpaperHost is not null && (requestedDisplay is null ||
                !string.Equals(WallpaperDisplay?.Id, requestedDisplay.Id, StringComparison.OrdinalIgnoreCase)))
                TryRestoreWidget();
            return;
        }

        if (_wallpaperHost is not null)
        {
            if (requestedDisplay is not null &&
                string.Equals(WallpaperDisplay?.Id, requestedDisplay.Id, StringComparison.OrdinalIgnoreCase))
            {
                _wallpaperHost.Refresh(requestedDisplay.Bounds);
                WallpaperDisplay = requestedDisplay;
                UpdateWallpaperBottomInset(requestedDisplay);
                UpdateSurfaceBackdrop(immediate: true);
            }
            return;
        }

        // A display change must leave tray-hidden widgets hidden. A pending wallpaper may
        // resume when its target becomes available again.
        if (_hiddenToTray && (requestedDisplay is null || !_windows.CanUseWallpaperDisplay(this, requestedDisplay)))
        {
            if (Settings.TargetDisplayId is not null && _windows.PreferredDisplay(this) is null)
                _usingFallbackDisplay = true;
            return;
        }

        KeepWidgetOnAvailableDisplay();
        if (Settings.WallpaperEnabled) TryRestoreRequestedWallpaper(notifyOnError: false);
    }

    private bool TryRestoreRequestedWallpaper(bool notifyOnError)
    {
        if (_changingWallpaper || _wallpaperHost is not null || GetWallpaperTarget() is not { } display ||
            !_windows.CanUseWallpaperDisplay(this, display)) return false;

        _changingWallpaper = true;
        try
        {
            _widgetPlacementBeforeWallpaper = CaptureWidgetPlacement();
            _restoreLocked = Settings.IsLocked;
            _restoreFullScreen = IsFullScreen || Settings.MainWindowPlacement is { IsFullScreen: true };
            bool wasMaximized = Settings.MainWindowPlacement is { IsMaximized: true };
            if (_widgetPlacementBeforeWallpaper is { } placement)
                _widgetPlacementBeforeWallpaper = placement with
                {
                    IsFullScreen = _restoreFullScreen,
                    IsMaximized = placement.IsMaximized || wasMaximized,
                };
            if (_restoreLocked) ExitLock();
            SetFullScreen(false);
            // Save the widget layout after fullscreen has restored its insets.
            _restoreExtendsContentIntoTitleBar = ExtendsContentIntoTitleBar;
            _restoreVisualizerMargin = VisualizerHost.Margin;
            if (_appWindow.Presenter is OverlappedPresenter presenter)
            {
                _restoreWindowState = wasMaximized ? OverlappedPresenterState.Maximized : presenter.State;
                presenter.Restore(activateWindow: false);
            }

            _wallpaperHost = new DesktopWallpaperHost(_hwnd);
            _hiddenToTray = false;
            _appWindow.Show(activateWindow: false);
            MyCanvas.SetRenderingSuspended(false);
            StopIdleTimer();
            StopHoverTimer();
            AppTitleBar.Visibility = Visibility.Collapsed;
            AppTitleBar.IsHitTestVisible = false;
            _appWindow.TitleBar.SetDragRectangles([]);
            _dragRegionRegistered = false;
            ExtendsContentIntoTitleBar = false;
            if (_appWindow.Presenter is OverlappedPresenter borderPresenter)
                borderPresenter.SetBorderAndTitleBar(false, false);
            VisualizerHost.Margin = new Thickness(0);
            _wallpaperHost.Attach(display.Bounds);
            WallpaperDisplay = display;
            UpdateWallpaperBottomInset(display);
            UpdateSurfaceBackdrop(immediate: true);
            StartWallpaperTimer();
            return true;
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Wallpaper attach failed.");
            try { RestoreWidget(); }
            catch (Exception restoreError) { AppLog.Caught(restoreError, "Wallpaper recovery failed."); }
            if (notifyOnError) ShowWallpaperError();
            return false;
        }
        finally
        {
            _changingWallpaper = false;
            _panelScreenRectCache = null;
            PresentationChanged?.Invoke(this, EventArgs.Empty);
            if (_wallpaperHost is null)
            {
                UpdateDragRegion();
                UpdateMaximizeGlyph();
            }
        }
    }

    private bool TryRestoreWidget()
    {
        _changingWallpaper = true;
        try
        {
            RestoreWidget();
            return true;
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Wallpaper widget restore failed.");
            return false;
        }
        finally
        {
            _changingWallpaper = false;
            _panelScreenRectCache = null;
            PresentationChanged?.Invoke(this, EventArgs.Empty);
            if (_wallpaperHost is null)
            {
                UpdateDragRegion();
                UpdateMaximizeGlyph();
            }
        }
    }

    private void RestoreWidget()
    {
        _wallpaperHost?.Restore();
        _wallpaperHost = null;
        WallpaperDisplay = null;
        UpdateWallpaperBottomInset(null);
        _wallpaperTimer?.Stop();
        _wallpaperVisibilityTimer?.Stop();
        _wallpaperOcclusion = null;
        MyCanvas.SetRenderingSuspended(_hiddenToTray);
        ExtendsContentIntoTitleBar = _restoreExtendsContentIntoTitleBar;
        VisualizerHost.Margin = _restoreVisualizerMargin;
        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(true, false);
            if (_restoreWindowState == OverlappedPresenterState.Maximized) presenter.Maximize();
            else if (_restoreWindowState == OverlappedPresenterState.Minimized) presenter.Minimize(activateWindow: false);
        }
        if (_restoreFullScreen) SetFullScreen(true);
        AppTitleBar.Visibility = Visibility.Visible;
        AppTitleBar.IsHitTestVisible = true;
        AppTitleBar.Opacity = 0;
        if (_restoreLocked) ApplyLock();
        else SetAppStyle();
        UpdateSurfaceBackdrop(immediate: true);
    }

    private void StartWallpaperTimer()
    {
        if (_wallpaperTimer == null)
        {
            _wallpaperTimer = DispatcherQueue.CreateTimer();
            _wallpaperTimer.Interval = TimeSpan.FromSeconds(2);
            _wallpaperTimer.Tick += WallpaperTimer_Tick;
        }
        _wallpaperTimer.Start();
        _wallpaperOcclusion ??= new WallpaperOcclusionDetector(_hwnd);
        if (_wallpaperVisibilityTimer == null)
        {
            _wallpaperVisibilityTimer = DispatcherQueue.CreateTimer();
            _wallpaperVisibilityTimer.Interval = TimeSpan.FromMilliseconds(500);
            _wallpaperVisibilityTimer.Tick += WallpaperVisibilityTimer_Tick;
        }
        UpdateWallpaperRendering();
        _wallpaperVisibilityTimer.Start();
    }

    private void WallpaperVisibilityTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (!_closing && !_changingWallpaper && !_policyPaused) UpdateWallpaperRendering();
    }

    private void UpdateWallpaperRendering()
    {
        bool suspended = IsPaused;
        MyCanvas.SetRenderingSuspended(_wallpaperHost is not null && _wallpaperOcclusion?.IsFullyCovered() == true);
        if (suspended != IsPaused) _windows.RefreshMachiLocation();
    }

    private void UpdateWallpaperBottomInset(VisualizerDisplay? display)
    {
        int inset = _wallpaperHost is not null && display is not null
            ? VisualizerDisplays.QueryBottomInsetPixels(display.Bounds, display.WorkArea)
            : 0;
        MyCanvas.SetWallpaperBottomInsetPixels(inset);
    }

    private void WallpaperTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (_closing || _changingWallpaper || _wallpaperHost is null || WallpaperDisplay is not { } display) return;
        try
        {
            _wallpaperHost.Refresh(display.Bounds);
            UpdateWallpaperBottomInset(display);
            if (!_policyPaused)
            {
                UpdateSurfaceBackdrop(immediate: true);
                UpdateWallpaperRendering();
            }
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Wallpaper desktop refresh failed.");
            if (TryRestoreWidget())
            {
                // Keep the requested monitor and mode for a later topology change or launch.
                KeepWidgetOnAvailableDisplay();
            }
            ShowWallpaperError();
        }
    }

    private void ShowWallpaperError()
    {
        try
        {
            var resources = new ResourceLoader();
            _windows.ShowTrayWarning(resources.GetString("WallpaperErrorTitle"), resources.GetString("WallpaperErrorMessage"));
        }
        catch (Exception error) { AppLog.Caught(error, "Wallpaper notification failed."); }
    }
}
