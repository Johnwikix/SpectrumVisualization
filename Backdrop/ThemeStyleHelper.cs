using WinExSpectrumTest.Service;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System;
using System.Diagnostics;
using Windows.UI;
using WinExSpectrumTest.Model;
using WinUIEx;

namespace WinExSpectrumTest.Backdrop
{
    public class ThemeStyleHelper
    {
        public event EventHandler? ThemeChanged;
        public event EventHandler? StyleChanged;
        public event EventHandler? CustomStyleChanged;

        private readonly Window _window;
        private readonly AppWindow _appWindow;
        private readonly AppSettings _settings;

        public ThemeStyleHelper(Window window, AppWindow appWindow, AppSettings settings)
        {
            _window = window;
            _appWindow = appWindow;
            _settings = settings;
        }

        public void SetTransparent()
        {
            try
            {
                _window.SystemBackdrop = null;
                _window.SystemBackdrop = new TransparentTintBackdrop(Colors.Transparent);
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
                var uiColor = Color.FromArgb(255, 32, 32, 32);
                if (_settings.AppTheme == "Default")
                {
                    if (Application.Current.RequestedTheme != ApplicationTheme.Dark)
                    {
                        uiColor = Color.FromArgb(255, 255, 255, 255);
                    }
                }
                else
                {
                    if (_settings.AppTheme == "Light")
                    {
                        uiColor = Color.FromArgb(255, 255, 255, 255);
                    }
                }
                var backdrop = _window.SystemBackdrop as CustomAcrylicSystemBackdrop;
                switch (_settings.AppStyle)
                {
                    case "Acrylic":
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(0.5f, 0.8f, uiColor);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            var acrylic = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 0.5f,
                                LuminosityOpacity = 0.8f,
                                TintColor = uiColor
                            };
                            _window.SystemBackdrop = acrylic;
                        }
                        break;
                    case "TransparentAcrylic":
                        float colorOpacity = 0.4f;
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(0, colorOpacity, uiColor);
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            var customAcrylic = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 0,
                                LuminosityOpacity = 0,
                                TintColor = uiColor
                            };
                            _window.SystemBackdrop = customAcrylic;
                        }
                        break;
                    case "Mica":
                        _window.SystemBackdrop = null;
                        var mica = new CustomMicaSystemBackdrop
                        {
                            MicaKind = MicaKind.Base,
                            TintOpacity = 0.8f,
                            TintColor = uiColor
                        };
                        _window.SystemBackdrop = mica;
                        break;
                    case "TransparentTint":
                        _window.SystemBackdrop = null;
                        _window.SystemBackdrop = new TransparentTintBackdrop(Colors.Transparent);
                        break;
                    case "CustomAcrylicStyle":
                        if (backdrop != null)
                        {
                            backdrop.UpdateProperties(1.0,
                                            _settings.CustomAcrylicOpacity,
                                            Color.FromArgb(_settings.CustomColorAlpha,
                                                _settings.CustomColorRed,
                                                _settings.CustomColorGreen,
                                                _settings.CustomColorBlue));
                        }
                        else
                        {
                            _window.SystemBackdrop = null;
                            var customAcrylic = new CustomAcrylicSystemBackdrop
                            {
                                TintOpacity = 1.0,
                                LuminosityOpacity = _settings.CustomAcrylicOpacity,
                                TintColor = Color.FromArgb(_settings.CustomColorAlpha,
                                                _settings.CustomColorRed,
                                                _settings.CustomColorGreen,
                                                _settings.CustomColorBlue)
                            };
                            _window.SystemBackdrop = customAcrylic;
                        }
                        break;
                    default:
                        _window.SystemBackdrop = null;
                        _window.SystemBackdrop = new CustomAcrylicSystemBackdrop
                        {
                            TintOpacity = 0.5f,
                            LuminosityOpacity = 0.8f,
                            TintColor = uiColor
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
                    backdrop.UpdateProperties(1.0,
                        _settings.CustomAcrylicOpacity,
                        Color.FromArgb(_settings.CustomColorAlpha,
                            _settings.CustomColorRed,
                            _settings.CustomColorGreen,
                            _settings.CustomColorBlue));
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
    }
}
