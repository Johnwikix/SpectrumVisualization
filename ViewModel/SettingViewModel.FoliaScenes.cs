using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    public string FoliaNebbiaBehind
    {
        get => _settings.FoliaNebbiaBehind;
        set => _settings.FoliaNebbiaBehind = value;
    }

    public string FoliaNebbiaGlass
    {
        get => _settings.FoliaNebbiaGlass;
        set => _settings.FoliaNebbiaGlass = value;
    }
}
