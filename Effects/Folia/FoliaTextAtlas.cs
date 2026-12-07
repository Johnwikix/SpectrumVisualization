using WinExSpectrumTest.Service;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.Geometry;
using System.Runtime.InteropServices;
using Windows.UI;
using Windows.UI.Text;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaGlyph(float U, float V, float Uw, float Vh, float Width, float Height,
    float Advance, float BearingX, float BearingY, float CanvasCenterY = 0, float LineHeight = 1.32f, int Page = 0, float AlphabeticBaseline = 0);
internal readonly record struct FoliaPreparedGlyph(FoliaGlyph Glyph, float Offset, double Start, double End, int Word, int Index, Vector3? ActiveColor = null);
internal readonly record struct FoliaTextBounds(float Left, float Top, float Right, float Bottom)
{
    internal float Width => Right - Left;
    internal float Height => Bottom - Top;

    internal static FoliaTextBounds Measure(ReadOnlySpan<FoliaPreparedGlyph> glyphs)
    {
        if (glyphs.IsEmpty) return default;
        float left = float.PositiveInfinity, top = float.PositiveInfinity;
        float right = float.NegativeInfinity, bottom = float.NegativeInfinity;
        foreach (ref readonly var glyph in glyphs)
        {
            float x = glyph.Offset + glyph.Glyph.BearingX, y = glyph.Glyph.BearingY;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + glyph.Glyph.Width);
            bottom = Math.Max(bottom, y + glyph.Glyph.Height);
        }
        return new(left, top, right, bottom);
    }
}

internal sealed record FoliaPreparedLine(FoliaLine Source, FoliaPreparedGlyph[] Glyphs, float Width, FoliaPreparedGlyph[] Translation, float TranslationWidth)
{
    internal FoliaGlyph[] TiltItalic { get; init; } = [];
    internal FoliaTextBounds OriginalBounds { get; } = FoliaTextBounds.Measure(Glyphs);
    internal FoliaTextBounds TranslationBounds { get; } = FoliaTextBounds.Measure(Translation);
    private readonly FoliaPreparedGlyph[]? _subtitleGlyphs;
    private readonly FoliaPreparedGlyph[]? _subtitleTranslation;
    private readonly FoliaTextBounds? _subtitleOriginalBounds;
    private readonly FoliaTextBounds? _subtitleTranslationBounds;
    internal FoliaPreparedGlyph[] SubtitleGlyphs
    {
        get => _subtitleGlyphs ?? Glyphs;
        init
        {
            _subtitleGlyphs = ReferenceEquals(value, Glyphs) ? null : value;
            _subtitleOriginalBounds = _subtitleGlyphs != null ? FoliaTextBounds.Measure(_subtitleGlyphs) : null;
        }
    }
    internal FoliaPreparedGlyph[] SubtitleTranslation
    {
        get => _subtitleTranslation ?? Translation;
        init
        {
            _subtitleTranslation = ReferenceEquals(value, Translation) ? null : value;
            _subtitleTranslationBounds = _subtitleTranslation != null ? FoliaTextBounds.Measure(_subtitleTranslation) : null;
        }
    }
    internal FoliaTextBounds SubtitleOriginalBounds => _subtitleOriginalBounds ?? OriginalBounds;
    internal FoliaTextBounds SubtitleTranslationBounds => _subtitleTranslationBounds ?? TranslationBounds;
}

/// <summary>Scene layouts reference reusable glyph tiles. A private CPU atlas remains available for capacity fallback.</summary>
internal sealed class FoliaTextAtlas : IDisposable
{
    private FoliaPixelBuffer? _distancePixels, _shadowPixels;
    private int _owners = 1;
    private int _initialOwnerReleased;
    private readonly FoliaGlyphStore? _store;
    private IReadOnlyDictionary<string, FoliaGlyph> _italicGlyphs = new Dictionary<string, FoliaGlyph>();
    internal FoliaCachedGlyph[] SharedGlyphs { get; private set; } = [];
    internal IReadOnlyDictionary<FoliaGlyph, FoliaLumiereGeometry.LightAnchors>? PrivateLumiereAnchors { get; private set; }
    internal bool IsShared => _store != null;
    internal static FoliaTextAtlas Placeholder { get; } = new();

