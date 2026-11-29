using System;
using System.Drawing;
using H.NotifyIcon.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Vanara.PInvoke;
using Windows.Graphics;
using WinExSpectrumTest.Service;
using WinRT.Interop;

namespace WinExSpectrumTest.Control;

/// <summary>Anchors the live tray flyout to the shell's screen position.</summary>
internal sealed class TrayMenuHost : IDisposable
{
    private readonly Window _window;
    private readonly FrameworkElement _anchor;
    private readonly MenuFlyout _menu;
    private readonly MessageWindow _messages;
    private readonly nint _handle;
    private bool _opening;
    private bool _disposed;

    internal TrayMenuHost(Window window, FrameworkElement anchor, MenuFlyout menu, MessageWindow messages)
    {
        _window = window;
        _anchor = anchor;
        _menu = menu;
        _messages = messages;
        _handle = WindowNative.GetWindowHandle(window);

        _window.AppWindow.IsShownInSwitchers = false;
        WindowUtilities.MakeTransparent(_handle);
        var presenter = (OverlappedPresenter)_window.AppWindow.Presenter;
        presenter.SetBorderAndTitleBar(false, false);
        presenter.IsAlwaysOnTop = true;
        presenter.IsResizable = false;
        presenter.IsMinimizable = false;
        presenter.IsMaximizable = false;

        _window.Activated += OnWindowActivated;
        _anchor.Loaded += OnAnchorLoaded;
        _menu.Closed += OnMenuClosed;
        _messages.MouseEventReceived += OnMouseEvent;
        _messages.KeyboardEventReceived += OnKeyboardEvent;
    }

    private void OnMouseEvent(object? sender, MessageWindow.MouseEventReceivedEventArgs args)
    {
        if (args.MouseEvent == MouseEvent.IconRightMouseUp) Show(args.Point);
    }

    private void OnKeyboardEvent(object? sender, MessageWindow.KeyboardEventReceivedEventArgs args)
    {
        if (args.KeyboardEvent == KeyboardEvent.ContextMenu) Show(args.Point);
    }

    private void Show(Point position)
    {
        // A shell gesture can send both right-button release and a context-menu request.
        if (_disposed || App.IsExiting || _opening || _menu.IsOpen) return;

        // H.NotifyIcon 2.4.1 exposes the packed coordinates as unsigned words.
        int x = unchecked((short)position.X);
        int y = unchecked((short)position.Y);
        if (x == -1 && y == -1 && User32.GetPhysicalCursorPos(out POINT cursor))
        {
            x = cursor.X;
            y = cursor.Y;
        }

        try
        {
            _opening = true;
            // Move the anchor first so WinUI lays out the menu using the target monitor's DPI.
            _window.AppWindow.MoveAndResize(new RectInt32(x, y, 1, 1));
            if (!_anchor.IsLoaded)
            {
                _window.Activate();
                return;
            }
            _ = WindowUtilities.ShowWindow(_handle);
            OpenAtAnchor();
        }
        catch (Exception error)
        {
            OnOpenFailed(error);
        }
    }

    private void OnAnchorLoaded(object sender, RoutedEventArgs args) => OpenAtAnchor();

    private void OpenAtAnchor()
    {
        if (!_opening) return;
        _opening = false;
        if (App.IsExiting)
        {
            Hide();
            return;
        }
        try
        {
            _ = WindowUtilities.SetForegroundWindow(_handle);
            _menu.ShowAt(_anchor, new FlyoutShowOptions
            {
                Placement = FlyoutPlacementMode.Auto,
                Position = new Windows.Foundation.Point(0, 0),
                ShowMode = FlyoutShowMode.Standard
            });
        }
        catch (Exception error)
        {
            OnOpenFailed(error);
        }
    }

    private void OnOpenFailed(Exception error)
    {
        AppLog.Caught(error, "Could not open the tray menu.");
        Hide();
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated && (_opening || _menu.IsOpen))
            Hide();
    }

    private void OnMenuClosed(object? sender, object args)
    {
        if (!_opening && !_menu.IsOpen) _ = WindowUtilities.HideWindow(_handle);
    }

    internal void Hide()
    {
        _opening = false;
        try
        {
            if (_menu.IsOpen) _menu.Hide();
        }
        finally
        {
            _ = WindowUtilities.HideWindow(_handle);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _messages.MouseEventReceived -= OnMouseEvent;
        _messages.KeyboardEventReceived -= OnKeyboardEvent;
        _window.Activated -= OnWindowActivated;
        _anchor.Loaded -= OnAnchorLoaded;
        _menu.Closed -= OnMenuClosed;
        Hide();
    }
}
