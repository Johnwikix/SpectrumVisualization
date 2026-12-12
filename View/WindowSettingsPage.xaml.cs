using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.View;

public sealed partial class WindowSettingsPage : UserControl
{
    private readonly SettingsWindow _owner;
    private readonly Dictionary<string, Grid> _sections = [];
    private string? _lyricsCacheFolderBeforeEdit;
    private ContentDialog? _dialog;

    internal WindowSettingsPage(SettingsWindow owner, MainWindow target, string? section)
    {
        _owner = owner;
        Target = target;
        ViewModel = target.ViewModel;
        InitializeComponent();
        RefreshTitle();
        SelectorBarItem selected = SectionSelector.Items[0];
        foreach (SelectorBarItem item in SectionSelector.Items)
        {
            if (item.Tag is not string tag || tag != section) continue;
            selected = item;
            break;
        }
        SectionSelector.SelectedItem = selected;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SectionSelector.SelectionChanged += OnSectionSelectionChanged;
    }

    public SettingViewModel? ViewModel { get; private set; }
    internal MainWindow Target { get; }
    internal string? Section => SectionSelector.SelectedItem?.Tag as string;
    internal bool NeedsMachiLocation => Section == "General" && Target.Settings.UsePreciseLocation;

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        Loaded -= OnLoaded;
        ShowSelectedSection();
        BeginMonitoring();
    }

    private void OnSectionSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        CommitPendingInput();
        ShowSelectedSection();
        BeginMonitoring();
        _owner.RefreshMachiLocation();
    }

    private void ShowSelectedSection()
    {
        if (Section is not { } section) return;
        if (!_sections.TryGetValue(section, out var content))
        {
            // Realize this section before moving it to the presenter that runs the XAML transition.
            if (FindName(section + "Section") is not Grid deferred) return;
            SectionLayout.Children.Remove(deferred);
            deferred.Visibility = Visibility.Visible;
            _sections.Add(section, deferred);
            content = deferred;
        }
        if (!ReferenceEquals(SectionHost.Content, content)) SectionHost.Content = content;
    }

    internal void RefreshTitle() => WindowHeading.Text = Target.Title;

    internal void CommitPendingInput()
    {
        // A picker can finish while another instance of this editor is open for the same window.
        string? original = _lyricsCacheFolderBeforeEdit;
        _lyricsCacheFolderBeforeEdit = null;
        if (original is not null && ViewModel is { } viewModel && viewModel.LyricsCacheFolder == original &&
            LyricsCacheFolderInput is { } input && input.Text != original)
            viewModel.LyricsCacheFolder = input.Text;
    }

    private void OnLyricsCacheFolderGotFocus(object sender, RoutedEventArgs e) =>
        _lyricsCacheFolderBeforeEdit = ViewModel?.LyricsCacheFolder;

    private void OnLyricsCacheFolderLostFocus(object sender, RoutedEventArgs e) => CommitPendingInput();

    internal void Disconnect()
    {
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        StopMonitoring();
        SectionSelector.SelectionChanged -= OnSectionSelectionChanged;
        Target.FoliaPlayback.CancelChoices();
        ViewModel = null;
        if (_dialog is { } dialog)
        {
            try { dialog.Hide(); }
            catch (Exception error) { AppLog.Caught(error, "Closing the window settings dialog"); }
        }
        Bindings?.StopTracking();
    }

    private async void OnBrowseLyricsCacheClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel || !_owner.CanEditWindow(Target) || sender is not Button button) return;
        button.IsEnabled = false;
        try
        {
            string? path;
            try
            {
                var picker = new Microsoft.Windows.Storage.Pickers.FolderPicker(_owner.AppWindow.Id);
                path = (await picker.PickSingleFolderAsync())?.Path;
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or NotSupportedException)
            {
                AppLog.Caught(ex);
                if (ViewModel is null || !_owner.CanEditWindow(Target)) return;
                var picker = new Windows.Storage.Pickers.FolderPicker();
                picker.FileTypeFilter.Add("*");
                WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_owner));
                path = (await picker.PickSingleFolderAsync())?.Path;
            }
            if (path is not null && _owner.CanEditWindow(Target)) viewModel.LyricsCacheFolder = path;
        }
        catch (Exception ex)
        {
            App.WriteCrashLog("Lyrics cache folder picker", ex.Message, ex);
            if (_dialog is null && ViewModel is not null && _owner.CanEditWindow(Target) && XamlRoot is { } root)
            {
                try
                {
                    var resources = new ResourceLoader();
                    await ShowDialogAsync(new ContentDialog
                    {
                        XamlRoot = root,
                        Title = resources.GetString("LyricsCachePickerFailed"),
                        Content = ex.Message,
                        CloseButtonText = resources.GetString("LyricsCachePickerClose")
                    });
                }
                catch (Exception error) { AppLog.Caught(error, "Showing the folder picker error"); }
            }
        }
        finally
        {
            if (ViewModel is not null) button.IsEnabled = true;
        }
    }

    private async void OnResetSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_dialog is not null || ViewModel is not { } viewModel || !_owner.CanEditWindow(Target) || XamlRoot is not { } root) return;
        try
        {
            var resources = new ResourceLoader();
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = string.Format(CultureInfo.CurrentCulture, resources.GetString("ResetSettingsDialogTitle"), Target.Title),
                Content = resources.GetString("ResetSettingsDialogMessage"),
                PrimaryButtonText = resources.GetString("ResetSettingsDialogConfirm"),
                CloseButtonText = resources.GetString("ResetSettingsDialogCancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await ShowDialogAsync(dialog) == ContentDialogResult.Primary && _owner.CanEditWindow(Target))
                await viewModel.ResetSettingsCommand.ExecuteAsync(null);
        }
        catch (Exception error) { AppLog.Caught(error, "Resetting visualizer settings"); }
    }

    private async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        _dialog = dialog;
        try { return await dialog.ShowAsync(); }
        finally { _dialog = null; }
    }
}
