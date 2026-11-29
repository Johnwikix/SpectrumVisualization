using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Extensions;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.Control;

public sealed partial class NotifyIconControl : UserControl
{
    private readonly VisualizerWindowManager _windows;
    private MainWindow? _menuWindow;
    private bool _disposed;
    private bool _refreshQueued;

    internal NotifyIconControl(VisualizerWindowManager windows)
    {
        _windows = windows;
        InitializeComponent();
        NotifyIcon.LeftClickCommand = ShowMainWindowCommand;
        CreateWindowItem.Command = CreateWindowCommand;
        WallpaperMode.Command = ToggleWallpaperModeCommand;
        Unlock.Command = UnlockWindowCommand;
        SettingsItem.Command = SettingCommand;
        ExitItem.Command = ExitApplicationCommand;
        // SecondWindow hosts a separate flyout that shares these menu items.
        // Keep the items current so opening either flyout needs no handler.
        _windows.WindowsChanged += OnWindowsChanged;
        _windows.ActiveWindowChanged += OnActiveWindowChanged;
        UpdateWindowList();
        UpdateActiveWindow();
    }

    internal void InitializeTray() => NotifyIcon.ForceCreate(false);

    private void OnWindowsChanged(object? sender, EventArgs args)
    {
        if (_disposed) return;
        UpdateWindowList();
        UpdateActiveWindow();
    }

    private void OnActiveWindowChanged(object? sender, EventArgs args) => UpdateActiveWindow();

    private void UpdateActiveWindow()
    {
        if (_disposed) return;
        MainWindow? selected = _windows.ActiveWindow;
        if (selected != _menuWindow)
        {
            ClearWindowActions();
            _menuWindow = selected;
            if (selected is not null)
            {
                selected.Settings.Changed += OnWindowSettingsChanged;
                selected.ViewModel.PropertyChanged += OnWindowViewModelChanged;
                MenuFlyoutExtensions.SetPrepareCommand(SwitchEffect, selected.ViewModel.PrepareSceneMenuCommand);
                MenuFlyoutExtensions.SetItemsSource(SwitchEffect, selected.ViewModel.FoliaSceneMenu);
            }
        }
        RefreshWindowActions();
    }

    private void OnWindowSettingsChanged(string name)
    {
        if (_disposed || name is not (nameof(AppSettings.VisualEffect) or nameof(AppSettings.FoliaLyricMode) or
            nameof(AppSettings.FoliaMachiScene) or nameof(AppSettings.IsLocked) or nameof(AppSettings.WallpaperEnabled)))
            return;
        QueueWindowActionsRefresh();
    }

