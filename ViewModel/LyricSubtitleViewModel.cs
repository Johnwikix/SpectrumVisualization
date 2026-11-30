using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Numerics;
using Windows.UI;
using Windows.UI.Text;
using WinExSpectrumTest.Effects;
using WinExSpectrumTest.Effects.Folia;
using WinExSpectrumTest.Effects.Sonic;
using WinExSpectrumTest.Model;

namespace WinExSpectrumTest.ViewModel;

/// <summary>UI-thread SDR subtitle overlay for Sonic Topography, matching Folia's bottom subtitle layout and timing.</summary>
public sealed partial class LyricSubtitleViewModel : ObservableObject, IDisposable
{
    private readonly FoliaPlaybackState _playback;
    private readonly AppSettings _settings;
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private LyricTimelineLookup _lookup;
    private FoliaSong? _song;
    private int _lineIndex = -2;
    private double _width;
    private double _height;
    private double _bottomInsetDip;
    private double _usableHeight = 1;
    private float _baseFont = AppSettings.SubtitleDefaultFontSize;
    private bool _active;
    private bool _disposed;

    [ObservableProperty] public partial string OriginalText { get; set; } = "";
    [ObservableProperty] public partial string TranslationText { get; set; } = "";
    [ObservableProperty] public partial Visibility OriginalVisibility { get; set; } = Visibility.Collapsed;
    [ObservableProperty] public partial Visibility TranslationVisibility { get; set; } = Visibility.Collapsed;
    [ObservableProperty] public partial double ContainerOpacity { get; set; }
    [ObservableProperty] public partial FontFamily SubtitleFontFamily { get; set; } = new(LyricSubtitleLayout.DefaultFontFamily);
    [ObservableProperty] public partial FontWeight SubtitleFontWeight { get; set; } = new() { Weight = LyricSubtitleLayout.DefaultFontWeight };
    [ObservableProperty] public partial SolidColorBrush OriginalBrush { get; set; } = new(Color.FromArgb(230, 240, 244, 255));
    [ObservableProperty] public partial SolidColorBrush TranslationBrush { get; set; } = new(Color.FromArgb(217, 214, 224, 245));
    [ObservableProperty] public partial double OriginalFontSize { get; set; } = AppSettings.SubtitleDefaultFontSize;
    [ObservableProperty] public partial double TranslationFontSize { get; set; } = AppSettings.SubtitleDefaultFontSize * LyricSubtitleLayout.TranslationFontScale;
    [ObservableProperty] public partial double MaxLineWidth { get; set; } = 800;
    [ObservableProperty] public partial double MaxContainerHeight { get; set; } = 120;
    [ObservableProperty] public partial double LineSpacing { get; set; }
    [ObservableProperty] public partial Thickness BottomPaddingMargin { get; set; } = new(0, 0, 0, 24);

    internal LyricSubtitleViewModel(FoliaPlaybackState playback, AppSettings settings, DispatcherQueue dispatcher)
    {
        _playback = playback;
        _settings = settings;
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Tick += OnTick;
        _settings.Changed += OnSettingsChanged;
        ApplyTypography();
        ApplyThemeColors();
    }

    public void SetActive(bool active)
    {
        if (_disposed || _active == active) return;
        _active = active;
        if (active)
        {
            Refresh();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
            ClearSubtitle();
        }
    }

    public void UpdateLayout(double width, double height, double bottomInsetDip)
    {
        if (_disposed || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0) return;

        _width = width;
        _height = height;
        _bottomInsetDip = bottomInsetDip;
        float safeInset = LyricSubtitleLayout.ClampBottomInset((float)bottomInsetDip, (float)height);
        float usableHeight = LyricSubtitleLayout.UsableHeight((float)height, safeInset);
        float baseFont = LyricSubtitleLayout.FontSize(_settings.SubtitleFontSize, (float)width);
        float margin = LyricSubtitleLayout.BottomMargin(usableHeight);

        _usableHeight = usableHeight;
        _baseFont = baseFont;
        OriginalFontSize = baseFont;
        TranslationFontSize = baseFont * LyricSubtitleLayout.TranslationFontScale;
        MaxLineWidth = Math.Max(1, width * LyricSubtitleLayout.MaxWidthRatio);
        MaxContainerHeight = Math.Max(1, usableHeight - 2 * margin);
        BottomPaddingMargin = new Thickness(0, 0, 0, safeInset + margin);
        UpdateLineSpacing();
    }

    private void OnTick(DispatcherQueueTimer sender, object args) => Refresh();

