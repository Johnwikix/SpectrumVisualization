using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Rayscape;
using WinExSpectrumTest.Extensions;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.Control;

public sealed partial class NotifyIconControl : UserControl
{
    private readonly VisualizerWindowManager _windows;
    private readonly List<WindowMenu> _windowMenus = [];
    private readonly ResourceLoader _resources = new();
    private TrayMenuHost? _menuHost;
    private readonly int _windowMenuStart;
    private bool _windowListInitialized;
    private bool _disposed;

    internal NotifyIconControl(VisualizerWindowManager windows)
    {
        _windows = windows;
        InitializeComponent();
        _windowMenuStart = TrayMenu.Items.IndexOf(WindowCommandsSeparator);
        NotifyIcon.ToolTipText = _resources.GetString("AppMainTitle");
        NotifyIcon.LeftClickCommand = ShowMainWindowCommand;
        SettingsItem.Command = ShowSettingsCommand;
        CreateWindowItem.Command = CreateWindowCommand;
        ExitItem.Command = ExitApplicationCommand;
        // Materialize the per-window scene menus when the flyout is first opened.
        TrayMenu.Opening += OnMenuOpening;
    }

    internal void InitializeTray(Window host)
    {
        _menuHost = new TrayMenuHost(host, this, TrayMenu, NotifyIcon.TrayIcon.MessageWindow);
        NotifyIcon.ForceCreate(false);
    }

    internal void RefreshPolicies()
    {
        PauseItem.IsChecked = _windows.Paused;
        EcoItem.IsChecked = _windows.EcoMode;
        PauseItem.KeyboardAcceleratorTextOverride = _windows.Shortcuts.ActiveGesture(ShortcutAction.PauseAll);
        EcoItem.KeyboardAcceleratorTextOverride = _windows.Shortcuts.ActiveGesture(ShortcutAction.EcoMode);
        SettingsItem.KeyboardAcceleratorTextOverride = _windows.Shortcuts.ActiveGesture(ShortcutAction.Settings);
    }

    private void OnPause(object sender, RoutedEventArgs args) => _windows.SetPaused(PauseItem.IsChecked);
    private void OnEco(object sender, RoutedEventArgs args) => _windows.SetEco(EcoItem.IsChecked);
    private void OnKeys(object sender, RoutedEventArgs args) => _windows.ShowShortcuts();

    private void OnMenuOpening(object? sender, object args)
    {
        if (_disposed || App.IsExiting) return;
        RefreshPolicies();
        if (_windowListInitialized) return;
        UpdateWindowList();
        _windowListInitialized = true;
        _windows.WindowsChanged += OnWindowsChanged;
    }

    private void OnWindowsChanged(object? sender, EventArgs args) => UpdateWindowList();

