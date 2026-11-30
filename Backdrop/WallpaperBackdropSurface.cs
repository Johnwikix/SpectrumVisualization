using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.DirectX;
using Windows.UI;
using WinExSpectrumTest.Helper;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Backdrop;

internal readonly record struct WallpaperBackdropSpec(
    DesktopWallpaperSnapshot Wallpaper,
    string AppStyle,
    bool IsDarkTheme,
    Color CustomColor,
    float CustomOpacity,
    float DpiScale);

internal sealed record BakedBackdropFrame(
    byte[] Pixels,
    int Width,
    int Height,
    int Version,
    double AverageLuminance);

/// <summary>
/// Pre-bakes the configured window material (Acrylic / TransparentAcrylic / Mica / CustomAcrylicStyle)
/// over the target monitor's Windows desktop wallpaper and draws it directly inside Win2D's
/// CanvasDrawingSession when DWM top-level SystemBackdrop cannot composite (WS_CHILD wallpaper mode
/// and borderless fullscreen). Drawing inside Win2D avoids WinUI 3 SwapChainPanel occlusion of
/// behind-panel XAML elements and keeps the per-frame render path strictly zero-allocation.
/// </summary>
internal sealed class WallpaperBackdropSurface : IDisposable
{
    private const int MaxBakedEdge = 960;

    private readonly DispatcherQueueTimer _debounceTimer;
    private readonly object _stateGate = new();
    private readonly object _sourceCacheGate = new();
    private DesktopWallpaperSnapshot? _cachedSourceKey;
    private byte[]? _cachedSourcePixels;
    private int _cachedSourceWidth;
    private int _cachedSourceHeight;

    private CancellationTokenSource? _renderCts;
    private WallpaperBackdropSpec? _appliedSpec;
    private WallpaperBackdropSpec? _inFlightSpec;
    private WallpaperBackdropSpec? _pendingSpec;
    private BakedBackdropFrame? _publishedFrame;
    private int _frameVersion;
    private bool _active;
    private bool _disposed;

    // Render-thread-owned GPU texture (created/updated lazily on version change, freed on device-lost / Win2D barrier).
    private CanvasBitmap? _gpuBitmap;
    private Rect _gpuBounds;
    private int _uploadedVersion;

    internal WallpaperBackdropSurface(DispatcherQueue dispatcher)
    {
        _debounceTimer = dispatcher.CreateTimer();
        _debounceTimer.Interval = TimeSpan.FromMilliseconds(90);
        _debounceTimer.IsRepeating = false;
        _debounceTimer.Tick += OnDebounceTick;
    }

    internal bool TryGetAverageLuminance(out double luminance)
    {
        var frame = Volatile.Read(ref _publishedFrame);
        if (frame is null)
        {
            luminance = 0;
            return false;
        }
        luminance = frame.AverageLuminance;
        return true;
    }

    internal void Clear()
    {
        bool wasActive;
        CancellationTokenSource? oldCts;
        lock (_stateGate)
        {
            wasActive = _active || Volatile.Read(ref _publishedFrame) is not null;
            _active = false;
            oldCts = _renderCts;
            _renderCts = null;
            _appliedSpec = null;
            _inFlightSpec = null;
            _pendingSpec = null;
            Volatile.Write(ref _publishedFrame, null);
        }
        _debounceTimer.Stop();
        oldCts?.Cancel();
        oldCts?.Dispose();
        lock (_sourceCacheGate)
        {
            _cachedSourceKey = null;
            _cachedSourcePixels = null;
            _cachedSourceWidth = 0;
            _cachedSourceHeight = 0;
        }
        if (wasActive) AppLog.Info("Surface backdrop cleared.");
    }

    internal void Update(AppSettings settings, RectInt32 monitorBounds, float dpiScale, bool immediate)
    {
        lock (_stateGate)
        {
            if (_disposed) return;
        }
        string style = settings.AppStyle;
        if (string.Equals(style, "TransparentTint", StringComparison.Ordinal) || monitorBounds.Width <= 0 || monitorBounds.Height <= 0)
        {
            Clear();
            return;
        }

        var snapshot = DesktopWallpaperReader.ReadForMonitor(monitorBounds);
        bool isDark = ResolveIsDarkTheme(settings);
        var customColor = Color.FromArgb(settings.CustomColorAlpha, settings.CustomColorRed, settings.CustomColorGreen, settings.CustomColorBlue);
        float safeDpi = float.IsFinite(dpiScale) && dpiScale > 0f ? dpiScale : 1f;
        var spec = new WallpaperBackdropSpec(snapshot, style, isDark, customColor, Math.Clamp(settings.CustomAcrylicOpacity, 0f, 1f), safeDpi);

        lock (_stateGate)
        {
            if (_disposed) return;
            _active = true;
            if (_appliedSpec is { } applied && applied == spec && Volatile.Read(ref _publishedFrame) is not null)
                return;
            if (_inFlightSpec is { } inFlight && inFlight == spec && _renderCts is not null)
                return;
            _pendingSpec = spec;
        }

        if (immediate)
        {
            _debounceTimer.Stop();
            StartBake(spec);
        }
        else
        {
            _debounceTimer.Stop();
            _debounceTimer.Start();
        }
    }

