using Microsoft.UI.Xaml.Controls;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.View;

public sealed partial class AboutPage : UserControl
{
    internal AboutPage(VisualizerWindowManager windows, SettingsWindow owner)
    {
        ViewModel = new(windows, WinRT.Interop.WindowNative.GetWindowHandle(owner));
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.RefreshAsync();
    }

    internal void Refresh() => _ = ViewModel.RefreshAsync();
    internal void Disconnect() => ViewModel.Dispose();

    private AboutViewModel ViewModel { get; }
}
