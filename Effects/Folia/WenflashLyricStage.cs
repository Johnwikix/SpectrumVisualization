using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

namespace WinExSpectrumTest.Effects.Folia;

// Native port of Zilux2's fresh Wenflash configuration. See External/Folia/NOTICE.md.
internal sealed partial class WenflashLyricStage
{
    private const float Motion = .82f;
    private const float CameraOverlap = .7f;
    private const float EntryDelay = .1f;
    private const float EntryDuration = 1;
    private const float FlashWindow = .3f;
    private const double RestTransition = .85;
    private const double MinimumInstrumentalGap = RestTransition + CameraOverlap;
    private const float StageSize = 1.12f;
    private const float Degrees = MathF.PI / 180;

    private readonly Shot[] _shots;
    private readonly RollKey[] _rollTrack;
    private readonly double[] _invertTrack;
    private readonly Vector2 _viewport;
    private readonly Vector3 _ink, _accent;
    internal Vector3[] Palette { get; }
    internal bool HasLyrics => _shots.Length != 0;
    private double _previousTime = double.NaN;
    private Vector2 _focus;
    private Vector2 _focusVelocity;
    private float _zoom = 1, _zoomVelocity, _roll, _rollVelocity;
    private Vector2 _lastTarget;
    private float _lastTargetZoom = 1, _targetSpeed;
    private readonly Impact[] _impacts = new Impact[6];
    private int _impactCount, _impactLine = -1;

    private readonly record struct Timing(string Text, int Offset, double Start, double End);
    private readonly record struct Segment(int First, int End, string Text, bool IsWord);
    private readonly record struct Line(double Start, double End, Timing[] Timeline, Segment[] Segments, bool Chorus, int Index);
    private readonly record struct Letter(FoliaGlyph Texture, Vector2 Center, float Advance, float Font,
        double Start, double End, Vector2 Approach, float Tilt, float InitialScale, int Style,
        Vector3 Color, bool Keyword, bool Glow, bool IsLetterOrDigit, float AnchorY);
    private sealed record Shot(Letter[] Letters, double Start, double Finish, double Exit, double Reveal, double Settle,
        Vector2 Minimum, Vector2 Maximum, Vector2 GlyphCenter, float Tilt, float MaximumFont,
        uint Seed, uint LayoutSeed, uint Impact, StrokeStyle Stroke, ScoreCell[]? Score, Vector3 DominantInk, PhraseArt? Art,
        double KeywordStart, double RestStart = double.PositiveInfinity);
    private readonly record struct RollKey(double Start, double End, float Angle, double EarliestStart = 0);
    private readonly record struct Impact(double Start, float Angle, float Amplitude, float Decay, float Frequency);

    internal WenflashLyricStage(FoliaTextAtlas atlas, in FoliaSceneRequest request, CancellationToken token)
    {
        _viewport = new(Math.Max(request.Width, 320), Math.Max(request.Height, 240));
        var song = request.Song;
        string track = song.TrackKey.Length > 0 ? song.TrackKey : string.Concat(song.Title, "|", song.Artist);
        var palette = request.WenflashPalette ?? WenflashCoverPalette.Extract(song, token);
        if (palette.Length < 2)
            palette = WenflashColor.Fallback(song.Title, song.Artist);
        Palette = palette;
        _ink = WenflashColor.Quantize(Vector3.Lerp(palette[0], Vector3.One, .6f));
        _accent = palette[1];
        var tints = WenflashColor.TextPalette(_accent);

        _shots = Compile(atlas, request, track, tints, new(song.Lines, palette, token), token);
        _rollTrack = BuildRollTrack(_shots);
        _invertTrack = BuildInvertTrack(_shots);
    }

