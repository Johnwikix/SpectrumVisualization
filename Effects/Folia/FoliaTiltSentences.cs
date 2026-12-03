using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaTiltSentences
{
    private const string Punctuation = "，。；！？、…·.,;!?";
    private const string Special = "：:/／\\|｜~～";
    private const string BoundaryPairs = "「」『』《》【】｛｝［］[]（）()\"\"''";
    private const string Whitespace = @"[\u0009-\u000d\u0020\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]";

    internal static List<string> Split(string text, int target, double timeSeed, CancellationToken token)
    {
        var sentences = new List<string> { text };
        for (int level = 1; level <= 5 && sentences.Count < target; level++)
        {
            var split = new List<string>();
            foreach (string sentence in sentences)
            {
                token.ThrowIfCancellationRequested();
                switch (level)
                {
                    case 1: SplitByPunctuation(sentence, split); break;
                    case 2: SplitByPairs(sentence, split, token); break;
                    case 3: SplitWesternBlocks(sentence, split); break;
                    case 4: SplitCjkSpaces(sentence, split); break;
                    case 5: SplitSpecialCharacters(sentence, split); break;
                }
            }
            sentences = split;
        }
        while (sentences.Count < target && SplitAtWordOrMiddle(sentences, timeSeed, token)) { }
        while (sentences.Count > target)
        {
            token.ThrowIfCancellationRequested();
            int best = 0, length = int.MaxValue;
            for (int i = 0; i + 1 < sentences.Count; i++)
            {
                int combined = sentences[i].Length + sentences[i + 1].Length;
                if (combined < length)
                {
                    length = combined;
                    best = i;
                }
            }
            sentences[best] += sentences[best + 1];
            sentences.RemoveAt(best + 1);
        }
        return sentences;
    }

    private static void SplitByPunctuation(string text, List<string> output)
    {
        int first = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!Punctuation.Contains(text[i]))
                continue;
            do { i++; } while (i < text.Length && Punctuation.Contains(text[i]));
            while (i < text.Length && FoliaLyricLayoutWords.IsWhitespace(text[i]))
                i++;
            output.Add(text[first..i]);
            first = i;
            i--;
        }
        if (first < text.Length || text.Length == 0)
            output.Add(text[first..]);
    }

    private static void SplitByPairs(string text, List<string> output, CancellationToken token)
    {
        int previousCount = output.Count;
        var pending = new Stack<(string Text, bool Paired)>();
        pending.Push((text, false));
        while (pending.TryPop(out var part))
        {
            token.ThrowIfCancellationRequested();
            if (part.Text.Length == 0)
                continue;
            if (part.Paired)
            {
                output.Add(part.Text);
                continue;
            }
            int bestOpen = part.Text.Length, bestEnd = -1;
            for (int i = 0; i < BoundaryPairs.Length; i += 2)
            {
                int open = part.Text.IndexOf(BoundaryPairs[i]);
                if (open < 0 || open > bestOpen)
                    continue;
                // Bracket definitions use non-global regexes, whose exec ignores lastIndex.
                // The quote definitions use indexOf with the explicit starting offset.
                int close = part.Text.IndexOf(BoundaryPairs[i + 1], i >= BoundaryPairs.Length - 4 ? open + 1 : 0);
                if (close >= 0 && (open < bestOpen || close + 1 > bestEnd))
                {
                    bestOpen = open;
                    bestEnd = close + 1;
                }
            }
            if (bestEnd < 0)
            {
                output.Add(part.Text);
                continue;
            }
            pending.Push((part.Text[bestEnd..], false));
            if (bestEnd > bestOpen)
                pending.Push((part.Text[bestOpen..bestEnd], true));
            pending.Push((part.Text[..bestOpen], false));
        }
        if (output.Count - previousCount <= 1)
        {
            output.RemoveRange(previousCount, output.Count - previousCount);
            output.Add(text);
        }
    }

    private static void SplitWesternBlocks(string text, List<string> output)
    {
        if (!FoliaLyricLayoutWords.HasCjk(text))
        {
            output.Add(text);
            return;
        }
        int cursor = 0;
        foreach (var match in WesternBlock().EnumerateMatches(text))
        {
            int end = match.Index + match.Length;
            if (match.Index > cursor && !KeepWesternBoundary(text, match.Index - 1))
            {
                output.Add(text[cursor..match.Index]);
                cursor = match.Index;
            }
            output.Add(text[cursor..end]);
            cursor = end;
        }
        if (cursor < text.Length)
            output.Add(text[cursor..]);
    }

    [GeneratedRegex("[a-zA-Z0-9]+(?:[a-zA-Z0-9'\\-]*[a-zA-Z0-9]+)?(?:" + Whitespace
        + "+[a-zA-Z0-9]+(?:[a-zA-Z0-9'\\-]*[a-zA-Z0-9]+)?)+[.,;:!?。，；：！？]?" + Whitespace + "*")]
    private static partial Regex WesternBlock();

    private static bool KeepWesternBoundary(string text, int index)
    {
        char character = text[index];
        return character == '-' || (character is ':' or '：' or '/' or '／' or '|' or '｜'
            && (text.IndexOf(character) != index || text.LastIndexOf(character) != index));
    }

    private static void SplitCjkSpaces(string text, List<string> output)
    {
        if (!FoliaLyricLayoutWords.HasCjk(text))
        {
            output.Add(text);
            return;
        }
        int start = 0, previousCount = output.Count;
        bool inCjkBlock = false;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (FoliaLyricLayoutWords.HasCjk(text.AsSpan(i, 1)))
                inCjkBlock = true;
            else if (character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9')
                continue;
            else if (i > start && (character == '　' || (inCjkBlock && FoliaLyricLayoutWords.IsWhitespace(character)
                    && FoliaLyricLayoutWords.HasCjk(text.AsSpan(i - 1, 1)))))
            {
                output.Add(text[start..(i + 1)]);
                start = i + 1;
                inCjkBlock = false;
            }
            else if (i == start && output.Count > previousCount)
            {
                output[^1] += character;
                start++;
            }
        }
        if (start < text.Length)
        {
            if (output.Count > previousCount && FoliaLyricLayoutWords.Trim(text.AsSpan(start)).IsEmpty)
                output[^1] += text[start..];
            else
                output.Add(text[start..]);
        }
    }

    private static void SplitSpecialCharacters(string text, List<string> output)
    {
        int first = 0, previousCount = output.Count, parts = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!Special.Contains(text[i]))
                continue;
            bool hasText = i > first;
            do { i++; } while (i < text.Length && Special.Contains(text[i]));
            parts += hasText ? 1 : 0;
            output.Add(text[first..i]);
            first = i;
            i--;
        }
        if (first < text.Length)
        {
            parts++;
            output.Add(text[first..]);
        }
        if (parts <= 1)
        {
            output.RemoveRange(previousCount, output.Count - previousCount);
            output.Add(text);
        }
    }

    private static bool SplitAtWordOrMiddle(List<string> sentences, double timeSeed, CancellationToken token)
    {
        int candidateCount = 0, bestIndex = -1, bestOffset = -1;
        double bestScore = double.NegativeInfinity;
        for (int i = 0; i < sentences.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var text = sentences[i].AsSpan();
            if (text.Length <= 2)
                continue;
            candidateCount++;
            int wordCount = CountWords(text, out int offset);
            if (wordCount < 2)
                continue;
            double mid = text.Length / 2d;
            double score = (1 - Math.Abs(offset - mid) / mid) * 10 + wordCount;
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = i;
                bestOffset = offset;
            }
        }
        if (candidateCount == 0)
            return false;
        if (bestIndex < 0)
        {
            double seed = 0;
            foreach (string sentence in sentences)
                foreach (char ch in sentence)
                    seed += ch;
            double value = Math.Sin(seed + sentences.Count + timeSeed) * 10000;
            int pick = (int)Math.Floor((value - Math.Floor(value)) * candidateCount);
            for (int i = 0; i < sentences.Count; i++)
                if (sentences[i].Length > 2 && pick-- == 0)
                {
                    bestIndex = i;
                    bestOffset = sentences[i].Length / 2;
                    break;
                }
        }
        string chosen = sentences[bestIndex];
        sentences[bestIndex] = chosen[..bestOffset];
        sentences.Insert(bestIndex + 1, chosen[bestOffset..]);
        return true;
    }

    private static int CountWords(ReadOnlySpan<char> text, out int bestOffset)
    {
        // The frozen Jint Intl.Segmenter classifies the first UTF-16 unit of each .NET text element.
        // This fallback differs from the explicit ICU boundaries supplied for semantic lyrics.
        double mid = text.Length / 2d, bestDistance = double.PositiveInfinity;
        bestOffset = -1;
        int wordCount = 0, offset = 0;
        while (offset < text.Length)
        {
            int start = offset;
            offset += StringInfo.GetNextTextElementLength(text[offset..]);
            if (!IsWordStart(text[start]))
                continue;
            double distance = Math.Abs(start - mid);
            if (wordCount++ > 0 && distance < bestDistance)
            {
                bestDistance = distance;
                bestOffset = start;
            }
            while (offset < text.Length)
            {
                char next = text[offset];
                int end = offset + StringInfo.GetNextTextElementLength(text[offset..]);
                if (IsWordStart(next) || next is '\'' or '-' || char.GetUnicodeCategory(next) == UnicodeCategory.NonSpacingMark)
                    offset = end;
                else if (next is '.' or ',' && end < text.Length && char.IsDigit(text[end]))
                    offset = end + StringInfo.GetNextTextElementLength(text[end..]);
                else
                    break;
            }
        }
        return wordCount;
    }

    private static bool IsWordStart(char character) => char.IsLetterOrDigit(character)
        || char.GetUnicodeCategory(character) == UnicodeCategory.ModifierLetter;
}
