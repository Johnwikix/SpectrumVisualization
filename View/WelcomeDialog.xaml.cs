using Microsoft.UI.Xaml.Controls;

namespace WinExSpectrumTest.View;

public sealed partial class WelcomeDialog : ContentDialog
{
    public WelcomeDialog() => InitializeComponent();

    internal bool UseOnlineLyrics => Online.IsChecked == true;
    internal bool UseDemo => Demo.IsChecked == true;
    internal string Effect => Sonic.IsChecked == true ? "sonic-topography" :
        Folia.IsChecked == true ? "folia" : Rayscape.IsChecked == true ? "rayscape" : "aurora-ring";
}
