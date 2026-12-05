using Microsoft.UI.Xaml.Controls;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.View;

public sealed partial class AboutPage : UserControl
{
    internal AboutPage() => InitializeComponent();

    private AboutViewModel ViewModel { get; } = new();
}
