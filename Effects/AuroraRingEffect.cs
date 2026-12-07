using WinExSpectrumTest.Service;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;
using Windows.UI.Text;
using WinExSpectrumTest.Audio;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.Effects
{
    /// <summary>
    /// Redesigned default effect page ("Aurora Ring"). Keeps the SMTC album art and
    /// track info of the legacy panel, but rebuilds the visuals around it:
    /// a circular timeline progress ring, a log-mapped radial spectrum with peak
    /// caps and beat ripples, plus the optional plain bar mode. Audio buffers and
    /// text layouts are cached; optional text effects run only during transitions.
    /// </summary>
    public sealed class AuroraRingEffect : IVisualizerEffect
    {
        public const string EffectId = "aurora-ring";

        public string Id => EffectId;
        public string DisplayName => EffectRegistry.GetDisplayName(EffectId);

        // Called on the UI thread after a render-thread barrier when changing hosts.
        public void SetActive(bool active)
        {
            if (_disposed) return;
            if (active) _adaptiveColorTimer?.Start();
            else _adaptiveColorTimer?.Stop();
        }

        private const int ProgressArcSegments = 96;
        private const int BassHistorySize = 43;

        private VisualizerServices _services = null!;
        private CanvasAnimatedControl _control = null!;

        // Audio state (render thread only).
        private int _barCount = 64;
        private readonly RadialSpectrumState _spectrum = new();
        private float[] _barT = [];             // 每根条在半圆内的频率位置（0 低频 → 1 高频）
        private int _bassBandEnd = 2;
        private float[] _smoothed = [];
        private float[] _peaks = [];
        private readonly float[] _bassHistory = new float[BassHistorySize];
        private int _bassHistoryIndex;
        private float _bass;
        private float _beatCooldown;
        private float _rotation;

        // Ripple ring pool.
        private readonly float[] _ringRadius = new float[4];
        private readonly float[] _ringAlpha = new float[4];
        private int _ringCursor;

        // SMTC state.
        private string? _title;
        private string? _artist;
        private IRandomAccessStreamReference? _lastThumbnailRef;   // 相同推送去重
        private bool _isPlaying;
        private readonly System.Diagnostics.Stopwatch _timelineWatch = new();
        private TimeSpan _timelineBase;
        private float _textFade;
        private CanvasBitmap? _albumArt;
        private CanvasBitmap? _previousAlbumArt;
        private float _coverTransition = 1f;
        private const float CoverTransitionSeconds = 0.35f;
        private readonly object _mediaGate = new();
        private bool _disposed;
        private int _thumbnailVersion;
        private MediaChange? _pendingMedia;
        private CoverChange? _pendingCover;
        private sealed record MediaChange(string? Title, string? Artist, IRandomAccessStreamReference? Thumbnail, int Version);
        private sealed record CoverChange(CanvasBitmap? Bitmap, Color Primary, Color[] Palette)
        {
            internal static readonly CoverChange Empty = new(null, default, []);
        }
        private string _textAnimation = "none";
        private bool _animateTextChange;
        private float _lastFontOpacity = -1;
        // 封面均色：节拍涟漪圆环的着色源
        private Color _primary = Color.FromArgb(255, 90, 170, 255);
        // 从封面提取的调色板（按色相排序），频谱条沿频率做渐变着色
        private Color[] _palette = [Color.FromArgb(255, 90, 170, 255), Color.FromArgb(255, 60, 220, 200)];

        // 文字颜色随背景自适应（移植 DesktopLyrics 思路）：1s 采样窗口外围环带亮度，
        // 阈值 128 + 滞回 16 切换黑/白文字，避免边界处采样抖动来回闪。
        private Microsoft.UI.Dispatching.DispatcherQueueTimer? _adaptiveColorTimer;
        private bool? _adaptiveIsDarkBackground;
        private Color _textColor = Color.FromArgb(255, 255, 255, 255);
        private const double AdaptiveSwitchThreshold = 128;
        private const double AdaptiveHysteresis = 16;

        // Cached device resources. The device is resolved lazily on first use -
        // CanvasAnimatedControl does not have one until it is loaded.
        private CanvasDevice? _deviceField;
        private CanvasDevice Device => _deviceField ??= _control.Device;
        private int _deviceResourcesInvalidated;
        private CanvasTextFormat? _titleFormat;
        private CanvasTextFormat? _artistFormat;
        private CanvasTextFormat? _timeFormat;
        private readonly AnimatedTrackText _titleText = new();
        private readonly AnimatedTrackText _artistText = new();
        private CanvasTextLayout? _titleLayout => _titleText.Layout;
        private CanvasTextLayout? _artistLayout => _artistText.Layout;
        private CanvasTextLayout? _timeLayout;
        private CanvasRenderTarget? _textLayer;          // 白色文字离屏层（软阴影源）
        private bool _textLayerDirty = true;
        private Vector2 _textLayerOrigin;
        private float _textLayerDpi;
        private int _textLayerWidth, _textLayerHeight;
        private bool _textLayerFullSize;
        private ShadowEffect? _shadowInner;
        private ShadowEffect? _shadowOuter;
        private Color _shadowTextColor;
        private float _shadowStrength;
        private CanvasGeometry? _clipCircle;
        private float _clipCircleRadius = -1f;
        private bool _clipDirty = true;
        private readonly Vector2[] _progressArc = new Vector2[ProgressArcSegments + 1];

        // Layout (recomputed on resize).
        private float _width;
        private float _height;
        private float _contentHeight;
        private float _centerX;
        private float _centerY;
        private float _outerRadius;
        private float _albumRadius;
        private float _spectrumInner;
        private int _lastTimeSecond = -1;
        private double _lastDuration;
        private float _timeLayoutWidth;
        private float _timeLayoutFontSize;
        private bool _layoutsDirty = true;

        // Subtitle & taskbar safe-inset state (render thread owns layouts; inset crosses threads atomically).
        private int _bottomInsetPixels;
        private float _appliedBottomInsetDip = -1f;
        private bool _appliedLyricsEnabled;
        private int _appliedSubtitleFontSize = -1;
        private LyricTimelineLookup _subtitleLookup;
        private FoliaSong? _subtitleSong;
        private int _subtitleLineIndex = -2;
        private string _subtitleFontFamily = "";
        private CanvasTextFormat? _subtitleOriginalFormat;
        private CanvasTextFormat? _subtitleTranslationFormat;
        private CanvasTextLayout? _subtitleOriginalLayout;
        private CanvasTextLayout? _subtitleTranslationLayout;
        private Vector2 _subtitleOriginalPos;
        private Vector2 _subtitleTranslationPos;
        private bool _subtitleLayoutDirty = true;
        private bool _lastDrawRoundSpectrum = true;

        /// <summary>Updates the physical bottom inset reserved for the desktop taskbar in wallpaper mode.</summary>
        public void SetBottomInsetPixels(int pixels) => Volatile.Write(ref _bottomInsetPixels, Math.Max(0, pixels));

        private float CurrentBottomInsetDip()
        {
            int pixels = Volatile.Read(ref _bottomInsetPixels);
            if (pixels <= 0 || _height <= 0f) return 0f;
            float dpi = _control != null && _control.Dpi > 0f ? _control.Dpi : 96f;
            return LyricSubtitleLayout.ClampBottomInset(pixels / (dpi / 96f), _height);
        }

        private bool IsSubtitleEnabled => _services != null && _services.Settings.BottomSubtitleEnabled
            && _services.Settings.AuroraLyricsEnabled && _services.Playback != null;

        /// <summary>三段文字共用的布局框宽：DrawTextLayout 绘制整个布局框、文字在框内
        /// 居中，布局框宽必须与定位基准（GetTextPositions 的 frameWidth）一致，否则偏心。</summary>
        private float TextFrameWidth => Math.Min(_width, _contentHeight > 0f ? _contentHeight : _height) * 0.46f;

        public void Initialize(VisualizerServices services)
        {
            _services = services;
            _control = services.Control;
            EnsureBandMapping();
            // 回放缓存：效果页切换回来时 SMTC 不会重新推送（推送只在曲目/状态变化时
            // 发生），从服务的快照恢复，避免"从 Sonic 切回 Aurora 信息丢失"。
            MediaInfoService media = _services.Media;
            lock (_mediaGate)
            {
                media.MediaTextChanged += OnMediaTextChanged;
                var track = media.CurrentTrack;
                if (track.Title is not null || track.Artist is not null)
                    OnMediaTextChanged(track.Title, track.Artist, track.Thumbnail);
            }
            media.PlaybackChanged += OnPlaybackChanged;
            media.TimelineChanged += OnTimelineChanged;
            _isPlaying = media.IsPlaying;
            _timelineBase = media.Position;
            if (_isPlaying) _timelineWatch.Start();

            // 背景亮度轮询：驱动文字黑/白自适应
            if (_services.WindowHandle != 0)
            {
                _adaptiveColorTimer = _control.DispatcherQueue.CreateTimer();
                _adaptiveColorTimer.Interval = TimeSpan.FromSeconds(1);
                _adaptiveColorTimer.Tick += OnAdaptiveColorTick;
            }
        }

        private void OnAdaptiveColorTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args) =>
            RefreshAdaptiveTextColor();

        /// <summary>采样窗口外围环带亮度（或激活的烘焙材质均值），经滞回判定黑/白文字色（DesktopLyrics 同款）。</summary>
        private void RefreshAdaptiveTextColor()
        {
            double luminance;
            if (_services.BackdropSurface is { } backdrop && backdrop.TryGetAverageLuminance(out luminance))
            {
            }
            else if (!Helper.ScreenLuminanceSampler.TrySampleWindowLuminance(_services.WindowHandle, out luminance))
            {
                return;
            }

            bool isDark;
            if (_adaptiveIsDarkBackground is { } previous)
            {
                isDark = previous
                    ? luminance < AdaptiveSwitchThreshold + AdaptiveHysteresis
                    : luminance < AdaptiveSwitchThreshold - AdaptiveHysteresis;
            }
            else
            {
                isDark = luminance < AdaptiveSwitchThreshold;
            }

            if (_adaptiveIsDarkBackground == isDark) return;
            _adaptiveIsDarkBackground = isDark;
            _textColor = isDark
                ? Color.FromArgb(255, 255, 255, 255)
                : Color.FromArgb(255, 16, 16, 16);
        }

        private void OnMediaTextChanged(string? title, string? artist, IRandomAccessStreamReference? thumbnail)
        {
            lock (_mediaGate)
            {
                if (_disposed) return;
                if (_pendingMedia is { } pending && pending.Title == title && pending.Artist == artist
                    && pending.Thumbnail == thumbnail) return;
                if (_pendingMedia == null && title == _title && artist == _artist && thumbnail == _lastThumbnailRef) return;
                _pendingMedia = new MediaChange(title, artist, thumbnail, ++_thumbnailVersion);
            }
        }

        private void ApplyMediaChanges()
        {
            MediaChange? change;
            lock (_mediaGate)
            {
                if (_disposed) return;
                change = _pendingMedia;
                _pendingMedia = null;
                if (change != null)
                {
                    bool textChanged = _title != change.Title || _artist != change.Artist;
                    _title = change.Title;
                    _artist = change.Artist;
                    _lastThumbnailRef = change.Thumbnail;
                    if (textChanged)
                    {
                        _textFade = _textAnimation == "none" ? 0 : 1;
                        _animateTextChange = true;
                        _layoutsDirty = true;
                    }
                    // A newer track invalidates any decoded cover waiting for this frame.
                    _pendingCover?.Bitmap?.Dispose();
                    _pendingCover = null;
                }
                if (_pendingCover is { } cover)
                {
                    _pendingCover = null;
                    _previousAlbumArt?.Dispose();
                    _previousAlbumArt = _albumArt;
                    _albumArt = cover.Bitmap;
                    _coverTransition = 0;
                    if (_albumArt != null)
                    {
                        _primary = cover.Primary;
                        _palette = cover.Palette;
                    }
                }
                // Keep the existing cover-removal transition for the next frame.
                if (change is { Thumbnail: null } && (_albumArt != null || _previousAlbumArt != null))
                    _pendingCover = CoverChange.Empty;
            }
            if (change?.Thumbnail is { } thumbnail) QueueThumbnailLoad(thumbnail, change.Version);
        }

        private void OnPlaybackChanged(bool playing)
        {
            _control.DispatcherQueue.TryEnqueue(() =>
            {
                if (_disposed) return;
                _isPlaying = playing;
                if (!playing) _timelineWatch.Reset();
                else if (!_timelineWatch.IsRunning) _timelineWatch.Start();
            });
        }

        private void OnTimelineChanged(TimeSpan position, TimeSpan duration)
        {
            _control.DispatcherQueue.TryEnqueue(() =>
            {
                if (_disposed) return;
                _timelineBase = position;
                _timelineWatch.Reset();
                if (_isPlaying) _timelineWatch.Start();
            });
        }

        private void QueueThumbnailLoad(IRandomAccessStreamReference thumbnail, int version)
        {
            // WinRT thumbnail operations can complete synchronously for cached artwork.
            // Take the device reference on the game loop before queueing the decode.
            var device = Device;
            _ = Task.Run(async () =>
            {
                try { await LoadThumbnailAsync(device, thumbnail, version).ConfigureAwait(false); }
                catch (Exception error) { AppLog.Caught(error); }
            });
        }

        private async Task LoadThumbnailAsync(CanvasDevice device, IRandomAccessStreamReference thumbnail, int version)
        {
            if (!IsCurrentThumbnail(version)) return;
            CanvasBitmap? bitmap = null;
            CoverChange cover = CoverChange.Empty;
            try
            {
                using var stream = await thumbnail.OpenReadAsync();
                if (!IsCurrentThumbnail(version)) return;
                bitmap = await CanvasBitmap.LoadAsync(device, stream);
                if (!IsCurrentThumbnail(version))
                {
                    bitmap.Dispose();
                    return;
                }

                // 16x16 CPU 解码：均色作主色，再做 HSV 直方图取 4 色调色板。
                stream.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                if (!IsCurrentThumbnail(version))
                {
                    bitmap.Dispose();
                    return;
                }
                var transform = new BitmapTransform
                {
                    ScaledWidth = 16,
                    ScaledHeight = 16,
                    InterpolationMode = BitmapInterpolationMode.Fant,
                };
                var pixelData = await decoder.GetPixelDataAsync(
                    BitmapPixelFormat.Rgba8,
                    BitmapAlphaMode.Straight,
                    transform,
                    ExifOrientationMode.IgnoreExifOrientation,
                    ColorManagementMode.ColorManageToSRgb);
                if (!IsCurrentThumbnail(version))
                {
                    bitmap.Dispose();
                    return;
                }
                var (primary, palette) = AuroraCoverPalette.Extract(pixelData.DetachPixelData());
                cover = new CoverChange(bitmap, primary, palette);
            }
            catch (Exception caughtException)
            {
                AppLog.Caught(caughtException);
                bitmap?.Dispose();
                bitmap = null;
                cover = CoverChange.Empty;
            }

            lock (_mediaGate)
            {
                if (_disposed || version != _thumbnailVersion)
                {
                    bitmap?.Dispose();
                    return;
                }
                _pendingCover?.Bitmap?.Dispose();
                _pendingCover = cover;
            }
        }

        private bool IsCurrentThumbnail(int version)
        {
            lock (_mediaGate) return !_disposed && version == _thumbnailVersion;
        }

        internal void InvalidateDeviceResources() => Volatile.Write(ref _deviceResourcesInvalidated, 1);

        private void RefreshDeviceResources()
        {
            if (Volatile.Read(ref _deviceResourcesInvalidated) == 0) return;
            Interlocked.Exchange(ref _deviceResourcesInvalidated, 0);
            lock (_mediaGate)
            {
                int version = ++_thumbnailVersion;
                _pendingCover?.Bitmap?.Dispose();
                _pendingCover = null;
                if (_pendingMedia is { } pending)
                    _pendingMedia = pending with { Version = version };
                else if (_lastThumbnailRef is { } thumbnail)
                    _pendingMedia = new MediaChange(_title, _artist, thumbnail, version);
            }
            ReleaseDeviceResources();
            _layoutsDirty = _subtitleLayoutDirty = _clipDirty = true;
        }

        public void OnResize(float width, float height)
        {
            _width = width;
            _height = height;
            RecalculateLayout();
        }

        private void RecalculateLayout()
        {
            float bottomInsetDip = CurrentBottomInsetDip();
            bool lyricsEnabled = IsSubtitleEnabled;
            int subtitleFontSize = _services?.Settings.SubtitleFontSize ?? AppSettings.SubtitleDefaultFontSize;
            _appliedBottomInsetDip = bottomInsetDip;
            _appliedLyricsEnabled = lyricsEnabled;
            _appliedSubtitleFontSize = subtitleFontSize;

            float usableHeight = LyricSubtitleLayout.UsableHeight(_height, bottomInsetDip);
            float subtitleReserve = 0f;
            if (lyricsEnabled && _width > 0f && usableHeight > 0f)
            {
                float subFont = LyricSubtitleLayout.FontSize(subtitleFontSize, _width);
                float subMargin = LyricSubtitleLayout.BottomMargin(usableHeight);
                float subGap = LyricSubtitleLayout.LineGap(usableHeight, true, true, subFont);
                float estimated = subMargin + subFont * 1.3f + subFont * LyricSubtitleLayout.TranslationFontScale * 1.3f + subGap + 12f;
                subtitleReserve = Math.Min(estimated, usableHeight * 0.28f);
            }

            _contentHeight = Math.Max(1f, usableHeight - subtitleReserve);
            _centerX = _width * 0.5f;
            _centerY = _contentHeight * 0.5f;
            _outerRadius = Math.Min(_width, _contentHeight) * 0.5f;
            _albumRadius = _outerRadius * 0.42f;
            _spectrumInner = _outerRadius * 0.62f;
            _clipDirty = true;
            _layoutsDirty = true;
            _subtitleLayoutDirty = true;
            _textLayerDirty = true;
        }

        private void EnsureBandMapping()
        {
            int rate = _services.Analyzer.SampleRate;
            _spectrum.Configure(_services.Settings.BarCount, rate, SpectrumAnalyzer.BandCount);
            _barCount = _spectrum.Levels.Length;
            _smoothed = _spectrum.Levels;
            _peaks = _spectrum.Peaks;
            _barT = _spectrum.FrequencyPositions;
            float nyquist = Math.Max(rate, 8000) * 0.5f;
            _bassBandEnd = Math.Clamp((int)(250f / nyquist * SpectrumAnalyzer.BandCount), 1, SpectrumAnalyzer.BandCount - 1);
        }

        public void Update(double elapsedSeconds)
        {
            RefreshDeviceResources();
            float dt = (float)Math.Clamp(elapsedSeconds, 0.0, 0.1);
            string textAnimation = AnimatedTrackText.NormalizeEffect(_services.Settings.SmtcTextAnimation);
            if (_textAnimation != textAnimation)
            {
                _textAnimation = textAnimation;
                _textFade = 1;
                _layoutsDirty = true;
            }
            ApplyMediaChanges();
            if (_coverTransition < 1)
            {
                _coverTransition = Math.Min(1, _coverTransition + dt / CoverTransitionSeconds);
                if (_coverTransition >= 1)
                {
                    _previousAlbumArt?.Dispose();
                    _previousAlbumArt = null;
                }
            }
            if (_titleText.Update(dt) | _artistText.Update(dt)) _textLayerDirty = true;
            if (_lastFontOpacity != _services.Settings.FontOpacity)
            {
                _lastFontOpacity = _services.Settings.FontOpacity;
                _textLayerDirty = true;
            }
            if (_lastDrawRoundSpectrum != _services.Settings.IsDrawRoundSpectrum)
            {
                _lastDrawRoundSpectrum = _services.Settings.IsDrawRoundSpectrum;
                _textLayerDirty = true;
            }
            float bottomInsetDip = CurrentBottomInsetDip();
            bool lyricsEnabled = IsSubtitleEnabled;
            int subtitleFontSize = _services.Settings.SubtitleFontSize;
            if (_width > 0f && _height > 0f && (MathF.Abs(bottomInsetDip - _appliedBottomInsetDip) > 0.25f || lyricsEnabled != _appliedLyricsEnabled || subtitleFontSize != _appliedSubtitleFontSize))
            {
                RecalculateLayout();
            }
            UpdateSubtitleState(lyricsEnabled);
            EnsureBandMapping();
            using var audio = _services.Analyzer.ReadFrame();

            float gain = _services.Settings.Sensitivity * 0.1f;
            float smoothing = Math.Clamp(_services.Settings.SmoothingFactor, 0f, 0.99f);
            float bassSum = 0f;

            _spectrum.Update(audio.Left, audio.Right, gain, smoothing,
                100f / Math.Clamp(_services.Settings.PowCoe, 50, 500), dt);

            // 节拍检测用混音频段（低频两声道几乎一致，与改造前行为相同）；
            // 低频能量驱动节拍涟漪与封面的呼吸缩放。
            ReadOnlySpan<float> bandsMixed = audio.Bands;
            for (int b = 0; b <= _bassBandEnd; b++)
            {
                bassSum += bandsMixed[b];
            }
            _bass = bassSum / (_bassBandEnd + 1);
            _bassHistory[_bassHistoryIndex] = _bass;
            _bassHistoryIndex = (_bassHistoryIndex + 1) % BassHistorySize;
            float bassMean = 0f;
            for (int i = 0; i < BassHistorySize; i++) bassMean += _bassHistory[i];
            bassMean /= BassHistorySize;

            // 节拍涟漪：半径按窗口内切半径归一化，渐隐绑定扩散进度，
            // 保证涟漪始终完整收敛在窗口范围内（锁定态不被窗口边硬裁切）。
            _beatCooldown -= dt;
            if (_bass > bassMean * 1.35f && _bass > 0.03f && _beatCooldown <= 0f)
            {
                _beatCooldown = 0.35f;
                _ringRadius[_ringCursor] = _albumRadius * 1.05f;
                _ringAlpha[_ringCursor] = 1f;
                _ringCursor = (_ringCursor + 1) % _ringRadius.Length;
            }

            float maxRingRadius = MathF.Min(_centerX, _centerY);
            for (int i = 0; i < _ringRadius.Length; i++)
            {
                if (_ringAlpha[i] > 0f)
                {
                    _ringRadius[i] += dt * maxRingRadius * 0.55f;
                    float progress = (_ringRadius[i] - _albumRadius) / MathF.Max(maxRingRadius - _albumRadius, 1f);
                    if (progress >= 1f)
                    {
                        _ringAlpha[i] = 0f;
                    }
                    else
                    {
                        float fade = 1f - progress;
                        _ringAlpha[i] = 0.6f * fade * fade;
                    }
                }
            }

            _rotation += dt * _services.Settings.RotationSpeed * 0.006f;
            if (_textFade < 0.999f)
            {
                _textFade = Math.Min(1f, _textFade + Math.Clamp(dt * 3f, 0f, 1f));
                _textLayerDirty = true;   // 淡入期间离屏层透明度同步
            }
        }

        private float TrackFontSize => 17f * Math.Clamp(_outerRadius / 256f, 0.55f, 1.6f);

        private void UpdateTimeLayout(bool drawTrackText)
        {
            double duration = _services.Media.Duration.TotalSeconds;
            if (drawTrackText && duration > 1.0)
            {
                double elapsed = _timelineBase.TotalSeconds + (_timelineWatch.IsRunning ? _timelineWatch.Elapsed.TotalSeconds : 0);
                int currentSecond = (int)elapsed;
                float width = TextFrameWidth;
                float fontSize = TrackFontSize * 0.68f;
                if (_timeLayout != null && currentSecond == _lastTimeSecond && duration == _lastDuration && fontSize == _timeLayoutFontSize)
                {
                    if (width != _timeLayoutWidth)
                    {
                        _timeLayout.RequestedSize = new Size(width, 20);
                        _timeLayoutWidth = width;
                        _textLayerDirty = true;
                    }
                    return;
                }
                _timeFormat ??= new CanvasTextFormat
                {
                    HorizontalAlignment = CanvasHorizontalAlignment.Center,
                    WordWrapping = CanvasWordWrapping.NoWrap,
                };
                _timeFormat.FontSize = fontSize;
                var layout = new CanvasTextLayout(Device, FormatTime(elapsed) + " / " + FormatTime(duration),
                    _timeFormat, width, 20f);
                _timeLayout?.Dispose();
                _timeLayout = layout;
                _lastTimeSecond = currentSecond;
                _lastDuration = duration;
                _timeLayoutFontSize = fontSize;
                _timeLayoutWidth = width;
                _textLayerDirty = true;
            }
            else if (_timeLayout != null)
            {
                _timeLayout.Dispose();
                _timeLayout = null;
                _lastTimeSecond = -1;
                _textLayerDirty = true;
            }
        }

        private void RebuildTextLayouts()
        {
            _layoutsDirty = false;
            float maxTextWidth = TextFrameWidth;
            float fontSize = TrackFontSize;
            if (_titleFormat != null || !string.IsNullOrEmpty(_title))
            {
                _titleFormat ??= CreateTrackTextFormat(FontWeights.SemiBold);
                _titleFormat.FontSize = fontSize;
                _titleText.SetText(Device, _title, _titleFormat, maxTextWidth, fontSize * 1.4f,
                    _textAnimation, _animateTextChange);
            }
            if (_artistFormat != null || !string.IsNullOrEmpty(_artist))
            {
                _artistFormat ??= CreateTrackTextFormat(FontWeights.Normal);
                _artistFormat.FontSize = fontSize * 0.82f;
                _artistText.SetText(Device, _artist, _artistFormat, maxTextWidth, fontSize * 1.2f,
                    _textAnimation, _animateTextChange);
            }
            _animateTextChange = false;
            _textLayerDirty = true;
        }

        private static CanvasTextFormat CreateTrackTextFormat(FontWeight weight) => new()
        {
            FontWeight = weight,
            HorizontalAlignment = CanvasHorizontalAlignment.Center,
            WordWrapping = CanvasWordWrapping.NoWrap,
            TrimmingSign = CanvasTrimmingSign.Ellipsis,
            TrimmingGranularity = CanvasTextTrimmingGranularity.Character,
        };

        public void Draw(CanvasDrawingSession session, float width, float height)
        {
            RefreshDeviceResources();
            if (width != _width || height != _height)
            {
                OnResize(width, height);
            }

            // Resources that need a device are built here: Win2D only exposes the
            // control's device on the render thread (CreateResources/Draw).
            if (_layoutsDirty)
            {
                RebuildTextLayouts();
            }
            if (_subtitleLayoutDirty)
            {
                RebuildSubtitleLayouts();
            }
            bool drawTrackText = _services.Settings.IsDrawRoundSpectrum;
            // Build the time layout with the size and font of the frame that will draw it.
            UpdateTimeLayout(drawTrackText);
            if (drawTrackText)
            {
                DrawProgressRing(session);
                DrawRippleRings(session);
                DrawRadialSpectrum(session);
                DrawAlbumArt(session);
            }

            if (_services.Settings.IsDrawPlainSpectrum)
            {
                DrawPlainSpectrum(session, width, _contentHeight > 0f ? _contentHeight : height);
            }

            bool drawSubtitle = _subtitleOriginalLayout != null || _subtitleTranslationLayout != null;
            DrawTextShadows(session, drawTrackText, drawSubtitle);
            if (drawTrackText) DrawTrackInfoForeground(session);
            if (drawSubtitle) DrawSubtitleForeground(session);
        }

        private void DrawProgressRing(CanvasDrawingSession session)
        {
            double duration = _services.Media.Duration.TotalSeconds;
            if (duration <= 1.0) return;
            double elapsed = _timelineBase.TotalSeconds + (_timelineWatch.IsRunning ? _timelineWatch.Elapsed.TotalSeconds : 0);
            float fraction = (float)Math.Clamp(elapsed / duration, 0.0, 1.0);

            float radius = (_albumRadius + _spectrumInner) * 0.5f;
            // 跟随自适应文字色（深色模式白、亮色模式黑），与文字保持一致的可读性；
            // 之前用封面主色，深色封面在深背景上整条弧几乎不可见。
            Color c = _textColor;
            c.A = (byte)(200 * _services.Settings.SpectrumOpacity);
            Color glow = c;
            glow.A = (byte)(40 * _services.Settings.SpectrumOpacity);

            // 先取整段顶点，再补一段从最后整段顶点到圆点精确角度的部分段，
            // 让弧线与圆点严格同步平滑运动（而不是按 1/96 进度跳格）。
            float fractionAngle = fraction * MathF.PI * 2f;
            int fullSteps = (int)(fraction * ProgressArcSegments);
            float startAngle = -MathF.PI * 0.5f;
            float step = MathF.PI * 2f / ProgressArcSegments;
            if (fullSteps < 1) return;

            for (int i = 0; i <= fullSteps; i++)
            {
                float a = startAngle + i * step;
                _progressArc[i] = new Vector2(
                    _centerX + MathF.Cos(a) * radius,
                    _centerY + MathF.Sin(a) * radius);
            }

            var tip = new Vector2(
                _centerX + MathF.Cos(startAngle + fractionAngle) * radius,
                _centerY + MathF.Sin(startAngle + fractionAngle) * radius);

            for (int i = 0; i < fullSteps - 1; i++)
            {
                session.DrawLine(_progressArc[i], _progressArc[i + 1], glow, 5f);
            }
            for (int i = 0; i < fullSteps - 1; i++)
            {
                session.DrawLine(_progressArc[i], _progressArc[i + 1], c, 2f);
            }

            // 部分段：从最后一条整段边到圆点
            session.DrawLine(_progressArc[fullSteps - 1], tip, glow, 5f);
            session.DrawLine(_progressArc[fullSteps - 1], tip, c, 2f);

            c.A = 255;
            session.FillCircle(tip, 3f, c);
        }

        private void DrawRippleRings(CanvasDrawingSession session)
        {
            for (int i = 0; i < _ringRadius.Length; i++)
            {
                float alpha = _ringAlpha[i];
                if (alpha <= 0f) continue;
                Color c = _primary;
                c.A = (byte)(alpha * 255f * _services.Settings.SpectrumOpacity);
                session.DrawCircle(new Vector2(_centerX, _centerY), _ringRadius[i], c, 2f);
            }
        }

        /// <summary>沿频率位置在封面调色板上取渐变色，高亮处向白色提亮。
        /// 在 HSV 空间插值（色相走最短路径）：调色板相邻色跨越色相时，RGB 线性
        /// 插值会经过低饱和灰谷，视觉上呈"色块硬接"——HSV 插值让过渡带保持饱和。</summary>
        private Color GetGradientColor(float t, float intensity)
        {
            Color[] palette = _palette;
            if (palette.Length == 1)
            {
                // 单色调色板（封面主色相集中在同一桶，相邻桶去重后只剩 1 色）：
                // 此时 (palette.Length - 1) = 0、index 被 clamp 成 -1，继续索引会越界。
                // 无渐变可用，频谱整环退化为唯一色 + 按强度向白提亮。
                return LerpColor(palette[0], Color.FromArgb(255, 255, 255, 255), intensity * 0.35f);
            }
            float scaled = Math.Clamp(t, 0f, 1f) * (palette.Length - 1);
            int index = Math.Min((int)scaled, palette.Length - 2);
            Color c = LerpColorHsv(palette[index], palette[index + 1], scaled - index);
            return LerpColor(c, Color.FromArgb(255, 255, 255, 255), intensity * 0.35f);
        }

        private void DrawRadialSpectrum(CanvasDrawingSession session)
        {
            float spectrumRange = _outerRadius * 0.33f;
            float angleStep = MathF.PI * 2f / _barCount;
            float lineWidth = angleStep * _spectrumInner * 0.62f;
            byte baseAlpha = (byte)(255 * _services.Settings.SpectrumOpacity);

            for (int i = 0; i < _barCount; i++)
            {
                float intensity = Math.Clamp(_smoothed[i], 0f, 1f);
                float angle = i * angleStep - _rotation - MathF.PI * 0.5f;
                float cos = MathF.Cos(angle);
                float sin = MathF.Sin(angle);
                var inner = new Vector2(_centerX + cos * _spectrumInner, _centerY + sin * _spectrumInner);
                var outer = new Vector2(_centerX + cos * (_spectrumInner + intensity * spectrumRange),
                                        _centerY + sin * (_spectrumInner + intensity * spectrumRange));

                // 颜色跟随半圆内频率位置（镜像对称），与幅度映射一致：
                // 圆环首尾相接处两侧都是 t=0（palette[0]）、顶部两侧都是 t=1——
                // 若按环位置 0→1 取色，首尾分别是 palette 首尾色，底部出现暖冷硬接。
                Color c = GetGradientColor(_barT[i], intensity);
                c.A = baseAlpha;
                session.DrawLine(inner, outer, c, lineWidth);

                // Peak cap.
                float capRadius = _spectrumInner + _peaks[i] * spectrumRange + lineWidth * 0.6f;
                var cap = new Vector2(_centerX + cos * capRadius, _centerY + sin * capRadius);
                c.A = (byte)(baseAlpha * 0.85f);
                session.FillCircle(cap, lineWidth * 0.42f, c);

                // Mirrored inner bars, subtler.
                var inner2 = new Vector2(_centerX + cos * (_spectrumInner - 6f), _centerY + sin * (_spectrumInner - 6f));
                var inner3 = new Vector2(_centerX + cos * (_spectrumInner - 6f - intensity * spectrumRange * 0.28f),
                                         _centerY + sin * (_spectrumInner - 6f - intensity * spectrumRange * 0.28f));
                c.A = (byte)(baseAlpha * 0.35f);
                session.DrawLine(inner2, inner3, c, lineWidth * 0.7f);
            }
        }

        private void DrawAlbumArt(CanvasDrawingSession session)
        {
            if (_albumArt == null && _previousAlbumArt == null) return;
            // Quantize the pulse radius so the clip geometry is only rebuilt when the
            // quantized value flips (avoids allocating a new geometry every frame).
            float radius = MathF.Round(_albumRadius * (1f + (_services.Settings.CoverPulseEnabled ? Math.Clamp(_bass, 0f, 1f) * 0.05f : 0f)) * 2f) * 0.5f;
            if (_clipDirty || _clipCircleRadius != radius)
            {
                _clipCircle?.Dispose();
                _clipCircle = CanvasGeometry.CreateCircle(session, _centerX, _centerY, radius);
                _clipCircleRadius = radius;
                _clipDirty = false;
            }

            float progress = 1f - MathF.Pow(1f - _coverTransition, 3);
            Matrix3x2 transform = session.Transform;
            try
            {
                session.Transform = Matrix3x2.CreateRotation(_rotation * 0.25f, new Vector2(_centerX, _centerY)) * transform;
                using (session.CreateLayer(1f, _clipCircle))
                {
                    // ImageSwitcher.ScaleInOut: old 1 → .8, new .85 → 1, over 350 ms.
                    DrawCover(session, _previousAlbumArt, radius, 1f - 0.2f * progress, 1f - progress);
                    DrawCover(session, _albumArt, radius, 0.85f + 0.15f * progress, progress);
                }
            }
            finally { session.Transform = transform; }
        }

        private void DrawCover(CanvasDrawingSession session, CanvasBitmap? bitmap, float radius, float scale, float opacity)
        {
            if (bitmap == null || opacity <= 0) return;
            float aspect = (float)(bitmap.Size.Width / bitmap.Size.Height);
            float drawWidth, drawHeight;
            if (aspect > 1f)
            {
                drawHeight = radius * 2f;
                drawWidth = drawHeight * aspect;
            }
            else
            {
                drawWidth = radius * 2f;
                drawHeight = drawWidth / aspect;
            }

            Matrix3x2 transform = session.Transform;
            try
            {
                session.Transform = Matrix3x2.CreateScale(scale, new Vector2(_centerX, _centerY)) * transform;
                using var clip = session.CreateLayer(1f, _clipCircle);
                session.DrawImage(
                    bitmap,
                    new Rect(_centerX - drawWidth * 0.5f, _centerY - drawHeight * 0.5f, drawWidth, drawHeight),
                    new Rect(0, 0, bitmap.Size.Width, bitmap.Size.Height),
                    _services.Settings.CoverOpacity * opacity,
                    CanvasImageInterpolation.Linear);
            }
            finally { session.Transform = transform; }
        }

        private void UpdateSubtitleState(bool lyricsEnabled)
        {
            if (!lyricsEnabled || _services.Playback is not { } playback)
            {
                if (_subtitleLineIndex != -1 || _subtitleSong != null)
                {
                    _subtitleSong = null;
                    _subtitleLineIndex = -1;
                    _subtitleLayoutDirty = true;
                }
                return;
            }

            string family = _services.Settings.SubtitleFontFamily;
            if (!string.Equals(_subtitleFontFamily, family, StringComparison.Ordinal))
            {
                _subtitleFontFamily = family;
                _subtitleLayoutDirty = true;
            }

            FoliaSong song = playback.Song;
            int active = -1;
            if (song.Title.Length > 0 && song.Lines.Length > 0)
            {
                double position = playback.Clock.Now;
                active = _subtitleLookup.FindActive(song.Lines, position);
            }

            if (!ReferenceEquals(song, _subtitleSong) || active != _subtitleLineIndex)
            {
                _subtitleSong = song;
                _subtitleLineIndex = active;
                _subtitleLayoutDirty = true;
            }
        }

        private void RebuildSubtitleLayouts()
        {
            _subtitleLayoutDirty = false;
            _subtitleOriginalLayout?.Dispose();
            _subtitleOriginalLayout = null;
            _subtitleTranslationLayout?.Dispose();
            _subtitleTranslationLayout = null;
            _textLayerDirty = true;

            if (!_appliedLyricsEnabled || _width <= 0f || _height <= 0f || _subtitleSong == null
                || (uint)_subtitleLineIndex >= (uint)_subtitleSong.Lines.Length)
            {
                return;
            }

            FoliaLine line = _subtitleSong.Lines[_subtitleLineIndex];
            string originalText = line.Text.Trim();
            string translationText = line.Translation.Trim();
            if (originalText.Length == 0 && translationText.Length == 0) return;

            float usableHeight = LyricSubtitleLayout.UsableHeight(_height, _appliedBottomInsetDip);
            float baseFont = LyricSubtitleLayout.FontSize(_appliedSubtitleFontSize, _width);
            float maxWidth = MathF.Max(1f, _width * LyricSubtitleLayout.MaxWidthRatio);
            float margin = LyricSubtitleLayout.BottomMargin(usableHeight);
            float gap = LyricSubtitleLayout.LineGap(usableHeight, originalText.Length > 0, translationText.Length > 0, baseFont);
            string family = string.IsNullOrWhiteSpace(_subtitleFontFamily) ? LyricSubtitleLayout.DefaultFontFamily : _subtitleFontFamily;
            var weight = new FontWeight { Weight = LyricSubtitleLayout.DefaultFontWeight };

            _subtitleOriginalFormat ??= new CanvasTextFormat
            {
                HorizontalAlignment = CanvasHorizontalAlignment.Left,
                VerticalAlignment = CanvasVerticalAlignment.Top,
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            _subtitleTranslationFormat ??= new CanvasTextFormat
            {
                HorizontalAlignment = CanvasHorizontalAlignment.Left,
                VerticalAlignment = CanvasVerticalAlignment.Top,
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            _subtitleOriginalFormat.FontFamily = family;
            _subtitleOriginalFormat.FontWeight = weight;
            _subtitleTranslationFormat.FontFamily = family;
            _subtitleTranslationFormat.FontWeight = weight;

            float originalFont = baseFont;
            float translationFont = baseFont * LyricSubtitleLayout.TranslationFontScale;
            CanvasTextLayout? originalLayout = null;
            CanvasTextLayout? translationLayout = null;
            try
            {
                originalLayout = CreateFittedSubtitleLayout(originalText, _subtitleOriginalFormat, ref originalFont, maxWidth);
                translationLayout = CreateFittedSubtitleLayout(translationText, _subtitleTranslationFormat, ref translationFont, maxWidth);

                float originalHeight = originalLayout != null ? (float)originalLayout.LayoutBounds.Height : 0f;
                float translationHeight = translationLayout != null ? (float)translationLayout.LayoutBounds.Height : 0f;
                float reservedBand = usableHeight > _contentHeight ? MathF.Max(1f, usableHeight - _contentHeight - margin - gap) : usableHeight - 2f * margin - gap;
                float maxTotalHeight = MathF.Max(1f, MathF.Min(usableHeight - 2f * margin - gap, reservedBand));
                float totalHeight = originalHeight + translationHeight;
                if (totalHeight > maxTotalHeight && totalHeight > 0f)
                {
                    float verticalScale = maxTotalHeight / totalHeight;
                    originalLayout?.Dispose();
                    translationLayout?.Dispose();
                    originalLayout = null;
                    translationLayout = null;
                    originalFont = MathF.Max(6f, originalFont * verticalScale);
                    translationFont = MathF.Max(6f, translationFont * verticalScale);
                    originalLayout = CreateSubtitleLayout(originalText, _subtitleOriginalFormat, originalFont);
                    translationLayout = CreateSubtitleLayout(translationText, _subtitleTranslationFormat, translationFont);
                    originalHeight = originalLayout != null ? (float)originalLayout.LayoutBounds.Height : 0f;
                    translationHeight = translationLayout != null ? (float)translationLayout.LayoutBounds.Height : 0f;
                }

                float bottom = usableHeight - margin;
                if (translationLayout != null)
                {
                    Rect bounds = translationLayout.LayoutBounds;
                    _subtitleTranslationPos = new Vector2(
                        (_width - (float)bounds.Width) * 0.5f - (float)bounds.X,
                        bottom - (float)bounds.Height - (float)bounds.Y);
                }
                if (originalLayout != null)
                {
                    Rect bounds = originalLayout.LayoutBounds;
                    float originalBottom = translationLayout != null ? bottom - translationHeight - gap : bottom;
                    _subtitleOriginalPos = new Vector2(
                        (_width - (float)bounds.Width) * 0.5f - (float)bounds.X,
                        originalBottom - (float)bounds.Height - (float)bounds.Y);
                }

                _subtitleOriginalLayout = originalLayout;
                _subtitleTranslationLayout = translationLayout;
                originalLayout = null;
                translationLayout = null;
            }
            finally
            {
                originalLayout?.Dispose();
                translationLayout?.Dispose();
            }
        }

        private CanvasTextLayout? CreateFittedSubtitleLayout(string text, CanvasTextFormat format, ref float fontSize, float maxWidth)
        {
            CanvasTextLayout? layout = CreateSubtitleLayout(text, format, fontSize);
            if (layout == null) return null;
            float width = (float)layout.LayoutBounds.Width;
            if (width > maxWidth && width > 0f)
            {
                float fitted = MathF.Max(6f, fontSize * (maxWidth / width));
                layout.Dispose();
                fontSize = fitted;
                layout = CreateSubtitleLayout(text, format, fontSize);
            }
            return layout;
        }

        private CanvasTextLayout? CreateSubtitleLayout(string text, CanvasTextFormat format, float fontSize)
        {
            if (text.Length == 0) return null;
            format.FontSize = MathF.Max(6f, fontSize);
            return new CanvasTextLayout(Device, text, format, 16384f, 1024f);
        }

        private void DrawTextShadows(CanvasDrawingSession session, bool drawTrackText, bool drawSubtitle)
        {
            float opacity = Math.Clamp(_services.Settings.FontOpacity, 0f, 1f);
            float strength = Math.Clamp(_services.Settings.FontShadow, 0f, 100f) / 100f;
            bool drawTrackShadow = drawTrackText && (byte)(255 * opacity * _textFade) > 0
                && (_titleLayout != null || _artistLayout != null || _timeLayout != null);
            if (opacity <= 0f || strength <= 0f || (!drawTrackShadow && !drawSubtitle)
                || !EnsureTextLayer(opacity, drawTrackShadow))
            {
                ReleaseTextLayer();
                return;
            }

            // Generate the two soft shadows from the white text layer's alpha.
            _shadowInner ??= new ShadowEffect { Source = _textLayer, BlurAmount = 6f };
            _shadowOuter ??= new ShadowEffect { Source = _textLayer, BlurAmount = 16f };
            Color textColor = _textColor;
            if (_shadowTextColor != textColor || _shadowStrength != strength)
            {
                _shadowTextColor = textColor;
                _shadowStrength = strength;
                byte red = (byte)(255 - textColor.R);
                byte green = (byte)(255 - textColor.G);
                byte blue = (byte)(255 - textColor.B);
                _shadowInner.ShadowColor = Color.FromArgb((byte)(255 * strength * 0.85f), red, green, blue);
                _shadowOuter.ShadowColor = Color.FromArgb((byte)(255 * strength * 0.45f), red, green, blue);
            }
            var old = session.Transform;
            try
            {
                session.Transform = Matrix3x2.CreateTranslation(_textLayerOrigin + new Vector2(1.5f, 1.5f)) * old;
                session.DrawImage(_shadowInner);
                session.Transform = Matrix3x2.CreateTranslation(_textLayerOrigin + new Vector2(4f, 4f)) * old;
                session.DrawImage(_shadowOuter);
            }
            finally { session.Transform = old; }
        }

        private void DrawTrackInfoForeground(CanvasDrawingSession session)
        {
            byte alpha = (byte)(255 * Math.Clamp(_services.Settings.FontOpacity, 0f, 1f) * _textFade);
            if (alpha == 0) return;

            Color textColor = _textColor;
            textColor.A = alpha;

            GetTextPositions(out Vector2 titlePos, out Vector2 artistPos, out Vector2 timePos);

            if (_titleLayout != null)
            {
                _titleText.Draw(session, titlePos, textColor);
            }
            if (_artistLayout != null)
            {
                Color artistColor = textColor;
                artistColor.A = (byte)(alpha * 0.62f);
                _artistText.Draw(session, artistPos, artistColor);
            }

            double duration = _services.Media.Duration.TotalSeconds;
            if (duration > 1.0 && _timeLayout != null)
            {
                Color timeColor = textColor;
                timeColor.A = (byte)(alpha * 0.45f);
                session.DrawTextLayout(_timeLayout, timePos, timeColor);
            }
        }

        private void DrawSubtitleForeground(CanvasDrawingSession session)
        {
            float opacity = Math.Clamp(_services.Settings.FontOpacity, 0f, 1f);
            if (opacity <= 0f) return;

            Color originalColor = _textColor;
            originalColor.A = (byte)(255 * opacity * LyricSubtitleLayout.OriginalOpacity);
            if (_subtitleOriginalLayout != null)
            {
                session.DrawTextLayout(_subtitleOriginalLayout, _subtitleOriginalPos, originalColor);
            }

            if (_subtitleTranslationLayout != null)
            {
                Color translationColor = _textColor;
                translationColor.A = (byte)(255 * opacity * LyricSubtitleLayout.TranslationOpacity);
                session.DrawTextLayout(_subtitleTranslationLayout, _subtitleTranslationPos, translationColor);
            }
        }

        /// <summary>三段文字的绘制位置（DrawTrackInfo 与离屏层共用同一套布局）。
        /// 注意按"布局框宽"定位：DrawTextLayout 绘制整个布局框（文字已在框内居中），
        /// 若按 LayoutBounds.Width（紧凑宽）定位会系统性右偏 (框宽-文字宽)/2。</summary>
        private void GetTextPositions(out Vector2 titlePos, out Vector2 artistPos, out Vector2 timePos)
        {
            float frameWidth = TextFrameWidth;
            float frameX = _centerX - frameWidth * 0.5f;
            float textY = _centerY + _outerRadius * 0.70f;
            titlePos = _titleLayout != null
                ? new Vector2(frameX, textY)
                : default;
            float fontSize = TrackFontSize;
            if (!string.IsNullOrEmpty(_title) || _titleText.IsAnimating) textY += fontSize * 1.4f;
            artistPos = _artistLayout != null
                ? new Vector2(frameX, textY)
                : default;
            if (!string.IsNullOrEmpty(_artist) || _artistText.IsAnimating) textY += fontSize * 0.82f * 1.4f;
            timePos = _timeLayout != null
                ? new Vector2(frameX, textY + 2f)
                : default;
        }

        // Crop static text to pixel-aligned glyph bounds and reuse texture capacity
        // across resize. Animated glyphs can leave their layout bounds.
        private bool EnsureTextLayer(float opacity, bool drawTrackText)
        {
            if (_width <= 0 || _height <= 0) return false;
            float dpi = _control.Dpi;
            if (_textLayer != null && !_textLayerDirty && _textLayerDpi == dpi) return true;

            GetTextPositions(out Vector2 titlePos, out Vector2 artistPos, out Vector2 timePos);
            float scale = dpi / 96f;
            int canvasWidth = (int)MathF.Round(_width * scale);
            int canvasHeight = (int)MathF.Round(_height * scale);
            int left = 0, top = 0, right = canvasWidth, bottom = canvasHeight;
            const int block = 64;
            bool fullSize = drawTrackText && (_titleText.IsAnimating || _artistText.IsAnimating);
            if (!fullSize)
            {
                Rect ink = default;
                if (drawTrackText)
                {
                    ink = IncludeTextBounds(ink, _titleLayout, titlePos);
                    ink = IncludeTextBounds(ink, _artistLayout, artistPos);
                    ink = IncludeTextBounds(ink, _timeLayout, timePos);
                }
                ink = IncludeTextBounds(ink, _subtitleOriginalLayout, _subtitleOriginalPos);
                ink = IncludeTextBounds(ink, _subtitleTranslationLayout, _subtitleTranslationPos);
                if (ink.Width <= 0 || ink.Height <= 0) return false;

                const int padding = 2; // Preserve glyph antialiasing at the edges of the layer.
                // Align the crop to pixel blocks to keep blur sampling stable as the bounds move.
                left = Math.Max(0, ((int)Math.Floor(ink.Left * scale) - padding) / block * block);
                top = Math.Max(0, ((int)Math.Floor(ink.Top * scale) - padding) / block * block);
                right = Math.Min(canvasWidth, (int)Math.Ceiling(ink.Right * scale) + padding);
                bottom = Math.Min(canvasHeight, (int)Math.Ceiling(ink.Bottom * scale) + padding);
            }
            int width = right - left;
            int height = bottom - top;
            if (width <= 0 || height <= 0) return false;
            int availableWidth = canvasWidth - left;
            int availableHeight = canvasHeight - top;
            if (_textLayer == null || _textLayerDpi != dpi || _textLayerFullSize != fullSize
                || _textLayerWidth < width || _textLayerHeight < height
                || _textLayerWidth > availableWidth || _textLayerHeight > availableHeight)
            {
                // Reserve at most one small block beyond the visible static text.
                int layerWidth = Math.Min(availableWidth, (width + block - 1) / block * block);
                int layerHeight = Math.Min(availableHeight, (height + block - 1) / block * block);
                var next = new CanvasRenderTarget(Device, layerWidth / scale, layerHeight / scale, dpi);
                var previous = _textLayer;
                _textLayer = next;
                _textLayerDpi = dpi;
                _textLayerWidth = layerWidth;
                _textLayerHeight = layerHeight;
                _textLayerFullSize = fullSize;
                if (_shadowInner != null) _shadowInner.Source = next;
                if (_shadowOuter != null) _shadowOuter.Source = next;
                previous?.Dispose();
            }
            _textLayerOrigin = new Vector2(left / scale, top / scale);

            byte trackAlpha = (byte)(255 * opacity * _textFade);
            byte subtitleBaseAlpha = (byte)(255 * opacity);
            using (CanvasDrawingSession s = _textLayer.CreateDrawingSession())
            {
                s.Clear(Color.FromArgb(0, 0, 0, 0));
                s.Transform = Matrix3x2.CreateTranslation(-_textLayerOrigin);
                if (drawTrackText)
                {
                    Color white = Color.FromArgb(trackAlpha, 255, 255, 255);
                    if (_titleLayout != null) _titleText.Draw(s, titlePos, white);
                    if (_artistLayout != null)
                    {
                        white.A = (byte)(trackAlpha * 0.62f);
                        _artistText.Draw(s, artistPos, white);
                    }
                    if (_timeLayout != null)
                    {
                        white.A = (byte)(trackAlpha * 0.45f);
                        s.DrawTextLayout(_timeLayout, timePos, white);
                    }
                }
                if (_subtitleOriginalLayout != null)
                {
                    s.DrawTextLayout(_subtitleOriginalLayout, _subtitleOriginalPos,
                        Color.FromArgb((byte)(subtitleBaseAlpha * LyricSubtitleLayout.OriginalOpacity), 255, 255, 255));
                }
                if (_subtitleTranslationLayout != null)
                {
                    s.DrawTextLayout(_subtitleTranslationLayout, _subtitleTranslationPos,
                        Color.FromArgb((byte)(subtitleBaseAlpha * LyricSubtitleLayout.TranslationOpacity), 255, 255, 255));
                }
            }
            _textLayerDirty = false;
            return true;
        }

        private static Rect IncludeTextBounds(Rect area, CanvasTextLayout? layout, Vector2 position)
        {
            if (layout == null) return area;
            Rect ink = layout.DrawBounds;
            if (ink.Width <= 0 || ink.Height <= 0) return area;
            double left = ink.Left + position.X;
            double top = ink.Top + position.Y;
            if (area.Width <= 0) return new Rect(left, top, ink.Width, ink.Height);

            double right = Math.Max(area.Right, ink.Right + position.X);
            double bottom = Math.Max(area.Bottom, ink.Bottom + position.Y);
            left = Math.Min(area.Left, left);
            top = Math.Min(area.Top, top);
            return new Rect(left, top, right - left, bottom - top);
        }

        private void ReleaseTextLayer()
        {
            if (_textLayer == null) return;
            if (_shadowInner != null) _shadowInner.Source = null;
            if (_shadowOuter != null) _shadowOuter.Source = null;
            _textLayer.Dispose();
            _textLayer = null;
            _textLayerDirty = true;
        }


        private static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            int total = (int)seconds;
            return (total / 60).ToString() + ":" + (total % 60).ToString("00");
        }

        private void DrawPlainSpectrum(CanvasDrawingSession session, float width, float height)
        {
            float centerY = height * 0.5f;
            float maxHeight = height * 0.3f;
            float barWidth = width / _barCount;
            float lineWidth = MathF.Max(barWidth - 2f, 1.5f);
            byte baseAlpha = (byte)(255 * _services.Settings.SpectrumOpacity);
            float frequencySpan = 1f / MathF.Max(_barCount - 1, 1);

            for (int i = 0; i < _barCount; i++)
            {
                float intensity = Math.Clamp(_smoothed[i], 0f, 1f);
                float x = i * barWidth + barWidth * 0.5f;
                float barHeight = intensity * maxHeight;
                var top = new Vector2(x, centerY - barHeight);
                var bottom = new Vector2(x, centerY + barHeight);

                Color c = GetGradientColor(i * frequencySpan, intensity);
                c.A = baseAlpha;
                session.DrawLine(top, bottom, c, lineWidth);

                if (intensity > 0.08f)
                {
                    Color glow = c;
                    glow.A = (byte)(baseAlpha * 0.14f);
                    var glowTop = new Vector2(x, centerY - barHeight - 6f);
                    var glowBottom = new Vector2(x, centerY + barHeight + 6f);
                    session.DrawLine(glowTop, glowBottom, glow, barWidth);
                }

                float capY = centerY - Math.Clamp(_peaks[i], 0f, 1f) * maxHeight - 4f;
                c.A = (byte)(baseAlpha * 0.8f);
                session.FillCircle(new Vector2(x, capY), lineWidth * 0.45f, c);
            }
        }

        private static Color LerpColor(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (byte)(a.A + (b.A - a.A) * t),
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        /// <summary>HSV 空间插值（色相走最短路径）。调色板相邻色常跨越色相，
        /// RGB 线性插值的中段会掉进低饱和灰谷，看起来像色块之间"硬接"。</summary>
        private static Color LerpColorHsv(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            RgbToHsv(a, out float h1, out float s1, out float v1);
            RgbToHsv(b, out float h2, out float s2, out float v2);

            float dh = h2 - h1;
            if (dh > 180f) dh -= 360f;
            else if (dh < -180f) dh += 360f;

            return HsvToRgb(h1 + dh * t, s1 + (s2 - s1) * t, v1 + (v2 - v1) * t, (byte)Math.Clamp(a.A + (b.A - a.A) * t, 0f, 255f));
        }

        private static void RgbToHsv(Color c, out float h, out float s, out float v)
        {
            float r = c.R / 255f, g = c.G / 255f, b = c.B / 255f;
            float max = MathF.Max(r, MathF.Max(g, b));
            float min = MathF.Min(r, MathF.Min(g, b));
            float d = max - min;
            v = max;
            s = max <= 0f ? 0f : d / max;
            if (d <= 0f)
            {
                h = 0f;
            }
            else if (max == r)
            {
                h = 60f * (((g - b) / d) % 6f);
            }
            else if (max == g)
            {
                h = 60f * ((b - r) / d + 2f);
            }
            else
            {
                h = 60f * ((r - g) / d + 4f);
            }
            if (h < 0f) h += 360f;
        }

        private static Color HsvToRgb(float h, float s, float v, byte alpha)
        {
            h = h % 360f;
            if (h < 0f) h += 360f;
            float c = v * s;
            float x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
            float m = v - c;
            float r, g, b;
            switch ((int)(h / 60f))
            {
                case 0: r = c; g = x; b = 0f; break;
                case 1: r = x; g = c; b = 0f; break;
                case 2: r = 0f; g = c; b = x; break;
                case 3: r = 0f; g = x; b = c; break;
                case 4: r = x; g = 0f; b = c; break;
                default: r = c; g = 0f; b = x; break;
            }
            return Color.FromArgb(
                alpha,
                (byte)Math.Clamp((r + m) * 255f, 0f, 255f),
                (byte)Math.Clamp((g + m) * 255f, 0f, 255f),
                (byte)Math.Clamp((b + m) * 255f, 0f, 255f));
        }

        public void Dispose()
        {
            lock (_mediaGate)
            {
                if (_disposed) return;
                _disposed = true;
                ++_thumbnailVersion;
                _pendingMedia = null;
                _pendingCover?.Bitmap?.Dispose();
                _pendingCover = null;
            }
            _services.Media.MediaTextChanged -= OnMediaTextChanged;
            _services.Media.PlaybackChanged -= OnPlaybackChanged;
            _services.Media.TimelineChanged -= OnTimelineChanged;
            if (_adaptiveColorTimer is { } timer)
            {
                timer.Stop();
                timer.Tick -= OnAdaptiveColorTick;
                _adaptiveColorTimer = null;
            }
            ReleaseDeviceResources();
            _subtitleOriginalFormat?.Dispose();
            _subtitleTranslationFormat?.Dispose();
            _titleFormat?.Dispose();
            _artistFormat?.Dispose();
            _timeFormat?.Dispose();
        }

        private void ReleaseDeviceResources()
        {
            _deviceField = null;
            _titleText.ResetLayout();
            _artistText.ResetLayout();
            _timeLayout?.Dispose();
            _timeLayout = null;
            _subtitleOriginalLayout?.Dispose();
            _subtitleOriginalLayout = null;
            _subtitleTranslationLayout?.Dispose();
            _subtitleTranslationLayout = null;
            _clipCircle?.Dispose();
            _clipCircle = null;
            ReleaseTextLayer();
            _shadowInner?.Dispose();
            _shadowInner = null;
            _shadowOuter?.Dispose();
            _shadowOuter = null;
            _shadowStrength = 0;
            _albumArt?.Dispose();
            _albumArt = null;
            _previousAlbumArt?.Dispose();
            _previousAlbumArt = null;
        }
    }
}
