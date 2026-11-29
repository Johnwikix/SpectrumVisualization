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

    internal void RestoreWindowPlacement()
    {
        if (AppSettings.MainWindowPlacement is not { HasValidBounds: true } placement) return;

        var bounds = GetBounds(placement);
        var display = DisplayArea.GetFromRect(bounds, DisplayAreaFallback.None);
        if ((display ?? DisplayArea.Primary) is not { } target) return;

        // The desktop App SDK returns WorkArea in virtual-screen coordinates, like AppWindow.Position.
        var work = target.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return;

        bounds = FitWindowBounds(bounds, work, center: display is null);
        // Moving can change DPI and resize the window. Set the saved pixel size after moving.
        _appWindow.Move(new PointInt32(bounds.X, bounds.Y));
        var size = new SizeInt32(bounds.Width, bounds.Height);
        _appWindow.Resize(size);
        if (_appWindow.Size.Width != size.Width || _appWindow.Size.Height != size.Height)
            _appWindow.Resize(size);

        if (placement.IsMaximized && _appWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();
        if (placement.IsFullScreen && !AppSettings.WallpaperEnabled)
            SetFullScreen(true);
        UpdateMaximizeGlyph();
    }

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
        var placement = _wallpaperHost != null || _changingWallpaper
            ? _widgetPlacementBeforeWallpaper
            : CaptureWidgetPlacement();
        if (placement is { HasValidBounds: true }) AppSettings.MainWindowPlacement = placement;
    }

    private MainWindowPlacement? CaptureWidgetPlacement()
    {
        if (!IsFullScreen) return CaptureWindowedPlacement();
        if (_windowedPlacementBeforeFullScreen is not { } placement) return null;

        var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.None);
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
        var display = DisplayArea.GetFromWindowId(_appWindow.Id, DisplayAreaFallback.None);
        if (usesWorkspaceCoordinates && display != null)
        {
            // WINDOWPLACEMENT subtracts the taskbar inset. Add only the difference between the two screen origins.
            var work = display.WorkArea;
            var monitor = display.OuterBounds;
            bounds.X += work.X - monitor.X;
            bounds.Y += work.Y - monitor.Y;
        }

        var placement = new MainWindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height,
            presenter.State == OverlappedPresenterState.Maximized, false);
        return KeepPlacementOnDisplay(placement, display);
    }

    private static MainWindowPlacement KeepPlacementOnDisplay(MainWindowPlacement placement, DisplayArea? display)
    {
        if (!placement.HasValidBounds || display is null) return placement;

        // Moving a maximized or fullscreen window can leave its restore rectangle on the previous monitor.
        var bounds = GetBounds(placement);
        var restoreDisplay = DisplayArea.GetFromRect(bounds, DisplayAreaFallback.None);
        if (restoreDisplay?.DisplayId.Value == display.DisplayId.Value) return placement;

        var work = display.WorkArea;
        if (work.Width <= 0 || work.Height <= 0) return placement;
        bounds = FitWindowBounds(bounds, work, center: true);
        return placement with { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height };
    }
}
