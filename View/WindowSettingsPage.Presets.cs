using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.View;

public sealed partial class WindowSettingsPage
{
    private async Task ApplySceneAsync(MainWindow target, SaveSetting scene)
    {
        if (ViewModel == null || !Target.WindowsManager.IsOpen(target)) return;
        if (!target.ViewModel.ApplyScene(scene)) await AskAsync("SceneTitle", _resources.GetString("MachiRequiresDxr"));
    }

    private async void BrowseScenes(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        int count = ViewModel!.MachiAvailable ? 6 : 4;
        var names = Enumerable.Range(0, count).Select(i => _resources.GetString("BuiltInScene" + i)).ToArray();
        int index = await SelectAsync("SceneTitle", names);
        if (index >= 0) await ApplySceneAsync(Target, ScenePresets.Create(index));
    });

    private async void SaveScene(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var scene = ScenePresets.Capture(Target.Settings);
        var name = new TextBox { Text = ViewModel!.ActiveSceneName, MaxLength = 60 };
        var dialog = new ContentDialog
        {
            Title = _resources.GetString("NameScene"), Content = name, XamlRoot = XamlRoot,
            PrimaryButtonText = _resources.GetString("ApplyChoice"),
            CloseButtonText = _resources.GetString("ResetSettingsDialogCancel")
        };
        name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text);
        if (await ShowDialogAsync(dialog) != ContentDialogResult.Primary || ViewModel == null) return;
        string label = name.Text.Trim();
        await Task.Run(() => ScenePresets.SaveFavorite(scene, label));
    });

    private async void Favorites(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var entries = await Task.Run(ScenePresets.Favorites);
        if (ViewModel == null || _dialog != null) return;
        if (entries.Length == 0)
        {
            await AskAsync("FavoriteTitle", _resources.GetString("NoFavorites"));
            return;
        }
        var labels = entries.Select(item => item.Preset.Name ?? EffectRegistry.GetDisplayName(item.Preset.Scene.VisualEffect)).ToArray();
        var list = new ListView { ItemsSource = labels, SelectedIndex = 0, MaxHeight = 300 };
        var dialog = new ContentDialog
        {
            Title = _resources.GetString("FavoriteTitle"), Content = list, XamlRoot = XamlRoot,
            PrimaryButtonText = _resources.GetString("ApplyChoice"),
            SecondaryButtonText = _resources.GetString("RemoveScene"),
            CloseButtonText = _resources.GetString("ResetSettingsDialogCancel")
        };
        var result = await ShowDialogAsync(dialog);
        if (ViewModel == null || list.SelectedIndex < 0) return;
        var selected = entries[list.SelectedIndex];
        if (result == ContentDialogResult.Primary) await ApplySceneAsync(Target, selected.Preset.Scene);
        else if (result == ContentDialogResult.Secondary &&
            await AskAsync("RemoveScene", labels[list.SelectedIndex], true))
            await Task.Run(() => ScenePresets.RemoveFavorite(selected.Id));
    });

    private async void ExportScene(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var scene = ScenePresets.Capture(Target.Settings);
        var picker = new FileSavePicker { SuggestedFileName = "LightRhymes-" + scene.VisualEffect };
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(_owner));
        picker.FileTypeChoices.Add("LightRhymes", new[] { ".json" });
        if (await picker.PickSaveFileAsync() is not { } file) return;
        await FileIO.WriteBytesAsync(file, ScenePresets.Encode(scene));
    });

    private async void ImportScene(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        if (await PickFileAsync(".json") is not { } path) return;
        var preset = await Task.Run(() => ScenePresets.Read(path));
        if (await AskAsync("SceneTitle", EffectRegistry.GetDisplayName(preset.Scene.VisualEffect), true))
            await ApplySceneAsync(Target, preset.Scene);
    });

    private async void ApplyToWindow(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var windows = Target.WindowsManager.OpenWindows.Where(item => item != Target).ToArray();
        if (windows.Length == 0)
        {
            await AskAsync("WindowChoice", _resources.GetString("NoOtherWindow"));
            return;
        }
        var scene = ScenePresets.Capture(Target.Settings);
        int index = await SelectAsync("WindowChoice", windows.Select(item => item.Title).ToArray());
        if (index >= 0) await ApplySceneAsync(windows[index], scene);
    });

    private async void ResetScene(object sender, RoutedEventArgs args) => await RunActionAsync(sender, async () =>
    {
        var effect = Target.Settings.VisualEffect;
        if (await AskAsync("ResetSceneTitle", EffectRegistry.GetDisplayName(effect), true) && effect == Target.Settings.VisualEffect)
            await ApplySceneAsync(Target, new SaveSetting { VisualEffect = effect });
    });
}
