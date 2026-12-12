using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Storage.Pickers;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.Services.Lyrics;

namespace WinExSpectrumTest.View;

public sealed partial class WindowSettingsPage
{
    private readonly ResourceLoader _resources = new();
    private DispatcherQueueTimer? _audioTimer;
    private const int AudioStatusIntervalMs = 250;
    private bool _meterInView = true;
    private long _nextAudioStatusUpdate;
    private TimeSpan AudioInterval => TimeSpan.FromMilliseconds(_meterInView ? 16 : AudioStatusIntervalMs);
    private readonly Dictionary<string, (int Index, string? Name)> _search = new();

    private void OnUnloaded(object sender, RoutedEventArgs args) => StopMonitoring();

    private void StopMonitoring()
    {
        if (_audioTimer == null) return;
        _audioTimer.Stop();
        _audioTimer.Tick -= UpdateAudio;
        _audioTimer = null;
    }

    private void BeginMonitoring()
    {
        StopMonitoring();
        if (!IsLoaded || Section != "General" || ViewModel is not { } vm || LevelScale == null) return;
        _ = vm.UpdateStartupAsync(false);
        _nextAudioStatusUpdate = 0;
        _audioTimer = DispatcherQueue.CreateTimer();
        _audioTimer.Interval = AudioInterval;
        _audioTimer.Tick += UpdateAudio;
        _audioTimer.Start();
        RefreshAudioCard();
    }

    private void AudioViewportChanged(FrameworkElement sender, EffectiveViewportChangedEventArgs args)
    {
        bool inView = args.BringIntoViewDistanceY < sender.ActualHeight;
        if (_meterInView == inView) return;
        _meterInView = inView;
        if (_audioTimer == null) return;
        _audioTimer.Interval = AudioInterval;
        if (inView) RefreshAudioCard();
    }

    private void UpdateAudio(DispatcherQueueTimer sender, object args)
    {
        if (sender == _audioTimer) RefreshAudioCard();
    }

    private void RefreshAudioCard()
    {
        if (ViewModel is not { } vm) return;
        if (_meterInView)
        {
            // A render transform keeps the left edge fixed without measuring the card on each tick.
            float level = vm.ReadAudioMeter();
            if (LevelScale.ScaleX != level) LevelScale.ScaleX = level;
        }

        long now = Environment.TickCount64;
        if (now < _nextAudioStatusUpdate) return;
        _nextAudioStatusUpdate = now + AudioStatusIntervalMs;
        vm.RefreshAudio();
    }

    private void DemoToggled(object sender, RoutedEventArgs args)
    {
        if (sender is ToggleSwitch toggle && toggle.IsLoaded && ViewModel is { } vm && toggle.IsOn != vm.Demo)
            vm.ToggleDemoCommand.Execute(null);
    }