    private void OnSettingsChanged(string name)
    {
        if (_disposed) return;
        if (name is not (nameof(AppSettings.SubtitleFontFamily) or nameof(AppSettings.SubtitleFontSize) or nameof(AppSettings.SonicTheme)))
            return;
        if (!_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(() => OnSettingsChanged(name));
            return;
        }
        if (name == nameof(AppSettings.SubtitleFontFamily))
            ApplyTypography();
        if (name == nameof(AppSettings.SubtitleFontSize))
        {
            if (_width > 0 && _height > 0)
                UpdateLayout(_width, _height, _bottomInsetDip);
            else
            {
                _baseFont = LyricSubtitleLayout.FontSize(_settings.SubtitleFontSize, 0f);
                OriginalFontSize = _baseFont;
                TranslationFontSize = _baseFont * LyricSubtitleLayout.TranslationFontScale;
                UpdateLineSpacing();
            }
        }
        if (name == nameof(AppSettings.SonicTheme))
            ApplyThemeColors();
    }

    private void ApplyTypography()
    {
        string family = string.IsNullOrWhiteSpace(_settings.SubtitleFontFamily) ? LyricSubtitleLayout.DefaultFontFamily : _settings.SubtitleFontFamily;
        if (!string.Equals(SubtitleFontFamily.Source, family, StringComparison.Ordinal))
            SubtitleFontFamily = new FontFamily(family);
        if (SubtitleFontWeight.Weight != LyricSubtitleLayout.DefaultFontWeight)
            SubtitleFontWeight = new FontWeight { Weight = LyricSubtitleLayout.DefaultFontWeight };
    }

    private void ApplyThemeColors()
    {
        SonicPalette palette = SonicThemes.Resolve(_settings.SonicTheme);
        Vector3 warm = Vector3.Clamp(palette.WarmCore, Vector3.Zero, Vector3.One);
        Vector3 cool = Vector3.Clamp(palette.CoolCore, Vector3.Zero, Vector3.One);
        Vector3 primary = Vector3.Lerp(warm, Vector3.One, 0.80f);
        Vector3 secondary = Vector3.Lerp(Vector3.Lerp(cool, warm, 0.5f), Vector3.One, 0.72f);

        OriginalBrush = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Round(255 * LyricSubtitleLayout.OriginalOpacity),
            ToByte(primary.X), ToByte(primary.Y), ToByte(primary.Z)));
        TranslationBrush = new SolidColorBrush(Color.FromArgb(
            (byte)Math.Round(255 * LyricSubtitleLayout.TranslationOpacity),
            ToByte(secondary.X), ToByte(secondary.Y), ToByte(secondary.Z)));
    }

    private static byte ToByte(float channel) => (byte)Math.Clamp(MathF.Round(channel * 255f), 0f, 255f);

    private void Refresh()
    {
        if (!_active || _disposed) return;

        FoliaSong song = _playback.Song;
        int active = -1;
        if (song.Title.Length > 0 && song.Lines.Length > 0)
        {
            double position = _playback.Clock.Now;
            active = _lookup.FindActive(song.Lines, position);
        }

        if (ReferenceEquals(song, _song) && active == _lineIndex) return;
        _song = song;
        _lineIndex = active;

        if ((uint)active >= (uint)song.Lines.Length)
        {
            ContainerOpacity = 0;
            return;
        }

        FoliaLine line = song.Lines[active];
        string original = line.Text.Trim();
        string translation = line.Translation.Trim();
        if (original.Length == 0 && translation.Length == 0)
        {
            ContainerOpacity = 0;
            return;
        }

        OriginalText = original;
        TranslationText = translation;
        OriginalVisibility = original.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        TranslationVisibility = translation.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateLineSpacing();
        ContainerOpacity = 1;
    }

    private void ClearSubtitle()
    {
        _song = null;
        _lineIndex = -2;
        ClearSubtitleText();
    }

    private void ClearSubtitleText()
    {
        ContainerOpacity = 0;
        OriginalText = "";
        TranslationText = "";
        OriginalVisibility = Visibility.Collapsed;
        TranslationVisibility = Visibility.Collapsed;
        LineSpacing = 0;
    }

    private void UpdateLineSpacing()
    {
        LineSpacing = LyricSubtitleLayout.LineGap(
            (float)_usableHeight,
            OriginalVisibility == Visibility.Visible,
            TranslationVisibility == Visibility.Visible,
            _baseFont);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _active = false;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _settings.Changed -= OnSettingsChanged;
        ClearSubtitle();
    }
}