    private void OnWindowViewModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!_disposed && args.PropertyName == nameof(SettingViewModel.MachiAvailable))
            QueueWindowActionsRefresh();
    }

    private void QueueWindowActionsRefresh()
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            DispatcherQueue.TryEnqueue(QueueWindowActionsRefresh);
            return;
        }
        if (_disposed || _refreshQueued) return;

        // A menu command can publish several changes. Update the items after its
        // activation has finished so the command doesn't remove its own item.
        _refreshQueued = DispatcherQueue.TryEnqueue(() =>
        {
            _refreshQueued = false;
            RefreshWindowActions();
        });
    }

    private void RefreshWindowActions()
    {
        if (_disposed) return;
        var viewModel = _menuWindow?.ViewModel;
        WindowActions.IsEnabled = viewModel is not null;
        WindowActions.Text = _menuWindow is { } target
            ? SettingViewModel.GetWindowLabel(target.Settings, _windows)
            : new ResourceLoader().GetString("TrayWindowActions");
        Aurora.Text = viewModel?.AuroraEffectName ?? "";
        Aurora.Command = viewModel?.SelectEffectCommand;
        Aurora.IsChecked = viewModel?.IsAuroraSelected == true;
        Sonic.Text = viewModel?.SonicEffectName ?? "";
        Sonic.Command = viewModel?.SelectEffectCommand;
        Sonic.IsChecked = viewModel?.IsSonicSelected == true;
        SwitchEffect.Text = viewModel?.FoliaSceneMenuTitle ?? "";
        if (viewModel is not null) MenuFlyoutExtensions.Refresh(SwitchEffect);

        WallpaperMode.IsChecked = viewModel?.WallpaperEnabled == true;
        Unlock.IsEnabled = _menuWindow is { } selectedWindow && selectedWindow.Settings.IsLocked && selectedWindow.WallpaperDisplay is null;
    }

    private void UpdateWindowList()
    {
        var resources = new ResourceLoader();
        string showText = resources.GetString("TrayShowWindow");
        string settingsText = resources.GetString("TrayOpenWindowSettings");
        WindowsMenu.Items.Clear();
        foreach (MainWindow listed in _windows.OpenWindows)
        {
            var submenu = new MenuFlyoutSubItem { Text = SettingViewModel.GetWindowLabel(listed.Settings, _windows) };
            Guid windowId = listed.Settings.WindowId;
            var show = new MenuFlyoutItem { Text = showText };
            show.Click += (_, _) =>
            {
                if (FindWindow(windowId) is { } window) _windows.ShowWindow(window);
            };
            var settings = new MenuFlyoutItem { Text = settingsText };
            settings.Click += (_, _) =>
            {
                if (FindWindow(windowId) is { } window) _windows.ShowSettings(window);
            };
            submenu.Items.Add(show);
            submenu.Items.Add(settings);
            WindowsMenu.Items.Add(submenu);
        }
        WindowsMenu.IsEnabled = WindowsMenu.Items.Count > 0;
    }

    private MainWindow? FindWindow(Guid id) => _windows.OpenWindows.FirstOrDefault(window => window.Settings.WindowId == id);

    private void ClearWindowActions()
    {
        if (_menuWindow is { } current)
        {
            current.Settings.Changed -= OnWindowSettingsChanged;
            current.ViewModel.PropertyChanged -= OnWindowViewModelChanged;
        }
        _menuWindow = null;
        WindowActions.IsEnabled = false;
        Aurora.Command = null;
        Sonic.Command = null;
        SwitchEffect.ClearValue(MenuFlyoutExtensions.PrepareCommandProperty);
        SwitchEffect.ClearValue(MenuFlyoutExtensions.ItemsSourceProperty);
        SwitchEffect.Items.Clear();
    }

    [RelayCommand]
    private void ShowMainWindow() => _windows.ShowFromActivation();

    [RelayCommand]
    private async Task CreateWindowAsync()
    {
        try
        {
            if (await _windows.CreateWindowAsync() is null && !App.IsExiting)
                ShowCreateError();
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Creating visualizer from the tray");
            if (!App.IsExiting) ShowCreateError();
        }
    }

    private void ShowCreateError()
    {
        if (_disposed) return;
        var resources = new ResourceLoader();
        _windows.ShowTrayWarning(resources.GetString("TrayCreateWindow"), resources.GetString("WindowCreateError"));
    }

    [RelayCommand]
    private void ToggleWallpaperMode()
    {
        var viewModel = _menuWindow?.ViewModel;
        viewModel?.ToggleWallpaperModeCommand.Execute(null);
        WallpaperMode.IsChecked = viewModel?.WallpaperEnabled == true;
    }

    [RelayCommand]
    private void Setting()
    {
        if (_menuWindow is { } target) _windows.ShowSettings(target);
    }

    [RelayCommand]
    private void UnlockWindow()
    {
        if (_menuWindow is { } target && target.Settings.IsLocked && target.WallpaperDisplay is null)
            target.ExitLock();
    }

    [RelayCommand]
    private void ExitApplication() => App.Current_Exit();

    internal void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _windows.WindowsChanged -= OnWindowsChanged;
        _windows.ActiveWindowChanged -= OnActiveWindowChanged;
        ClearWindowActions();
        WindowsMenu.Items.Clear();
        NotifyIcon.Dispose();
    }
}