    private void NavigateTo(int index, string? name)
    {
        SectionSelector.SelectedItem = SectionSelector.Items[index];
        if (name is null) return;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (ViewModel == null || SectionSelector.SelectedItem != SectionSelector.Items[index] ||
                FindName(name) is not FrameworkElement anchor) return;
            if (anchor is CommunityToolkit.WinUI.Controls.SettingsExpander group) group.IsExpanded = true;
            anchor.StartBringIntoView();
        });
    }

    private void TuneQuality(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs args) =>
        NavigateTo(0, "RenderExpander");

    private void SearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        if (_search.Count == 0)
        {
            for (int i = 0; i < SectionSelector.Items.Count; i++) _search[SectionSelector.Items[i].Text] = (i, null);
            AddSearchEntries(0, "Presets", "Effects", "Audio", "Subtitle", "Lyrics", "Cache", "Appearance",
                "Quality", "Hdr", "Advanced", "Location", "Tray");
            AddSearchEntries(1, "Spectrum", "Rotation");
            AddSearchEntries(2, "Sonic");
            AddSearchEntries(3, "FoliaTheme");
            AddSearchEntries(4, "Environment", "Board", "Camera", "Dxr");
            _search[_resources.GetString("SearchRendering")] = (0, "RenderExpander");
            _search[_resources.GetString("SearchFoliaMotion")] = (3, "FoliaAudioResponseCard");
            foreach (var mode in Model.FoliaSettings.LyricModes)
                _search[_resources.GetString("FoliaModeName_" + mode)] = (3, "FoliaLyricsModeCard");
        }
        sender.ItemsSource = _search.Keys.Where(key => key.Contains(sender.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
    }

    private void AddSearchEntries(int section, params string[] entries)
    {
        foreach (string name in entries) _search[_resources.GetString("Search" + name)] = (section, name + "Anchor");
    }

    private void SearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(args.QueryText) && args.ChosenSuggestion == null) return;
        string? text = args.ChosenSuggestion as string ?? _search.Keys.FirstOrDefault(key =>
            key.Contains(args.QueryText.Trim(), StringComparison.CurrentCultureIgnoreCase));
        if (text == null || !_search.TryGetValue(text, out var result)) return;
        sender.Text = "";
        NavigateTo(result.Index, result.Name);
    }

    private async Task<int> SelectAsync(string titleKey, string[] labels, int selected = 0)
    {
        if (ViewModel == null || _dialog != null || XamlRoot == null || labels.Length == 0) return -1;
        var list = new ListView { ItemsSource = labels, SelectedIndex = selected, MaxHeight = 300 };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = _resources.GetString(titleKey),
            Content = list,
            PrimaryButtonText = _resources.GetString("ApplyChoice"),
            CloseButtonText = _resources.GetString("ResetSettingsDialogCancel")
        };
        return await ShowDialogAsync(dialog) == ContentDialogResult.Primary && ViewModel != null ? list.SelectedIndex : -1;
    }

    private async Task<bool> AskAsync(string key, string message, bool confirm = false)
    {
        if (ViewModel == null || _dialog != null || XamlRoot == null) return false;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = _resources.GetString(key), Content = message,
            CloseButtonText = _resources.GetString(confirm ? "ResetSettingsDialogCancel" : "LyricsCachePickerClose"),
            DefaultButton = ContentDialogButton.Close
        };
        if (confirm) dialog.PrimaryButtonText = _resources.GetString("ApplyChoice");
        return await ShowDialogAsync(dialog) == ContentDialogResult.Primary && ViewModel != null;
    }

    private readonly HashSet<Button> _inProgress = [];

    private async Task RunActionAsync(object sender, Func<Task> action)
    {
        if (sender is not Button button || ViewModel == null || !button.IsEnabled) return;
        if (!_inProgress.Add(button)) return;
        button.IsHitTestVisible = false;
        try { await action(); }
        catch (Exception error)
        {
            AppLog.Caught(error);
            try { await AskAsync("ActionFailed", _resources.GetString("ActionRetry")); }
            catch (Exception dialogError) { AppLog.Caught(dialogError); }
        }
        finally
        {
            _inProgress.Remove(button);
            if (ViewModel != null) button.IsHitTestVisible = true;
        }
    }

    private async void ChooseDevice(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var devices = await Task.Run(SpectrumAnalyzer.Devices);
        var names = devices.Select(d => d.Name).Prepend(_resources.GetString("SystemDefault")).ToArray();
        int index = await SelectAsync("OutputTitle", names, Array.FindIndex(devices, d => d.Id == ViewModel?.DeviceId) + 1);
        if (index >= 0) ViewModel?.SelectDevice(index == 0 ? null : devices[index - 1].Id);
    });

    private async void ChooseSource(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var media = App.MediaInfoService;
        var choices = new List<string> { _resources.GetString("SourceAuto") };
        // A pinned app may be closed. Keep its selection visible so returning to Auto is explicit.
        string? selectedSource = media.PinnedSource ?? media.IgnoredSource;
        var sources = (selectedSource == null ? media.Sources.AsEnumerable() : media.Sources.Append(selectedSource))
            .Distinct().ToArray();
        int selected = 0;
        foreach (string source in sources)
        {
            if (source == media.PinnedSource) selected = choices.Count;
            if (source == media.IgnoredSource) selected = choices.Count + 1;
            string name = WinExSpectrumTest.ViewModel.SettingViewModel.DisplayPlayer(source);
            choices.Add(_resources.GetString("PinSource") + name);
            choices.Add(_resources.GetString("IgnoreSource") + name);
        }
        int index = await SelectAsync("SourceTitle", choices.ToArray(), selected);
        if (index >= 0) media.SelectSource(index == 0 ? null : sources[(index - 1) / 2], index != 0 && index % 2 == 0);
    });

    private async void PickLyrics(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        string key = Target.FoliaPlayback.CurrentKey;
        if (ViewModel?.OnlineLyricsEnabled != true || key.Length == 0) return;
        MatchProgress.Visibility = Visibility.Visible;
        MatchProgress.IsActive = true;
        List<(LyricsProvider Provider, LyricsContent Content)> results;
        try { results = await Target.FoliaPlayback.ChoicesAsync(); }
        finally
        {
            MatchProgress.IsActive = false;
            MatchProgress.Visibility = Visibility.Collapsed;
        }
        if (ViewModel?.OnlineLyricsEnabled != true || key != Target.FoliaPlayback.CurrentKey) return;
        if (results.Count == 0)
        {
            await AskAsync("MatchTitle", _resources.GetString("NoMatches"));
            return;
        }
        string[] providers = ["QQ Music", "Kugou", "NetEase", "LRCLIB"];
        var labels = results.Select(r => providers[(int)r.Provider] + " · " +
            r.Content.Original.Trim().ReplaceLineEndings(" ")).Select(t => t[..Math.Min(t.Length, 76)]).ToArray();
        int choice = await SelectAsync("MatchTitle", labels);
        if (choice >= 0 && ViewModel is { OnlineLyricsEnabled: true } vm) await vm.ChooseLyricsAsync(key, results[choice].Content);
    });

    private async Task<string?> PickFileAsync(params string[] formats)
    {
        var picker = new FileOpenPicker();
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_owner));
        foreach (string type in formats) picker.FileTypeFilter.Add(type);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    private async void ImportLyrics(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        string key = Target.FoliaPlayback.CurrentKey;
        if (key.Length == 0 || await PickFileAsync(".lrc", ".qrc", ".ttml", ".krc") is not { } path) return;
        var lyrics = await Task.Run(async () =>
        {
            var content = new LyricsContent(LyricsTextFile.UnwrapQrc(await LyricsTextFile.ReadAsync(path, default)), null);
            if (!OriginalSoundLyricsSource.IsUsable(content, 0)) throw new FormatException();
            return content;
        });
        if (ViewModel is { } vm) await vm.ChooseLyricsAsync(key, lyrics);
    });

    private async void AutomaticLyrics(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        string key = Target.FoliaPlayback.CurrentKey;
        if (await AskAsync("MatchTitle", _resources.GetString("ResetTrack"), true) && ViewModel is { } vm)
            await vm.ChooseLyricsAsync(key, null);
    });

    private async void OpenCache(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        string path = ViewModel!.CachePath;
        await Task.Run(() => System.IO.Directory.CreateDirectory(path));
        if (ViewModel != null && !await Windows.System.Launcher.LaunchFolderPathAsync(path)) throw new InvalidOperationException();
    });

    private async void ClearCache(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        string folder = ViewModel!.CachePath;
        if (!await AskAsync("ClearTitle", _resources.GetString("ClearText") + Environment.NewLine + folder, true)) return;
        int count = await Task.Run(() => LyricsDiskCache.ClearAsync(folder));
        await AskAsync("ClearTitle", string.Format(_resources.GetString("ClearedCount"), count));
    });
}
