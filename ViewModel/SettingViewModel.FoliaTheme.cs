using System;
using CommunityToolkit.Mvvm.Input;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    private static readonly string[] FoliaThemeSources = ["cover", "preset"];
    private static readonly string[] FoliaThemeVariants = ["dark", "light", "system"];

    public string FoliaThemeSource
    {
        get => _settings.FoliaTheme.Source;
        set => _settings.FoliaTheme = _settings.FoliaTheme with { Source = value };
    }

    public int FoliaThemeSourceIndex
    {
        get => Array.IndexOf(FoliaThemeSources, _settings.FoliaTheme.Source);
        set { if (_isInitialized && (uint)value < (uint)FoliaThemeSources.Length) FoliaThemeSource = FoliaThemeSources[value]; }
    }

    public string FoliaThemeVariant
    {
        get => _settings.FoliaTheme.Variant;
        set => _settings.FoliaTheme = _settings.FoliaTheme with { Variant = value };
    }

    public int FoliaThemeVariantIndex
    {
        get => Array.IndexOf(FoliaThemeVariants, _settings.FoliaTheme.Variant);
        set { if (_isInitialized && (uint)value < (uint)FoliaThemeVariants.Length) FoliaThemeVariant = FoliaThemeVariants[value]; }
    }

    public bool IsFoliaCoverTheme => FoliaThemeSource == "cover";
    public bool FoliaKeywordColorsEnabled
    {
        get => _settings.FoliaTheme.KeywordColorsEnabled;
        set => _settings.FoliaTheme = _settings.FoliaTheme with { KeywordColorsEnabled = value };
    }

    [RelayCommand]
    private void RegenerateFoliaTheme() => _settings.FoliaTheme = _settings.FoliaTheme with { Seed = unchecked(_settings.FoliaTheme.Seed + 1) };

    private void NotifyFoliaThemeSettings()
    {
        OnPropertyChanged(nameof(FoliaThemeSource));
        OnPropertyChanged(nameof(FoliaThemeSourceIndex));
        OnPropertyChanged(nameof(FoliaThemeVariant));
        OnPropertyChanged(nameof(FoliaThemeVariantIndex));
        OnPropertyChanged(nameof(IsFoliaCoverTheme));
        OnPropertyChanged(nameof(FoliaKeywordColorsEnabled));
    }
}
