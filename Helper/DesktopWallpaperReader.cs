using System;
using System.IO;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.UI;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Helper;

internal enum DesktopWallpaperPosition
{
    Center = 0,
    Tile = 1,
    Stretch = 2,
    Fit = 3,
    Fill = 4,
    Span = 5
}

internal readonly record struct DesktopWallpaperSnapshot(
    string? ImagePath,
    long LastWriteTicks,
    long FileLength,
    Color BackgroundColor,
    DesktopWallpaperPosition Position,
    RectInt32 MonitorBounds,
    RectInt32 VirtualBounds);

/// <summary>
/// Read-only NativeAOT-safe reader for the active Windows desktop wallpaper on a specific monitor.
/// Uses raw COM vtable calls against IDesktopWallpaper with SystemParametersInfo fallback.
/// </summary>
internal static unsafe class DesktopWallpaperReader
{
    private static readonly Guid ClsidDesktopWallpaper = new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
    private static readonly Guid IidDesktopWallpaper = new("B92B56A9-8B55-4E14-9A89-0199BBB6F93B");
    private const uint ClsCtxAll = 0x17;
    private const uint CoInitApartmentThreaded = 0x2;
    private const uint CoInitDisableOle1Dde = 0x4;
    private const int RpcEChangedMode = unchecked((int)0x80010106);
    private const uint SpiGetDeskWallpaper = 0x0073;
    private const int ColorDesktop = 1;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;

