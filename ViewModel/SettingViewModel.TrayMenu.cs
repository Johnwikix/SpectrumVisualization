using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Rayscape;
using WinExSpectrumTest.Effects.Sonic;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

/// <summary>主窗口与托盘共用的场景快捷切换。</summary>
public partial class SettingViewModel
{
    private const string EffectGroup = "QuickSceneEffect";
    private const string FoliaLyricGroup = "QuickSceneFoliaLyricMode";
    private const string MachiSceneGroup = "QuickSceneMachiScene";
    private static readonly string[] MachiScenes = ["auto", "konbini", "station", "kowloon", "cruise"];

    private ObservableCollection<MenuModel>? _sceneMenu;
    private MenuModel[]? _foliaSceneMenu;
    private MenuModel[]? _machiSceneMenu;

    public string ActiveSceneName
    {
        get
        {
            string id = EffectRegistry.Resolve(_settings.VisualEffect).Id;
            string name = EffectRegistry.GetDisplayName(id);
            if (id == FoliaGpuEffect.EffectId) return name + " · " + CurrentFoliaModeName;
            if (id == RayscapeGpuEffect.EffectId) return name + " · " + CurrentMachiSceneName;
            return name;
        }
    }
    internal string FoliaSceneMenuTitle => EffectRegistry.GetDisplayName(FoliaGpuEffect.EffectId) + " · " + CurrentFoliaModeName;
    internal string RayscapeSceneMenuTitle => EffectRegistry.GetDisplayName(RayscapeGpuEffect.EffectId) + " · " + CurrentMachiSceneName;
    private string CurrentFoliaModeName =>
        new ResourceLoader().GetString("FoliaModeName_" + FoliaSettings.NormalizeLyricMode(_settings.FoliaLyricMode));
    private string CurrentMachiSceneName =>
        new ResourceLoader().GetString("MachiSceneName_" + _settings.FoliaMachiScene);

    public ObservableCollection<MenuModel> SceneMenu => _sceneMenu ??= CreateSceneMenu();
    private IReadOnlyList<MenuModel> FoliaSceneMenu => _foliaSceneMenu ??= CreateFoliaSceneMenu();
    private IReadOnlyList<MenuModel> MachiSceneMenu => _machiSceneMenu ??= CreateMachiSceneMenu();

    [RelayCommand]
    private void PrepareSceneMenu()
    {
        string active = EffectRegistry.Resolve(_settings.VisualEffect).Id;
        string lyricMode = _settings.FoliaLyricMode;
        string machiScene = _settings.FoliaMachiScene;
        foreach (var item in SceneMenu)
        {
            if (item.Tag is FoliaGpuEffect.EffectId && item.Children is { } foliaChildren)
            {
                foreach (var child in foliaChildren)
                    if (child.Tag is string mode)
                        child.IsChecked = mode == lyricMode;
            }
            else if (item.Tag is RayscapeGpuEffect.EffectId && item.Children is { } rayscapeChildren)
            {
                item.IsEnabled = MachiAvailable;
                foreach (var child in rayscapeChildren)
                    if (child.Tag is string scene)
                        child.IsChecked = scene == machiScene;
            }
            else if (item.Tag is string id)
            {
                item.IsChecked = id == active;
            }
        }
    }

    private void NotifySceneSelection()
    {
        OnPropertyChanged(nameof(ActiveSceneName));
    }

    [RelayCommand]
    private void SelectEffect(string? id)
    {
        if (string.IsNullOrEmpty(id)) return;
        VisualEffect = id;
    }

    /// <summary>选择歌词模式即进入辞曲新境；重复点击当前模式也可单独进入该效果。</summary>
    [RelayCommand]
    private void SelectFoliaLyricMode(string? mode)
    {
        if (string.IsNullOrEmpty(mode)) return;
        FoliaLyricMode = mode;
        VisualEffect = FoliaGpuEffect.EffectId;
    }

    /// <summary>选择光追场景即进入光迹万象；重复点击当前场景也可单独进入该效果。</summary>
    [RelayCommand]
    private void SelectFoliaMachiScene(string? scene)
    {
        if (string.IsNullOrEmpty(scene) || !MachiAvailable) return;
        FoliaMachiScene = scene;
        VisualEffect = RayscapeGpuEffect.EffectId;
    }

    private ObservableCollection<MenuModel> CreateSceneMenu()
    {
        string active = EffectRegistry.Resolve(_settings.VisualEffect).Id;
        var menu = new ObservableCollection<MenuModel>();
        foreach (var (id, name) in EffectRegistry.GetCatalog())
        {
            if (id == FoliaGpuEffect.EffectId)
            {
                menu.Add(new MenuModel
                {
                    Title = name,
                    Tag = id,
                    IconGlyph = GetEffectIconGlyph(id),
                    Children = FoliaSceneMenu,
                    AutomationId = "SwitchEffect_" + id
                });
            }
            else if (id == RayscapeGpuEffect.EffectId)
            {
                menu.Add(new MenuModel
                {
                    Title = name,
                    Tag = id,
                    IconGlyph = GetEffectIconGlyph(id),
                    IsEnabled = MachiAvailable,
                    Children = MachiSceneMenu,
                    AutomationId = "SwitchEffect_" + id
                });
            }
            else
            {
                menu.Add(new MenuModel
                {
                    Title = name,
                    Tag = id,
                    IconGlyph = GetEffectIconGlyph(id),
                    GroupName = EffectGroup,
                    IsChecked = id == active,
                    AutomationId = "SwitchEffect_" + id,
                    Command = SelectEffectCommand
                });
            }
        }
        return menu;
    }

    private MenuModel[] CreateFoliaSceneMenu()
    {
        var resources = new ResourceLoader();
        string lyricMode = _settings.FoliaLyricMode;
        var items = new MenuModel[FoliaSettings.LyricModes.Length];
        for (int i = 0; i < items.Length; i++)
        {
            string mode = FoliaSettings.LyricModes[i];
            items[i] = new MenuModel
            {
                Title = resources.GetString("FoliaModeName_" + mode),
                Tag = mode,
                GroupName = FoliaLyricGroup,
                IsChecked = mode == lyricMode,
                AutomationId = "SwitchEffect_" + FoliaGpuEffect.EffectId + "_" + mode,
                Command = SelectFoliaLyricModeCommand
            };
        }
        return items;
    }

    private MenuModel[] CreateMachiSceneMenu()
    {
        var resources = new ResourceLoader();
        var items = new MenuModel[MachiScenes.Length];
        for (int i = 0; i < items.Length; i++)
        {
            string scene = MachiScenes[i];
            items[i] = new MenuModel
            {
                Title = resources.GetString("MachiSceneName_" + scene),
                Tag = scene,
                GroupName = MachiSceneGroup,
                IsChecked = scene == _settings.FoliaMachiScene,
                AutomationId = "SwitchEffect_" + RayscapeGpuEffect.EffectId + "_" + scene,
                Command = SelectFoliaMachiSceneCommand
            };
        }
        return items;
    }

    private static string GetEffectIconGlyph(string id) => id switch
    {
        AuroraRingEffect.EffectId => "\uEA3A",
        SonicTopographyEffect.EffectId => "\uE9D2",
        FoliaGpuEffect.EffectId => "\uE71D",
        RayscapeGpuEffect.EffectId => "\uE706",
        _ => "\uE71D"
    };
}
