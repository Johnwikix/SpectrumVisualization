using WinExSpectrumTest.Service;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using System;
using System.IO;
using WinExSpectrumTest.ViewModel;
using WinUIEx;

// To learn more about WinUI, visit the WinUI project structure,
// and more about WinUI project templates, see: http://aka.ms/winui-project-info.

namespace WinExSpectrumTest.View
{
    public sealed partial class SettingWindow : WindowEx
    {
        public SettingViewModel ViewModel { get; }
        private bool _closed;

        internal SettingWindow(SettingViewModel viewModel, VisualizerWindowManager windows)
        {
            ViewModel = viewModel;
            try
            {
                ViewModel.BindWindowManagement(windows);
                InitializeComponent();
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
            _closed = true;
            DisconnectBindings();
            AppWindow.Closing -= AppWindow_Closing;
            Closed -= OnClosed;
        }

        private void DisconnectBindings()
        {
            // The visualizer keeps its ViewModel when the settings window closes.
            Bindings?.StopTracking();
            ViewModel.UnbindWindowManagement();
        }

        private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            // 同步落盘：窗口关闭后异步写入可能被随后的应用退出终止。
            ViewModel.PersistSettingsCommand.Execute(null);
        }

        private async void OnBrowseLyricsCacheClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button) return;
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
                    var picker = new Windows.Storage.Pickers.FolderPicker();
                    picker.FileTypeFilter.Add("*");
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
                    path = (await picker.PickSingleFolderAsync())?.Path;
                }
                if (!_closed && path is not null) ViewModel.LyricsCacheFolder = path;
            }
            catch (Exception ex)
            {
                App.WriteCrashLog("Lyrics cache folder picker", ex.Message, ex);
                if (!_closed && Content?.XamlRoot is { } root)
                {
                    var resources = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader();
                    await new ContentDialog
                    {
                        XamlRoot = root, Title = resources.GetString("LyricsCachePickerFailed"),
                        Content = ex.Message, CloseButtonText = resources.GetString("LyricsCachePickerClose")
                    }.ShowAsync();
                }
            }
            finally { button.IsEnabled = true; }
        }

        private async void OnCloseVisualizerClick(object sender, RoutedEventArgs e)
        {
            if (Content?.XamlRoot is not { } root || !ViewModel.CanCloseWindow) return;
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
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !_closed)
                await ViewModel.CloseWindowCommand.ExecuteAsync(null);
        }

        /// <summary>重置是破坏性操作，先经确认对话框再执行 ViewModel 命令。</summary>
        private async void OnResetSettingsClick(object sender, RoutedEventArgs e)
        {
            if (Content?.XamlRoot is null) return;
            var resources = new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader();
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = resources.GetString("ResetSettingsDialogTitle"),
                Content = resources.GetString("ResetSettingsDialogMessage"),
                PrimaryButtonText = resources.GetString("ResetSettingsDialogConfirm"),
                CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !_closed)
            {
                await ViewModel.ResetSettingsCommand.ExecuteAsync(null);
            }
        }
    }
}