    private void UpdateWindowList()
    {
        if (_disposed || App.IsExiting) return;

        for (int i = _windowMenus.Count - 1; i >= 0; i--)
        {
            WindowMenu menu = _windowMenus[i];
            if (menu.Window is { } window && _windows.IsOpen(window)) continue;
            menu.Dispose();
            _windowMenus.RemoveAt(i);
            TrayMenu.Items.RemoveAt(i + _windowMenuStart);
        }

        for (int i = 0; i < _windows.OpenWindows.Count; i++)
        {
            MainWindow window = _windows.OpenWindows[i];
            int previous = _windowMenus.FindIndex(menu => menu.Window == window);
            WindowMenu menu;
            if (previous < 0)
            {
                menu = new WindowMenu(_windows, window, DispatcherQueue, _resources);
            }
            else
            {
                menu = _windowMenus[previous];
                if (previous != i)
                {
                    _windowMenus.RemoveAt(previous);
                    TrayMenu.Items.RemoveAt(previous + _windowMenuStart);
                }
            }

            if (previous != i)
            {
                _windowMenus.Insert(i, menu);
                TrayMenu.Items.Insert(i + _windowMenuStart, menu.Item);
            }
            menu.Item.Text = SettingViewModel.GetWindowLabel(window.Settings, _windows);
        }
        WindowCommandsSeparator.Visibility = _windowMenus.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    private void ShowMainWindow()
    {
        if (_disposed) return;
        _menuHost?.Hide();
        if (_windows.OpenWindows.Count > 1 && _windows.ActiveWindow is not { CanShowFromTray: true })
            _windows.ShowWindowManagement();
        else
            _windows.ShowFromActivation();
    }

    [RelayCommand]
    private void ShowSettings()
    {
        if (!_disposed) _windows.ShowWindowManagement();
    }

    [RelayCommand]
    private async Task CreateWindowAsync()
    {
        if (_disposed || App.IsExiting) return;
        try
        {
            if (await _windows.CreateWindowAsync() is null)
                ShowCreateError();
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Creating visualizer from the tray");
            ShowCreateError();
        }
    }

    private void ShowCreateError()
    {
        if (_disposed || App.IsExiting) return;
        _windows.ShowTrayWarning(_resources.GetString("TrayCreateWindow"), _resources.GetString("WindowCreateError"));
    }

    [RelayCommand]
    private void ExitApplication()
    {
        if (!_disposed) App.Current_Exit();
    }

    internal void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        TrayMenu.Opening -= OnMenuOpening;
        _windows.WindowsChanged -= OnWindowsChanged;
        try
        {
            _menuHost?.Dispose();
        }
        finally
        {
            _menuHost = null;
            try
            {
                foreach (WindowMenu menu in _windowMenus) menu.Dispose();
                _windowMenus.Clear();
                TrayMenu.Items.Clear();
            }
            finally
            {
                NotifyIcon.Dispose();
            }
        }
    }

    private sealed class WindowMenu
    {
        private readonly VisualizerWindowManager _windows;
        private readonly DispatcherQueue _dispatcher;
        private readonly MenuFlyoutItem _showWindow;
        private readonly ToggleMenuFlyoutItem _wallpaper;
        private readonly MenuFlyoutItem _unlock;
        private readonly List<(MenuModel Model, MenuFlyoutItemBase Item)> _scenes = [];
        private bool _refreshQueued;

        internal WindowMenu(VisualizerWindowManager windows, MainWindow window, DispatcherQueue dispatcher, ResourceLoader resources)
        {
            _windows = windows;
            _dispatcher = dispatcher;
            Window = window;
            Item = new MenuFlyoutSubItem
            {
                MinWidth = 192,
                Icon = new FontIcon { Glyph = "\uE7F4" }
            };
            _showWindow = new MenuFlyoutItem
            {
                Text = resources.GetString("TrayShowWindow"),
                Command = new RelayCommand(ShowWindow),
                Icon = new FontIcon { Glyph = "\uE8A7" }
            };
            Item.Items.Add(_showWindow);
            Item.Items.Add(new MenuFlyoutSeparator());

            string groupPrefix = "Tray" + window.Settings.WindowId.ToString("N");
            foreach (MenuModel model in window.ViewModel.SceneMenu)
            {
                if (MenuFlyoutExtensions.CreateItem(model, groupPrefix, ExecuteSceneCommand) is not { } scene) continue;
                _scenes.Add((model, scene));
                Item.Items.Add(scene);
            }

            Item.Items.Add(new MenuFlyoutSeparator());
            _wallpaper = new ToggleMenuFlyoutItem
            {
                Text = resources.GetString("TrayWallpaperMode"),
                Command = new RelayCommand(ToggleWallpaper),
                Icon = new SymbolIcon(Symbol.Pictures)
            };
            AutomationProperties.SetAutomationId(_wallpaper, "WallpaperMode");
            Item.Items.Add(_wallpaper);
            _unlock = new MenuFlyoutItem
            {
                Text = resources.GetString("TrayUnlockWindow"),
                Command = new RelayCommand(UnlockWindow),
                Icon = new FontIcon { Glyph = "\uE785" }
            };
            Item.Items.Add(_unlock);

            Refresh();
            Item.Loaded += OnLoaded;
            window.PresentationChanged += OnPresentationChanged;
            window.Settings.Changed += OnSettingsChanged;
            window.ViewModel.PropertyChanged += OnViewModelChanged;
        }

