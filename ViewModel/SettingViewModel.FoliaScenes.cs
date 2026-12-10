using System;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    private static readonly string[] FoliaNebbiaBehindModes = ["night", "aquarium", "backdrop"];
    private static readonly string[] FoliaNebbiaGlassModes = ["rain", "dew", "snow"];

    public string FoliaNebbiaBehind
    {
        get => _settings.FoliaNebbiaBehind;
        set => _settings.FoliaNebbiaBehind = value;
    }

    public int FoliaNebbiaBehindIndex
    {
        get => Array.IndexOf(FoliaNebbiaBehindModes, _settings.FoliaNebbiaBehind);
        set { if (_isInitialized && (uint)value < (uint)FoliaNebbiaBehindModes.Length) FoliaNebbiaBehind = FoliaNebbiaBehindModes[value]; }
    }

    public string FoliaNebbiaGlass
    {
        get => _settings.FoliaNebbiaGlass;
        set => _settings.FoliaNebbiaGlass = value;
    }

    public int FoliaNebbiaGlassIndex
    {
        get => Array.IndexOf(FoliaNebbiaGlassModes, _settings.FoliaNebbiaGlass);
        set { if (_isInitialized && (uint)value < (uint)FoliaNebbiaGlassModes.Length) FoliaNebbiaGlass = FoliaNebbiaGlassModes[value]; }
    }
}
