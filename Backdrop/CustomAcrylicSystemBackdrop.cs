using WinExSpectrumTest.Service;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using Windows.UI;

namespace WinExSpectrumTest.Backdrop
{
    public partial class CustomAcrylicSystemBackdrop : SystemBackdrop
    {
        private DesktopAcrylicController? _acrylicController;
        private SystemBackdropConfiguration? _backdropConfiguration;
        private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcherQueue;

        private FrameworkElement? _rootElement;
        private bool _isConnected;

        public double TintOpacity { get; set; } = 0.8;
        public double LuminosityOpacity { get; set; } = 0.7;
        public Color TintColor { get; set; } = Color.FromArgb(255, 32, 32, 32);
        public Color FallbackColor { get; set; } = Color.FromArgb(255, 32, 32, 32);

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
        {
            _isConnected = true;
            _dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            // Keep Acrylic live even while the settings window or another app holds input focus.
            _backdropConfiguration = new SystemBackdropConfiguration { IsInputActive = true };

            _rootElement = xamlRoot.Content as FrameworkElement;
            if (_rootElement != null)
            {
                SetConfigurationSourceTheme(_rootElement);
                _rootElement.ActualThemeChanged += RootElement_ActualThemeChanged;
            }

            if (connectedTarget is Window window)
            {
                window.Closed += Window_Closed;
            }

            _acrylicController = new DesktopAcrylicController
            {
                TintColor = TintColor,
                TintOpacity = (float)TintOpacity,
                LuminosityOpacity = (float)LuminosityOpacity,
                FallbackColor = FallbackColor
            };
            _acrylicController.SetSystemBackdropConfiguration(_backdropConfiguration);
            _acrylicController.AddSystemBackdropTarget(connectedTarget);
        }

        private void RootElement_ActualThemeChanged(FrameworkElement sender, object args)
        {
            if (_isConnected)
            {
                SetConfigurationSourceTheme(sender);
            }
        }

        protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
        {
            _isConnected = false;

            if (_rootElement != null)
            {
                _rootElement.ActualThemeChanged -= RootElement_ActualThemeChanged;
                _rootElement = null;
            }

            if (disconnectedTarget is Window window)
            {
                window.Closed -= Window_Closed;
            }

            if (_acrylicController != null)
            {
                _acrylicController.RemoveSystemBackdropTarget(disconnectedTarget);
                _acrylicController.Dispose();
                _acrylicController = null;
            }

            _backdropConfiguration = null;
        }

        private void Window_Closed(object sender, WindowEventArgs args)
        {
            if (_acrylicController != null)
            {
                _acrylicController.Dispose();
                _acrylicController = null;
            }
            _backdropConfiguration = null;
        }

        private void SetConfigurationSourceTheme(FrameworkElement element)
        {
            if (_backdropConfiguration == null) return;
            _backdropConfiguration.Theme = element.ActualTheme switch
            {
                ElementTheme.Dark => SystemBackdropTheme.Dark,
                ElementTheme.Light => SystemBackdropTheme.Light,
                _ => SystemBackdropTheme.Default
            };
        }

        private void ApplyAcrylicProperties()
        {
            if (_acrylicController == null || _dispatcherQueue == null || !_isConnected) return;

            if (_dispatcherQueue.HasThreadAccess)
            {
                ApplyNow();
                return;
            }
            _dispatcherQueue.TryEnqueue(ApplyNow);

            void ApplyNow()
            {
                try
                {
                    if (_acrylicController != null && _isConnected)
                    {
                        _acrylicController.TintColor = TintColor;
                        _acrylicController.TintOpacity = (float)TintOpacity;
                        _acrylicController.LuminosityOpacity = (float)LuminosityOpacity;
                        _acrylicController.FallbackColor = FallbackColor;
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Caught(ex);
                }
            }
        }

        public void UpdateProperties(double tintOpacity, double luminosityOpacity, Color tintColor, Color? fallbackColor = null)
        {
            TintOpacity = tintOpacity;
            LuminosityOpacity = luminosityOpacity;
            TintColor = tintColor;
            FallbackColor = fallbackColor ?? Color.FromArgb(255, tintColor.R, tintColor.G, tintColor.B);
            ApplyAcrylicProperties();
        }

        public void UpdateActiveState(bool isActive)
        {
            if (_backdropConfiguration != null)
            {
                _backdropConfiguration.IsInputActive = isActive;
            }
        }
    }
}
