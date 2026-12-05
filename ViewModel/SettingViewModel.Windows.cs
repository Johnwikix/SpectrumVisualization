using System;
using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    private string _settingsError = "";

    public string SettingsError => _settingsError;
    public bool HasSettingsError => _settingsError.Length > 0;

    private void ShowSettingsError(string? resourceKey)
    {
        if (_disposed) return;
        _settingsError = resourceKey is null ? "" : new ResourceLoader().GetString(resourceKey);
        OnPropertyChanged(nameof(SettingsError));
        OnPropertyChanged(nameof(HasSettingsError));
    }

    internal static string GetWindowLabel(AppSettings settings, VisualizerWindowManager manager)
    {
        var resources = new ResourceLoader();
        string defaultLabel = resources.GetString("WindowDefaultLabel");
        int index = 1;
        foreach (MainWindow window in manager.OpenWindows)
        {
            if (window.Settings == settings) break;
            index++;
        }
        string label = GetWindowName(settings, defaultLabel, index);
        for (int i = 0; i < manager.OpenWindows.Count; i++)
        {
            AppSettings other = manager.OpenWindows[i].Settings;
            if (other != settings && string.Equals(label, GetWindowName(other, defaultLabel, i + 1),
                StringComparison.CurrentCultureIgnoreCase))
                return string.Format(CultureInfo.CurrentCulture, resources.GetString("WindowDuplicateLabel"), label, index);
        }
        return label;
    }

    private static string GetWindowName(AppSettings settings, string defaultLabel, int index) =>
        settings.WindowName.Length == 0
            ? string.Format(CultureInfo.CurrentCulture, defaultLabel, index)
            : settings.WindowName;
}
