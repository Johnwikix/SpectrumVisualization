using Microsoft.UI.Xaml.Controls;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.Control;

public sealed partial class LyricSubtitleOverlay : UserControl
{
    public LyricSubtitleViewModel ViewModel { get; }

    public LyricSubtitleOverlay(LyricSubtitleViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }
}
