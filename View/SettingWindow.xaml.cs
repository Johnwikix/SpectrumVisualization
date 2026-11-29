using WinExSpectrumTest.Service;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using System;
using System.ComponentModel;
using System.IO;
using WinExSpectrumTest.ViewModel;
using WinUIEx;

// To learn more about WinUI, visit the WinUI project structure,
// and more about WinUI project templates, see: http://aka.ms/winui-project-info.

namespace WinExSpectrumTest.View
{
    public sealed partial class SettingWindow : WindowEx
    {
        public SettingViewModel? ViewModel { get; private set; }

        internal SettingWindow(SettingViewModel viewModel, VisualizerWindowManager windows)
        {
            ViewModel = viewModel;
            try
            {
                viewModel.BindWindowManagement(windows);
                InitializeComponent();
                ExtendsContentIntoTitleBar = true;
                Title = viewModel.SettingsWindowTitle;
                viewModel.PropertyChanged += OnViewModelPropertyChanged;
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets/icon.ico");
                if (File.Exists(iconPath))
                    this.SetIcon(iconPath);
                AppWindow.Closing += AppWindow_Closing;
                Closed += OnClosed;
            }
            catch
            {
                DisconnectBindings();
                try { Close(); }
                catch (Exception error) { AppLog.Caught(error, "Settings window initialization cleanup"); }
                throw;
            }
        }

        private void OnClosed(object sender, WindowEventArgs args)
        {
            DisconnectBindings();
            AppWindow.Closing -= AppWindow_Closing;
            Closed -= OnClosed;
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SettingViewModel.SettingsWindowTitle) && ViewModel is { } viewModel)
                Title = viewModel.SettingsWindowTitle;
        }

        private void DisconnectBindings()
        {
            if (ViewModel is not { } viewModel) return;
            // A pending Activated event can restart the generated bindings after StopTracking.
            ViewModel = null;
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            Bindings?.StopTracking();
            viewModel.UnbindWindowManagement();
        }

        private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            // 同步落盘：窗口关闭后异步写入可能被随后的应用退出终止。
            ViewModel?.PersistSettingsCommand.Execute(null);
        }

        private async void OnBrowseLyricsCacheClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel is null || sender is not Button button) return;
            button.IsEnabled = false;
            try
            {
                string? path;
                try
                {
                    var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(AppWindow.Id);
                    path = (await picker.PickSingleFolderAsync())?.Path;
                }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or NotSupportedException)
                {
                    AppLog.Caught(ex);
                    if (ViewModel is null) return;
                    var picker = new Windows.Storage.Pickers.FolderPicker();
                    picker.FileTypeFilter.Add("*");
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
                    path = (await picker.PickSingleFolderAsync())?.Path;
                }
                if (path is not null && ViewModel is { } viewModel) viewModel.LyricsCacheFolder = path;
            }
            catch (Exception ex)
            {
                App.WriteCrashLog("Lyrics cache folder picker", ex.Message, ex);
                if (ViewModel is not null && Content?.XamlRoot is { } root)
                {
                    var resources = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader();
                    await new ContentDialog
                    {
                        XamlRoot = root, Title = resources.GetString("LyricsCachePickerFailed"),
                        Content = ex.Message, CloseButtonText = resources.GetString("LyricsCachePickerClose")
                    }.ShowAsync();
                }
            }
            finally
            {
                if (ViewModel is not null) button.IsEnabled = true;
            }
        }

        private async void OnCloseVisualizerClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel?.CanCloseWindow != true || Content?.XamlRoot is not { } root) return;
            var resources = new ResourceLoader();
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = resources.GetString("WindowCloseDialogTitle"),
                Content = resources.GetString("WindowCloseDialogMessage"),
                PrimaryButtonText = resources.GetString("WindowCloseDialogConfirm"),
                CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && ViewModel is { } viewModel)
                await viewModel.CloseWindowCommand.ExecuteAsync(null);
        }

        /// <summary>重置是破坏性操作，先经确认对话框再执行 ViewModel 命令。</summary>
        private async void OnResetSettingsClick(object sender, RoutedEventArgs e)
        {
            if (ViewModel is null || Content?.XamlRoot is not { } root) return;
            var resources = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader();
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = resources.GetString("ResetSettingsDialogTitle"),
                Content = resources.GetString("ResetSettingsDialogMessage"),
                PrimaryButtonText = resources.GetString("ResetSettingsDialogConfirm"),
                CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && ViewModel is { } viewModel)
            {
                await viewModel.ResetSettingsCommand.ExecuteAsync(null);
            }
        }
    }
}
