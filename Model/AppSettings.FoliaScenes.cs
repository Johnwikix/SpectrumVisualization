namespace WinExSpectrumTest.Model;

public partial class AppSettings
{
    private string _foliaNebbiaBehind = "night";
    public string FoliaNebbiaBehind
    {
        get => _foliaNebbiaBehind;
        set => Set(ref _foliaNebbiaBehind, value is "aquarium" or "backdrop" ? value : "night");
    }

    private string _foliaNebbiaGlass = "rain";
    public string FoliaNebbiaGlass
    {
        get => _foliaNebbiaGlass;
        set => Set(ref _foliaNebbiaGlass, value is "dew" or "snow" ? value : "rain");
    }
}
