using System;
using System.Buffers;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Original semantic chunk planning on the cold path; native shared word transitions per frame.</summary>
internal sealed class FoliaPartita
{
    private readonly record struct Word(int First, int End, int State, double Start, double Finish);
    private sealed record Chunk(Vector2 Position, float Scale, Word[] Words);
    private sealed record Line(float Density, Chunk[] Chunks);
    private long _atlasIdentity;
    private Line[] _lines = [];
    private float _width, _height, _scale;

    internal void Prepare(FoliaTextAtlas atlas, float width, float height, float scale, string family, int weight, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (atlas.Identity == _atlasIdentity && width == _width && height == _height && scale == _scale)
            return;
        double rowLimit = Math.Max(1, Math.Floor(FoliaPlanNumber.FromSingle(height) * .65 / 100));
        var layouts = new Line[atlas.Lines.Length];
        for (int li = 0; li < layouts.Length; li++)
        {
            token.ThrowIfCancellationRequested();
            layouts[li] = BuildLine(atlas.Lines[li], rowLimit, token);
        }
        token.ThrowIfCancellationRequested();
        _lines = layouts;
        _atlasIdentity = atlas.Identity;
        _width = width;
        _height = height;
        _scale = scale;
    }

    private static Line BuildLine(FoliaPreparedLine line, double rowLimit, CancellationToken token)
    {
        var units = FoliaLyricLayoutWords.Build(line, token);
        int rowCount = (int)Math.Min(units.Count, rowLimit);
        var chunks = new Chunk[rowCount];
        var parserWords = line.Source.Words.AsSpan();
        float density = parserWords.Length > 40 || CountVisibleGraphemes(line.Source.Text) > 40 ? .8f : 1;
        if (rowCount == 0)
            return new(density, chunks);

        using var rowEnds = MemoryPool<int>.Shared.Rent(rowCount);
        var ends = rowEnds.Memory.Span[..rowCount];
        int unitIndex = 0;
        double seed = line.Source.Start;
        // Finish all split draws before drawing the stagger and scale for each row.
        for (int row = 0; row < rowCount; row++)
        {
            int remaining = units.Count - unitIndex;
            int remainingRows = rowCount - row;
            int length = remaining;
            if (remainingRows > 1)
            {
                double average = (double)remaining / remainingRows;
                double value = average + (Next(ref seed) - .5) * average;
                double floor = Math.Floor(value);
                double rounded = value - floor < .5 ? floor : floor + 1;
                length = (int)Math.Clamp(rounded, 1, Math.Ceiling(average * 1.5));
                length = Math.Clamp(length, 1, remaining - (remainingRows - 1));
            }
            unitIndex += length;
            ends[row] = unitIndex;
        }

        int glyph = 0;
        unitIndex = 0;
        for (int row = 0; row < rowCount; row++)
        {
            token.ThrowIfCancellationRequested();
            int endUnit = ends[row], endWord = units[endUnit - 1].End;
            int cursor = units[unitIndex].First;
            var words = new List<Word>(endWord - cursor);
            for (; unitIndex < endUnit; unitIndex++)
            {
                var unit = units[unitIndex];
                if (unit.JoinForDisplay)
                {
                    AddWord(words, line.Glyphs, parserWords[..endWord], FoliaLyricLayoutWords.Join(unit, parserWords), ref cursor, ref glyph);
                }
                else
                {
                    for (int wi = unit.First; wi < unit.End; wi++)
                        AddWord(words, line.Glyphs, parserWords[..endWord], parserWords[wi], ref cursor, ref glyph);
                }
            }
            double stagger = 20 + Next(ref seed) * 80;
            double x = row % 2 == 0 ? -stagger : stagger;
            double y = (row - (rowCount - 1) / 2d) * 2.5;
            double scale = .8 + Next(ref seed) * .9;
            chunks[row] = new(new(FoliaPlanNumber.ToSingle(x), FoliaPlanNumber.ToSingle(y)), FoliaPlanNumber.ToSingle(scale), words.ToArray());
        }
        return new(density, chunks);
    }

    private static void AddWord(List<Word> words, ReadOnlySpan<FoliaPreparedGlyph> glyphs, ReadOnlySpan<FoliaWord> parserWords,
        FoliaWord word, ref int cursor, ref int glyph)
    {
        int firstWord = cursor;
        cursor = FoliaLyricLayoutWords.ConsumeParserWords(parserWords, cursor, word.Text.Length);
        while (glyph < glyphs.Length && glyphs[glyph].Word < firstWord)
            glyph++;
        int first = glyph;
        while (glyph < glyphs.Length && glyphs[glyph].Word < cursor)
            glyph++;
        if (glyph > first)
            words.Add(new(first, glyph, firstWord, word.Start, word.End));
    }

    private static double Next(ref double seed)
    {
        double value = Math.Sin(seed++) * 10000;
        return value - Math.Floor(value);
    }