        internal MainWindow? Window { get; private set; }
        internal MenuFlyoutSubItem Item { get; }
        private MainWindow? Target => Window is { } window && _windows.IsOpen(window) ? window : null;

        private void ShowWindow()
        {
            if (Target is { } window) _windows.ShowWindow(window);
        }

        private void ExecuteSceneCommand(ICommand command, object? parameter)
        {
            if (Target is null) return;
            try
            {
                if (command.CanExecute(parameter)) command.Execute(parameter);
            }
            finally
            {
                QueueRefresh();
            }
        }

        private void ToggleWallpaper()
        {
            if (Target is not { } window) return;
            ICommand command = window.ViewModel.ToggleWallpaperModeCommand;
            try
            {
                if (command.CanExecute(null)) command.Execute(null);
            }
            finally
            {
                // Restore the check from AppSettings if wallpaper attachment is denied.
                QueueRefresh();
            }
        }

        private static bool CanUnlock(MainWindow window) => window.Settings.IsLocked && window.WallpaperDisplay is null;

        private void UnlockWindow()
        {
            if (Target is { } window && CanUnlock(window)) window.ExitLock();
        }

        private void OnSettingsChanged(string name)
        {
            if (name is nameof(AppSettings.VisualEffect) or nameof(AppSettings.FoliaLyricMode) or
                nameof(AppSettings.FoliaMachiScene) or nameof(AppSettings.IsLocked) or nameof(AppSettings.WallpaperEnabled))
                QueueRefresh();
        }

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SettingViewModel.MachiAvailable)) QueueRefresh();
        }

        private void OnLoaded(object sender, RoutedEventArgs args) => Refresh();

        private void OnPresentationChanged(object? sender, EventArgs args) => QueueRefresh();

        private void QueueRefresh()
        {
            if (!_dispatcher.HasThreadAccess)
            {
                _dispatcher.TryEnqueue(QueueRefresh);
                return;
            }
            if (_refreshQueued || Target is null) return;

            // Refresh after the command and synchronous settings changes have completed.
            _refreshQueued = _dispatcher.TryEnqueue(() =>
            {
                _refreshQueued = false;
                Refresh();
            });
        }

        private void Refresh()
        {
            if (Target is not { } window) return;
            _showWindow.IsEnabled = window.CanShowFromTray;
            SettingViewModel viewModel = window.ViewModel;
            viewModel.PrepareSceneMenuCommand.Execute(null);
            foreach (var (model, item) in _scenes)
            {
                string? title = model.Tag switch
                {
                    FoliaGpuEffect.EffectId => viewModel.FoliaSceneMenuTitle,
                    RayscapeGpuEffect.EffectId => viewModel.RayscapeSceneMenuTitle,
                    _ => null
                };
                RefreshSceneItem(item, model, title);
            }
            _wallpaper.IsChecked = viewModel.WallpaperEnabled;
            _wallpaper.KeyboardAcceleratorTextOverride = window == _windows.ActiveWindow
                ? _windows.Shortcuts.ActiveGesture(ShortcutAction.Wallpaper) : "";
            _unlock.IsEnabled = CanUnlock(window);
        }

        private static void RefreshSceneItem(MenuFlyoutItemBase item, MenuModel model, string? title = null)
        {
            item.IsEnabled = model.IsEnabled;
            if (item is RadioMenuFlyoutItem radio)
                radio.IsChecked = model.IsChecked;
            else if (item is MenuFlyoutSubItem submenu && model.Children is { } children)
            {
                submenu.Text = title ?? model.Title ?? "";
                for (int i = 0; i < children.Count; i++) RefreshSceneItem(submenu.Items[i], children[i]);
            }
        }

        internal void Dispose()
        {
            if (Window is not { } window) return;
            Window = null;
            window.PresentationChanged -= OnPresentationChanged;
            window.Settings.Changed -= OnSettingsChanged;
            window.ViewModel.PropertyChanged -= OnViewModelChanged;
            Item.Loaded -= OnLoaded;
            Item.IsEnabled = false;
            Item.Items.Clear();
            _scenes.Clear();
        }
    }
}
