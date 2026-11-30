using WinExSpectrumTest.Service;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using Windows.UI;

namespace WinExSpectrumTest.Backdrop
{
    public partial class CustomMicaSystemBackdrop : SystemBackdrop
    {
        private MicaController? _micaController;
        private SystemBackdropConfiguration? _backdropConfiguration;
        private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcherQueue;

        private FrameworkElement? _rootElement;
        private bool _isConnected;

        public MicaKind MicaKind { get; set; } = MicaKind.Base;
        public Color TintColor { get; set; } = Color.FromArgb(255, 32, 32, 32);
        public Color FallbackColor { get; set; } = Color.FromArgb(255, 32, 32, 32);
        public float TintOpacity { get; set; } = 0.8f;

        protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
        {
            _isConnected = true;
            _dispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
            // Keep Mica active even while the settings window or another app holds input focus.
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

            _micaController = new MicaController
            {
                Kind = MicaKind,
                TintColor = TintColor,
                TintOpacity = TintOpacity,
                FallbackColor = FallbackColor
            };
            _micaController.SetSystemBackdropConfiguration(_backdropConfiguration);
            _micaController.AddSystemBackdropTarget(connectedTarget);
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

            if (_micaController != null)
            {
                _micaController.RemoveSystemBackdropTarget(disconnectedTarget);
                _micaController.Dispose();
                _micaController = null;
            }

            _backdropConfiguration = null;
        }

        private void Window_Closed(object sender, WindowEventArgs args)
        {
            if (_micaController != null)
            {
                _micaController.Dispose();
                _micaController = null;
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

        private void ApplyMicaProperties()
        {
            if (_micaController == null || _dispatcherQueue == null || !_isConnected) return;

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
                    if (_micaController != null && _isConnected)
                    {
                        _micaController.Kind = MicaKind;
                        _micaController.TintColor = TintColor;
                        _micaController.TintOpacity = TintOpacity;
                        _micaController.FallbackColor = FallbackColor;
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Caught(ex);
                }
            }
        }

        public void UpdateProperties(MicaKind micaKind, float tintOpacity, Color tintColor, Color? fallbackColor = null)
        {
            MicaKind = micaKind;
            TintOpacity = tintOpacity;
            TintColor = tintColor;
            FallbackColor = fallbackColor ?? Color.FromArgb(255, tintColor.R, tintColor.G, tintColor.B);
            ApplyMicaProperties();
        }

        public static bool IsSupported() => MicaController.IsSupported();

        public void UpdateActiveState(bool isActive)
        {
            if (_backdropConfiguration != null)
            {
                _backdropConfiguration.IsInputActive = isActive;
            }
        }
    }
}