    private static int CountVisibleGraphemes(ReadOnlySpan<char> text)
    {
        char[]? rented = null;
        Span<char> visible = text.Length <= 256 ? stackalloc char[text.Length] : (rented = ArrayPool<char>.Shared.Rent(text.Length));
        try
        {
            int length = 0;
            foreach (char character in text)
                if (!FoliaLyricLayoutWords.IsWhitespace(character))
                    visible[length++] = character;
            var remaining = visible[..length];
            int count = 0;
            while (!remaining.IsEmpty && count <= 40)
            {
                remaining = remaining[StringInfo.GetNextTextElementLength(remaining)..];
                count++;
            }
            return count;
        }
        finally
        {
            if (rented != null)
                ArrayPool<char>.Shared.Return(rented);
        }
    }

    internal void Write(ref FoliaPainter p, FoliaPreparedLine line, int index, double time, float animation, float scale, Vector3 primary, Vector3 accent, FoliaGlowWords motion)
    {
        var layout = _lines[index];
        float font = Math.Clamp(p.Width * .055f, 40, 72) * scale * layout.Density;
        float lineHeight = font * 1.22f, rowHeight = lineHeight + 16;
        float top = (p.Height - layout.Chunks.Length * rowHeight) * .5f;
        int firstInstance = p.Count;
        for (int row = 0; row < layout.Chunks.Length; row++)
        {
            var chunk = layout.Chunks[row];
            float width = 16;
            foreach (var word in chunk.Words)
                width += (line.Glyphs[word.End - 1].Offset + line.Glyphs[word.End - 1].Glyph.Advance - line.Glyphs[word.First].Offset) * font + 12.8f;
            float left = (p.Width - width) * .5f + chunk.Position.X;
            float y = top + row * rowHeight + chunk.Position.Y;
            if (chunk.Words.Length > 0 && time >= chunk.Words[0].Start - .15)
            {
                bool passed = time > chunk.Words[^1].Finish;
                Vector3 guide = passed ? Vector3.One : accent;
                float alpha = passed ? .22f : 1;
                float reveal = FoliaMotion.Bezier(0, 0, .58f, 1, (float)(time - chunk.Words[0].Start + line.Source.Timing.Lookahead) / .4f);
                alpha *= reveal;
                float x = row % 2 == 0 ? left - 8 : left + width + 8;
                float bottom = y + lineHeight + 6.4f + 16;
                p.Line(x, bottom - 32 * reveal, x, bottom, guide, alpha);
                p.Line(left - 16, y + lineHeight + 6.4f + 8, left - 16 + (width + 36) * reveal, y + lineHeight + 6.4f + 8, guide, alpha);
            }
            float xCursor = left + 8;
            for (int wi = 0; wi < chunk.Words.Length; wi++)
            {
                var word = chunk.Words[wi];
                float offset = line.Glyphs[word.First].Offset;
                float span = (line.Glyphs[word.End - 1].Offset + line.Glyphs[word.End - 1].Glyph.Advance - offset) * font;
                double seed = chunk.Words[0].Start + wi * 7.13;
                var pose = motion.Resolve(word.State, word.Start, word.Finish, time,
                    new((FoliaPainter.Random(seed, 1) - .5f) * 12, (FoliaPainter.Random(seed, 2) - .5f) * 12),
                    (FoliaPainter.Random(seed, 3) - .5f) * 6 * MathF.PI / 180, chunk.Scale,
                    (FoliaPainter.Random(seed, 8) - .5f) * 20 * MathF.PI / 180);
                float cos = MathF.Cos(pose.Rotation), sin = MathF.Sin(pose.Rotation), size = font * pose.Scale;
                float centerX = xCursor + span * .5f + pose.Offset.X, centerY = y + 3.2f + lineHeight * .5f + pose.Offset.Y;
                FoliaGlowWords.Ripple(ref p, line.Source.IsChorus, word.Start, word.Finish, time, new(centerX, centerY), font * pose.Scale, accent, line.Source.Timing);
                for (int gi = word.First; gi < word.End; gi++)
                {
                    ref readonly var glyph = ref line.Glyphs[gi];
                    float localX = ((glyph.Offset - offset + glyph.Glyph.BearingX + glyph.Glyph.Width * .5f) * font - span * .5f) * pose.Scale;
                    float localY = ((glyph.Glyph.BearingY + glyph.Glyph.Height * .5f + (1.22f - glyph.Glyph.LineHeight) * .5f) * font - lineHeight * .5f) * pose.Scale;
                    float cx = centerX + localX * cos - localY * sin, cy = centerY + localX * sin + localY * cos;
                    float glow = FoliaGlowWords.CharGlow(glyph, time, word.Finish);
                    p.Glyph(glyph.Glyph, cx - (glyph.Glyph.BearingX + glyph.Glyph.Width * .5f) * size,
                        cy - (glyph.Glyph.BearingY + glyph.Glyph.Height * .5f) * size, size, Vector3.Lerp(primary, glyph.ActiveColor ?? accent, pose.ColorMix), pose.Alpha,
                        pose.Rotation, pose.Blur, glow, emission: glow * .5f, paperWhite: 1);
                }
                xCursor += span + 12.8f;
            }
        }
        FoliaGlowWords.Breathe(ref p, firstInstance, animation);
    }
}
