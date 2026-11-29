using WinExSpectrumTest.Service;
using System;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Services.Lyrics;

namespace WinExSpectrumTest.ViewModel;

public partial class SettingViewModel
{
    public bool LyricsCacheEnabled
    {
        get => _settings.LyricsCacheEnabled;
        set => _settings.LyricsCacheEnabled = value;
    }

    public string LyricsCacheFolder
    {
        get => _settings.LyricsCacheFolder;
        set => _settings.LyricsCacheFolder = value;
    }

    public string LyricsCacheLocation
    {
        get
        {
            try { return LyricsDiskCache.GetFolder(_settings); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or System.IO.IOException)
            {
                AppLog.Caught(ex);
                return new ResourceLoader().GetString("LyricsCacheFolderInvalid");
            }
        }
    }

    private void NotifyLyricsSettings()
    {
        OnPropertyChanged(nameof(LyricsCacheEnabled));
        OnPropertyChanged(nameof(LyricsCacheFolder));
        OnPropertyChanged(nameof(LyricsCacheLocation));
    }
}
