using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics;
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

/// <summary>
/// Pre-bakes the configured window material (Acrylic / TransparentAcrylic / Mica / CustomAcrylicStyle)
/// over the target monitor's Windows desktop wallpaper when embedded as a WS_CHILD wallpaper window,
/// where DWM top-level SystemBackdropController does not composite. Zero per-frame cost once baked.
/// </summary>
internal sealed class WallpaperBackdropSurface : IDisposable
{
    private const int MaxBakedEdge = 960;
    private readonly Image _target;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _debounceTimer;
    private CancellationTokenSource? _renderCts;
    private WallpaperBackdropSpec? _appliedSpec;
    private WallpaperBackdropSpec? _pendingSpec;
    private WriteableBitmap? _bitmap;
    private bool _active;
    private bool _disposed;

    internal WallpaperBackdropSurface(Image target, DispatcherQueue dispatcher)
    {
        _target = target;
        _dispatcher = dispatcher;
        _debounceTimer = dispatcher.CreateTimer();
        _debounceTimer.Interval = TimeSpan.FromMilliseconds(90);
        _debounceTimer.IsRepeating = false;
        _debounceTimer.Tick += OnDebounceTick;
    }

    internal void Clear()
    {
        _active = false;
        _debounceTimer.Stop();
        _renderCts?.Cancel();
        _renderCts?.Dispose();
        _renderCts = null;
        _appliedSpec = null;
        _pendingSpec = null;
        _target.Visibility = Visibility.Collapsed;
        _target.Source = null;
        _bitmap = null;
    }

    internal void Update(AppSettings settings, RectInt32 monitorBounds, float dpiScale, bool immediate)
    {
        if (_disposed) return;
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

        _active = true;
        if (_appliedSpec is { } applied && applied == spec && _target.Source != null)
        {
            _target.Visibility = Visibility.Visible;
            return;
        }

        _pendingSpec = spec;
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

    private void OnDebounceTick(DispatcherQueueTimer sender, object args)
    {
        if (_disposed || !_active || _pendingSpec is not { } spec) return;
        StartBake(spec);
    }

    private void StartBake(WallpaperBackdropSpec spec)
    {
        _renderCts?.Cancel();
        _renderCts?.Dispose();
        var cts = new CancellationTokenSource();
        _renderCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                var baked = await BakeBytesAsync(spec, token).ConfigureAwait(false);
                if (token.IsCancellationRequested || _disposed) return;
                _dispatcher.TryEnqueue(() =>
                {
                    if (_disposed || !_active || token.IsCancellationRequested || !ReferenceEquals(_renderCts, cts))
                        return;
                    ApplyBakedPixels(spec, baked.Pixels, baked.Width, baked.Height);
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                AppLog.Caught(ex, "Wallpaper backdrop material bake failed.");
            }
        });
    }

    private void ApplyBakedPixels(WallpaperBackdropSpec spec, byte[] bgraPixels, int width, int height)
    {
        if (_bitmap == null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height)
            _bitmap = new WriteableBitmap(width, height);
        using (Stream pixelStream = _bitmap.PixelBuffer.AsStream())
        {
            pixelStream.Seek(0, SeekOrigin.Begin);
            pixelStream.Write(bgraPixels, 0, bgraPixels.Length);
        }
        _bitmap.Invalidate();
        _target.Source = _bitmap;
        _target.Visibility = Visibility.Visible;
        _appliedSpec = spec;
    }

    /// <summary>Off-thread GPU bake of the frosted/Mica wallpaper backdrop. Pure Win2D + BGRA8 readback.</summary>
    internal static async Task<(byte[] Pixels, int Width, int Height)> BakeBytesAsync(WallpaperBackdropSpec spec, CancellationToken token)
    {
        int monW = Math.Max(1, spec.Wallpaper.MonitorBounds.Width);
        int monH = Math.Max(1, spec.Wallpaper.MonitorBounds.Height);
        float scale = MathF.Min(1f, (float)MaxBakedEdge / Math.Max(monW, monH));
        int width = Math.Clamp((int)MathF.Round(monW * scale), 64, MaxBakedEdge);
        int height = Math.Clamp((int)MathF.Round(monH * scale), 64, MaxBakedEdge);

        using var device = new CanvasDevice();
        CanvasBitmap? wallpaper = null;
        try
        {
            if (spec.Wallpaper.ImagePath is { Length: > 0 } path)
            {
                using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var memory = new MemoryStream((int)Math.Min(fileStream.Length, 64 * 1024 * 1024));
                await fileStream.CopyToAsync(memory, token).ConfigureAwait(false);
                memory.Position = 0;
                using var ras = memory.AsRandomAccessStream();
                wallpaper = await CanvasBitmap.LoadAsync(device, ras).AsTask(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();

            using var sourceTarget = new CanvasRenderTarget(device, width, height, 96f);
            using (var session = sourceTarget.CreateDrawingSession())
            {
                session.Clear(spec.Wallpaper.BackgroundColor);
                if (wallpaper != null)
                    DrawWallpaperFitted(session, wallpaper, width, height, spec.Wallpaper);
            }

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
                    Source = sourceTarget,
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
            if (addNoise) ApplySubtleGrain(pixels, width, height);
            return (pixels, width, height);
        }
        finally
        {
            wallpaper?.Dispose();
        }
    }

    private static void ResolveMaterialParameters(WallpaperBackdropSpec spec, Color uiColor, float dipToTarget,
        out float blurSigma, out Color tintColor, out float luminosityAlpha, out float tintAlpha, out bool addNoise)
    {
        switch (spec.AppStyle)
        {
            case "TransparentAcrylic":
                blurSigma = 20f * dipToTarget;
                tintColor = uiColor;
                luminosityAlpha = 0.08f;
                tintAlpha = 0.06f;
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

    // Subtle ±2-level monochromatic dither matching Acrylic's fine frosted texture and eliminating 8-bit banding.
    private static void ApplySubtleGrain(byte[] bgra, int width, int height)
    {
        for (int y = 0; y < height; y++)
        {
            uint rowSeed = (uint)(y * 747796405 + 2891336453);
            int rowOffset = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                uint h = rowSeed ^ (uint)(x * 277803737);
                h = (h ^ (h >> 16)) * 2246822519u;
                int delta = (int)((h >> 24) % 5) - 2; // [-2 .. +2]
                int idx = rowOffset + x * 4;
                bgra[idx] = ClampByte(bgra[idx] + delta);
                bgra[idx + 1] = ClampByte(bgra[idx + 1] + delta);
                bgra[idx + 2] = ClampByte(bgra[idx + 2] + delta);
                bgra[idx + 3] = 255;
            }
        }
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
        if (_disposed) return;
        _disposed = true;
        _debounceTimer.Tick -= OnDebounceTick;
        Clear();
    }
}
