using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

/// <summary>
/// 主窗口标题栏的命令与装饰状态（最大化 / 全屏图标）。
/// 窗口的 presenter、拖动和锁定操作由所属的 MainWindow 执行。
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly MainWindow _owner;
    private bool _disposed;

    private bool _isMaximized;
    /// <summary>是否最大化；由窗口按 presenter 状态推送，驱动图标绑定。</summary>
    public bool IsMaximized
    {
        get => _isMaximized;
        internal set
        {
            if (SetProperty(ref _isMaximized, value)) OnPropertyChanged(nameof(MaximizeGlyph));
        }
    }

    public string MaximizeGlyph => IsMaximized ? "\uE744" : "\uE71A";

    private bool _isFullScreen;
    /// <summary>是否全屏；由窗口在进入 / 退出全屏时推送，驱动图标绑定。</summary>
    public bool IsFullScreen
    {
        get => _isFullScreen;
        internal set
        {
            if (SetProperty(ref _isFullScreen, value)) OnPropertyChanged(nameof(FullScreenGlyph));
        }
    }

    public string FullScreenGlyph => IsFullScreen ? "\uE73F" : "\uE740";

    internal MainViewModel(MainWindow owner)
    {
        _owner = owner;
        // 壁纸模式期间禁用全屏入口；与 MainWindow.ToggleFullScreen 内的守卫一致。
        _owner.Settings.Changed += OnSettingsChanged;
    }

    private void OnSettingsChanged(string name)
    {
        if (_disposed || name != nameof(AppSettings.WallpaperEnabled)) return;
        if (_dispatcher.HasThreadAccess)
        {
            ToggleFullScreenCommand.NotifyCanExecuteChanged();
            return;
        }
        _dispatcher.TryEnqueue(() => OnSettingsChanged(name));
    }

    internal void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Settings.Changed -= OnSettingsChanged;
    }

    [RelayCommand]
    private void Minimize() => _owner.MinimizeWindow();

    [RelayCommand]
    private void ToggleMaximize() => _owner.ToggleMaximize();

    [RelayCommand]
    private void CloseWindow() => _owner.RequestClose();

    private bool CanToggleFullScreen() => !_owner.Settings.WallpaperEnabled;

    [RelayCommand(CanExecute = nameof(CanToggleFullScreen))]
    private void ToggleFullScreen() => _owner.ToggleFullScreen();

    [RelayCommand]
    private void ToggleLock() => _owner.ToggleLock();
}
