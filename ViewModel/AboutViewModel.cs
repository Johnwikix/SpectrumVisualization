using System;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Windows.ApplicationModel;
using Windows.System;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.ViewModel;

internal sealed partial class AboutViewModel
{
    public string CopyrightNotice => $"© {DateTime.Now.Year} Sennpei Studio";

    public string AppVersion { get; } = GetAppVersion();

    private static string GetAppVersion()
    {
        try
        {
            PackageVersion version = Package.Current.Id.Version;
            return $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
        }
        catch (Exception error)
        {
            AppLog.Caught(error);
        }

        if (Environment.ProcessPath is { } path)
        {
            FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
            return $"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart}.{version.FilePrivatePart}";
        }

        return typeof(AboutViewModel).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
    }

    [RelayCommand]
    private async Task OpenOriginalSoundAsync()
    {
        await Launcher.LaunchUriAsync(new Uri("originalsoundhqplayer:"), new LauncherOptions
        {
            FallbackUri = new Uri("ms-windows-store://pdp/?ProductId=9NFW1RPPT999")
        });
    }
}
