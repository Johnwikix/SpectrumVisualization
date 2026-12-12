using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.ViewModel;

public sealed record WindowManagementDisplayOption(string? Id, string Name);

public sealed class WindowManagementItem : ObservableObject
{
    private string _name = "";
    private string _status = "";
    private string _savedName;

    internal WindowManagementItem(MainWindow window)
    {
        Window = window;
        _savedName = NameDraft = window.Settings.WindowName;
    }

    internal MainWindow Window { get; }
    internal string NameDraft { get; set; }
    public string Name => _name;
    public string Status => _status;

    internal void UpdateStatus(string status) => SetProperty(ref _status, status, nameof(Status));

    internal bool UpdateName(string name)
    {
        SetProperty(ref _name, name, nameof(Name));
        string savedName = Window.Settings.WindowName;
        bool updateDraft = _savedName != savedName && NameDraft == _savedName;
        _savedName = savedName;
        if (updateDraft) NameDraft = savedName;
        return updateDraft;
    }
}

public sealed partial class WindowManagementViewModel : ObservableObject
{
    private readonly VisualizerWindowManager _windows;
    private readonly Action<MainWindow> _openSettings;
    private readonly DispatcherQueue _dispatcher;
    private readonly ResourceLoader _resources = new();
    private readonly ObservableCollection<WindowManagementItem> _items = [];
    private WindowManagementItem? _selectedWindow;
    private WindowManagementDisplayOption? _selectedDisplay;
    private string _errorMessage = "";
    private bool _sessionChangeRunning;
    private bool _syncingWindows;
    private bool _syncingDisplays;
    private bool _refreshQueued;
    private bool _disconnected;

    internal WindowManagementViewModel(VisualizerWindowManager windows, Action<MainWindow> openSettings, DispatcherQueue dispatcher)
    {
        _windows = windows;
        _openSettings = openSettings;
        _dispatcher = dispatcher;
        Windows = new(_items);
        windows.WindowsChanged += OnWindowsChanged;
        windows.DisplaysChanged += OnDisplaysChanged;
        try { SynchronizeWindows(); }
        catch
        {
            Disconnect();
            throw;
        }
    }

    public ReadOnlyObservableCollection<WindowManagementItem> Windows { get; }
    public bool HasWindows => _items.Count > 0;

    public WindowManagementItem? SelectedWindow
    {
        get => _selectedWindow;
        set
        {
            if (_syncingWindows || _disconnected || !SetProperty(ref _selectedWindow, value)) return;
            OnPropertyChanged(nameof(HasSelectedWindow));
            OnPropertyChanged(nameof(SelectedSettings));
            OnPropertyChanged(nameof(WindowNameDraft));
            SetError(null);
            RefreshDisplayOptions();
            RefreshSelectionCommands();
        }
    }

    private MainWindow? SelectedTarget => _selectedWindow?.Window;
    public bool HasSelectedWindow => _selectedWindow is not null;
    public SettingViewModel? SelectedSettings => SelectedTarget?.ViewModel;

    public string WindowNameDraft
    {
        get => _selectedWindow?.NameDraft ?? "";
        set
        {
            if (_selectedWindow is not { } item || item.NameDraft == value) return;
            item.NameDraft = value;
            OnPropertyChanged();
            RenameWindowCommand.NotifyCanExecuteChanged();
        }
    }

    public IReadOnlyList<WindowManagementDisplayOption> DisplayOptions { get; private set; } = [];

    public WindowManagementDisplayOption? SelectedDisplay
    {
        get => _selectedDisplay;
        set
        {
            if (_syncingDisplays || !CanActOn(SelectedTarget) || SelectedTarget is not { } window || value is null ||
                !DisplayOptions.Contains(value) || string.Equals(window.Settings.TargetDisplayId, value.Id, StringComparison.OrdinalIgnoreCase)) return;

            ExecuteWindowAction(() => _windows.MoveWindowToDisplay(window, value.Id), "WindowMoveError");
            // The ComboBox may still be handling its own selection event when a move is rejected.
            _dispatcher.TryEnqueue(() =>
            {
                if (!_disconnected) OnPropertyChanged(nameof(SelectedDisplay));
            });
        }
    }

