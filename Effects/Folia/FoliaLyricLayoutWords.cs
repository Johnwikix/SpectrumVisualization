using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Ordered parser-word spans for the Classic and Partita semantic layouts.</summary>
internal static class FoliaLyricLayoutWords
{
    internal readonly record struct Unit(string Text, int First, int End, bool Semantic, bool Sticky = false)
    {
        internal bool JoinForDisplay => Sticky && !Semantic;
    }

    internal static List<Unit> Build(FoliaPreparedLine line, CancellationToken token)
    {
        var words = line.Source.Words;
        var units = new List<Unit>(words.Length);
        if (words.Length == 0)
            return units;
        if (!HasCjk(line.Source.Text) || line.Glyphs.Length == 0 || !TryMapSegments(line.Source, units, token))
        {
            units.Clear();
            for (int wi = 0; wi < words.Length; wi++)
                units.Add(new(words[wi].Text, wi, wi + 1, false));
        }

        int count = 1;
        for (int i = 1; i < units.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var current = units[i];
            var previous = units[count - 1];
            var trimmed = Trim(current.Text);
            var previousText = TrimEnd(previous.Text);
            bool canAttach = EndsWithLetterOrNumber(previousText);
            if (trimmed.Length == 1 && IsApostrophe(trimmed[0]) && i + 1 < units.Count && canAttach
                && IsContractionSuffix(Trim(units[i + 1].Text)))
            {
                var next = units[++i];
                units[count - 1] = previous with { Text = previous.Text + current.Text + next.Text, End = next.End, Sticky = true };
            }
            else if ((canAttach && ((trimmed.Length > 1 && IsApostrophe(trimmed[0]) && IsContractionSuffix(trimmed[1..]))
                    || IsTrailingPunctuation(trimmed)))
                || (!previousText.IsEmpty && IsApostrophe(previousText[^1]) && IsContractionSuffix(trimmed)))
            {
                units[count - 1] = previous with { Text = previous.Text + current.Text, End = current.End, Sticky = true };
            }
            else
            {
                units[count++] = current;
            }
        }
        units.RemoveRange(count, units.Count - count);
        for (int i = 0; i < units.Count; i++)
        {
            var unit = units[i];
            if (!unit.Sticky && unit.End - unit.First > 1 && !unit.Semantic
                && (IsTrailingPunctuation(Trim(words[unit.End - 1].Text)) || HasInlineContraction(unit.Text)))
                units[i] = unit with { Sticky = true };
        }
        return units;
    }

    private static bool TryMapSegments(FoliaLine line, List<Unit> units, CancellationToken token)
    {
        // The reference supplies ICU segment boundaries, with word likeness determined by the
        // first UTF-16 code unit and by .NET whitespace before it enters the script.
        int[] boundaries = FoliaWordSegmentation.Boundaries(line.Text);
        var words = line.Words;
        int wi = 0;
        for (int i = 1; i < boundaries.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var text = line.Text.AsSpan(boundaries[i - 1], boundaries[i] - boundaries[i - 1]);
            if (Trim(text).IsEmpty)
                continue;
            int first = wi, length = 0;
            while (wi < words.Length && length < text.Length)
            {
                string word = words[wi++].Text;
                if (!text[length..].StartsWith(word, StringComparison.Ordinal))
                    return false;
                length += word.Length;
            }
            if (length != text.Length || wi == first)
                return false;
            bool wordLike = !text.IsWhiteSpace() && !char.IsPunctuation(text[0]);
            if (!wordLike && units.Count > 0)
            {
                var previous = units[^1];
                units[^1] = previous with { Text = string.Concat(previous.Text, text), End = wi };
            }
            else
            {
                units.Add(new(text.ToString(), first, wi, wordLike && wi - first > 1 && HasCjk(text)));
            }
        }
        return wi == words.Length && units.Count > 0;
    }

    internal static FoliaWord Join(in Unit unit, ReadOnlySpan<FoliaWord> words) =>
        new(unit.Text, words[unit.First].Start, words[unit.End - 1].End);

    internal static int ConsumeParserWords(ReadOnlySpan<FoliaWord> words, int cursor, int textLength)
    {
        int length = 0;
        while (cursor < words.Length && length < textLength)
            length += words[cursor++].Text.Length;
        return cursor;
    }

    internal static bool IsWhitespace(char value) => value is >= '\u0009' and <= '\u000d'
        or ' ' or '\u00a0' or '\u1680' or >= '\u2000' and <= '\u200a' or '\u2028' or '\u2029'
        or '\u202f' or '\u205f' or '\u3000' or '\ufeff';

    internal static ReadOnlySpan<char> Trim(ReadOnlySpan<char> text)
    {
        int start = 0;
        while (start < text.Length && IsWhitespace(text[start]))
            start++;
        return TrimEnd(text[start..]);
    }

    internal static ReadOnlySpan<char> TrimEnd(ReadOnlySpan<char> text)
    {
        int end = text.Length;
        while (end > 0 && IsWhitespace(text[end - 1]))
            end--;
        return text[..end];
    }

    internal static bool HasCjk(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
            if (character is >= '\u4e00' and <= '\u9fa5' or >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af')
                return true;
        return false;
    }

    private static bool EndsWithLetterOrNumber(ReadOnlySpan<char> text) =>
        Rune.DecodeLastFromUtf16(text, out var rune, out _) == System.Buffers.OperationStatus.Done
        && Rune.GetUnicodeCategory(rune) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter
            or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
            or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;

    private static bool IsApostrophe(char character) => character is '\'' or '’';

    private static bool IsContractionSuffix(ReadOnlySpan<char> text) =>
        text.Equals("s", StringComparison.OrdinalIgnoreCase) || text.Equals("t", StringComparison.OrdinalIgnoreCase)
        || text.Equals("m", StringComparison.OrdinalIgnoreCase) || text.Equals("d", StringComparison.OrdinalIgnoreCase)
        || text.Equals("ll", StringComparison.OrdinalIgnoreCase) || text.Equals("re", StringComparison.OrdinalIgnoreCase)
        || text.Equals("ve", StringComparison.OrdinalIgnoreCase) || text.Equals("em", StringComparison.OrdinalIgnoreCase);

    private static bool IsTrailingPunctuation(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
            if (!",.;:!?，。！？、：；）】》」』〉〕］)}]\"'’”".Contains(character))
                return false;
        return !text.IsEmpty;
    }

    private static bool HasInlineContraction(ReadOnlySpan<char> text)
    {
        for (int i = 1; i < text.Length - 1; i++)
        {
            if (!IsApostrophe(text[i]) || !EndsWithLetterOrNumber(text[..i]))
                continue;
            var tail = text[(i + 1)..];
            if (tail[0] == 'ſ' || IsContractionSuffix(tail[..1]) || (tail.Length > 1 && IsContractionSuffix(tail[..2])))
                return true;
        }
        return false;
    }
}
