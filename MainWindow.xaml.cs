using WinExSpectrumTest.Service;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Graphics;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Backdrop;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Rayscape;
using WinExSpectrumTest.Helper;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Rendering;
using WinExSpectrumTest.Services;
using WinRT.Interop;
using WinUIEx;

namespace WinExSpectrumTest
{
    // 基类与 music_player 一致使用 WinUIEx.WindowEx：基类构造阶段即完成 AppWindow
    // 初始化；SetIsShownInSwitchers / ToggleWindowStyle 等 WinUIEx 扩展方法同样可用。
    public sealed partial class MainWindow : WindowEx
    {
        private readonly IntPtr _hwnd;
        private readonly VisualizerWindowManager _windows;
        private readonly ThemeStyleHelper themeStyleHelper;
        private readonly FoliaSystemThemeService _foliaSystemTheme;
        private WallpaperBackdropSurface? _wallpaperBackdrop;
        private bool IsFullScreen;
        private bool _closing;
        private bool _hiddenToTray;
        private bool _canvasInitialized;
        private bool _restoreFullScreenTitleBarExtension;
        private Thickness _restoreFullScreenVisualizerMargin;
        // WindowEx 基类构造中 WindowManager 已订阅 AppWindow 事件，此引用必定非 null：
        // 缓存后全程只用字段。
        private readonly AppWindow _appWindow;
        private bool _dragRegionRegistered;
        private bool _windowLayoutQueued;

        // 锁定态光标轮询（DesktopLyrics 同款两档）：
        // 慢轮询 200ms 做进窗检测与自愈；悬停窗口期间切 50ms 快轮询保证按钮跟手；
        // 光标移到标题栏按钮区上才临时取消穿透供点击，离开立即恢复穿透。
        private const double HoverPollingIntervalMs = 50;
        private const double IdlePollingIntervalMs = 200;
        private const double TitleBarHoverMargin = 6.0;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _hoverTimer;
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _idleTimer;
        private bool _cursorOverPanel;
        private RectInt32? _panelScreenRectCache;

        public ViewModel.SettingViewModel ViewModel { get; }
        internal VisualizerWindowManager WindowsManager => _windows;
        internal AppSettings Settings { get; }
        internal FoliaPlaybackService FoliaPlayback { get; }
        internal HdrStatus HdrStatus { get; } = new();
        internal ReconstructionAvailability Reconstruction { get; } = new();
        internal bool IsWidgetHidden => _hiddenToTray;
        internal bool IsWidgetMinimized => _appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        internal bool CanShowFromTray => !Visible ||
            (_wallpaperHost is null && (!Settings.IsLocked || IsWidgetHidden || IsWidgetMinimized));
        internal event EventHandler? PresentationChanged;
        internal bool NeedsMachiLocation => !IsPaused && Settings.UsePreciseLocation && !_closing && !_hiddenToTray && (_wallpaperHost != null || !IsWidgetMinimized)
            && Settings.VisualEffect == RayscapeGpuEffect.EffectId && FoliaMachi.UsesAstronomicalTime(Settings.FoliaMachiTimeOfDay)
            && Reconstruction.Known && Reconstruction.Status.HardwareRaytracing;

        /// <summary>标题栏命令与图标状态；实现按项目约定回跳本窗口的公共入口。</summary>
        public ViewModel.MainViewModel MainViewModel { get; }

        internal MainWindow(AppSettings settings, VisualizerWindowManager windows, SpectrumAnalyzer analyzer)
        {
            Settings = settings;
            _windows = windows;
            _hwnd = WindowNative.GetWindowHandle(this);
            _appWindow = AppWindow;
            themeStyleHelper = new ThemeStyleHelper(this, _appWindow, settings);
            FoliaPlayback = new FoliaPlaybackService(App.MediaInfoService, settings);
            _foliaSystemTheme = new FoliaSystemThemeService(settings);
            ViewModel = new ViewModel.SettingViewModel(analyzer, this);
            MainViewModel = new ViewModel.MainViewModel(this);
        }