    public bool IsRunningBackend
    {
        get => SelectedTarget?.ViewModel.IsRunningBackend == true;
        set
        {
            if (!_syncingWindows && CanActOn(SelectedTarget) && SelectedTarget is { } window)
                window.ViewModel.IsRunningBackend = value;
        }
    }

    public string VisibilityAction => _resources.GetString(SelectedTarget is { } window && NeedsShow(window)
        ? "WindowManagementShow" : "WindowManagementHide");
    public string WallpaperAction => _resources.GetString(SelectedTarget?.Settings.WallpaperEnabled == true
        ? "WindowManagementUseWidget" : "WindowManagementUseWallpaper");
    public string LockAction => _resources.GetString(SelectedTarget?.Settings.IsLocked == true
        ? "WindowManagementUnlock" : "WindowManagementLock");
    public string ErrorMessage => _errorMessage;
    public bool HasError => _errorMessage.Length > 0;
    public bool CanCloseSelectedWindow => CanCloseWindow(SelectedTarget);

    private bool CanActOn(MainWindow? window) => !_disconnected && window is not null && _windows.IsOpen(window);
    private bool CanActOnSelection() => CanActOn(SelectedTarget);
    private bool CanManageWidget() => CanActOnSelection() && SelectedTarget?.WallpaperDisplay is null;
    private bool CanRenameWindow() => CanActOnSelection() &&
        !string.Equals(WindowNameDraft.Trim(), SelectedTarget?.Settings.WindowName, StringComparison.Ordinal);
    private bool CanCreateWindow() => !_disconnected && !_sessionChangeRunning && !App.IsExiting;
    private bool CanCloseWindow(MainWindow? window) => CanActOn(window) && !_sessionChangeRunning && _windows.OpenWindows.Count > 1;
    private static bool NeedsShow(MainWindow window) => window.IsWidgetHidden || window.IsWidgetMinimized;

    [RelayCommand(CanExecute = nameof(CanCreateWindow))]
    private Task CreateWindowAsync() => AddWindowAsync(null, false);

    private bool CanDuplicate() => CanCreateWindow() && CanActOnSelection();

