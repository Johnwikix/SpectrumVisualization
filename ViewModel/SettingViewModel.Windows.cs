using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.ViewModel;

public sealed record WindowDisplayOption(string? Id, string Name);
public sealed record WindowSettingsOption(Guid Id, string Name);

public partial class SettingViewModel
{
    private VisualizerWindowManager? _windowManager;
    private WindowSettingsOption? _selectedWindow;
    private WindowDisplayOption? _selectedDisplay;
    private string _windowManagementError = "";
    private bool _refreshingWindowOptions;

    public string SettingsWindowTitle => string.Format(CultureInfo.CurrentCulture,
        new ResourceLoader().GetString("WindowSettingsTitle"), GetWindowLabel(_settings, _windowManager));

    public string WindowName
    {
        get => _settings.WindowName;
        set
        {
            string name = value?.Trim() ?? "";
            if (!_disposed && !string.Equals(_settings.WindowName, name, StringComparison.Ordinal))
                _windowManager?.RenameWindow(_owner, name);
        }
    }

    public IReadOnlyList<WindowDisplayOption> DisplayOptions { get; private set; } = [];
    public IReadOnlyList<WindowSettingsOption> WindowOptions { get; private set; } = [];

    public WindowDisplayOption? SelectedDisplay
    {
        get => _selectedDisplay;
        set
        {
            if (_disposed || _refreshingWindowOptions || value is null ||
                string.Equals(value.Id, _settings.TargetDisplayId, StringComparison.OrdinalIgnoreCase)) return;
            if (_windowManager?.MoveWindowToDisplay(_owner, value.Id) == true)
                ShowWindowError(null);
            else
            {
                ShowWindowError("WindowMoveError");
                OnPropertyChanged(nameof(SelectedDisplay));
            }
        }
    }

    public WindowSettingsOption? SelectedWindow
    {
        get => _selectedWindow;
        set
        {
            if (_refreshingWindowOptions || !SetProperty(ref _selectedWindow, value)) return;
            OpenSelectedSettingsCommand.NotifyCanExecuteChanged();
        }
    }

    public bool CanCloseWindow => !_disposed && _windowManager is { OpenWindows.Count: > 1 };
    public string WindowManagementError => _windowManagementError;
    public bool HasWindowManagementError => _windowManagementError.Length > 0;

    internal void BindWindowManagement(VisualizerWindowManager windowManager)
    {
        UnbindWindowManagement();
        _windowManager = windowManager;
        windowManager.WindowsChanged += OnWindowsChanged;
        windowManager.DisplaysChanged += OnDisplaysChanged;
        ShowWindowError(null);
        RefreshWindowOptions();
        RefreshDisplayOptions();
    }

    internal void UnbindWindowManagement()
    {
        if (_windowManager is not { } manager) return;
        manager.WindowsChanged -= OnWindowsChanged;
        manager.DisplaysChanged -= OnDisplaysChanged;
        _windowManager = null;
    }

    private void OnWindowsChanged(object? sender, EventArgs args) => RefreshWindowOptions();
    private void OnDisplaysChanged(object? sender, EventArgs args) => RefreshDisplayOptions();

    private void RefreshWindowOptions()
    {
        if (_windowManager is not { } manager) return;
        _refreshingWindowOptions = true;
        try
        {
            Guid? previouslySelected = _selectedWindow?.Id;
            WindowOptions = manager.OpenWindows
                .Where(window => window != _owner)
                .Select(window => new WindowSettingsOption(window.Settings.WindowId, GetWindowLabel(window.Settings, manager)))
                .ToArray();
            _selectedWindow = WindowOptions.FirstOrDefault(option => option.Id == previouslySelected)
                ?? WindowOptions.FirstOrDefault();
            OnPropertyChanged(nameof(WindowOptions));
            OnPropertyChanged(nameof(SelectedWindow));
            OnPropertyChanged(nameof(CanCloseWindow));
            OnPropertyChanged(nameof(SettingsWindowTitle));
            OpenSelectedSettingsCommand.NotifyCanExecuteChanged();
        }
        finally { _refreshingWindowOptions = false; }
    }

