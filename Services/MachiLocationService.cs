using System;
using System.Threading;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Windows.Devices.Geolocation;
using Windows.Security.Authorization.AppCapabilityAccess;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Services;

/// <summary>定位请求由窗口管理器在 UI 线程管理，渲染线程只读取内存中的坐标。</summary>
internal sealed class MachiLocationService
{
    private const long RefreshMilliseconds = 30 * 60 * 1000, RetryMilliseconds = 5 * 60 * 1000;
    private static readonly TimeSpan MaximumPositionAge = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PositionTimeout = TimeSpan.FromSeconds(8);

    internal static MachiLocationService Shared { get; } = new();

    private sealed record Position(MachiObserver Observer);

    private Position? _position;
    private Task _request = Task.CompletedTask;
    private CancellationTokenSource? _cancellation;
    private bool _accessAllowed, _running, _refreshRequested;
    private long _nextAttempt, _nextBackgroundAccessCheck;

    private MachiLocationService() { }

    internal MachiObserver? Current => Volatile.Read(ref _position)?.Observer;
    internal event Action? PositionChanged;

    private void PublishPosition(MachiObserver? observer)
    {
        if (Current == observer) return;
        Volatile.Write(ref _position, observer is { } position ? new(position) : null);
        PositionChanged?.Invoke();
    }

    internal void Refresh()
    {
        _refreshRequested = true;
        if (_running) return;
        _running = true;
        _request = RunRequestsAsync();
    }

    private async Task RunRequestsAsync()
    {
        try
        {
            while (_refreshRequested)
            {
                _refreshRequested = false;
                long now = Environment.TickCount64;
                if (now < _nextAttempt) return;
                // Windows 要求新的权限请求来自前台 UI 线程，纯壁纸启动只查询已有授权。
                bool requestConsent = !_accessAllowed && IsInForeground();
                if (!_accessAllowed && !requestConsent)
                {
                    if (now < _nextBackgroundAccessCheck) return;
                    _nextBackgroundAccessCheck = now + RetryMilliseconds;
                }
                _cancellation?.Dispose();
                _cancellation = new();
                await RefreshAsync(requestConsent, _cancellation.Token);
            }
        }
        finally { _running = false; }
    }

    private async Task RefreshAsync(bool requestConsent, CancellationToken token)
    {
        long delay = RetryMilliseconds;
        try
        {
            if (!_accessAllowed)
            {
                bool allowed = requestConsent
                    ? await Geolocator.RequestAccessAsync().AsTask(token) == GeolocationAccessStatus.Allowed
                    : await Task.Run(HasExistingConsent, token);
                token.ThrowIfCancellationRequested();
                _accessAllowed = allowed;
                if (!allowed)
                {
                    // 后台只能检查已有授权。进入前台后可以立即走系统权限请求。
                    if (!requestConsent) delay = 0;
                    return;
                }
            }

            var locator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
            var fix = await locator.GetGeopositionAsync(MaximumPositionAge, PositionTimeout).AsTask(token);
            token.ThrowIfCancellationRequested();
            var point = fix.Coordinate.Point.Position;
            if (point.Latitude is >= -90 and <= 90 && point.Longitude is >= -180 and <= 180)
            {
                PublishPosition(new MachiObserver(point.Latitude, point.Longitude));
                delay = RefreshMilliseconds;
                return;
            }
            PublishPosition(null);
        }
        catch (Exception error)
        {
            if (token.IsCancellationRequested) return;
            PublishPosition(null);
            if (error is UnauthorizedAccessException || error.HResult == unchecked((int)0x80070005))
                _accessAllowed = false;
            AppLog.Info($"Rayscape location unavailable (0x{error.HResult:X8}).");
        }
        finally
        {
            if (!token.IsCancellationRequested) _nextAttempt = Environment.TickCount64 + delay;
        }
    }

    internal void Pause()
    {
        _refreshRequested = false;
        _cancellation?.Cancel();
        _nextAttempt = 0;
        _nextBackgroundAccessCheck = 0;
        PublishPosition(null);
    }

    internal async Task StopAsync()
    {
        Pause();
        await _request;
        _cancellation?.Dispose();
        _cancellation = null;
    }

    private static bool HasExistingConsent()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362)) return false;
        try { return AppCapability.Create("location").CheckAccess() == AppCapabilityAccessStatus.Allowed; }
        catch (Exception) { return false; } // 某些桌面或未打包运行环境不支持此权限查询。
    }

    private static bool IsInForeground()
    {
        User32.GetWindowThreadProcessId(User32.GetForegroundWindow(), out uint processId);
        return processId == (uint)Environment.ProcessId;
    }
}
