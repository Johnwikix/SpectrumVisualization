using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Service;
using WinUIEx;

namespace WinExSpectrumTest.View;

public sealed partial class SettingsWindow : WindowEx
{
    private readonly VisualizerWindowManager _windows;
    private readonly Dictionary<MainWindow, NavigationViewItem> _windowItems = [];
    private WindowManagementPage? _managementPage;
    private AboutPage? _aboutPage;
    private ShortcutsPage? _shortcutsPage;
    private WindowSettingsPage? _editor;
    private string? _section;
    private bool _updatingItems;
    private bool _closed;

    internal SettingsWindow(VisualizerWindowManager windows)
    {
        _windows = windows;
        try
        {
            string title = new ResourceLoader().GetString("SettingsNavigationTitle");
            Title = title;
            InitializeComponent();
            InitializeTitleBar(title);
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets/icon.ico");
            if (File.Exists(iconPath)) this.SetIcon(iconPath);
            RefreshWindowItems();
            _windows.WindowsChanged += OnWindowsChanged;
            AppWindow.Closing += OnClosing;
            Closed += OnClosed;
            Activated += OnActivated;
        }
        catch
        {
            _windows.WindowsChanged -= OnWindowsChanged;
            try { Close(); }
            catch (Exception error) { AppLog.Caught(error, "Settings window initialization cleanup"); }
            throw;
        }
    }

