using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Dispatching;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

/// <summary>
/// 主窗口标题栏的命令与装饰状态（锁定 / 最大化 / 全屏图标）。
/// 窗口的 presenter、拖动和锁定操作由所属的 MainWindow 执行。
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly MainWindow _owner;
    private bool _disposed;

    /// <summary>是否处于锁定态；直接读取 <see cref="AppSettings.IsLocked"/>，驱动图标绑定。</summary>
    public bool IsLocked => _owner.Settings.IsLocked;

    // 与 MaximizeGlyph / FullScreenGlyph 保持一致的操作语义：未锁定显示锁定图标，已锁定显示解锁图标。
    public string LockGlyph => IsLocked ? "\uE785" : "\uE72E";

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
            if (!SetProperty(ref _isFullScreen, value)) return;
            OnPropertyChanged(nameof(FullScreenGlyph));
            MinimizeCommand.NotifyCanExecuteChanged();
            ToggleMaximizeCommand.NotifyCanExecuteChanged();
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
        if (_disposed || name is not (nameof(AppSettings.WallpaperEnabled) or nameof(AppSettings.IsLocked))) return;
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(() => OnSettingsChanged(name));
            return;
        }
        if (name == nameof(AppSettings.WallpaperEnabled))
        {
            ToggleFullScreenCommand.NotifyCanExecuteChanged();
            return;
        }
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(LockGlyph));
    }

    internal void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.Settings.Changed -= OnSettingsChanged;
    }

    private bool CanUseWindowControls => !IsFullScreen;

    [RelayCommand(CanExecute = nameof(CanUseWindowControls))]
    private void Minimize() => _owner.MinimizeWindow();

    [RelayCommand(CanExecute = nameof(CanUseWindowControls))]
    private void ToggleMaximize() => _owner.ToggleMaximize();

    [RelayCommand]
    private void CloseWindow() => _owner.RequestClose();

    private bool CanToggleFullScreen() => !_owner.Settings.WallpaperEnabled;

    [RelayCommand(CanExecute = nameof(CanToggleFullScreen))]
    private void ToggleFullScreen() => _owner.ToggleFullScreen();

    [RelayCommand]
    private void ToggleLock() => _owner.ToggleLock();
}