        internal void InitializeWindow(SpectrumAnalyzer analyzer)
        {
            InitializeComponent();
            _appWindow.TitleBar.PreferredTheme = TitleBarTheme.UseDefaultAppMode;
            _appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            _appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
            _wallpaperBackdrop = new WallpaperBackdropSurface(DispatcherQueue);
            MyCanvas.Initialize(Settings, _hwnd, analyzer, FoliaPlayback, HdrStatus, Reconstruction, _wallpaperBackdrop);
            _canvasInitialized = true;
            Settings.Changed += OnSettingsChanged;
            Reconstruction.Changed += RefreshMachiLocation;
            PresentationChanged += OnLocationPresentationChanged;
            MyMainwindow.ActualThemeChanged += MyMainwindow_ActualThemeChanged;
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets/icon.ico");
            if (File.Exists(iconPath))
            {
                _appWindow.SetIcon(iconPath);
            }

            // music_player 同款：保留边框，移除系统标题栏与右上角系统按钮，
            // 由自绘 AppTitleBar（拖动区 + 最小化/最大化/关闭）接管。
            if (_appWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.SetBorderAndTitleBar(true, false);
            }

            _appWindow.Closing += AppWindow_Closing;
            // music_player MainPage.SetTitleBarArea 同款：Loaded/SizeChanged 主动注册拖动区，
            // 只靠 AppWindow.Changed 被动刷新会在首帧 XamlRoot 未就绪时被跳过，导致拖动区缺失。
            MinWidth = 280;
            // VK_OEM_COMMA has no named member in Windows.System.VirtualKey.
            var settingsKey = new KeyboardAccelerator
            {
                Key = (Windows.System.VirtualKey)0xBC,
                Modifiers = Windows.System.VirtualKeyModifiers.Control
            };
            settingsKey.Invoked += OpenSettingsShortcut;
            AppTitleBar.KeyboardAccelerators.Add(settingsKey);
            AppTitleBar.Loaded += AppTitleBar_Loaded;
            LeftButtons.SizeChanged += AppTitleBar_SizeChanged;
            RightButtons.SizeChanged += AppTitleBar_SizeChanged;
            AppTitleBar.SizeChanged += AppTitleBar_SizeChanged;
            // 首次激活时 AppWindow.TitleBar 才保证就绪（SizeChanged 可能早于它），补注册一次
            Activated += MainWindow_Activated;
            SetAppTheme();
        }

        internal void UpdateWindowTitle() => Title = WinExSpectrumTest.ViewModel.SettingViewModel.GetWindowLabel(Settings, _windows);

        internal void ShowInitial(bool activate)
        {
            _appWindow.Changed += AppWindow_Changed;
            _foliaSystemTheme.Start();
            var placement = Settings.MainWindowPlacement;
            bool restoreFullScreen = placement is { IsFullScreen: true };
            _movingWidgetPlacement = restoreFullScreen;
            try
            {
                if (Settings.IsLocked && !Settings.WallpaperEnabled) ApplyLock();
                if (activate && !Settings.WallpaperEnabled && !Settings.IsLocked) Activate();
                else _appWindow.Show(activateWindow: false);

                // The first show can reset the full-screen presenter of a non-activated window.
                if (restoreFullScreen && !Settings.WallpaperEnabled)
                    RestoreWidgetPresenter(placement);
            }
            finally { _movingWidgetPlacement = false; }
            if (Settings.WallpaperEnabled)
                DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, RestoreStartupWallpaper);
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (_closing) return;
            if (args.WindowActivationState != WindowActivationState.Deactivated)
            {
                _windows.MarkActive(this);
                if (IsFullScreen) UpdateSurfaceBackdrop(immediate: true);
            }
            if (_dragRegionRegistered) return;
            try
            {
                UpdateDragRegion();
                UpdateMaximizeGlyph();
            }
            catch (Exception caughtException)
            {
                AppLog.Caught(caughtException);
            }
        }

        private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
        {
            args.Cancel = true;
            if (!_closing) RequestClose();
        }

        /// <summary>Shared close request for the custom title bar and Windows close affordances.</summary>
        internal void RequestClose() => _windows.RequestClose(this);

        internal void ShowSettings() => _windows.ShowSettings(this);