    /// <summary>
    /// Draws the active baked backdrop inside the Win2D render thread before Aurora Ring draws.
    /// Zero per-frame heap allocation; GPU upload runs only when a newly baked version is published.
    /// </summary>
    internal void Draw(CanvasDrawingSession session, float width, float height)
    {
        if (width <= 0f || height <= 0f) return;

        var frame = Volatile.Read(ref _publishedFrame);
        if (frame is null)
        {
            if (_gpuBitmap is not null) ReleaseGpuResources();
            return;
        }

        if (_gpuBitmap is null || _uploadedVersion != frame.Version)
        {
            _gpuBitmap?.Dispose();
            _gpuBitmap = null;
            _gpuBounds = default;
            _uploadedVersion = 0;
            try
            {
                _gpuBitmap = CanvasBitmap.CreateFromBytes(
                    session.Device,
                    frame.Pixels,
                    frame.Width,
                    frame.Height,
                    DirectXPixelFormat.B8G8R8A8UIntNormalized,
                    96f,
                    CanvasAlphaMode.Premultiplied);
                _gpuBounds = _gpuBitmap.Bounds;
                _uploadedVersion = frame.Version;
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex, "Surface backdrop GPU upload failed.");
                return;
            }
        }

        session.DrawImage(_gpuBitmap, new Rect(0, 0, width, height), _gpuBounds, 1f, CanvasImageInterpolation.Linear);
    }

    /// <summary>Must be called on the Win2D render thread (e.g. CreateResources) or after a RunOnGameLoopThreadAsync barrier.</summary>
    internal void ReleaseGpuResources()
    {
        _gpuBitmap?.Dispose();
        _gpuBitmap = null;
        _gpuBounds = default;
        _uploadedVersion = 0;
    }

    private void OnDebounceTick(DispatcherQueueTimer sender, object args)
    {
        WallpaperBackdropSpec spec;
        lock (_stateGate)
        {
            if (_disposed || !_active || _pendingSpec is not { } pending) return;
            spec = pending;
        }
        StartBake(spec);
    }

    private void StartBake(WallpaperBackdropSpec spec)
    {
        var cts = new CancellationTokenSource();
        CancellationTokenSource? oldCts;
        lock (_stateGate)
        {
            if (_disposed || !_active)
            {
                cts.Dispose();
                return;
            }
            oldCts = _renderCts;
            _renderCts = cts;
            _inFlightSpec = spec;
        }
        oldCts?.Cancel();
        oldCts?.Dispose();

        var token = cts.Token;
        int version = Interlocked.Increment(ref _frameVersion);

        _ = Task.Run(async () =>
        {
            try
            {
                var baked = await BakeWithCacheAsync(spec, token).ConfigureAwait(false);
                bool published = false;
                lock (_stateGate)
                {
                    if (!token.IsCancellationRequested && !_disposed && _active && ReferenceEquals(_renderCts, cts))
                    {
                        var frame = new BakedBackdropFrame(baked.Pixels, baked.Width, baked.Height, version, baked.AverageLuminance);
                        Volatile.Write(ref _publishedFrame, frame);
                        _appliedSpec = spec;
                        _inFlightSpec = null;
                        published = true;
                    }
                }
                if (published)
                    AppLog.Info($"Surface backdrop baked: style={spec.AppStyle}, dark={spec.IsDarkTheme}, size={baked.Width}x{baked.Height}, lum={baked.AverageLuminance:F1}, hasImage={spec.Wallpaper.ImagePath is not null}.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                lock (_stateGate)
                {
                    if (ReferenceEquals(_renderCts, cts)) _inFlightSpec = null;
                }
                AppLog.Caught(ex, "Wallpaper backdrop material bake failed.");
            }
        });
    }

    private async Task<(byte[] Pixels, int Width, int Height, double AverageLuminance)> BakeWithCacheAsync(WallpaperBackdropSpec spec, CancellationToken token)
    {
        byte[]? cachedPixels = null;
        int cachedW = 0, cachedH = 0;
        lock (_sourceCacheGate)
        {
            if (_cachedSourceKey is { } key && key == spec.Wallpaper && _cachedSourcePixels is not null)
            {
                cachedPixels = _cachedSourcePixels;
                cachedW = _cachedSourceWidth;
                cachedH = _cachedSourceHeight;
            }
        }

        if (cachedPixels is not null)
            return BakeFromSourceBytes(spec, cachedPixels, cachedW, cachedH, token);

        var (sourcePixels, width, height) = await DecodeFittedWallpaperAsync(spec.Wallpaper, token).ConfigureAwait(false);
        if (!token.IsCancellationRequested)
        {
            lock (_sourceCacheGate)
            {
                _cachedSourceKey = spec.Wallpaper;
                _cachedSourcePixels = sourcePixels;
                _cachedSourceWidth = width;
                _cachedSourceHeight = height;
            }
        }
        return BakeFromSourceBytes(spec, sourcePixels, width, height, token);
    }

    /// <summary>Off-thread GPU bake of the frosted/Mica wallpaper backdrop. Pure Win2D + BGRA8 readback.</summary>
    internal static async Task<(byte[] Pixels, int Width, int Height, double AverageLuminance)> BakeBytesAsync(WallpaperBackdropSpec spec, CancellationToken token)
    {
        var (sourcePixels, width, height) = await DecodeFittedWallpaperAsync(spec.Wallpaper, token).ConfigureAwait(false);
        return BakeFromSourceBytes(spec, sourcePixels, width, height, token);
    }

    private static async Task<(byte[] SourcePixels, int Width, int Height)> DecodeFittedWallpaperAsync(DesktopWallpaperSnapshot wp, CancellationToken token)
    {
        int monW = Math.Max(1, wp.MonitorBounds.Width);
        int monH = Math.Max(1, wp.MonitorBounds.Height);
        float scale = MathF.Min(1f, (float)MaxBakedEdge / Math.Max(monW, monH));
        int width = Math.Clamp((int)MathF.Round(monW * scale), 64, MaxBakedEdge);
        int height = Math.Clamp((int)MathF.Round(monH * scale), 64, MaxBakedEdge);

        using var device = new CanvasDevice();
        CanvasBitmap? wallpaper = null;
        try
        {
            if (wp.ImagePath is { Length: > 0 } path)
            {
                try
                {
                    using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var memory = new MemoryStream((int)Math.Min(fileStream.Length, 64 * 1024 * 1024));
                    await fileStream.CopyToAsync(memory, token).ConfigureAwait(false);
                    memory.Position = 0;
                    using var ras = memory.AsRandomAccessStream();
                    wallpaper = await CanvasBitmap.LoadAsync(device, ras).AsTask(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    // Fall back to solid desktop background color rather than degrading to transparent.
                    AppLog.Caught(ex, $"Wallpaper image load failed ({path}); falling back to desktop background color.");
                }
            }
            token.ThrowIfCancellationRequested();

            using var sourceTarget = new CanvasRenderTarget(device, width, height, 96f);
            using (var session = sourceTarget.CreateDrawingSession())
            {
                session.Clear(wp.BackgroundColor);
                if (wallpaper != null)
                    DrawWallpaperFitted(session, wallpaper, width, height, wp);
            }
            token.ThrowIfCancellationRequested();
            return (sourceTarget.GetPixelBytes(), width, height);
        }
        finally
        {
            wallpaper?.Dispose();
        }
    }

    private static (byte[] Pixels, int Width, int Height, double AverageLuminance) BakeFromSourceBytes(
        WallpaperBackdropSpec spec, byte[] sourcePixels, int width, int height, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var device = new CanvasDevice();
        using var sourceBitmap = CanvasBitmap.CreateFromBytes(
            device, sourcePixels, width, height, DirectXPixelFormat.B8G8R8A8UIntNormalized, 96f, CanvasAlphaMode.Premultiplied);

        int monW = Math.Max(1, spec.Wallpaper.MonitorBounds.Width);
        float monitorWidthDip = MathF.Max(320f, monW / spec.DpiScale);
        float dipToTarget = width / monitorWidthDip;
        Color uiColor = spec.IsDarkTheme
            ? Color.FromArgb(255, 32, 32, 32)
            : Color.FromArgb(255, 255, 255, 255);

        ResolveMaterialParameters(spec, uiColor, dipToTarget,
            out float blurSigma, out Color tintColor, out float luminosityAlpha, out float tintAlpha, out bool addNoise);

        using var finalTarget = new CanvasRenderTarget(device, width, height, 96f);
        using (var session = finalTarget.CreateDrawingSession())
        {
            session.Clear(spec.Wallpaper.BackgroundColor);
            using var blur = new GaussianBlurEffect
            {
                Source = sourceBitmap,
                BlurAmount = Math.Clamp(blurSigma, 1f, 120f),
                BorderMode = EffectBorderMode.Hard,
                Optimization = EffectOptimization.Balanced
            };
            session.DrawImage(blur);

            if (luminosityAlpha > 0.001f)
            {
                Color lumSolid = Color.FromArgb(255, tintColor.R, tintColor.G, tintColor.B);
                using var lumColor = new ColorSourceEffect { Color = lumSolid };
                using var lumBlend = new BlendEffect
                {
                    Background = blur,
                    Foreground = lumColor,
                    Mode = BlendEffectMode.Luminosity
                };
                session.DrawImage(lumBlend, new Rect(0, 0, width, height), new Rect(0, 0, width, height),
                    luminosityAlpha, CanvasImageInterpolation.Linear);
            }

            if (tintAlpha > 0.001f)
            {
                Color overlay = Color.FromArgb((byte)Math.Clamp(MathF.Round(tintAlpha * 255f), 0f, 255f),
                    tintColor.R, tintColor.G, tintColor.B);
                session.FillRectangle(0, 0, width, height, overlay);
            }
        }

        token.ThrowIfCancellationRequested();
        byte[] pixels = finalTarget.GetPixelBytes();
        double avgLuminance = FinalizeOpaqueAndMeasureLuminance(pixels, width, height, addNoise);
        return (pixels, width, height, avgLuminance);
    }

    private static void ResolveMaterialParameters(WallpaperBackdropSpec spec, Color uiColor, float dipToTarget,
        out float blurSigma, out Color tintColor, out float luminosityAlpha, out float tintAlpha, out bool addNoise)
    {
        switch (spec.AppStyle)
        {
            case "TransparentAcrylic":
                blurSigma = 22f * dipToTarget;
                tintColor = uiColor;
                luminosityAlpha = 0.14f;
                tintAlpha = 0.08f;
                addNoise = true;
                break;
            case "Mica":
                blurSigma = Math.Clamp(64f * dipToTarget, 24f, 110f);
                tintColor = uiColor;
                luminosityAlpha = 0.82f;
                tintAlpha = spec.IsDarkTheme ? 0.78f : 0.72f;
                addNoise = false;
                break;
            case "CustomAcrylicStyle":
            {
                blurSigma = 24f * dipToTarget;
                tintColor = spec.CustomColor;
                float colorAlpha = spec.CustomColor.A / 255f;
                float opacity = Math.Clamp(spec.CustomOpacity, 0f, 1f);
                luminosityAlpha = Math.Clamp(opacity * colorAlpha * 0.85f, 0f, 0.92f);
                tintAlpha = Math.Clamp(colorAlpha * (0.12f + 0.78f * opacity), 0f, 0.94f);
                addNoise = true;
                break;
            }
            default: // "Acrylic"
                blurSigma = 24f * dipToTarget;
                tintColor = uiColor;
                luminosityAlpha = 0.75f;
                tintAlpha = 0.50f;
                addNoise = true;
                break;
        }
    }

    private static void DrawWallpaperFitted(CanvasDrawingSession session, CanvasBitmap bitmap, int targetW, int targetH, DesktopWallpaperSnapshot wp)
    {
        float imgW = (float)bitmap.SizeInPixels.Width;
        float imgH = (float)bitmap.SizeInPixels.Height;
        if (imgW <= 0f || imgH <= 0f) return;

        float monW = Math.Max(1, wp.MonitorBounds.Width);
        float monH = Math.Max(1, wp.MonitorBounds.Height);
        float toTargetX = targetW / monW;
        float toTargetY = targetH / monH;
        var fullSrc = new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height);

        switch (wp.Position)
        {
            case DesktopWallpaperPosition.Stretch:
                session.DrawImage(bitmap, new Rect(0, 0, targetW, targetH), fullSrc, 1f, CanvasImageInterpolation.HighQualityCubic);
                break;
            case DesktopWallpaperPosition.Fit:
            {
                float s = MathF.Min(targetW / imgW, targetH / imgH);
                float dw = imgW * s, dh = imgH * s;
                session.DrawImage(bitmap, new Rect((targetW - dw) * 0.5f, (targetH - dh) * 0.5f, dw, dh),
                    fullSrc, 1f, CanvasImageInterpolation.HighQualityCubic);
                break;
            }
            case DesktopWallpaperPosition.Center:
            {
                float dw = imgW * toTargetX, dh = imgH * toTargetY;
                session.DrawImage(bitmap, new Rect((targetW - dw) * 0.5f, (targetH - dh) * 0.5f, dw, dh),
                    fullSrc, 1f, CanvasImageInterpolation.HighQualityCubic);
                break;
            }
            case DesktopWallpaperPosition.Tile:
            {
                float tileW = MathF.Max(1f, imgW * toTargetX);
                float tileH = MathF.Max(1f, imgH * toTargetY);
                for (float y = 0; y < targetH; y += tileH)
                    for (float x = 0; x < targetW; x += tileW)
                        session.DrawImage(bitmap, new Rect(x, y, tileW, tileH), fullSrc, 1f, CanvasImageInterpolation.Linear);
                break;
            }
            case DesktopWallpaperPosition.Span:
            {
                float vW = Math.Max(1, wp.VirtualBounds.Width);
                float vH = Math.Max(1, wp.VirtualBounds.Height);
                float scale = MathF.Max(vW / imgW, vH / imgH);
                float scaledW = imgW * scale, scaledH = imgH * scale;
                float originX = wp.VirtualBounds.X + (vW - scaledW) * 0.5f;
                float originY = wp.VirtualBounds.Y + (vH - scaledH) * 0.5f;
                float dx = (originX - wp.MonitorBounds.X) * toTargetX;
                float dy = (originY - wp.MonitorBounds.Y) * toTargetY;
                session.DrawImage(bitmap, new Rect(dx, dy, scaledW * toTargetX, scaledH * toTargetY),
                    fullSrc, 1f, CanvasImageInterpolation.HighQualityCubic);
                break;
            }
            default: // Fill
            {
                float s = MathF.Max(targetW / imgW, targetH / imgH);
                float dw = imgW * s, dh = imgH * s;
                session.DrawImage(bitmap, new Rect((targetW - dw) * 0.5f, (targetH - dh) * 0.5f, dw, dh),
                    fullSrc, 1f, CanvasImageInterpolation.HighQualityCubic);
                break;
            }
        }
    }

    // Ensures every baked pixel has Alpha=255, applies optional ±2-level frosted Acrylic grain,
    // and returns mean YIQ luminance (0..255) for adaptive text readability.
    private static double FinalizeOpaqueAndMeasureLuminance(byte[] bgra, int width, int height, bool addNoise)
    {
        double lumSum = 0;
        for (int y = 0; y < height; y++)
        {
            uint rowSeed = (uint)(y * 747796405 + 2891336453);
            int rowOffset = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int idx = rowOffset + x * 4;
                byte b = bgra[idx];
                byte g = bgra[idx + 1];
                byte r = bgra[idx + 2];
                if (addNoise)
                {
                    uint h = rowSeed ^ (uint)(x * 277803737);
                    h = (h ^ (h >> 16)) * 2246822519u;
                    int delta = (int)((h >> 24) % 5) - 2; // [-2 .. +2]
                    b = ClampByte(b + delta);
                    g = ClampByte(g + delta);
                    r = ClampByte(r + delta);
                    bgra[idx] = b;
                    bgra[idx + 1] = g;
                    bgra[idx + 2] = r;
                }
                bgra[idx + 3] = 255;
                lumSum += 0.299 * r + 0.587 * g + 0.114 * b;
            }
        }
        int count = Math.Max(1, width * height);
        return lumSum / count;
    }

    private static byte ClampByte(int value) => (byte)(value < 0 ? 0 : value > 255 ? 255 : value);

    private static bool ResolveIsDarkTheme(AppSettings settings) => settings.AppTheme switch
    {
        "Dark" => true,
        "Light" => false,
        _ => Application.Current.RequestedTheme == ApplicationTheme.Dark
    };

    public void Dispose()
    {
        lock (_stateGate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _debounceTimer.Tick -= OnDebounceTick;
        Clear();
        ReleaseGpuResources();
    }
}