    private Shot[] Compile(FoliaTextAtlas atlas, in FoliaSceneRequest request, string track,
        Vector3[] tints, WenflashKeywords keywords, CancellationToken token)
    {
        var source = request.Song.Lines;
        if (source.Length == 0) return [];
        var lines = CompileLines(source, token);
        var shots = new List<Shot>(lines.Length);
        using var device = new CanvasDevice();
        using var format = new CanvasTextFormat
        {
            FontFamily = request.Family, FontSize = 100,
            FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)request.Weight },
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        var shapedWidths = new Dictionary<string, float>(StringComparer.Ordinal);
        float referenceInkMidpoint = atlas.WenflashReferenceInkMidpoint(device, format);
        string? previousKind = null;
        Vector2? previous = null;
        for (int first = 0, paragraph = 0; first < lines.Length; paragraph++)
        {
            token.ThrowIfCancellationRequested();
            int limit = ParagraphEnd(lines, first);
            bool chorus = false;
            int wordCount = 0;
            for (int i = first; i < limit; i++)
            {
                chorus |= lines[i].Chorus;
                wordCount += CountWords(lines[i].Segments);
            }
            bool breath = !chorus && limit < lines.Length
                && (lines[limit - 1].End - lines[first].Start <= 3.5 || wordCount <= 3);
            uint sceneSeed = FoliaShotTimeline.Seed(FormattableString.Invariant($"{track}:tempera-p{paragraph}"));
            for (int i = first; i < limit; i++)
            {
                token.ThrowIfCancellationRequested();
                ref readonly var line = ref lines[i];
                int ordinal = i - first;
                uint seed = unchecked(sceneSeed + (uint)(ordinal * 97));
                string shotId = FormattableString.Invariant($"p{paragraph}-s{ordinal}");
                uint flashSeed = FoliaShotTimeline.Seed(shotId);
                string text = source[line.Index].Text;
                bool quiet = breath || !chorus && CountWords(line.Segments) <= 2;
                var profile = FoliaTempera.WenflashEntrance(
                    FoliaShotTimeline.Seed(FormattableString.Invariant($"{track}:{paragraph}:{ordinal}:{text}")),
                    quiet, chorus, previousKind);
                previousKind = profile.Kind;
                int glyphCount = 0;
                foreach (ref readonly var timing in line.Timeline.AsSpan())
                    if (!string.IsNullOrWhiteSpace(timing.Text))
                        glyphCount++;
                float font = Math.Clamp(_viewport.X * 1.5f / Math.Max(5, glyphCount * 1.05f), 34, 150)
                    * request.Scale * StageSize * profile.FontScale;
                float tilt = SignedRoll(seed, 31, 173, 78 * Degrees);
                var letters = LayoutLine(atlas, text, line, font, seed, tilt, profile.Direction,
                    previous, device, format, shapedWidths, tints, keywords, referenceInkMidpoint);
                if (letters.Length == 0) continue;
                var last = letters[^1];
                previous = new(last.Center.X - last.Advance * .5f, last.Center.Y + last.Font * .5f);
                Vector2 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity), sum = default;
                double settle = 0, finish = letters[0].Start + .2;
                double keywordStart = double.PositiveInfinity;
                bool wordSynced = source[line.Index] is { WordSynced: true, Words.Length: > 0 };
                float maximumFont = 0;
                foreach (ref readonly var letter in letters.AsSpan())
                {
                    var (ink, size) = InkBounds(letter);
                    min = Vector2.Min(min, letter.Center + ink - size * .5f);
                    max = Vector2.Max(max, letter.Center + ink + size * .5f);
                    sum += letter.Center;
                    settle = Math.Max(settle, Math.Max(letter.End, letter.Start + .34));
                    finish = Math.Max(finish, letter.End);
                    maximumFont = Math.Max(maximumFont, letter.Font);
                    if (wordSynced && letter.Keyword && letter.Start < line.End)
                        keywordStart = Math.Min(keywordStart, Math.Max(letters[0].Start, letter.Start));
                }
                uint impact = FoliaShotTimeline.Seed(FormattableString.Invariant($"line:{i}"));
                int milliseconds = (int)Math.Floor(letters[0].Start * 1000 + .5);
                uint strokeSeed = FoliaShotTimeline.Seed(string.Concat(shotId, ":", RemoveWhitespace(text)));
                var stroke = (StrokeStyle)(((int)(Roll(strokeSeed, milliseconds, 99173) * 30) + 7 * milliseconds) % 30);
                shots.Add(new(letters, letters[0].Start, finish, 0, settle, settle, min, max,
                    sum / letters.Length, tilt, maximumFont, flashSeed, seed, impact, stroke,
                    Roll(seed, 0, 1747) < .68 ? PrepareScore(letters) : null, DominantInk(letters),
                    PreparePhraseArt(letters, min, max, maximumFont, seed, _accent), keywordStart));
            }
            first = limit;
        }
        for (int i = 0; i < shots.Count; i++)
        {
            var shot = shots[i];
            double next = i + 1 < shots.Count ? shots[i + 1].Start : double.PositiveInfinity;
            // The final plate leaves with its track. Real instrumental gaps can also
            // reveal the whole phrase once the last timed glyph has settled.
            shots[i] = shot with
            {
                Exit = Math.Max(shot.Finish, next + .5),
                RestStart = next - shot.Settle >= MinimumInstrumentalGap ? shot.Settle : double.PositiveInfinity
            };
        }
        return shots.ToArray();
    }

    private Letter[] LayoutLine(FoliaTextAtlas atlas, string sourceText, in Line line, float font, uint seed,
        float tilt, Vector2 profile, Vector2? anchor, CanvasDevice device, CanvasTextFormat format,
        Dictionary<string, float> shapedWidths, Vector3[] tints, WenflashKeywords keywords, float referenceInkMidpoint)
    {
        var widths = new float[line.Timeline.Length];
        var scales = new float[widths.Length];
        var ranked = new List<(int Index, double Roll)>(widths.Length);
        var accents = new List<int>(widths.Length);
        for (int i = 0; i < widths.Length; i++)
            if (Rune.IsLetterOrDigit(Rune.GetRuneAt(line.Timeline[i].Text, 0)))
                accents.Add(i);
        int emphasized = accents.Count >= 2 && Roll(seed, 0, 503) < .6
            ? accents[(int)(Roll(seed, 0, 509) * accents.Count)] : -1;
        var keyword = new Vector3?[widths.Length];
        var isKeyword = new bool[widths.Length];
        var glow = new bool[widths.Length];
        float totalWidth = 0;
        int visibleIndex = 0;
        int firstVisible = widths.Length, lastVisible = -1;
        for (int s = 0, ordinal = 0; s < line.Segments.Length; s++)
        {
            ref readonly var segment = ref line.Segments[s];
            if (string.IsNullOrWhiteSpace(segment.Text)) continue;
            int segmentIndex = ordinal++;
            int from = line.Timeline[segment.First].Offset;
            var accentColor = keywords.Color(sourceText, from, from + segment.Text.Length);
            var withoutLeadingSpace = segment.Text.AsSpan().TrimStart();
            var shapedText = withoutLeadingSpace.TrimEnd();
            int shapedStart = from + segment.Text.Length - withoutLeadingSpace.Length;
            int shapedEnd = shapedStart + shapedText.Length;
            float raw = 0, shapedSpace = 0;
            for (int i = segment.First; i < segment.End; i++)
            {
                ref readonly var timing = ref line.Timeline[i];
                if (!atlas.CharacterGlyphs.TryGetValue(timing.Text, out var glyph)) continue;
                if (string.IsNullOrWhiteSpace(timing.Text))
                {
                    // ICU can keep a narrow no-break space inside a word or number.
                    if (timing.Offset >= shapedStart && timing.Offset < shapedEnd) shapedSpace += glyph.Advance;
                    continue;
                }
                widths[i] = glyph.Advance;
                raw += glyph.Advance;
            }
            if (raw == 0) continue;
            string shaped = shapedText.Length == segment.Text.Length ? segment.Text : shapedText.ToString();
            if (!shapedWidths.TryGetValue(shaped, out float advance))
            {
                using var layout = new CanvasTextLayout(device, shaped, format, 8192, 512);
                advance = (float)layout.LayoutBounds.Width / format.FontSize;
                shapedWidths.Add(shaped, advance);
            }
            float shapeScale = Math.Max(0, advance - shapedSpace) / raw;
            for (int i = segment.First; i < segment.End; i++)
            {
                ref readonly var timing = ref line.Timeline[i];
                if (widths[i] <= 0) continue;
                float scale = emphasized == i ? 1.32f
                    : emphasized >= 0 ? .88f + .12f * F(seed, visibleIndex, 521) : 1;
                scales[i] = scale;
                widths[i] *= shapeScale * font * scale;
                totalWidth += widths[i];
                if (visibleIndex == 0) firstVisible = i;
                lastVisible = i;
                visibleIndex++;
                keyword[i] = accentColor;
                isKeyword[i] = accentColor.HasValue;
                glow[i] = isKeyword[i] || Roll(FoliaShotTimeline.Seed(FormattableString.Invariant(
                    $"0:0:{segmentIndex}:{timing.Start:F3}:{timing.Text}")), 0, 0) < .21;
                if (keyword[i] == null)
                {
                    uint colorSeed = FoliaShotTimeline.Seed(FormattableString.Invariant(
                        $"0:{segmentIndex}:{timing.Start:F3}:{timing.Text}:text-color-roll"));
                    ranked.Add((i, Roll(colorSeed, 0, 0)));
                }
            }
        }

        // Advance across source whitespace between visible glyphs without adding animated letters.
        for (int i = firstVisible + 1; i < lastVisible; i++)
        {
            string text = line.Timeline[i].Text;
            if (!string.IsNullOrWhiteSpace(text) || !atlas.CharacterGlyphs.TryGetValue(text, out var glyph)) continue;
            widths[i] = glyph.Advance * font;
            totalWidth += widths[i];
        }

        ranked.Sort(static (first, second) =>
        {
            int order = first.Roll.CompareTo(second.Roll);
            return order != 0 ? order : first.Index.CompareTo(second.Index);
        });
        for (int i = 0, count = (int)Math.Floor(ranked.Count * .52 + .5); i < count; i++)
            keyword[ranked[i].Index] = tints[i % tints.Length];

        float x = anchor?.X ?? (_viewport.X - totalWidth) * .5f;
        float y = anchor is { } previous ? previous.Y + Math.Max(2, font * .18f) + font * .5f : _viewport.Y * .5f;
        var letters = new List<Letter>(visibleIndex);
        for (int i = firstVisible; i <= lastVisible; i++)
        {
            if (widths[i] <= 0) continue;
            if (scales[i] == 0)
            {
                x += widths[i];
                continue;
            }
            ref readonly var timing = ref line.Timeline[i];
            var glyph = atlas.CharacterGlyphs[timing.Text];
            int salt = letters.Count * 37 + 7;
            float angle = MathF.Atan2(profile.Y, profile.X) + (F(seed, salt, 149) - .5f) * 1.7f;
            float magnitude = profile.Length() * font * (.55f + F(seed, salt, 151) * 1.05f);
            float rotation = (F(seed, salt, 157) - .5f) * .7f + SignedRoll(seed, salt, 167, 223 * Degrees) + tilt;
            letters.Add(new(glyph, new(x + widths[i] * .5f, y), widths[i], font * scales[i], timing.Start,
                timing.End, new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * magnitude, rotation,
                .6f + F(seed, salt, 163) * .3f, (int)(Roll(seed, salt, 193) * 7), keyword[i] ?? _ink,
                isKeyword[i], glow[i], Rune.IsLetterOrDigit(Rune.GetRuneAt(timing.Text, 0)), glyph.AlphabeticBaseline + referenceInkMidpoint));
            x += widths[i];
        }
        return letters.ToArray();
    }

    private static int CountWords(ReadOnlySpan<Segment> segments)
    {
        int count = 0;
        foreach (ref readonly var segment in segments)
            if (segment.IsWord) count++;
        return count;
    }

    private static double Roll(uint seed, int index, uint salt) =>
        unchecked(((seed + (uint)((index + 1) * 97)) ^ salt) * 2654435761u) / 4294967296d;

    private static float F(uint seed, int index, uint salt) => (float)Roll(seed, index, salt);
    private static float SignedRoll(uint seed, int index, uint salt, float range) => (F(seed, index, salt) - .5f) * 2 * range;
    private static float Clamp(double value) => (float)Math.Clamp(value, 0, 1);
    private static float Smooth(float value) => value * value * (3 - 2 * value);

    private static (Vector2 Offset, Vector2 Size) InkBounds(in Letter letter)
    {
        var glyph = letter.Texture;
        var center = new Vector2(glyph.BearingX + (glyph.Width - glyph.Advance) * .5f,
            glyph.BearingY + glyph.Height * .5f - letter.AnchorY) * letter.Font;
        var size = Vector2.Max(Vector2.One, (new Vector2(glyph.Width, glyph.Height)
            - new Vector2(FoliaTextAtlas.GlyphPaddingEm * 2)) * letter.Font);
        return (center, size);
    }

    private static string RemoveWhitespace(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (char character in text)
            if (!char.IsWhiteSpace(character)) clean.Append(character);
        return clean.ToString();
    }

    private static Vector3 DominantInk(Letter[] letters)
    {
        var counts = new Dictionary<Vector3, int>();
        foreach (ref readonly var letter in letters.AsSpan())
        {
            counts.TryGetValue(letter.Color, out int count);
            counts[letter.Color] = count + 1;
        }
        int maximum = 0;
        Vector3 color = letters[0].Color;
        foreach (var entry in counts)
            if (entry.Value > maximum)
            {
                maximum = entry.Value;
                color = entry.Key;
            }
        return color;
    }
}