        internal void HideWidget()
        {
            if (_wallpaperHost is not null || _closing || _hiddenToTray) return;
            _hiddenToTray = true;
            StopIdleTimer();
            StopHoverTimer();
            if (Settings.IsLocked)
            {
                AppTitleBar.Opacity = 0;
                _cursorOverPanel = false;
                WindowHelper.SetClickThrough(_hwnd, true);
            }
            this.Hide();
            MyCanvas.SetRenderingSuspended(true);
            PresentationChanged?.Invoke(this, EventArgs.Empty);
        }

        internal void ShowFromActivation()
        {
            if (App.IsExiting || _closing) return;
            ShowWidget(activate: true);
            if (_wallpaperHost is not null || Settings.IsLocked) ShowSettings();
        }

        internal void ShowWidget(bool activate = false)
        {
            if (App.IsExiting || _closing) return;
            bool wasHidden = _hiddenToTray;
            _hiddenToTray = false;
            if (_wallpaperHost is not null)
            {
                if (!Visible)
                {
                    _appWindow.Show(activateWindow: false);
                    MyCanvas.SetRenderingSuspended(false);
                }
                return;
            }

            if (wasHidden) KeepWidgetOnAvailableDisplay();
            bool activateWidget = activate && !Settings.IsLocked;
            if (activateWidget) this.Show();
            else if (!Visible) _appWindow.Show(activateWindow: false);
            if (_appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
                presenter.Restore(activateWindow: activateWidget);
            MyCanvas.SetRenderingSuspended(false);
            if (Settings.IsLocked) StartIdleTimer();
            if (activateWidget) WindowHelper.SetForegroundWindow(this);
            if (wasHidden) PresentationChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnStateChanged(WinUIEx.WindowState state)
        {
            base.OnStateChanged(state);
            if (!_closing) PresentationChanged?.Invoke(this, EventArgs.Empty);
        }

        private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
        {
            if (_closing) return;
            if (args.DidVisibilityChange || args.DidPresenterChange)
                PresentationChanged?.Invoke(this, EventArgs.Empty);
            // 锁定态：z 序变动后被挤出置顶层时幂等重申
            if (Settings.IsLocked && !_changingWallpaper && _wallpaperHost == null && args.DidZOrderChange)
            {
                WindowHelper.EnsureTopmost(_hwnd);
            }
            if (args.DidPositionChange || args.DidSizeChange)
            {
                _panelScreenRectCache = null;
                TrackWidgetPlacement();
                // AppWindow.Changed 在锁定/解锁的样式切换中途同步触发，
                // 此刻改动 XAML/标题栏可能抛出 stowed exception，延迟到 UI 队列执行
                if (!_windowLayoutQueued)
                    _windowLayoutQueued = DispatcherQueue.TryEnqueue(RefreshWindowLayout);
            }
        }

        private void RefreshWindowLayout()
        {
            _windowLayoutQueued = false;
            if (_closing) return;
            try
            {
                UpdateDragRegion();
                UpdateMaximizeGlyph();
                if (IsFullScreen) UpdateSurfaceBackdrop(immediate: true);
            }
            catch (Exception error) { AppLog.Caught(error); }
        }

        // ==== 自绘标题栏 ====

        private void AppTitleBar_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateDragRegion();
            if (Settings.ShowWelcome) DispatcherQueue.TryEnqueue(ShowWelcome);
            else if (!Settings.WallpaperEnabled && !Settings.IsLocked) RevealControls();
            AppTitleBar.Loaded -= AppTitleBar_Loaded;
        }

        private View.WelcomeDialog? _welcome;
        private DispatcherQueueTimer? _revealTimer;

        private async void ShowWelcome()
        {
            if (_closing || App.IsExiting) return;
            try
            {
                if (MyMainwindow.XamlRoot is not { } root) return;
                var dialog = _welcome = new View.WelcomeDialog { XamlRoot = root };
                var result = await dialog.ShowAsync();
                if (_closing || App.IsExiting) return;
                ViewModel.OnlineLyricsEnabled = dialog.UseOnlineLyrics;
                if (result != Microsoft.UI.Xaml.Controls.ContentDialogResult.None)
                {
                    if (dialog.UseDemo) _windows.SetDemo(true);
                    if (dialog.Effect == "folia") ViewModel.FoliaLyricMode = "diorama";
                    if (dialog.Effect == "rayscape") ViewModel.FoliaMachiScene = "cruise";
                    ViewModel.VisualEffect = dialog.Effect;
                    if (result == Microsoft.UI.Xaml.Controls.ContentDialogResult.Secondary) SetWallpaperMode(true);
                }
            }
            catch (Exception error) { AppLog.Caught(error, "Showing first-run scene choices"); }
            finally
            {
                _welcome = null;
                if (!_closing && !App.IsExiting)
                {
                    FoliaPlayback.FinishWelcome();
                    if (!Settings.WallpaperEnabled && !Settings.IsLocked) RevealControls();
                }
            }
        }

        private void RevealControls()
        {
            AppTitleBar.Opacity = 1;
            _revealTimer = DispatcherQueue.CreateTimer();
            _revealTimer.Interval = TimeSpan.FromSeconds(4);
            _revealTimer.IsRepeating = false;
            _revealTimer.Tick += EndReveal;
            _revealTimer.Start();
        }

        private void EndReveal(DispatcherQueueTimer sender, object args)
        {
            sender.Tick -= EndReveal;
            _revealTimer = null;
            if (!_closing && !_titleFocused && !_pointerInTitle && !Settings.IsLocked) AppTitleBar.Opacity = 0;
        }

        private void AppTitleBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateDragRegion();
        }

