using CommunityToolkit.Mvvm.Input;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    public string FoliaThemeSource
    {
        get => _settings.FoliaTheme.Source;
        set => _settings.FoliaTheme = _settings.FoliaTheme with { Source = value };
    }
    public string FoliaThemeVariant
    {
        get => _settings.FoliaTheme.Variant;
        set => _settings.FoliaTheme = _settings.FoliaTheme with { Variant = value };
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
        OnPropertyChanged(nameof(FoliaThemeVariant));
        OnPropertyChanged(nameof(IsFoliaCoverTheme));
        OnPropertyChanged(nameof(FoliaKeywordColorsEnabled));
    }
}
