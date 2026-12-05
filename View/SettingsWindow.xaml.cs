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

    internal void SelectWindow(MainWindow window)
    {
        if (CanEditWindow(window) && _windowItems.TryGetValue(window, out var item)) Navigate(item, window);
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
        if (item == ManageWindowsItem)
        {
            SelectWindowManagement();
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
        if (_editor?.Target != window || PageHost.Content is null)
        {
            if (_editor is { } previousEditor)
            {
                if (CanEditWindow(previousEditor.Target)) previousEditor.CommitPendingInput();
                _section = previousEditor.Section ?? _section;
            }

            var editor = window is null ? null : new WindowSettingsPage(this, window, _section);
            if (editor is null) _managementPage ??= new WindowManagementPage(_windows, SelectWindow);

            if (_editor is not null) _editor.Disconnect();
            else if (window is not null) _managementPage?.CancelPendingConfirmation();
            _editor = editor;
            PageHost.Content = editor is null ? _managementPage : editor;
        }

        if (!ReferenceEquals(Navigation.SelectedItem, item)) Navigation.SelectedItem = item;
    }

    private void OnWindowsChanged(object? sender, EventArgs args)
    {
        if (_closed || App.IsExiting) return;
        RefreshWindowItems();
        if (_editor is { } editor && CanEditWindow(editor.Target))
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
        _managementPage = null;
        _windowItems.Clear();
    }
}
