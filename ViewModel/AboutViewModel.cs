using System;
using CommunityToolkit.Mvvm.ComponentModel;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.ApplicationModel.DataTransfer;
using Windows.Services.Store;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Windows.ApplicationModel;
using Windows.System;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.ViewModel;

internal sealed partial class AboutViewModel : ObservableObject, IDisposable
{
    private const string ProductId = "9PL2DSHJ79W7";
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly ResourceLoader _resources = new();
    private readonly VisualizerWindowManager _windows;
    private readonly nint _hwnd;
    private StoreContext? _context;
    private bool _disposed, _busy, _owned, _refreshAgain, _purchaseConfirmed, _checked;
    private string _license = "", _feedback = "";

    internal AboutViewModel(VisualizerWindowManager windows, nint hwnd)
    {
        _windows = windows;
        _hwnd = hwnd;
    }

    public string LicenseText { get => _license; private set => SetProperty(ref _license, value); }
    public string Feedback { get => _feedback; private set => SetProperty(ref _feedback, value); }
    public bool ShowPurchase => _checked && !_owned && !_purchaseConfirmed && Idle;
    public bool Idle => !_busy && !_disposed;

    private StoreContext Context()
    {
        if (_context != null) return _context;
        var context = StoreContext.GetDefault();
        WinRT.Interop.InitializeWithWindow.Initialize(context, _hwnd);
        context.OfflineLicensesChanged += LicenseChanged;
        return _context = context;
    }

    private void LicenseChanged(StoreContext sender, object args) =>
        _dispatcher.TryEnqueue(() => _ = RefreshAsync());

    private void SetBusy(bool value)
    {
        _busy = value;
        OnPropertyChanged(nameof(Idle));
        OnPropertyChanged(nameof(ShowPurchase));
    }

    // Store notifications can arrive during the purchase dialog or a cached license read.
    [RelayCommand]
    internal async Task RefreshAsync()
    {
        if (_disposed) return;
        if (_busy)
        {
            _refreshAgain = true;
            return;
        }
        SetBusy(true);
        try
        {
            do
            {
                _refreshAgain = false;
                LicenseText = _resources.GetString("LicenseChecking");
                var license = await Context().GetAppLicenseAsync();
                if (_disposed) return;
                _owned = license.IsActive && !license.IsTrial;
                if (_owned) _purchaseConfirmed = false;
                LicenseText = _resources.GetString(_owned ? "LicenseOwned" :
                    _purchaseConfirmed ? "PurchaseComplete" : "LicenseTrial");
            } while (_refreshAgain);
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Checking Store license");
            if (!_disposed) LicenseText = _resources.GetString(_owned ? "LicenseOwned" : "LicenseUnknown");
        }
        finally
        {
            _checked = true;
            SetBusy(false);
        }
    }

    [RelayCommand]
    private async Task PurchaseAsync()
    {
        if (!ShowPurchase || _disposed) return;
        SetBusy(true);
        Feedback = "";
        try
        {
            var context = Context();
            var product = await context.GetStoreProductForCurrentAppAsync();
            if (_disposed) return;
            if (product.Product?.StoreId is not { Length: > 0 } id ||
                !string.Equals(id, ProductId, StringComparison.OrdinalIgnoreCase))
            {
                await OpenListingAsync();
                return;
            }
            var result = await context.RequestPurchaseAsync(id);
            if (_disposed) return;
            switch (result.Status)
            {
                case StorePurchaseStatus.Succeeded:
                case StorePurchaseStatus.AlreadyPurchased:
                    _purchaseConfirmed = true;
                    break;
                case StorePurchaseStatus.NotPurchased:
                    Feedback = _resources.GetString("PurchaseCancelled");
                    break;
                default:
                    Feedback = _resources.GetString("PurchaseFailed");
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            if (!_disposed) Feedback = _resources.GetString("PurchaseCancelled");
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Requesting Store purchase");
            if (!_disposed) await OpenListingAsync();
        }
        finally
        {
            SetBusy(false);
            if (!_disposed) await RefreshAsync();
        }
    }

    private async Task OpenListingAsync()
    {
        try
        {
            if (await Launcher.LaunchUriAsync(new Uri($"ms-windows-store://pdp/?ProductId={ProductId}"),
                new LauncherOptions { FallbackUri = new Uri($"https://apps.microsoft.com/detail/{ProductId}") })) return;
        }
        catch (Exception error) { AppLog.Caught(error, "Opening Store listing"); }
        if (!_disposed) Feedback = _resources.GetString("PurchaseFailed");
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        try
        {
            var text = new System.Text.StringBuilder($"LightRhymes {AppVersion} / {Environment.OSVersion} / x64");
            foreach (var window in _windows.OpenWindows)
            {
                var vm = window.ViewModel;
                text.AppendLine().Append($"{vm.ActiveSceneName} | {vm.HdrStatusText} | {vm.GpuReconstructionStatus} | {vm.SampleRate} Hz");
            }
            var data = new DataPackage();
            data.SetText(text.ToString());
            Clipboard.SetContent(data);
            Feedback = _resources.GetString("DiagnosticsCopied");
        }
        catch (Exception error)
        {
            AppLog.Caught(error);
            Feedback = _resources.GetString("DiagnosticsFailed");
        }
    }

    public void Dispose()
    {
        _disposed = true;
        try { if (_context is not null) _context.OfflineLicensesChanged -= LicenseChanged; }
        catch (Exception error) { AppLog.Caught(error, "Unsubscribing Store license changes"); }
        _context = null;
    }

    public string CopyrightNotice => $"© {DateTime.Now.Year} Sennpai Studio";

    public string AppVersion { get; } = GetAppVersion();

    private static string GetAppVersion()
    {
        try
        {
            PackageVersion version = Package.Current.Id.Version;
            return $"{version.Major}.{version.Minor}.{version.Build}.{version.Revision}";
        }
        catch (Exception error)
        {
            AppLog.Caught(error);
        }

        if (Environment.ProcessPath is { } path)
        {
            FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
            return $"{version.FileMajorPart}.{version.FileMinorPart}.{version.FileBuildPart}.{version.FilePrivatePart}";
        }

        return typeof(AboutViewModel).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
    }

    [RelayCommand]
    private async Task OpenOriginalSoundAsync()
    {
        try
        {
            if (await Launcher.LaunchUriAsync(new Uri("originalsoundhqplayer:"), new LauncherOptions
            {
                FallbackUri = new Uri("ms-windows-store://pdp/?ProductId=9NFW1RPPT999")
            })) return;
        }
        catch (Exception error) { AppLog.Caught(error, "Opening Sincerus"); }
        if (!_disposed) Feedback = _resources.GetString("ActionRetry");
    }
}