    private FoliaTextAtlas()
    {
        Seed = "";
        Width = Height = 1;
        _distancePixels = new(8);
        _shadowPixels = new(1);
        CharacterGlyphs = new Dictionary<string, FoliaGlyph>();
        Lines = [];
        Timeline = new(Lines);
        Title = Artist = MonetTitle = [];
        ChatTimestamps = [];
        ChatTimestampWidths = [];
        ChatSenders = [];
    }
    private static long _nextIdentity;
    internal long Identity { get; } = System.Threading.Interlocked.Increment(ref _nextIdentity);
    internal void ReleaseDistancePixels()
    {
        DetachDistancePixels()?.Dispose();
    }
    internal FoliaPixelBuffer? DetachDistancePixels() => Interlocked.Exchange(ref _distancePixels, null);
    internal FoliaTextAtlas Retain()
    {
        if (Interlocked.Increment(ref _owners) <= 1)
        {
            Interlocked.Decrement(ref _owners);
            throw new ObjectDisposedException(nameof(FoliaTextAtlas));
        }
        return this;
    }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _initialOwnerReleased, 1) == 0) ReleaseLease();
    }
    // Each prepared scene releases its own lease once. Dispose separately owns the
    // constructor/preparation lease, and remains idempotent even while a scene is active.
    internal void ReleaseLease()
    {
        if (Interlocked.Decrement(ref _owners) != 0) return;
        ReleaseDistancePixels();
        _shadowPixels?.Dispose();
        _shadowPixels = null;
        _store?.Release(SharedGlyphs);
    }
    internal FoliaPreparedGlyph[] MonetTitle { get; }
    internal bool HasMachiCard { get; }
    internal string NativeDecor { get; } = "";
    internal FoliaPreparedGlyph[] MachiCardTitle { get; } = [];
    internal FoliaPreparedGlyph[] MachiCardArtist { get; } = [];
    internal float MachiCardTitleWidth { get; }
    internal float MachiCardArtistWidth { get; }
    internal bool HasKeywords { get; }
    internal float MonetTitleWidth { get; }
    internal FoliaPreparedGlyph[][] ChatTimestamps { get; }
    internal float[] ChatTimestampWidths { get; }
    internal string Seed
    {
        get;
    }
    internal IReadOnlyDictionary<string, FoliaGlyph> CharacterGlyphs { get; private set; } = null!;
    internal FoliaChatSender[] ChatSenders
    {
        get;
    }
    private const float Em = 96;
    private const int Padding = 24;
    internal const float GlyphPaddingEm = Padding / Em;
    private float? _wenflashReferenceInkMidpoint;

    internal float WenflashReferenceInkMidpoint(CanvasDevice device, CanvasTextFormat format)
    {
        if (_wenflashReferenceInkMidpoint is { } inkMidpoint) return inkMidpoint;
        // Pixi centers each line on the ink of this reference string about its alphabetic
        // baseline. Measure it once for the atlas's font and weight using native shaping.
        using var reference = new CanvasTextLayout(device, "|ÉqÅM", format, 2048, 256);
        var ink = reference.DrawBounds;
        var (baseline, _) = FoliaDistanceField.TextMetrics(reference);
        inkMidpoint = ((float)(ink.Y + ink.Height * .5) - baseline) / format.FontSize;
        _wenflashReferenceInkMidpoint = inkMidpoint;
        return inkMidpoint;
    }
    internal int Width
    {
        get;
    }
    internal int Height
    {
        get;
    }
    internal Span<byte> ShadowPixels => _shadowPixels == null ? [] : _shadowPixels.Span;
    internal Span<byte> Pixels => _distancePixels == null ? [] : _distancePixels.Span;
    internal FoliaPreparedLine[] Lines
    {
        get;
    }
    internal FoliaLineTimingIndex Timeline { get; }
    internal FoliaPreparedGlyph[] Title
    {
        get;
    }
    internal FoliaPreparedGlyph[] Artist
    {
        get;
    }
    internal float TitleWidth
    {
        get;
    }
    internal float ArtistWidth
    {
        get;
    }

    internal bool HasItalicGlyphs(IReadOnlySet<string> characters)
    {
        foreach (string character in characters)
            if (!_italicGlyphs.ContainsKey(character)) return false;
        return true;
    }
    internal FoliaTextAtlas(FoliaSong song, string family, int weight, CancellationToken token = default, bool includeItalics = false,
        FoliaGlyphStore? store = null, IReadOnlySet<string>? italicCharacters = null, bool includeMachi = false,
        string nativeDecor = "", string? subtitleFamily = null, int? subtitleWeight = null)
    {
        _store = store;
        try
        {
            Seed = song.Title.StartsWith("Folia ·", StringComparison.Ordinal) ? "spectrum-reference" : song.Title + "\n" + song.Artist;
            HasKeywords = song.KeywordRanges.Length > 0;
            HasMachiCard = includeMachi;
            NativeDecor = nativeDecor;
            const int MachiCardWeight = 700;
            string machiTitle = includeMachi ? $"♪ {song.Title}" : "";
            string effectiveSubtitleFamily = string.IsNullOrWhiteSpace(subtitleFamily) ? family : subtitleFamily.Trim();
            int effectiveSubtitleWeight = subtitleWeight is int sw ? Math.Clamp(sw, 100, 900) : weight;
            bool separateSubtitle = !string.Equals(effectiveSubtitleFamily, family, StringComparison.OrdinalIgnoreCase)
                || effectiveSubtitleWeight != weight;
            var characters = new SortedSet<string>(StringComparer.Ordinal);
            var subtitleCharacters = separateSubtitle ? new SortedSet<string>(StringComparer.Ordinal) : null;
            AddCharacters(characters, song.Title);
            AddCharacters(characters, song.Artist);
            AddCharacters(characters, "0123456789:");
            if (nativeDecor == "hanabi")
                AddCharacters(characters, "HANABI花火No.–/!?( )");
            if (nativeDecor == "metaphor")
                AddCharacters(characters, "()+=,./:<=>ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz°²³¹Å×ħΔΣαβγθλμνπχ—⁰⁴⁶⁺⁻ⁿ₀₁₂₃ℓ→−√≥");
            if (includeMachi && weight == MachiCardWeight)
                AddCharacters(characters, machiTitle);
            foreach (var line in song.Lines)
            {
                AddCharacters(characters, line.Text);
                AddCharacters(characters, line.Translation);
                if (subtitleCharacters != null)
                {
                    AddCharacters(subtitleCharacters, line.Text);
                    AddCharacters(subtitleCharacters, line.Translation);
                }
                foreach (var word in line.Words)
                    AddCharacters(characters, word.Text);
            }
            // Mode-specific CSS headings and timestamps have fixed weights; retain their real outlines.
            var requests = new List<(string Family, string Text, int Weight, bool Italic, bool Subtitle)>();
            foreach (string text in characters)
                requests.Add((family, text, weight, false, false));
            if (weight != 600)
            {
                var titleCharacters = new SortedSet<string>(StringComparer.Ordinal);
                AddCharacters(titleCharacters, song.Title);
                foreach (string text in titleCharacters)
                    requests.Add((family, text, 600, false, false));
            }
            if (weight != 500)
                foreach (char digit in "0123456789:")
                    requests.Add((family, digit.ToString(), 500, false, false));
            if (includeMachi && weight != MachiCardWeight)
            {
                var machiCharacters = new SortedSet<string>(StringComparer.Ordinal);
                AddCharacters(machiCharacters, machiTitle);
                AddCharacters(machiCharacters, song.Artist);
                foreach (string text in machiCharacters)
                    requests.Add((family, text, MachiCardWeight, false, false));
            }
            if (includeItalics)
                foreach (string text in characters)
                    if (italicCharacters == null || italicCharacters.Contains(text)) requests.Add((family, text, weight, true, false));
            if (subtitleCharacters != null)
                foreach (string text in subtitleCharacters)
                    requests.Add((effectiveSubtitleFamily, text, effectiveSubtitleWeight, false, true));
            var glyphs = new Dictionary<string, FoliaGlyph>(characters.Count, StringComparer.Ordinal);
            var titleGlyphs = weight == 600 ? glyphs : new Dictionary<string, FoliaGlyph>(StringComparer.Ordinal);
            var italicGlyphs = new Dictionary<string, FoliaGlyph>(characters.Count, StringComparer.Ordinal);
            var timestampGlyphs = weight == 500 ? glyphs : new Dictionary<string, FoliaGlyph>(StringComparer.Ordinal);
            var machiGlyphs = includeMachi && weight != MachiCardWeight ? new Dictionary<string, FoliaGlyph>(StringComparer.Ordinal) : glyphs;
            var subtitleGlyphs = subtitleCharacters != null ? new Dictionary<string, FoliaGlyph>(subtitleCharacters.Count, StringComparer.Ordinal) : glyphs;
            if (store != null)
            {
                Width = Height = FoliaGlyphStore.PageSize;
                SharedGlyphs = new FoliaCachedGlyph[requests.Count];
                var missing = new List<int>();
                for (int i = 0; i < requests.Count; i++)
                {
                    var request = requests[i];
                    if (store.TryAcquire(new(request.Family, request.Weight, request.Italic, request.Text), out var found)) SharedGlyphs[i] = found!;
                    else missing.Add(i);
                }
                if (missing.Count > 0)
                {
                    // Cache hits need neither a new graphics device nor per-worker font objects.
                    using var device = new CanvasDevice();
                    Parallel.For(0, missing.Count, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 4 },
                        () => new GlyphWorker(family, 0), (i, _, worker) =>
                        {
                            i = missing[i];
                            var request = requests[i];
                            var key = new FoliaGlyphKey(request.Family, request.Weight, request.Italic, request.Text);
                            SharedGlyphs[i] = store.Acquire(key, () =>
                            {
                                worker.Format.FontFamily = request.Family;
                                worker.Format.FontWeight = new FontWeight { Weight = (ushort)request.Weight };
                                worker.Format.FontStyle = request.Italic ? FontStyle.Italic : FontStyle.Normal;
                                using var layout = new CanvasTextLayout(device, request.Text, worker.Format, 2048, 256);
                                var bounds = layout.DrawBounds;
                                using var geometry = CanvasGeometry.CreateText(layout);
                                float center = FoliaDistanceField.CanvasMiddleCenter(layout, Em, out float baseline);
                                return new FoliaGlyphSource(new FoliaGlyphOutline(geometry),
                                    Math.Max(1, (int)Math.Ceiling(bounds.Width) + Padding * 2),
                                    Math.Max(1, (int)Math.Ceiling(bounds.Height) + Padding * 2),
                                    Padding - (float)bounds.X, Padding - (float)bounds.Y,
                                    (float)layout.LayoutBoundsIncludingTrailingWhitespace.Width,
                                    (float)bounds.X - Padding, (float)bounds.Y - Padding,
                                    center, (float)layout.LayoutBounds.Height / Em, baseline);
                            });
                            return worker;
                        }, static worker => worker.Dispose());
                }
                for (int i = 0; i < requests.Count; i++)
                {
                    var request = requests[i];
                    var destination = request.Subtitle ? subtitleGlyphs : request.Italic ? italicGlyphs : GlyphsForWeight(request.Weight);
                    destination[request.Text] = SharedGlyphs[i].Glyph;
                }
                store.PrepareCpuTiles(SharedGlyphs, token);
            }
            else
            {
                using var device = new CanvasDevice();
                using var format = new CanvasTextFormat
                {
                    FontFamily = family, FontSize = Em,
                    FontWeight = new FontWeight { Weight = (ushort)Math.Clamp(weight, 100, 900) },
                    WordWrapping = CanvasWordWrapping.NoWrap, VerticalAlignment = CanvasVerticalAlignment.Top
                };
                // A shelf atlas preserves actual glyph bounds, including combining marks and italic overhang.
                var entries = new List<(string Family, string Text, int Weight, bool Italic, bool Subtitle, int X, int Y, int Width, int Height, float Advance, float XBearing, float YBearing)>();
                Width = requests.Count > 256 ? 2048 : 1024;
                int x = 0, y = 0, row = 0;
                foreach (var request in requests)
                {
                    token.ThrowIfCancellationRequested();
                    string character = request.Text;
                    format.FontFamily = request.Family;
                    format.FontWeight = new FontWeight { Weight = (ushort)request.Weight };
                    format.FontStyle = request.Italic ? FontStyle.Italic : FontStyle.Normal;
                    using var layout = new CanvasTextLayout(device, character, format, 2048, 256);
                    var bounds = layout.DrawBounds;
                    int w = Math.Max(1, (int)Math.Ceiling(bounds.Width) + Padding * 2);
                    int h = Math.Max(1, (int)Math.Ceiling(bounds.Height) + Padding * 2);
                    if (w > Width)
                        continue;
                    if (x + w > Width)
                    {
                        x = 0;
                        y += row;
                        row = 0;
                    }
                    entries.Add((request.Family, character, request.Weight, request.Italic, request.Subtitle, x, y, w, h, (float)layout.LayoutBoundsIncludingTrailingWhitespace.Width,
                        (float)bounds.X, (float)bounds.Y));
                    x += w;
                    row = Math.Max(row, h);
                }
                Height = 64;
                while (Height < y + row)
                    Height *= 2;
                if (Height > 16384)
                    throw new InvalidOperationException("The lyric glyph atlas exceeds the D3D12 texture limit.");
                _distancePixels = new(checked(Width * Height * 8));
                var atlasPixels = MemoryMarshal.Cast<byte, Half>(Pixels);
                int maximumPixels = 0;
                foreach (var entry in entries)
                    maximumPixels = Math.Max(maximumPixels, entry.Width * entry.Height * 4);
                var kernel = FoliaGlyphShadow.Kernel(Em * .09f);
                _shadowPixels = new(checked(Width * Height));
                var tiles = new byte[entries.Count][];
                var metrics = new FoliaGlyph[entries.Count];
                // Outline conversion is CPU work. Bound concurrency and give each worker its own mutable format/scratch.
                // Only this cold preparation path uses Parallel; atlas packing and dictionaries remain single-owner.
                Parallel.For(0, entries.Count, new ParallelOptions
                {
                    CancellationToken = token, MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount / 2))
                }, () => new GlyphWorker(family, maximumPixels), (i, _, worker) =>
                {
                    var entry = entries[i];
                    worker.Format.FontFamily = entry.Family;
                    worker.Format.FontWeight = new FontWeight { Weight = (ushort)entry.Weight };
                    worker.Format.FontStyle = entry.Italic ? FontStyle.Italic : FontStyle.Normal;
                    using var layout = new CanvasTextLayout(device, entry.Text, worker.Format, 2048, 256);
                    using var outline = CanvasGeometry.CreateText(layout);
                    tiles[i] = FoliaGlyphCache.Get(outline, entry.Width, entry.Height, Padding - entry.XBearing, Padding - entry.YBearing,
                        worker.Field, worker.Coverage, worker.Horizontal, kernel);
                    float center = FoliaDistanceField.CanvasMiddleCenter(layout, Em, out float baseline);
                    metrics[i] = new((float)entry.X / Width, (float)entry.Y / Height,
                        (float)entry.Width / Width, (float)entry.Height / Height,
                        entry.Width / Em, entry.Height / Em, entry.Advance / Em,
                        (entry.XBearing - Padding) / Em, (entry.YBearing - Padding) / Em,
                        center, (float)layout.LayoutBounds.Height / Em, AlphabeticBaseline: baseline);
                    return worker;
                }, static worker => worker.Dispose());
                var anchors = new Dictionary<FoliaGlyph, FoliaLumiereGeometry.LightAnchors>(characters.Count);
                for (int i = 0; i < entries.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = entries[i];
                    byte[] tile = tiles[i];
                    int tilePixels = entry.Width * entry.Height;
                    var tileDistances = MemoryMarshal.Cast<byte, Half>(tile.AsSpan(0, tilePixels * 8));
                    var tileShadow = tile.AsSpan(tilePixels * 8);
                    if (!entry.Subtitle && !entry.Italic && entry.Weight == weight && !string.IsNullOrWhiteSpace(entry.Text))
                        anchors.TryAdd(metrics[i], FoliaLumiereGeometry.FindTileLightAnchors(tileDistances, entry.Width, entry.Height, Padding));
                    for (int rowIndex = 0; rowIndex < entry.Height; rowIndex++)
                    {
                        tileDistances.Slice(rowIndex * entry.Width * 4, entry.Width * 4)
                            .CopyTo(atlasPixels.Slice(((entry.Y + rowIndex) * Width + entry.X) * 4, entry.Width * 4));
                        tileShadow.Slice(rowIndex * entry.Width, entry.Width)
                            .CopyTo(ShadowPixels.Slice((entry.Y + rowIndex) * Width + entry.X, entry.Width));
                    }
                    var destinationGlyphs = entry.Subtitle ? subtitleGlyphs : entry.Italic ? italicGlyphs : GlyphsForWeight(entry.Weight);
                    destinationGlyphs[entry.Text] = metrics[i];
                }
                PrivateLumiereAnchors = anchors;
            }
            CharacterGlyphs = glyphs;
            _italicGlyphs = italicGlyphs;
            Lines = new FoliaPreparedLine[song.Lines.Length];
            for (int i = 0; i < Lines.Length; i++)
            {
                var line = song.Lines[i];
                var prepared = new List<FoliaPreparedGlyph>();
                var italics = new List<FoliaGlyph>();
                float offset = 0;
                int index = 0;
                int textOffset = 0;
                for (int wi = 0; wi < line.Words.Length; wi++)
                {
                    var word = line.Words[wi];
                    var enumerator = StringInfo.GetTextElementEnumerator(word.Text);
                    int count = StringInfo.ParseCombiningCharacters(word.Text).Length;
                    int inWord = 0;
                    while (enumerator.MoveNext())
                    {
                        string text = enumerator.GetTextElement();
                        if (!glyphs.TryGetValue(text, out var glyph))
                            continue;
                        // Real syllables keep exact timing; line-only words carry cold-path display estimates.
                        double start = word.Start + (word.End - word.Start) * inWord / Math.Max(1, count);
                        double end = word.Start + (word.End - word.Start) * (inWord + 1) / Math.Max(1, count);
                        inWord++;
                        Vector3? activeColor = null;
                        if (i < song.KeywordRanges.Length)
                            foreach (var range in song.KeywordRanges[i])
                                if (textOffset + enumerator.ElementIndex + text.Length > range.Start && textOffset + enumerator.ElementIndex < range.End)
                                {
                                    activeColor = range.Color;
                                    break;
                                }
                        prepared.Add(new(glyph, offset, start, Math.Max(start + .001, end), wi, index++, activeColor));
                        italics.Add(italicGlyphs.TryGetValue(text, out var italic) ? italic : glyph);
                        offset += glyph.Advance;
                    }
                    textOffset += word.Text.Length;
                }
                var preparedArray = prepared.ToArray();
                var translation = PrepareText(line.Translation, glyphs, out float translationWidth);
                var subtitleOriginal = separateSubtitle ? PrepareText(line.Text, subtitleGlyphs, out _) : preparedArray;
                var subtitleTranslation = separateSubtitle ? PrepareText(line.Translation, subtitleGlyphs, out _) : translation;
                Lines[i] = new(line, preparedArray, offset, translation, translationWidth)
                {
                    TiltItalic = italics.ToArray(),
                    SubtitleGlyphs = subtitleOriginal,
                    SubtitleTranslation = subtitleTranslation
                };
            }
            Timeline = new(Lines);
            MonetTitle = PrepareText(song.Title, titleGlyphs, out float monetTitleWidth);
            MonetTitleWidth = monetTitleWidth;
            ChatTimestamps = new FoliaPreparedGlyph[song.Lines.Length][];
            ChatTimestampWidths = new float[song.Lines.Length];
            for (int i = 0; i < song.Lines.Length; i++)
            {
                int seconds = (int)Math.Max(0, song.Lines[i].End);
                string timestamp = string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
                ChatTimestamps[i] = PrepareText(timestamp, timestampGlyphs, out float timestampWidth);
                ChatTimestampWidths[i] = timestampWidth;
            }
            Title = PrepareText(song.Title, glyphs, out float titleWidth);
            Artist = PrepareText(song.Artist, glyphs, out float artistWidth);
            if (includeMachi)
            {
                MachiCardTitle = PrepareText(machiTitle, machiGlyphs, out float machiTitleWidth);
                MachiCardArtist = PrepareText(song.Artist, machiGlyphs, out float machiArtistWidth);
                MachiCardTitleWidth = machiTitleWidth;
                MachiCardArtistWidth = machiArtistWidth;
            }
            TitleWidth = titleWidth;
            ArtistWidth = artistWidth;
            Dictionary<string, FoliaGlyph> GlyphsForWeight(int requested) => requested == weight ? glyphs : requested switch
            {
                600 => titleGlyphs,
                MachiCardWeight => machiGlyphs,
                _ => timestampGlyphs
            };
            ChatSenders = FoliaCappellaSenders.Build(song.Lines);
        }
        catch (global::System.Exception caughtException)
        {
            AppLog.Caught(caughtException);
            Dispose();
            throw;
        }
    }

    private sealed class GlyphWorker(string family, int pixels) : IDisposable
    {
        internal CanvasTextFormat Format { get; } = new()
        {
            FontFamily = family, FontSize = Em, WordWrapping = CanvasWordWrapping.NoWrap,
            VerticalAlignment = CanvasVerticalAlignment.Top
        };
        internal float[] Field { get; } = new float[pixels];
        internal float[] Coverage { get; } = new float[pixels / 4];
        internal float[] Horizontal { get; } = new float[pixels / 4];
        public void Dispose() => Format.Dispose();
    }

    private static FoliaPreparedGlyph[] PrepareText(string text, Dictionary<string, FoliaGlyph> glyphs, out float width)
    {
        var result = new List<FoliaPreparedGlyph>();
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        width = 0;
        while (enumerator.MoveNext())
        {
            if (!glyphs.TryGetValue(enumerator.GetTextElement(), out var glyph))
                continue;
            result.Add(new(glyph, width, 0, double.MaxValue, 0, result.Count));
            width += glyph.Advance;
        }
        return result.ToArray();
    }

    private static void AddCharacters(SortedSet<string> characters, string text)
    {
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
            characters.Add(enumerator.GetTextElement());
    }
}