    private void RefreshDisplayOptions()
    {
        if (_windowManager is not { } manager) return;
        var resources = new ResourceLoader();
        string? preferred = _settings.TargetDisplayId;
        var choices = new List<WindowDisplayOption>
        {
            new(null, resources.GetString("WindowDisplayAutomatic"))
        };
        foreach (var display in manager.Displays)
        {
            string label = display.IsPrimary
                ? string.Format(CultureInfo.CurrentCulture, resources.GetString("WindowDisplayPrimary"), display.Name)
                : display.Name;
            choices.Add(new WindowDisplayOption(display.Id, label));
        }
        _selectedDisplay = choices.Find(choice => string.Equals(choice.Id, preferred, StringComparison.OrdinalIgnoreCase));
        if (_selectedDisplay is null)
        {
            _selectedDisplay = new WindowDisplayOption(preferred, resources.GetString("WindowDisplayDisconnected"));
            choices.Add(_selectedDisplay);
        }

        _refreshingWindowOptions = true;
        try
        {
            DisplayOptions = choices;
            OnPropertyChanged(nameof(DisplayOptions));
            OnPropertyChanged(nameof(SelectedDisplay));
        }
        finally { _refreshingWindowOptions = false; }
    }

    private void OnWindowPreferenceChanged(string name)
    {
        if (name == nameof(AppSettings.WindowName))
        {
            OnPropertyChanged(nameof(WindowName));
            OnPropertyChanged(nameof(SettingsWindowTitle));
        }
        else
        {
            RefreshDisplayOptions();
        }
    }

    internal static string GetWindowLabel(AppSettings settings, VisualizerWindowManager? manager)
    {
        var resources = new ResourceLoader();
        string defaultLabel = resources.GetString("WindowDefaultLabel");
        int index = 1;
        if (manager is not null)
        {
            foreach (MainWindow window in manager.OpenWindows)
            {
                if (window.Settings == settings) break;
                index++;
            }
        }
        string label = GetWindowName(settings, defaultLabel, index);
        if (manager is not null)
        {
            for (int i = 0; i < manager.OpenWindows.Count; i++)
            {
                AppSettings other = manager.OpenWindows[i].Settings;
                if (other != settings && string.Equals(label, GetWindowName(other, defaultLabel, i + 1),
                    StringComparison.CurrentCultureIgnoreCase))
                    return string.Format(CultureInfo.CurrentCulture, resources.GetString("WindowDuplicateLabel"), label, index);
            }
        }
        return label;
    }

    private static string GetWindowName(AppSettings settings, string defaultLabel, int index) =>
        settings.WindowName.Length == 0
            ? string.Format(CultureInfo.CurrentCulture, defaultLabel, index)
            : settings.WindowName;

    private bool CanOpenSelectedSettings() => !_disposed && _windowManager is not null && _selectedWindow is not null;

    [RelayCommand(CanExecute = nameof(CanOpenSelectedSettings))]
    private void OpenSelectedSettings()
    {
        if (_windowManager is not { } manager || _selectedWindow is not { } selected) return;
        var window = manager.OpenWindows.FirstOrDefault(window => window.Settings.WindowId == selected.Id);
        if (window is not null) manager.ShowSettings(window);
    }

    [RelayCommand]
    private async Task CreateWindowAsync()
    {
        if (_windowManager is not { } manager) return;
        try
        {
            var window = await manager.CreateWindowAsync();
            ShowWindowError(window is null ? "WindowCreateError" : null);
        }
        catch (Exception exception)
        {
            AppLog.Caught(exception, "Creating visualizer from settings");
            ShowWindowError("WindowCreateError");
        }
    }

    [RelayCommand]
    private async Task CloseWindowAsync()
    {
        if (!CanCloseWindow || _windowManager is not { } manager) return;
        try
        {
            if (!await manager.CloseWindowAsync(_owner)) ShowWindowError("WindowCloseError");
        }
        catch (Exception exception)
        {
            AppLog.Caught(exception, "Closing visualizer from settings");
            ShowWindowError("WindowCloseError");
        }
    }

    private void ShowWindowError(string? resourceKey)
    {
        if (_disposed) return;
        _windowManagementError = resourceKey is null ? "" : new ResourceLoader().GetString(resourceKey);
        OnPropertyChanged(nameof(WindowManagementError));
        OnPropertyChanged(nameof(HasWindowManagementError));
    }
}
