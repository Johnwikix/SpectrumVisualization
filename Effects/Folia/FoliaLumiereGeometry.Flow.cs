using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiereGeometry
{
    private readonly record struct GlyphMeasure(string Text, double Scale, double Advance, double Jag, bool Upright)
    {
        internal bool Blank => FoliaLyricLayoutWords.Trim(Text).IsEmpty;
    }

    private enum SpanKind { Space, Word, Punctuation }
    private readonly record struct TextSpan(int Start, int End, SpanKind Kind);
    private readonly record struct Piece(int Start, int End, string Text, double Size, bool Space);
    private readonly record struct Item(Piece Piece, double Occupied);
    private readonly record struct Fragment(Item Item, double Gap);
    private sealed record FlowRow(List<Fragment> Fragments, double Width);

    private static Flow[] PlanFlow(GlyphMeasure[] glyphs, SourceWord[] words, IReadOnlyDictionary<string, FoliaGlyph> atlas,
        double hero, double horizontalLimit, double verticalLimit, CancellationToken token)
    {
        var spans = BuildSpans(glyphs, words);
        var pieces = BuildPieces(glyphs, spans, hero);
        var horizontal = new double[glyphs.Length];
        var vertical = new double[glyphs.Length];
        foreach (var span in spans)
        {
            token.ThrowIfCancellationRequested();
            var text = JoinGlyphs(glyphs, span.Start, span.End);
            double width = Natural(text, hero * glyphs[span.Start].Scale, atlas);
            double canvas = 0;
            for (int i = span.Start; i < span.End; i++)
                canvas += glyphs[i].Advance;
            for (int i = span.Start; i < span.End; i++)
            {
                horizontal[i] = canvas > 0 ? width * glyphs[i].Advance / canvas : width / (span.End - span.Start);
                vertical[i] = glyphs[i].Upright ? hero * glyphs[i].Scale * 1.04 : horizontal[i];
            }
        }
        return [Variant(glyphs, pieces, horizontal, atlas, hero, horizontalLimit, false, false, token),
            Variant(glyphs, pieces, horizontal, atlas, hero, horizontalLimit, false, true, token),
            Variant(glyphs, pieces, vertical, atlas, hero, verticalLimit, true, false, token),
            Variant(glyphs, pieces, vertical, atlas, hero, verticalLimit, true, true, token)];
    }

    private static List<TextSpan> BuildSpans(GlyphMeasure[] glyphs, SourceWord[] words)
    {
        var spans = new List<TextSpan>();
        int cursor = 0;
        foreach (var word in words)
        {
            int start = Math.Max(cursor, Math.Min(glyphs.Length, word.Start));
            int end = Math.Min(glyphs.Length, word.End);
            for (int i = cursor; i < start; i++)
                AddSpan(i, i + 1, SpanKind.Punctuation);
            if (end > start)
                AddSpan(start, end, word.Blank ? SpanKind.Punctuation : SpanKind.Word);
            cursor = Math.Max(cursor, end);
        }
        for (int i = cursor; i < glyphs.Length; i++)
            AddSpan(i, i + 1, SpanKind.Punctuation);
        return spans;

        void AddSpan(int start, int end, SpanKind kind)
        {
            while (start < end && glyphs[start].Blank)
            {
                spans.Add(new(start, start + 1, SpanKind.Space));
                start++;
            }
            int rest = end;
            while (end > start && glyphs[end - 1].Blank)
                end--;
            if (end > start)
                spans.Add(new(start, end, kind));
            for (int i = end; i < rest; i++)
                spans.Add(new(i, i + 1, SpanKind.Space));
        }
    }

    private static List<Piece> BuildPieces(GlyphMeasure[] glyphs, List<TextSpan> spans, double hero)
    {
        var pieces = new List<Piece>();
        TextSpan? opening = null;
        for (int i = 0; i < spans.Count; i++)
        {
            var span = spans[i];
            string text = JoinGlyphs(glyphs, span.Start, span.End);
            if (span.Kind == SpanKind.Space)
            {
                if (opening is { } pending)
                    pieces.Add(new(pending.Start, pending.End, JoinGlyphs(glyphs, pending.Start, pending.End), hero * glyphs[pending.Start].Scale, false));
                opening = null;
                pieces.Add(new(span.Start, span.End, text, hero * glyphs[span.Start].Scale, true));
                continue;
            }
            if (span.Kind == SpanKind.Punctuation)
            {
                if (IsOpening(text) && i + 1 < spans.Count && spans[i + 1].Kind != SpanKind.Space)
                {
                    opening = opening is { } open ? open with { End = span.End } : span;
                    continue;
                }
                if (!opening.HasValue && pieces.Count > 0 && !pieces[^1].Space && pieces[^1].End == span.Start)
                {
                    pieces[^1] = pieces[^1] with { End = span.End };
                    continue;
                }
            }
            pieces.Add(new(opening?.Start ?? span.Start, span.End, text, hero * glyphs[span.Start].Scale, false));
            opening = null;
        }
        if (opening is { } last)
            pieces.Add(new(last.Start, last.End, JoinGlyphs(glyphs, last.Start, last.End), hero * glyphs[last.Start].Scale, false));
        return pieces;
    }

    private static Flow Variant(GlyphMeasure[] glyphs, List<Piece> pieces, double[] advances, IReadOnlyDictionary<string, FoliaGlyph> atlas,
        double hero, double limit, bool vertical, bool wrap, CancellationToken token)
    {
        var items = new List<Item>(pieces.Count);
        double widest = 0, widestGap = 0;
        foreach (var piece in pieces)
        {
            token.ThrowIfCancellationRequested();
            if (piece.Space)
            {
                items.Add(new(piece, Natural(piece.Text, piece.Size, atlas)));
                widestGap = Math.Max(widestGap, Natural("a a", piece.Size, atlas) - Natural("aa", piece.Size, atlas));
                continue;
            }
            double extent = Extent(advances, piece.Start, piece.End);
            if (extent <= limit || piece.End - piece.Start < 2)
            {
                AddItem(piece, extent);
                continue;
            }
            int first = piece.Start;
            for (int i = first + 1; i < piece.End; i++)
            {
                if (!HasLetterOrNumber(glyphs[i].Text))
                    continue;
                AddSpan(first, i);
                first = i;
            }
            AddSpan(first, piece.End);
        }

        var rows = RowsOf(items, double.PositiveInfinity);
        if (wrap && rows.Count == 1 && rows[0].Fragments.Count > 1)
        {
            double total = rows[0].Width;
            double target = (total + widest) / 2 + widestGap;
            rows = RowsOf(items, target);
            if (rows.Count > 2)
                rows = RowsOf(items, total / 2 + widest + widestGap);
            if (rows.Count > 2)
            {
                var joined = new List<Fragment>();
                double width = 0;
                for (int r = 1; r < rows.Count; r++)
                {
                    var fragments = rows[r].Fragments;
                    for (int i = 0; i < fragments.Count; i++)
                    {
                        var fragment = r > 1 && i == 0 ? fragments[i] with { Gap = widestGap } : fragments[i];
                        joined.Add(fragment);
                        width = width + fragment.Gap + fragment.Item.Occupied;
                    }
                }
                rows.RemoveRange(1, rows.Count - 1);
                rows.Add(new(joined, width));
            }
        }

        var offsets = new double[glyphs.Length];
        var rowOf = new int[glyphs.Length];
        rowOf.AsSpan().Fill(-1);
        double along = 0;
        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            along = Math.Max(along, row.Width);
            double cursor = 0;
            foreach (var fragment in row.Fragments)
            {
                double before = cursor;
                cursor += fragment.Gap;
                var piece = fragment.Item.Piece;
                for (int i = piece.Start - 1; i >= 0 && rowOf[i] == -1 && glyphs[i].Blank; i--)
                {
                    rowOf[i] = r;
                    offsets[i] = before + fragment.Gap / 2;
                }
                double extent = Extent(advances, piece.Start, piece.End);
                double ratio = extent > 0 ? fragment.Item.Occupied / extent : 0;
                double inner = cursor;
                for (int i = piece.Start; i < piece.End; i++)
                {
                    double advance = advances[i] * ratio;
                    rowOf[i] = r;
                    offsets[i] = inner + advance / 2;
                    inner += advance;
                }
                cursor += fragment.Item.Occupied;
            }
        }
        for (int i = 1; i < glyphs.Length; i++)
            if (rowOf[i] == -1 && rowOf[i - 1] != -1)
            {
                rowOf[i] = rowOf[i - 1];
                offsets[i] = offsets[i - 1] + advances[i - 1] / 2;
            }
        for (int i = glyphs.Length - 1; i >= 0; i--)
            if (rowOf[i] == -1)
            {
                rowOf[i] = i + 1 < glyphs.Length && rowOf[i + 1] != -1 ? rowOf[i + 1] : 0;
                offsets[i] = i + 1 < glyphs.Length ? Math.Max(0, offsets[i + 1] - advances[i + 1] / 2) : 0;
            }

        int count = Math.Max(1, rows.Count);
        double pitch = 1.6 * hero, center = (count - 1) / 2d, inkX = 0, inkY = 0;
        var points = new Vector2[glyphs.Length];
        var spots = new Vector2[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            double size = hero * glyphs[i].Scale;
            int row = rowOf[i];
            double offset = offsets[i] - (rows.Count == 0 ? 0 : rows[row].Width / 2);
            double x, y;
            if (vertical)
            {
                double columnX = (center - row) * pitch;
                x = columnX + glyphs[i].Jag * .8;
                y = offset;
                spots[i] = Point(columnX, y);
            }
            else
            {
                double rowY = (row - center) * pitch;
                x = offset;
                y = rowY + (1 - glyphs[i].Scale) * hero * .32 + glyphs[i].Jag;
                spots[i] = Point(x, rowY);
            }
            points[i] = Point(x, y);
            if (!glyphs[i].Blank)
            {
                inkX = Math.Max(inkX, Math.Abs(x) + (vertical ? size : advances[i]) / 2);
                inkY = Math.Max(inkY, Math.Abs(y) + (vertical ? advances[i] : size) / 2);
            }
        }
        return new(points, spots, Single(along), Single((count - 1) * pitch + hero), Single(inkX * 2), Single(inkY * 2), count);

        void AddSpan(int first, int end)
        {
            var fragment = new Piece(first, end, glyphs[first].Text, hero * glyphs[first].Scale, false);
            AddItem(fragment, Extent(advances, first, end));
        }

        void AddItem(in Piece piece, double extent)
        {
            // Keep the original correction to the text width, including the rounding of both additions.
            double measure = Natural(piece.Text, piece.Size, atlas);
            items.Add(new(piece, measure + (extent - measure)));
            widest = Math.Max(widest, extent);
        }
    }

    private static List<FlowRow> RowsOf(List<Item> items, double limit)
    {
        var rows = new List<FlowRow>();
        var fragments = new List<Fragment>();
        double width = 0, gap = 0;
        foreach (var item in items)
        {
            if (item.Piece.Space)
            {
                gap += item.Occupied;
                continue;
            }
            if (fragments.Count > 0 && width + gap + item.Occupied > limit)
            {
                rows.Add(new(fragments, width));
                fragments = [];
                width = gap = 0;
            }
            double before = fragments.Count > 0 ? gap : 0;
            fragments.Add(new(item, before));
            width += before + item.Occupied;
            gap = 0;
        }
        if (fragments.Count > 0)
            rows.Add(new(fragments, width));
        return rows;
    }

    private static double Extent(ReadOnlySpan<double> advances, int first, int end)
    {
        double value = 0;
        for (int i = first; i < end; i++)
            value += advances[i];
        return value;
    }

    private static double Natural(ReadOnlySpan<char> text, double size, IReadOnlyDictionary<string, FoliaGlyph> atlas)
    {
        double width = 0, spacing = .04 * size;
        while (!text.IsEmpty)
        {
            int length = FoliaLyricLayoutMetrics.SegmentLength(text);
            width += FoliaLyricLayoutMetrics.Advance(atlas, text[..length]) * size + spacing;
            text = text[length..];
        }
        return width;
    }

    private static string JoinGlyphs(GlyphMeasure[] glyphs, int start, int end)
    {
        if (end == start + 1)
            return glyphs[start].Text;
        var text = new StringBuilder();
        for (int i = start; i < end; i++)
            text.Append(glyphs[i].Text);
        return text.ToString();
    }

    private static bool IsOpening(ReadOnlySpan<char> text)
    {
        foreach (char ch in text)
            if (!"([{（【《「『〈〔［“‘".Contains(ch))
                return false;
        return !text.IsEmpty;
    }

    private static bool HasLetterOrNumber(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.UppercaseLetter
                or System.Globalization.UnicodeCategory.LowercaseLetter or System.Globalization.UnicodeCategory.TitlecaseLetter
                or System.Globalization.UnicodeCategory.ModifierLetter or System.Globalization.UnicodeCategory.OtherLetter
                or System.Globalization.UnicodeCategory.DecimalDigitNumber or System.Globalization.UnicodeCategory.LetterNumber
                or System.Globalization.UnicodeCategory.OtherNumber)
                return true;
        return false;
    }
}
