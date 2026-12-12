using System;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.View;

public sealed partial class WindowManagementPage : UserControl
{
    private ContentDialog? _closeDialog;
    private bool _disconnected;

    public WindowManagementViewModel ViewModel { get; }

    internal WindowManagementPage(VisualizerWindowManager windows, Action<MainWindow> openSettings)
    {
        ViewModel = new WindowManagementViewModel(windows, openSettings, DispatcherQueue);
        try { InitializeComponent(); }
        catch
        {
            ViewModel.Disconnect();
            throw;
        }
    }

    public static Visibility VisibleWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility VisibleWhenEmpty(bool hasWindows) => VisibleWhen(!hasWindows);

    private void OnContentSizeChanged(object sender, SizeChangedEventArgs args)
    {
        // List height follows its rows until the viewport needs to reserve space for the actions.
        WindowList.MaxHeight = Math.Min(248, args.NewSize.Height / 2);
    }

    internal void ConfirmRemoval(MainWindow window)
    {
        foreach (var item in ViewModel.Windows)
        {
            if (item.Window != window) continue;
            ViewModel.SelectedWindow = item;
            if (XamlRoot != null) ShowRemovalDialog();
            else DispatcherQueue.TryEnqueue(() =>
            {
                if (ViewModel.SelectedWindow == item) ShowRemovalDialog();
            });
            break;
        }
    }

    private void OnCloseWindowClick(object sender, RoutedEventArgs args) => ShowRemovalDialog();

    private async void ShowRemovalDialog()
    {
        if (_disconnected || _closeDialog is not null || !ViewModel.CanCloseSelectedWindow ||
            ViewModel.SelectedWindow is not { } item || XamlRoot is not { } root) return;

        var resources = new ResourceLoader();
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = resources.GetString("WindowCloseDialogTitle"),
            Content = string.Format(CultureInfo.CurrentCulture, resources.GetString("WindowManagementCloseConfirm"), item.Name),
            PrimaryButtonText = resources.GetString("WindowCloseDialogConfirm"),
            CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        _closeDialog = dialog;
        try
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !_disconnected)
                await ViewModel.CloseWindowAsync(item.Window);
        }
        catch (Exception exception) { AppLog.Caught(exception, "Confirming visualizer close"); }
        finally { _closeDialog = null; }
    }

    internal void Disconnect()
    {
        if (_disconnected) return;
        _disconnected = true;
        CancelPendingConfirmation();
        ViewModel.Disconnect();
        Bindings?.StopTracking();
    }

    internal void CancelPendingConfirmation()
    {
        if (_closeDialog is { } dialog)
        {
            try { dialog.Hide(); }
            catch (Exception exception) { AppLog.Caught(exception, "Closing visualizer confirmation dialog"); }
        }
    }
}
