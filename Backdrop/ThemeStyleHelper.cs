using WinExSpectrumTest.Service;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.UI;
using WinExSpectrumTest.Model;
using WinRT.Interop;
using WinUIEx;

namespace WinExSpectrumTest.Backdrop
{
    public class ThemeStyleHelper
    {
        public event EventHandler? ThemeChanged;
        public event EventHandler? StyleChanged;
        public event EventHandler? CustomStyleChanged;

        private const uint DwmBbEnable = 0x00000001;

        private readonly Window _window;
        private readonly AppWindow _appWindow;
        private readonly AppSettings _settings;
        private readonly IntPtr _hwnd;
        private bool _hadTransparentBackdrop;

        public ThemeStyleHelper(Window window, AppWindow appWindow, AppSettings settings)
        {
            _window = window;
            _appWindow = appWindow;
            _settings = settings;
            _hwnd = WindowNative.GetWindowHandle(window);
        }

        public void SetTransparent()
        {
            try
            {
                _window.SystemBackdrop = null;
                _window.SystemBackdrop = new TransparentTintBackdrop(Colors.Transparent);
                _hadTransparentBackdrop = true;
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex);
                Debug.WriteLine($"SetTransparentTitleBar error: {ex.Message}");
            }
        }

        public void SetAppStyle()
        {
            try
            {
                Color uiColor = ResolveUiColor();
                Color fallbackColor = ResolveFallbackColor(uiColor);
                bool leavingTransparent = _hadTransparentBackdrop || _window.SystemBackdrop is TransparentTintBackdrop;

                if (_settings.AppStyle == "TransparentTint")
                {
                    _window.SystemBackdrop = null;
                    _window.SystemBackdrop = new TransparentTintBackdrop(Colors.Transparent);
                    _hadTransparentBackdrop = true;
                    StyleChanged?.Invoke(this, EventArgs.Empty);
                    return;
                }

                // WinUIEx.TransparentTintBackdrop enables DwmEnableBlurBehindWindow with an empty region
                // and never disables it on disconnect. Detach it and clear DWM blur-behind before attaching
                // Acrylic or Mica so the HWND does not stay permanently transparent.
                if (leavingTransparent)
                {
                    _window.SystemBackdrop = null;
                    ResetTransparentBlurBehind();
                    _hadTransparentBackdrop = false;
                }

                var backdrop = _window.SystemBackdrop as CustomAcrylicSystemBackdrop;
                switch (_settings.AppStyle)
                {
                    case "Acrylic":
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(0.5f, 0.8f, uiColor, fallbackColor);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            _window.SystemBackdrop = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 0.5f,
                                LuminosityOpacity = 0.8f,
                                TintColor = uiColor,
                                FallbackColor = fallbackColor
                            };
                        }
                        break;
                    case "TransparentAcrylic":
                        const float transparentAcrylicLuminosity = 0.2f;
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(0f, transparentAcrylicLuminosity, uiColor, fallbackColor);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            _window.SystemBackdrop = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 0f,
                                LuminosityOpacity = transparentAcrylicLuminosity,
                                TintColor = uiColor,
                                FallbackColor = fallbackColor
                            };
                        }
                        break;
                    case "Mica":
                        if (_window.SystemBackdrop is CustomMicaSystemBackdrop existingMica)
                        {
                            existingMica.UpdateProperties(MicaKind.Base, 0.8f, uiColor, fallbackColor);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            _window.SystemBackdrop = new CustomMicaSystemBackdrop
                            {
                                MicaKind = MicaKind.Base,
                                TintOpacity = 0.8f,
                                TintColor = uiColor,
                                FallbackColor = fallbackColor
                            };
                        }
                        break;
                    case "CustomAcrylicStyle":
                        Color customTint = Color.FromArgb(
                            _settings.CustomColorAlpha,
                            _settings.CustomColorRed,
                            _settings.CustomColorGreen,
                            _settings.CustomColorBlue);
                        Color customFallback = Color.FromArgb(255, customTint.R, customTint.G, customTint.B);
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(1.0, _settings.CustomAcrylicOpacity, customTint, customFallback);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            _window.SystemBackdrop = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 1.0,
                                LuminosityOpacity = _settings.CustomAcrylicOpacity,
                                TintColor = customTint,
                                FallbackColor = customFallback
                            };
                        }
                        break;
                    default:
                        _window.SystemBackdrop = null;
                        _window.SystemBackdrop = new CustomAcrylicSystemBackdrop
                        {
                            TintOpacity = 0.5f,
                            LuminosityOpacity = 0.8f,
                            TintColor = uiColor,
                            FallbackColor = fallbackColor
                        };
                        break;
                }
                StyleChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex);
                Debug.WriteLine($"SetAppStyle error: {ex.Message}");
            }
        }

        public void ChangeCustomAcrylicStyle()
        {
            if (_settings.AppStyle == "CustomAcrylicStyle")
            {
                if (_window.SystemBackdrop is CustomAcrylicSystemBackdrop backdrop)
                {
                    Color customTint = Color.FromArgb(
                        _settings.CustomColorAlpha,
                        _settings.CustomColorRed,
                        _settings.CustomColorGreen,
                        _settings.CustomColorBlue);
                    backdrop.UpdateProperties(
                        1.0,
                        _settings.CustomAcrylicOpacity,
                        customTint,
                        Color.FromArgb(255, customTint.R, customTint.G, customTint.B));
                    CustomStyleChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public void IsBackdropActive(bool IsActive)
        {
            try
            {
                if (_window.SystemBackdrop is CustomAcrylicSystemBackdrop Acrylicbackdrop)
                {
                    Acrylicbackdrop.UpdateActiveState(IsActive);
                }
                else if (_window.SystemBackdrop is CustomMicaSystemBackdrop Micabackdrop)
                {
                    Micabackdrop.UpdateActiveState(IsActive);
                }
            }
            catch (Exception caughtException)
            {
                AppLog.Caught(caughtException);
            }
        }

        public void SetAppTheme()
        {
            try
            {
                AppWindowTitleBar titleBar = _appWindow.TitleBar;
                if (_window.Content is FrameworkElement rootElement)
                {
                    switch (_settings.AppTheme)
                    {
                        case "Default":
                            titleBar.ButtonForegroundColor = null;
                            titleBar.ButtonHoverForegroundColor = null;
                            titleBar.ButtonPressedForegroundColor = null;
                            titleBar.ButtonHoverBackgroundColor = null;
                            titleBar.ButtonPressedBackgroundColor = null;
                            rootElement.RequestedTheme = ElementTheme.Default;
                            _settings.elementTheme = ElementTheme.Default;
                            break;
                        case "Dark":
                            rootElement.RequestedTheme = ElementTheme.Dark;
                            _settings.elementTheme = ElementTheme.Dark;
                            titleBar.ButtonForegroundColor = Colors.White;
                            titleBar.ButtonHoverForegroundColor = Colors.White;
                            titleBar.ButtonPressedForegroundColor = Colors.White;
                            titleBar.ButtonHoverBackgroundColor = Color.FromArgb(255, 50, 50, 50);
                            titleBar.ButtonPressedBackgroundColor = Color.FromArgb(255, 80, 80, 80);
                            break;
                        case "Light":
                            rootElement.RequestedTheme = ElementTheme.Light;
                            _settings.elementTheme = ElementTheme.Light;
                            titleBar.ButtonForegroundColor = Colors.Black;
                            titleBar.ButtonHoverForegroundColor = Colors.Black;
                            titleBar.ButtonPressedForegroundColor = Colors.Black;
                            titleBar.ButtonHoverBackgroundColor = Color.FromArgb(255, 220, 220, 220);
                            titleBar.ButtonPressedBackgroundColor = Color.FromArgb(255, 190, 190, 190);
                            break;
                        default:
                            titleBar.ButtonForegroundColor = null;
                            titleBar.ButtonHoverForegroundColor = null;
                            titleBar.ButtonPressedForegroundColor = null;
                            titleBar.ButtonHoverBackgroundColor = null;
                            titleBar.ButtonPressedBackgroundColor = null;
                            rootElement.RequestedTheme = ElementTheme.Default;
                            _settings.elementTheme = ElementTheme.Default;
                            break;
                    }
                    ThemeChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex);
                Debug.WriteLine($"SetAppTheme error: {ex.Message}");
            }
        }

        private Color ResolveUiColor()
        {
            bool isLight = _settings.AppTheme == "Light"
                || (_settings.AppTheme == "Default" && Application.Current.RequestedTheme != ApplicationTheme.Dark);
            return isLight ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 32, 32, 32);
        }

        private static Color ResolveFallbackColor(Color uiColor) =>
            uiColor.R >= 128 ? Color.FromArgb(255, 243, 243, 243) : Color.FromArgb(255, 32, 32, 32);

        private void ResetTransparentBlurBehind()
        {
            if (_hwnd == IntPtr.Zero) return;
            var blurBehind = new DwmBlurBehind
            {
                dwFlags = DwmBbEnable,
                fEnable = false,
                hRgnBlur = IntPtr.Zero,
                fTransitionOnMaximized = false
            };
            _ = DwmEnableBlurBehindWindow(_hwnd, ref blurBehind);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DwmBlurBehind
        {
            public uint dwFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fEnable;
            public IntPtr hRgnBlur;
            [MarshalAs(UnmanagedType.Bool)] public bool fTransitionOnMaximized;
        }

        [DllImport("dwmapi.dll", ExactSpelling = true)]
        private static extern int DwmEnableBlurBehindWindow(IntPtr hWnd, ref DwmBlurBehind pBlurBehind);
    }
}