    private void InitializeTitleBar(string title)
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        SettingsTitleBar.Title = title;
        SettingsTitleBar.Visibility = Visibility.Visible;
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(SettingsTitleBar);
        AppWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
        Navigation.IsPaneToggleButtonVisible = false;
    }

    private void OnPaneToggleRequested(Microsoft.UI.Xaml.Controls.TitleBar sender, object args) =>
        Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    internal bool CanEditWindow(MainWindow window) => !_closed && _windows.IsOpen(window);

    internal bool NeedsMachiLocation => _editor is { NeedsMachiLocation: true } editor && CanEditWindow(editor.Target);

    internal void RefreshMachiLocation() => _windows.RefreshMachiLocation();

    internal void SelectWindow(MainWindow window)
    {
        if (CanEditWindow(window) && _windowItems.TryGetValue(window, out var item)) Navigate(item, window);
    }

    internal void ConfirmRemoval(MainWindow window)
    {
        SelectWindowManagement();
        _managementPage?.ConfirmRemoval(window);
    }

    internal async System.Threading.Tasks.Task<bool> ConfirmWallpaperAsync(string display, string name)
    {
        if (PageHost.XamlRoot is null) await System.Threading.Tasks.Task.Yield();
        if (_closed || PageHost.XamlRoot is null) return false;
        var resources = new ResourceLoader();
        var dialog = new ContentDialog
        {
            XamlRoot = PageHost.XamlRoot,
            Title = resources.GetString("ReplaceWallpaperTitle"),
            Content = string.Format(resources.GetString("ReplaceWallpaperText"), display, name),
            PrimaryButtonText = resources.GetString("ReplaceWallpaper"),
            CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary && !_closed;
    }

    internal void SelectShortcuts()
    {
        if (!_closed) Navigate(ShortcutsItem, null);
    }

    internal void SelectWindowManagement()
    {
        if (!_closed) Navigate(ManageWindowsItem, null);
    }

    internal void CommitPendingInput(MainWindow? target = null)
    {
        if (_editor is { } editor && (target is null || editor.Target == target)) editor.CommitPendingInput();
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_closed || _updatingItems) return;
        var item = args.SelectedItem as NavigationViewItem ?? args.SelectedItemContainer as NavigationViewItem;
        if (item is null) return;
        if (item == ManageWindowsItem || item == AboutItem || item == ShortcutsItem)
        {
            Navigate(item, null);
            return;
        }

        foreach (var (window, windowItem) in _windowItems)
        {
            if (windowItem != item) continue;
            SelectWindow(window);
            break;
        }
    }

    private void Navigate(NavigationViewItem item, MainWindow? window)
    {
        if (_editor is { } previousEditor && previousEditor.Target != window)
        {
            if (CanEditWindow(previousEditor.Target)) previousEditor.CommitPendingInput();
            _section = previousEditor.Section ?? _section;
        }

        UserControl page;
        if (window is not null)
            page = _editor is { } editor && editor.Target == window ? editor : new WindowSettingsPage(this, window, _section);
        else if (item == ShortcutsItem)
            page = _shortcutsPage ??= new ShortcutsPage(_windows.Shortcuts);
        else if (item == AboutItem)
            page = _aboutPage ??= new AboutPage(_windows, this);
        else
            page = _managementPage ??= new WindowManagementPage(_windows, SelectWindow);

        if (!ReferenceEquals(PageHost.Content, page))
        {
            _windows.Shortcuts.CancelRecording();
            _editor?.Disconnect();
            if (ReferenceEquals(PageHost.Content, _managementPage)) _managementPage?.CancelPendingConfirmation();
            _editor = page as WindowSettingsPage;
            PageHost.Content = page;
            RefreshMachiLocation();
        }

        if (!ReferenceEquals(Navigation.SelectedItem, item)) Navigation.SelectedItem = item;
    }

    private void OnWindowsChanged(object? sender, EventArgs args)
    {
        if (_closed || App.IsExiting) return;
        RefreshWindowItems();
        if (PageHost.Content is ShortcutsPage) SelectShortcuts();
        else if (_aboutPage is not null && ReferenceEquals(PageHost.Content, _aboutPage))
        {
            Navigate(AboutItem, null);
        }
        else if (_editor is { } editor && CanEditWindow(editor.Target))
        {
            editor.RefreshTitle();
            SelectWindow(editor.Target);
        }
        else
        {
            SelectWindowManagement();
        }
    }

    private void RefreshWindowItems()
    {
        _updatingItems = true;
        try
        {
            foreach (var (window, item) in _windowItems)
            {
                if (_windows.IsOpen(window)) continue;
                Navigation.MenuItems.Remove(item);
                _windowItems.Remove(window);
            }

            foreach (MainWindow window in _windows.OpenWindows)
            {
                if (!_windowItems.TryGetValue(window, out var item))
                {
                    item = new NavigationViewItem { Icon = new SymbolIcon(Symbol.View) };
                    _windowItems.Add(window, item);
                    Navigation.MenuItems.Add(item);
                }

                if (Equals(item.Content, window.Title)) continue;
                item.Content = window.Title;
                ToolTipService.SetToolTip(item, window.Title);
            }
        }
        finally { _updatingItems = false; }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_editor is not { } editor || !CanEditWindow(editor.Target)) return;
        editor.CommitPendingInput();
        if (!editor.Target.ViewModel.PersistSettings())
            _windows.ShowTrayWarning(editor.Target.Title, new ResourceLoader().GetString("WindowSaveError"));
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (_closed) return;
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            _windows.Shortcuts.CancelRecording();
            return;
        }
        if (PageHost.Content is AboutPage about) about.Refresh();
        else if (_editor is { Section: "General", ViewModel: { } vm }) _ = vm.UpdateStartupAsync(false);
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        _windows.WindowsChanged -= OnWindowsChanged;
        AppWindow.Closing -= OnClosing;
        Closed -= OnClosed;
        try { _editor?.Disconnect(); }
        catch (Exception error) { AppLog.Caught(error, "Window settings bindings shutdown"); }
        try { _managementPage?.Disconnect(); }
        catch (Exception error) { AppLog.Caught(error, "Window management bindings shutdown"); }
        _editor = null;
        Activated -= OnActivated;
        _shortcutsPage?.Disconnect();
        _shortcutsPage = null;
        _aboutPage?.Disconnect();
        _aboutPage = null;
        _managementPage = null;
        _windowItems.Clear();
    }
}