    [RelayCommand(CanExecute = nameof(CanDuplicate))]
    private Task DuplicateWindowAsync() =>
        CanDuplicate() ? AddWindowAsync(SelectedTarget, false) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanCreateWindow))]
    private Task RestoreWindowAsync() => AddWindowAsync(null, true);

    private async Task AddWindowAsync(MainWindow? copyFrom, bool restore)
    {
        if (!CanCreateWindow()) return;
        SetSessionChangeRunning(true);
        try
        {
            var window = await _windows.CreateWindowAsync(activate: false, copyFrom: copyFrom, restore: restore);
            if (_disconnected) return;
            if (window is not null && FindItem(window) is { } item) SelectedWindow = item;
            SetError(window is null && !App.IsExiting ? (restore ? "WindowRestoreError" : "WindowCreateError") : null);
        }
        catch (Exception exception)
        {
            AppLog.Caught(exception, "Creating visualizer from window management");
            SetError("WindowCreateError");
        }
        finally { SetSessionChangeRunning(false); }
    }

    internal async Task CloseWindowAsync(MainWindow window)
    {
        if (!CanCloseWindow(window)) return;
        SetSessionChangeRunning(true);
        try
        {
            bool closed = await _windows.CloseWindowAsync(window);
            SetError(closed || App.IsExiting ? null : "WindowCloseError");
        }
        catch (Exception exception)
        {
            AppLog.Caught(exception, "Closing visualizer from window management");
            SetError("WindowCloseError");
        }
        finally { SetSessionChangeRunning(false); }
    }

    [RelayCommand(CanExecute = nameof(CanRenameWindow))]
    private void RenameWindow()
    {
        if (!CanRenameWindow() || SelectedTarget is not { } window) return;
        _windows.RenameWindow(window, WindowNameDraft);
        WindowNameDraft = window.Settings.WindowName;
        SetError(null);
    }

    [RelayCommand(CanExecute = nameof(CanManageWidget))]
    private void ToggleVisibility()
    {
        if (!CanManageWidget() || SelectedTarget is not { } window) return;
        ExecuteWindowAction(() =>
        {
            if (NeedsShow(window)) window.ShowWidget();
            else window.HideWidget();
            return true;
        }, "WindowManagementVisibilityError");
    }

    [RelayCommand(CanExecute = nameof(CanActOnSelection))]
    private void ToggleWallpaper()
    {
        if (!CanActOnSelection() || SelectedTarget is not { } window) return;
        bool enabled = !window.Settings.WallpaperEnabled;
        ExecuteWindowAction(() =>
        {
            window.SetWallpaperMode(enabled);
            return window.Settings.WallpaperEnabled == enabled ||
                (enabled && window.WallpaperTarget is { } target && !_windows.CanUseWallpaperDisplay(window, target));
        }, "WindowManagementWallpaperError");
    }

    [RelayCommand(CanExecute = nameof(CanManageWidget))]
    private void ToggleLock()
    {
        if (!CanManageWidget() || SelectedTarget is not { } window) return;
        ExecuteWindowAction(() =>
        {
            window.ToggleLock();
            return true;
        }, "WindowManagementLockError");
    }

    [RelayCommand(CanExecute = nameof(CanActOnSelection))]
    private void OpenSettings()
    {
        if (CanActOnSelection() && SelectedTarget is { } window) _openSettings(window);
    }

    private void ExecuteWindowAction(Func<bool> action, string errorKey)
    {
        try { SetError(action() ? null : errorKey); }
        catch (Exception exception)
        {
            AppLog.Caught(exception, "Changing visualizer state from window management");
            SetError(errorKey);
        }
        QueueRefresh();
    }

    private void OnWindowsChanged(object? sender, EventArgs args) => SynchronizeWindows();
    private void OnDisplaysChanged(object? sender, EventArgs args) => QueueRefresh();
    private void OnPresentationChanged(object? sender, EventArgs args) => QueueRefresh();

    private void OnSettingsChanged(string name)
    {
        if (name is nameof(AppSettings.VisualEffect) or nameof(AppSettings.FoliaLyricMode) or nameof(AppSettings.FoliaMachiScene) or
            nameof(AppSettings.WindowName) or nameof(AppSettings.TargetDisplayId) or
            nameof(AppSettings.IsLocked) or nameof(AppSettings.WallpaperEnabled) or nameof(AppSettings.IsRunningBackend))
            QueueRefresh();
    }

    private WindowManagementItem? FindItem(MainWindow window) => _items.FirstOrDefault(item => item.Window == window);

    private void SynchronizeWindows()
    {
        if (_disconnected) return;
        _syncingWindows = true;
        try
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                MainWindow window = _items[i].Window;
                if (_windows.OpenWindows.Contains(window)) continue;
                Unsubscribe(window);
                _items.RemoveAt(i);
            }

            foreach (MainWindow window in _windows.OpenWindows)
            {
                if (FindItem(window) is not null) continue;
                _items.Add(new WindowManagementItem(window));
                window.PresentationChanged += OnPresentationChanged;
                window.Settings.Changed += OnSettingsChanged;
            }
        }
        finally { _syncingWindows = false; }

        if (_selectedWindow is null || !_items.Contains(_selectedWindow))
        {
            WindowManagementItem? active = _windows.ActiveWindow is { } window ? FindItem(window) : null;
            SelectedWindow = active ?? _items.FirstOrDefault();
        }
        OnPropertyChanged(nameof(HasWindows));
        OnPropertyChanged(nameof(SelectedWindow));
        RefreshState();
    }

    private void QueueRefresh()
    {
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(QueueRefresh);
            return;
        }
        if (_disconnected || _refreshQueued) return;
        // Wallpaper attachment and lock changes can raise multiple events before their final state is available.
        _refreshQueued = _dispatcher.TryEnqueue(() =>
        {
            _refreshQueued = false;
            if (!_disconnected) RefreshState();
        });
    }

    private void RefreshState()
    {
        foreach (var item in _items)
        {
            if (item.UpdateName(SettingViewModel.GetWindowLabel(item.Window.Settings, _windows)) && item == _selectedWindow)
                OnPropertyChanged(nameof(WindowNameDraft));
            string display = item.Window.WallpaperDisplay is null && item.Window.CurrentDisplay is { } screen
                ? $" · {screen.Name}" : "";
            item.UpdateStatus($"{item.Window.ViewModel.ActiveSceneName}{display} · {GetWindowStatus(item.Window)}");
        }
        RefreshDisplayOptions();
        RefreshSelectionCommands();
    }

    private string GetWindowStatus(MainWindow window)
    {
        if (window.WallpaperDisplay is { } wallpaper)
            return string.Format(CultureInfo.CurrentCulture, _resources.GetString("WindowManagementWallpaperOnDisplay"), wallpaper.Name);

        string statusKey = window.IsWidgetHidden ? "WindowManagementWidgetHidden" :
            window.IsWidgetMinimized ? "WindowManagementWidgetMinimized" : "WindowManagementWidgetVisible";
        string status = _resources.GetString(statusKey);
        if (window.Settings.IsLocked)
            status = string.Format(CultureInfo.CurrentCulture, _resources.GetString("WindowManagementWidgetLocked"), status);
        if (window.Settings.WallpaperEnabled)
            status = string.Format(CultureInfo.CurrentCulture, _resources.GetString("WindowManagementWallpaperPending"), status);
        return status;
    }

    private void RefreshDisplayOptions()
    {
        if (SelectedTarget is not { } window) return;
        var choices = new List<WindowManagementDisplayOption>
        {
            new(null, _resources.GetString("WindowDisplayAutomatic")),
        };
        foreach (var display in _windows.Displays)
        {
            string name = display.IsPrimary
                ? string.Format(CultureInfo.CurrentCulture, _resources.GetString("WindowDisplayPrimary"), display.Name)
                : display.Name;
            choices.Add(new WindowManagementDisplayOption(display.Id, name));
        }

        string? preferred = window.Settings.TargetDisplayId;
        var selected = choices.Find(choice => string.Equals(choice.Id, preferred, StringComparison.OrdinalIgnoreCase));
        if (selected is null)
        {
            selected = new WindowManagementDisplayOption(preferred, _resources.GetString("WindowDisplayDisconnected"));
            choices.Add(selected);
        }

        _syncingDisplays = true;
        try
        {
            if (DisplayOptions.SequenceEqual(choices))
            {
                SetProperty(ref _selectedDisplay, DisplayOptions[choices.IndexOf(selected)], nameof(SelectedDisplay));
                return;
            }

            DisplayOptions = choices;
            _selectedDisplay = selected;
            OnPropertyChanged(nameof(DisplayOptions));
            OnPropertyChanged(nameof(SelectedDisplay));
        }
        finally { _syncingDisplays = false; }
    }

    private void RefreshSelectionCommands()
    {
        OnPropertyChanged(nameof(VisibilityAction));
        OnPropertyChanged(nameof(WallpaperAction));
        OnPropertyChanged(nameof(LockAction));
        OnPropertyChanged(nameof(IsRunningBackend));
        OnPropertyChanged(nameof(CanCloseSelectedWindow));
        DuplicateWindowCommand.NotifyCanExecuteChanged();
        RenameWindowCommand.NotifyCanExecuteChanged();
        ToggleVisibilityCommand.NotifyCanExecuteChanged();
        ToggleWallpaperCommand.NotifyCanExecuteChanged();
        ToggleLockCommand.NotifyCanExecuteChanged();
        OpenSettingsCommand.NotifyCanExecuteChanged();
    }

    private void SetSessionChangeRunning(bool running)
    {
        _sessionChangeRunning = running;
        if (_disconnected) return;
        CreateWindowCommand.NotifyCanExecuteChanged();
        RestoreWindowCommand.NotifyCanExecuteChanged();
        DuplicateWindowCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanCloseSelectedWindow));
    }

    private void SetError(string? resourceKey)
    {
        if (_disconnected) return;
        string message = resourceKey is null ? "" : _resources.GetString(resourceKey);
        if (SetProperty(ref _errorMessage, message, nameof(ErrorMessage))) OnPropertyChanged(nameof(HasError));
    }

    private void Unsubscribe(MainWindow window)
    {
        window.PresentationChanged -= OnPresentationChanged;
        window.Settings.Changed -= OnSettingsChanged;
    }

    internal void Disconnect()
    {
        if (_disconnected) return;
        _disconnected = true;
        _windows.WindowsChanged -= OnWindowsChanged;
        _windows.DisplaysChanged -= OnDisplaysChanged;
        foreach (var item in _items) Unsubscribe(item.Window);
    }
}
