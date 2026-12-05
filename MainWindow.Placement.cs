using System;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using WinExSpectrumTest.Helper;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest;

public sealed partial class MainWindow
{
    private MainWindowPlacement? _windowedPlacementBeforeFullScreen;
    private MainWindowPlacement? _widgetPlacementBeforeWallpaper;
    private bool _usingFallbackDisplay;
    private bool _movingWidgetPlacement;

    internal VisualizerDisplay? CurrentDisplay => WallpaperDisplay ?? _windows.DisplayFor(
        DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.None)) ?? _windows.PrimaryDisplay;

    internal void RestoreWindowPlacement()
    {
        var placement = Settings.MainWindowPlacement;
        var savedDisplay = GetPlacementDisplay(placement);
        var preferred = _windows.PreferredDisplay(this);
        _usingFallbackDisplay = Settings.TargetDisplayId is not null && preferred is null;
        var target = Settings.TargetDisplayId is null ? savedDisplay ?? _windows.PrimaryDisplay : preferred ?? _windows.PrimaryDisplay;
        var initialSize = new SizeInt32(1024, 1024);
        if (target is not null && target.WorkArea.Width > 0 && target.WorkArea.Height > 0)
            ApplyWidgetPlacement(placement, target, center: target.RuntimeId != savedDisplay?.RuntimeId,
                initialSize: initialSize, restorePresenter: placement is not { IsFullScreen: true });
        else
            _appWindow.Resize(initialSize);
    }

    internal void SetDisplayPreference(string? targetDisplayId, VisualizerDisplay? target)
    {
        var placement = _wallpaperHost is null ? CaptureWidgetPlacement() : _widgetPlacementBeforeWallpaper;
        Settings.TargetDisplayId = targetDisplayId;
        _usingFallbackDisplay = false;
        if (_hiddenToTray && _wallpaperHost is null)
        {
            if (placement is { HasValidBounds: true } hiddenPlacement)
                Settings.MainWindowPlacement = KeepPlacementOnDisplay(hiddenPlacement, target);
            return;
        }
        if (_wallpaperHost is null && target is not null && target.RuntimeId != CurrentDisplay?.RuntimeId)
            ApplyWidgetPlacement(placement, target, center: true);
        RememberWindowPlacement();
    }

    private void KeepWidgetOnAvailableDisplay()
    {
        var current = _windows.DisplayFor(DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.None));
        var preferred = _windows.PreferredDisplay(this);
        var target = Settings.TargetDisplayId is null ? current ?? _windows.PrimaryDisplay : preferred ?? _windows.PrimaryDisplay;
        if (target is null) return;

        bool useFallback = Settings.TargetDisplayId is not null && preferred is null;
        bool returningToPreferred = _usingFallbackDisplay && !useFallback;
        _usingFallbackDisplay = useFallback;
        var placement = returningToPreferred ? Settings.MainWindowPlacement : CaptureWidgetPlacement();
        bool changingDisplay = target.RuntimeId != current?.RuntimeId;
        if (!returningToPreferred && !changingDisplay && (IsFullScreen ||
            _appWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored })) return;

        if (returningToPreferred || changingDisplay || (placement is { HasValidBounds: true } validPlacement &&
            !FitWindowBounds(GetBounds(validPlacement), target.WorkArea, center: false).Equals(GetBounds(validPlacement))))
        {
            bool center = returningToPreferred ? GetPlacementDisplay(placement)?.RuntimeId != target.RuntimeId : changingDisplay;
            ApplyWidgetPlacement(placement, target, center);
        }
        RememberWindowPlacement();
    }

    private void ApplyWidgetPlacement(MainWindowPlacement? placement, VisualizerDisplay display, bool center,
        SizeInt32? initialSize = null, bool restorePresenter = true)
    {
        var work = display.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return;
        var size = initialSize ?? _appWindow.Size;
        var bounds = placement is { HasValidBounds: true } validPlacement
            ? GetBounds(validPlacement) : new RectInt32(work.X, work.Y, size.Width, size.Height);
        bounds = FitWindowBounds(bounds, work, center);

        _movingWidgetPlacement = true;
        try
        {
            if (IsFullScreen) SetFullScreen(false);
            if (_appWindow.Presenter is OverlappedPresenter presenter &&
                presenter.State != OverlappedPresenterState.Restored) presenter.Restore(activateWindow: false);

            // Move first so a DPI change cannot consume the desired physical client size.
            var position = _appWindow.Position;
            if (position.X != bounds.X || position.Y != bounds.Y)
                _appWindow.Move(new PointInt32(bounds.X, bounds.Y));
            size = new SizeInt32(bounds.Width, bounds.Height);
            var actualSize = _appWindow.Size;
            if (actualSize.Width != size.Width || actualSize.Height != size.Height)
            {
                _appWindow.Resize(size);
                actualSize = _appWindow.Size;
                if (actualSize.Width != size.Width || actualSize.Height != size.Height)
                    _appWindow.Resize(size);
            }

            if (restorePresenter) RestoreWidgetPresenter(placement);
        }
        finally { _movingWidgetPlacement = false; }
    }

    private void RestoreWidgetPresenter(MainWindowPlacement? placement)
    {
        if (!Settings.WallpaperEnabled)
        {
            if (placement is { IsMaximized: true } && _appWindow.Presenter is OverlappedPresenter presenter)
                presenter.Maximize();
            if (placement is { IsFullScreen: true }) SetFullScreen(true);
        }
        UpdateMaximizeGlyph();
    }

    private VisualizerDisplay? GetPlacementDisplay(MainWindowPlacement? placement) =>
        placement is { HasValidBounds: true } validPlacement
            ? _windows.DisplayFor(DisplayArea.GetFromRect(GetBounds(validPlacement), DisplayAreaFallback.None)) : null;

    private static RectInt32 GetBounds(MainWindowPlacement placement) =>
        new(placement.X, placement.Y, placement.Width, placement.Height);

    private static RectInt32 FitWindowBounds(RectInt32 bounds, RectInt32 work, bool center)
    {
        // Keep spanning and partially off-screen windows when the title bar remains reachable.
        int titleWidth = Math.Min(bounds.Width, 64);
        int titleHeight = Math.Min(bounds.Height, 32);
        long visibleWidth = Math.Min((long)bounds.X + bounds.Width, (long)work.X + work.Width) - Math.Max(bounds.X, work.X);
        long visibleTitleHeight = Math.Min((long)bounds.Y + titleHeight, (long)work.Y + work.Height) - Math.Max(bounds.Y, work.Y);
        if (!center && visibleWidth >= titleWidth && visibleTitleHeight >= Math.Min(titleHeight, 16)) return bounds;

        int width = Math.Min(bounds.Width, work.Width);
        int height = Math.Min(bounds.Height, work.Height);
        int x = center ? work.X + (work.Width - width) / 2 : Math.Clamp(bounds.X, work.X, work.X + work.Width - width);
        int y = center ? work.Y + (work.Height - height) / 2 : Math.Clamp(bounds.Y, work.Y, work.Y + work.Height - height);
        return new RectInt32(x, y, width, height);
    }

    internal void RememberWindowPlacement()
    {
        if (_usingFallbackDisplay) return;
        var placement = _wallpaperHost != null || _changingWallpaper
            ? _widgetPlacementBeforeWallpaper
            : CaptureWidgetPlacement();
        if (placement is { HasValidBounds: true } validPlacement)
            Settings.MainWindowPlacement = KeepPlacementOnDisplay(validPlacement, _windows.PreferredDisplay(this));
    }

    private void TrackWidgetPlacement()
    {
        if (_movingWidgetPlacement || _changingWallpaper || _wallpaperHost is not null || _usingFallbackDisplay) return;
        if (Settings.TargetDisplayId is not null && !string.Equals(Settings.TargetDisplayId, CurrentDisplay?.Id,
                StringComparison.OrdinalIgnoreCase)) return;
        var placement = CaptureWidgetPlacement();
        if (placement is { HasValidBounds: true }) Settings.MainWindowPlacement = placement;
    }

    private MainWindowPlacement? CaptureWidgetPlacement()
    {
        if (!IsFullScreen) return CaptureWindowedPlacement();
        if (_windowedPlacementBeforeFullScreen is not { } placement) return null;

        var display = CurrentDisplay;
        return KeepPlacementOnDisplay(placement with { IsFullScreen = true }, display);
    }

    private MainWindowPlacement? CaptureWindowedPlacement()
    {
        if (_appWindow.Presenter is not OverlappedPresenter presenter) return null;

        if (presenter.State == OverlappedPresenterState.Restored)
        {
            var position = _appWindow.Position;
            var size = _appWindow.Size;
            return new MainWindowPlacement(position.X, position.Y, size.Width, size.Height, false, false);
        }

        // Windows retains the restore rectangle while maximized or minimized.
        if (!WindowHelper.TryGetNormalWindowBounds(_hwnd, out var bounds, out bool usesWorkspaceCoordinates)) return null;
        var display = CurrentDisplay;
        if (usesWorkspaceCoordinates && display != null)
        {
            // WINDOWPLACEMENT subtracts the taskbar inset. Add only the difference between the two screen origins.
            var work = display.WorkArea;
            var monitor = display.Bounds;
            bounds.X += work.X - monitor.X;
            bounds.Y += work.Y - monitor.Y;
        }

        var placement = new MainWindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height,
            presenter.State == OverlappedPresenterState.Maximized, false);
        return KeepPlacementOnDisplay(placement, display);
    }

    private static MainWindowPlacement KeepPlacementOnDisplay(MainWindowPlacement placement, VisualizerDisplay? display)
    {
        if (!placement.HasValidBounds || display is null) return placement;

        // Moving a maximized or fullscreen window can leave its restore rectangle on the previous monitor.
        var bounds = GetBounds(placement);
        var restoreDisplay = DisplayArea.GetFromRect(bounds, DisplayAreaFallback.None);
        if (restoreDisplay?.DisplayId.Value == display.RuntimeId) return placement;

        var work = display.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return placement;
        bounds = FitWindowBounds(bounds, work, center: true);
        return placement with { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height };
    }
}