    internal static DesktopWallpaperSnapshot ReadForMonitor(RectInt32 monitorBounds)
    {
        var virtualBounds = new RectInt32(
            GetSystemMetrics(SmXVirtualScreen),
            GetSystemMetrics(SmYVirtualScreen),
            Math.Max(1, GetSystemMetrics(SmCxVirtualScreen)),
            Math.Max(1, GetSystemMetrics(SmCyVirtualScreen)));

        string? imagePath = null;
        Color background = FromColorRef(GetSysColor(ColorDesktop));
        var position = DesktopWallpaperPosition.Fill;

        if (TryReadViaCom(monitorBounds, out string? comPath, out Color comBg, out DesktopWallpaperPosition comPos))
        {
            imagePath = comPath;
            background = comBg;
            position = comPos;
        }
        else
        {
            imagePath = ReadFallbackPath();
        }

        imagePath = ResolveReadablePath(imagePath);
        long writeTicks = 0;
        long length = 0;
        if (imagePath != null)
        {
            try
            {
                var info = new FileInfo(imagePath);
                if (info.Exists)
                {
                    writeTicks = info.LastWriteTimeUtc.Ticks;
                    length = info.Length;
                }
                else
                {
                    imagePath = null;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppLog.Caught(ex);
                imagePath = null;
            }
        }

        return new DesktopWallpaperSnapshot(imagePath, writeTicks, length, background, position, monitorBounds, virtualBounds);
    }

    private static bool TryReadViaCom(RectInt32 monitorBounds, out string? imagePath, out Color background, out DesktopWallpaperPosition position)
    {
        imagePath = null;
        background = FromColorRef(GetSysColor(ColorDesktop));
        position = DesktopWallpaperPosition.Fill;

        int initHr = CoInitializeEx(0, CoInitApartmentThreaded | CoInitDisableOle1Dde);
        bool shouldUninit = initHr is 0 or 1; // S_OK or S_FALSE
        if (initHr < 0 && initHr != RpcEChangedMode)
            return false;

        nint unk = 0;
        try
        {
            Guid clsid = ClsidDesktopWallpaper;
            Guid iid = IidDesktopWallpaper;
            if (CoCreateInstance(&clsid, 0, ClsCtxAll, &iid, &unk) < 0 || unk == 0)
                return false;

            nint* vtbl = *(nint**)unk;
            var getWallpaper = (delegate* unmanaged[Stdcall]<nint, char*, char**, int>)vtbl[4];
            var getMonitorAt = (delegate* unmanaged[Stdcall]<nint, uint, char**, int>)vtbl[5];
            var getMonitorCount = (delegate* unmanaged[Stdcall]<nint, uint*, int>)vtbl[6];
            var getMonitorRect = (delegate* unmanaged[Stdcall]<nint, char*, NativeRect*, int>)vtbl[7];
            var getBackgroundColor = (delegate* unmanaged[Stdcall]<nint, uint*, int>)vtbl[9];
            var getPosition = (delegate* unmanaged[Stdcall]<nint, int*, int>)vtbl[11];

            uint colorRef = 0;
            if (getBackgroundColor(unk, &colorRef) >= 0)
                background = FromColorRef(colorRef);

            int posValue = (int)DesktopWallpaperPosition.Fill;
            if (getPosition(unk, &posValue) >= 0 && posValue is >= 0 and <= 5)
                position = (DesktopWallpaperPosition)posValue;

            uint count = 0;
            string? matchedPath = null;
            if (getMonitorCount(unk, &count) >= 0 && count > 0)
            {
                long bestOverlap = -1;
                for (uint i = 0; i < count; i++)
                {
                    char* monitorId = null;
                    if (getMonitorAt(unk, i, &monitorId) < 0 || monitorId == null)
                        continue;
                    try
                    {
                        NativeRect rect = default;
                        if (getMonitorRect(unk, monitorId, &rect) < 0)
                            continue;
                        long overlap = OverlapArea(monitorBounds, rect);
                        if (overlap <= bestOverlap)
                            continue;

                        char* pathPtr = null;
                        int hr = getWallpaper(unk, monitorId, &pathPtr);
                        try
                        {
                            if (hr >= 0 && pathPtr != null)
                            {
                                bestOverlap = overlap;
                                matchedPath = Marshal.PtrToStringUni((nint)pathPtr);
                            }
                            else if (hr == 1 /* S_FALSE: solid color on this monitor */)
                            {
                                bestOverlap = overlap;
                                matchedPath = "";
                            }
                        }
                        finally
                        {
                            if (pathPtr != null) Marshal.FreeCoTaskMem((nint)pathPtr);
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem((nint)monitorId);
                    }
                }
            }

            if (matchedPath is null)
            {
                char* pathPtr = null;
                int hr = getWallpaper(unk, null, &pathPtr);
                try
                {
                    if (hr >= 0 && pathPtr != null)
                        matchedPath = Marshal.PtrToStringUni((nint)pathPtr);
                }
                finally
                {
                    if (pathPtr != null) Marshal.FreeCoTaskMem((nint)pathPtr);
                }
            }

            imagePath = string.IsNullOrWhiteSpace(matchedPath) ? null : matchedPath;
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Caught(ex, "IDesktopWallpaper query failed.");
            return false;
        }
        finally
        {
            if (unk != 0)
            {
                nint* vtbl = *(nint**)unk;
                ((delegate* unmanaged[Stdcall]<nint, uint>)vtbl[2])(unk);
            }
            if (shouldUninit) CoUninitialize();
        }
    }

    private static string? ReadFallbackPath()
    {
        char* buffer = stackalloc char[1024];
        if (SystemParametersInfoW(SpiGetDeskWallpaper, 1024, buffer, 0) == 0)
            return null;
        string path = new(buffer);
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static string? ResolveReadablePath(string? candidate)
    {
        if (!string.IsNullOrWhiteSpace(candidate))
        {
            try { if (File.Exists(candidate)) return candidate; }
            catch (Exception ex) { AppLog.Caught(ex); }
        }
        // Windows keeps the active decoded wallpaper here even when the original source file moved or is Spotlight.
        if (candidate is not null)
        {
            try
            {
                string transcoded = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                if (File.Exists(transcoded)) return transcoded;
            }
            catch (Exception ex) { AppLog.Caught(ex); }
        }
        return null;
    }

    private static long OverlapArea(RectInt32 target, NativeRect candidate)
    {
        int left = Math.Max(target.X, candidate.Left);
        int top = Math.Max(target.Y, candidate.Top);
        int right = Math.Min(target.X + target.Width, candidate.Right);
        int bottom = Math.Min(target.Y + target.Height, candidate.Bottom);
        return right > left && bottom > top ? (long)(right - left) * (bottom - top) : 0;
    }

    private static Color FromColorRef(uint colorRef) => Color.FromArgb(
        255,
        (byte)(colorRef & 0xFF),
        (byte)((colorRef >> 8) & 0xFF),
        (byte)((colorRef >> 16) & 0xFF));

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoInitializeEx(nint reserved, uint coInit);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(Guid* rclsid, nint pUnkOuter, uint dwClsContext, Guid* riid, nint* ppv);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SystemParametersInfoW(uint uiAction, uint uiParam, char* pvParam, uint fWinIni);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetSysColor(int nIndex);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetSystemMetrics(int nIndex);
}