        private bool _pointerInTitle;
        private bool _titleFocused;

        private void TitleGotFocus(object sender, RoutedEventArgs args)
        {
            _titleFocused = args.OriginalSource is Microsoft.UI.Xaml.Controls.Control { FocusState: FocusState.Keyboard };
            if (!Settings.IsLocked) AppTitleBar.Opacity = 1;
        }

        private void TitleLostFocus(object sender, RoutedEventArgs args)
        {
            _titleFocused = false;
            if (!_pointerInTitle && !Settings.IsLocked) AppTitleBar.Opacity = 0;
        }

        private void ToggleFullShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            ToggleFullScreen();
            args.Handled = true;
        }

        private void ExitFullScreen(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (!IsFullScreen) return;
            ToggleFullScreen();
            args.Handled = true;
        }

        private void OpenSettingsShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            ShowSettings();
            args.Handled = true;
        }

        private void AppTitleBar_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerInTitle = true;
            if (!Settings.IsLocked)
            {
                AppTitleBar.Opacity = 1;
            }
        }

        private void AppTitleBar_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerInTitle = false;
            if (!Settings.IsLocked && !_titleFocused)
            {
                AppTitleBar.Opacity = 0;
            }
        }

        private void PreviousEffectKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            ViewModel.PreviousEffectCommand.Execute(null);
            args.Handled = true;
        }

        private void NextEffectKeyboardAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            ViewModel.NextEffectCommand.Execute(null);
            args.Handled = true;
        }

        // ==== 标题栏命令入口 ====

        public void MinimizeWindow()
        {
            if (_appWindow.Presenter is OverlappedPresenter overlapped)
            {
                overlapped.Minimize();
            }
        }

        public void ToggleMaximize()
        {
            if (_appWindow.Presenter is OverlappedPresenter overlapped)
            {
                if (overlapped.State == OverlappedPresenterState.Maximized)
                {
                    overlapped.Restore();
                }
                else
                {
                    overlapped.Maximize();
                }
            }
            UpdateMaximizeGlyph();
        }

        /// <summary>锁定按钮可切换（DesktopLyrics 同款）：锁定态下悬停放行点击后可直接解锁。</summary>
        public void ToggleLock()
        {
            if (Settings.IsLocked)
            {
                ExitLock();
            }
            else
            {
                ApplyLock();
            }
        }

        public void ToggleFullScreen()
        {
            if (_wallpaperHost != null || Settings.WallpaperEnabled || _changingWallpaper || _closing) return;
            SetFullScreen(!IsFullScreen);
            RememberWindowPlacement();
        }

        private void UpdateMaximizeGlyph() => MainViewModel.IsMaximized =
            _appWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Maximized;

        // Only empty space between the two button groups belongs to the OS.
        private void UpdateDragRegion()
        {
            if (_closing || _changingWallpaper || _wallpaperHost != null || AppTitleBar.ActualWidth <= 0 ||
                Content?.XamlRoot is null || _appWindow.TitleBar is null) return;
            bool compact = AppTitleBar.ActualWidth < 600;
            SceneSwitcher.MinWidth = compact ? 0 : 180;
            SceneLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            MoreButton.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            WallpaperBtn.Visibility = FullScreenBtn.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            MinBtn.Visibility = MaxBtn.Visibility = compact || IsFullScreen ? Visibility.Collapsed : Visibility.Visible;
            double scale = Content.XamlRoot.RasterizationScale;
            int start = (int)Math.Ceiling(LeftButtons.ActualWidth * scale);
            int end = (int)Math.Floor((AppTitleBar.ActualWidth - RightButtons.ActualWidth) * scale);
            if (Settings.IsLocked || IsFullScreen || start >= end)
            {
                _appWindow.TitleBar.SetDragRectangles([]);
                _dragRegionRegistered = false;
                return;
            }
            _appWindow.TitleBar.SetDragRectangles([new RectInt32(start, 0, end - start,
                (int)Math.Floor(AppTitleBar.ActualHeight * scale))]);
            _dragRegionRegistered = true;
        }

        // ==== 锁定 / 解锁 ====

        private bool ShouldLockBorderless =>
            Effects.EffectRegistry.Resolve(Settings.VisualEffect).Host == Effects.EffectHost.Win2D;

        /// <summary>进入锁定态：透明效果去边框，其余保留原生边框 + 点击穿透 + 置顶；按钮组靠光标轮询显隐与放行。</summary>
        public void ApplyLock()
        {
            if (_wallpaperHost != null) return;
            AppTitleBar.Opacity = 0;
            bool borderless = ShouldLockBorderless;
            if (borderless) themeStyleHelper?.SetTransparent();
            _wallpaperBackdrop?.Clear();
            WindowHelper.Enable(this);
            WindowHelper.SetLock(this, true, borderless);
            Settings.IsLocked = true;
            UpdateDragRegion();
            _panelScreenRectCache = null;
            if (!_hiddenToTray) StartIdleTimer();
        }

        /// <summary>退出锁定态：还原边框/穿透/置顶。</summary>
        public void ExitLock()
        {
            StopIdleTimer();
            StopHoverTimer();
            _cursorOverPanel = false;
            bool wasBorderless = WindowHelper.IsBorderlessLocked(_hwnd);
            WindowHelper.SetLock(this, false);
            WindowHelper.Disable(this);
            Settings.IsLocked = false;
            if (wasBorderless) SetAppStyle();
            else UpdateSurfaceBackdrop(immediate: true);
            UpdateDragRegion();
            _panelScreenRectCache = null;
            AppTitleBar.Opacity = 0;
        }

        private bool SyncLockedPresentation()
        {
            if (_closing || !Settings.IsLocked || _wallpaperHost != null || IsFullScreen) return false;
            bool borderless = ShouldLockBorderless;
            if (borderless)
            {
                if (WindowHelper.IsBorderlessLocked(_hwnd)) return false;
                themeStyleHelper.SetTransparent();
                _wallpaperBackdrop?.Clear();
                WindowHelper.SetLockFrame(this, borderless: true);
                UpdateDragRegion();
                _panelScreenRectCache = null;
                return true;
            }
            if (!WindowHelper.IsBorderlessLocked(_hwnd)) return false;
            WindowHelper.SetLockFrame(this, borderless: false);
            SetAppStyle();
            UpdateDragRegion();
            _panelScreenRectCache = null;
            return true;
        }

        private void StartIdleTimer()
        {
            if (_idleTimer == null)
            {
                _idleTimer = DispatcherQueue.CreateTimer();
                _idleTimer.Interval = TimeSpan.FromMilliseconds(IdlePollingIntervalMs);
                _idleTimer.Tick += OnIdleTimerTick;
            }
            _idleTimer.Start();
        }

        private void StopIdleTimer() => _idleTimer?.Stop();

        private void StartHoverTimer()
        {
            if (_hoverTimer == null)
            {
                _hoverTimer = DispatcherQueue.CreateTimer();
                _hoverTimer.Interval = TimeSpan.FromMilliseconds(HoverPollingIntervalMs);
                _hoverTimer.Tick += OnHoverTimerTick;
            }
            _hoverTimer.Start();
        }

        private void StopHoverTimer() => _hoverTimer?.Stop();

        /// <summary>锁定态静默轮询：自愈 + 进窗检测；光标进入窗口即显示按钮组并切快轮询。</summary>
        private void OnIdleTimerTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
        {
            try
            {
                if (!Settings.IsLocked)
                {
                    sender.Stop();
                    return;
                }
                // 自愈：锁定窗不进任务栏，被偶发最小化/隐藏即无恢复入口（表现为可视化消失）
                if (WindowHelper.IsWindowMinimized(this) || !WindowHelper.IsWindowVisible(this))
                {
                    WindowHelper.RestoreOverlay(_hwnd);
                }
                if (WindowHelper.GetCursorPos(out WindowHelper.POINT cursor) && IsCursorOverWindow(cursor))
                {
                    AppTitleBar.Opacity = 1;   // 仅显示按钮组，穿透保持
                    StartHoverTimer();
                }
            }
            catch (Exception caughtException3)
            {
                AppLog.Caught(caughtException3);
                // 定时器回调里的异常会被 XAML stow 成进程崩溃，必须就地吞掉
            }
        }

        private void OnHoverTimerTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
        {
            try
            {
                if (!Settings.IsLocked || !WindowHelper.GetCursorPos(out WindowHelper.POINT cursor) || !IsCursorOverWindow(cursor))
                {
                    // 离开窗口：还原按钮组与穿透，回到慢轮询
                    sender.Stop();
                    _cursorOverPanel = false;
                    AppTitleBar.Opacity = 0;
                    WindowHelper.SetClickThrough(_hwnd, true);
                    return;
                }
                // 光标移到标题栏按钮区 = 临时取消穿透供点击；离开立即恢复穿透
                bool overPanel = IsCursorOverControlPanel(cursor);
                if (overPanel != _cursorOverPanel)
                {
                    _cursorOverPanel = overPanel;
                    WindowHelper.SetClickThrough(_hwnd, !overPanel);
                }
            }
            catch (Exception caughtException4)
            {
                AppLog.Caught(caughtException4);
            }
        }

        private bool IsCursorOverWindow(WindowHelper.POINT cursor)
        {
            PointInt32 pos = _appWindow.Position;
            SizeInt32 size = _appWindow.Size;
            return cursor.X >= pos.X && cursor.X < pos.X + size.Width
                && cursor.Y >= pos.Y && cursor.Y < pos.Y + size.Height;
        }

        /// <summary>光标是否悬停在标题栏按钮区上；屏幕矩形缓存，窗口静止时纯数值比较。</summary>
        private bool IsCursorOverControlPanel(WindowHelper.POINT cursor)
        {
            if (_panelScreenRectCache is { } cached)
            {
                return cursor.X >= cached.X && cursor.X <= cached.X + cached.Width
                    && cursor.Y >= cached.Y && cursor.Y <= cached.Y + cached.Height;
            }
            if (AppTitleBar.ActualWidth <= 0 || Content?.XamlRoot is null) return false;
            double scale = Content.XamlRoot.RasterizationScale;
            Windows.Foundation.Rect bounds = AppTitleBar.TransformToVisual(null)
                .TransformBounds(new Windows.Foundation.Rect(0, 0, AppTitleBar.ActualWidth, AppTitleBar.ActualHeight));
            var origin = new WindowHelper.POINT();
            if (!WindowHelper.ClientToScreen(_hwnd, ref origin)) return false;
            double margin = WindowHelper.IsBorderlessLocked(_hwnd) ? TitleBarHoverMargin : 0;
            int left = origin.X + (int)((bounds.X - margin) * scale);
            int top = origin.Y + (int)((bounds.Y - margin) * scale);
            int right = origin.X + (int)((bounds.X + bounds.Width + margin) * scale);
            int bottom = origin.Y + (int)((bounds.Y + bounds.Height + TitleBarHoverMargin) * scale);
            _panelScreenRectCache = new RectInt32(left, top, right - left, bottom - top);
            return cursor.X >= left && cursor.X <= right && cursor.Y >= top && cursor.Y <= bottom;
        }

        // ==== 其它 ====

        public void ChangeRefreshRate()
        {
            MyCanvas.ChangeRefreshRate();
        }

        public void SetAppStyle()
        {
            if (Settings.IsLocked && ShouldLockBorderless)
            {
                themeStyleHelper.SetTransparent();
                _wallpaperBackdrop?.Clear();
                return;
            }
            themeStyleHelper.SetAppStyle();
            UpdateSurfaceBackdrop(immediate: true);
        }

        public void SetCustomAppStyle()
        {
            if (Settings.IsLocked) return;
            themeStyleHelper.ChangeCustomAcrylicStyle();
            UpdateSurfaceBackdrop(immediate: false);
        }

        public void SetAppTheme()
        {
            SetAppStyle();
            themeStyleHelper.SetAppTheme();
            UpdateSurfaceBackdrop(immediate: true);
        }

        private void OnSettingsChanged(string name)
        {
            if (_closing) return;
            if (name == nameof(AppSettings.VisualEffect))
            {
                if (DispatcherQueue.HasThreadAccess) SyncLockedPresentation();
                else DispatcherQueue.TryEnqueue(() => SyncLockedPresentation());
            }
            if (name is nameof(AppSettings.VisualEffect) or nameof(AppSettings.FoliaMachiTimeOfDay) or nameof(AppSettings.UsePreciseLocation))
            {
                if (DispatcherQueue.HasThreadAccess) RefreshMachiLocation();
                else DispatcherQueue.TryEnqueue(RefreshMachiLocation);
            }
            if (name is nameof(AppSettings.VisualEffect) or nameof(AppSettings.AppStyle) or nameof(AppSettings.AppTheme))
            {
                if (DispatcherQueue.HasThreadAccess) UpdateSurfaceBackdrop(immediate: true);
                else DispatcherQueue.TryEnqueue(() => UpdateSurfaceBackdrop(immediate: true));
            }
        }

        private void RefreshMachiLocation() => _windows.RefreshMachiLocation();

        private void OnLocationPresentationChanged(object? sender, EventArgs args) => RefreshMachiLocation();

        private void MyMainwindow_ActualThemeChanged(FrameworkElement sender, object args) =>
            UpdateSurfaceBackdrop(immediate: true);

        internal void UpdateSurfaceBackdrop(bool immediate)
        {
            if (_wallpaperBackdrop is null) return;
            if (_closing || Settings.IsLocked || (_wallpaperHost is null && !IsFullScreen)
                || !string.Equals(Settings.VisualEffect, Effects.AuroraRingEffect.EffectId, StringComparison.Ordinal)
                || string.Equals(Settings.AppStyle, "TransparentTint", StringComparison.Ordinal))
            {
                _wallpaperBackdrop.Clear();
                return;
            }
            var display = _wallpaperHost is not null ? WallpaperDisplay ?? CurrentDisplay : CurrentDisplay;
            if (display is null)
            {
                _wallpaperBackdrop.Clear();
                return;
            }
            double scale = Content?.XamlRoot?.RasterizationScale ?? 1.0;
            _wallpaperBackdrop.Update(Settings, display.Bounds, (float)scale, immediate);
        }

        /// <summary>Activates a specific effect page by registry id.</summary>
        public void SwitchToEffect(string id)
        {
            MyCanvas.LoadEffect(id);
        }

        private bool _policyPaused;
        private WallpaperOcclusionDetector? _widgetCoverage;
        internal bool IsPaused => MyCanvas.IsSuspended;
        internal void ApplyPolicy(bool paused, bool reduce, bool checkFullscreen)
        {
            if (_closing) return;
            if (!paused && checkFullscreen && !_hiddenToTray && _wallpaperHost is null)
                paused = (_widgetCoverage ??= new(_hwnd)).IsForegroundFullscreen();
            if (_policyPaused && !paused && _wallpaperHost is not null) UpdateWallpaperRendering();
            _policyPaused = paused;
            MyCanvas.ApplyPolicy(paused, reduce);
        }

        internal Task StopRenderingAsync() => _canvasInitialized ? MyCanvas.StopAsync() : FoliaPlayback.StopAsync();

        internal void PrepareToClose()
        {
            _closing = true;
            _revealTimer?.Stop();
            if (_revealTimer is not null) _revealTimer.Tick -= EndReveal;
            try { _welcome?.Hide(); }
            catch (Exception error) { AppLog.Caught(error); }
            StopIdleTimer();
            if (_idleTimer is not null) _idleTimer.Tick -= OnIdleTimerTick;
            StopHoverTimer();
            if (_hoverTimer is not null) _hoverTimer.Tick -= OnHoverTimerTick;
            if (_wallpaperTimer is not null)
            {
                _wallpaperTimer.Stop();
                _wallpaperTimer.Tick -= WallpaperTimer_Tick;
            }
            if (_wallpaperVisibilityTimer is not null)
            {
                _wallpaperVisibilityTimer.Stop();
                _wallpaperVisibilityTimer.Tick -= WallpaperVisibilityTimer_Tick;
            }
        }

        internal void ReleaseWindowResources()
        {
            _appWindow.Closing -= AppWindow_Closing;
            _appWindow.Changed -= AppWindow_Changed;
            Activated -= MainWindow_Activated;
            Settings.Changed -= OnSettingsChanged;
            Reconstruction.Changed -= RefreshMachiLocation;
            PresentationChanged -= OnLocationPresentationChanged;
            if (MyMainwindow is not null) MyMainwindow.ActualThemeChanged -= MyMainwindow_ActualThemeChanged;
            _wallpaperBackdrop?.Dispose();
            _wallpaperBackdrop = null;
            if (AppTitleBar is not null)
            {
                LeftButtons.SizeChanged -= AppTitleBar_SizeChanged;
                RightButtons.SizeChanged -= AppTitleBar_SizeChanged;
                AppTitleBar.Loaded -= AppTitleBar_Loaded;
                AppTitleBar.SizeChanged -= AppTitleBar_SizeChanged;
            }
            WindowHelper.ForgetLockState(_hwnd);
            _wallpaperOcclusion = null;
            WallpaperDisplay = null;

            try { ViewModel.Dispose(); }
            catch (Exception error) { AppLog.Caught(error, "Settings view model shutdown"); }
            try { MainViewModel.Dispose(); }
            catch (Exception error) { AppLog.Caught(error, "Window view model shutdown"); }
            try { _foliaSystemTheme.Dispose(); }
            catch (Exception error) { AppLog.Caught(error, "Folia theme shutdown"); }
            if (_wallpaperHost is not null)
            {
                try { _wallpaperHost.Restore(); }
                finally { _wallpaperHost = null; }
            }
        }

        /// <summary>Cycles to the next/previous effect page.</summary>
        public void SwitchEffect(int direction)
        {
            MyCanvas.SwitchEffect(direction);
        }

        private void SetFullScreen(bool enabled)
        {
            if (enabled == IsFullScreen) return;
            if (enabled)
            {
                _windowedPlacementBeforeFullScreen = CaptureWindowedPlacement();
                _restoreFullScreenTitleBarExtension = ExtendsContentIntoTitleBar;
                _restoreFullScreenVisualizerMargin = VisualizerHost.Margin;
                // Match wallpaper mode: remove both the XAML island's title-bar
                // inset and the widget's margin before filling the screen.
                ExtendsContentIntoTitleBar = false;
                VisualizerHost.Margin = new Thickness(0);
                _appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
            }
            else
            {
                _appWindow.SetPresenter(AppWindowPresenterKind.Default);
                if (_appWindow.Presenter is OverlappedPresenter presenter)
                    presenter.SetBorderAndTitleBar(!WindowHelper.IsBorderlessLocked(_hwnd), false);
                ExtendsContentIntoTitleBar = _restoreFullScreenTitleBarExtension;
                VisualizerHost.Margin = _restoreFullScreenVisualizerMargin;
            }
            IsFullScreen = enabled;
            MainViewModel.IsFullScreen = enabled;
            if (!enabled)
            {
                if (!SyncLockedPresentation()) SetAppStyle();
                UpdateDragRegion();
            }
            else
            {
                UpdateDragRegion();
                UpdateSurfaceBackdrop(immediate: true);
            }
        }
    }
}
