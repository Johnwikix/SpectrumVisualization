using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaHanabiProgram
{
    private readonly record struct Piece(Slice Slice, double Start, double End);
    private readonly record struct Word(int From, int To, double Start, double End);

    private static List<Draft> DraftShots(FoliaPreparedLine[] lines, Section section, CancellationToken token)
    {
        var pieces = new List<Piece>();
        for (int i = section.First; i < section.Limit; i++)
        {
            token.ThrowIfCancellationRequested();
            SplitLine(lines, i, pieces);
        }
        var drafts = new List<Draft>();
        double cursor = pieces.Count == 0 ? section.Start : Math.Min(section.Start, pieces[0].Start);
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            double next = Math.Max(i + 1 < pieces.Count ? pieces[i + 1].Start : section.End, cursor + .05);
            if (i + 1 < pieces.Count && next - p.End >= 3)
            {
                double end = Math.Max(cursor + .05, p.End + .6);
                drafts.Add(new(cursor, end, p.End, [p.Slice]));
                Bridge(end, next);
                cursor = next;
            }
            else
            {
                double end = i + 1 < pieces.Count ? next : Math.Max(next, p.End);
                double lyricEnd = Math.Min(p.End, end);
                if (i + 1 == pieces.Count && section.End - lyricEnd >= 3)
                {
                    end = Math.Max(cursor + .05, lyricEnd + .6);
                    drafts.Add(new(cursor, end, lyricEnd, [p.Slice]));
                    Bridge(end, section.End);
                }
                else drafts.Add(new(cursor, end, lyricEnd, [p.Slice]));
                cursor = end;
            }
        }
        if (pieces.Count == 0 && section.End > section.Start) Bridge(section.Start, section.End);
        return drafts;

        void Bridge(double start, double end)
        {
            double length = end - start;
            int count = length <= 10 ? 1 : Math.Max(2, (int)Math.Floor(length / 7 + .5));
            for (int i = 0; i < count; i++)
            {
                double next = i + 1 == count ? end : start + length * (i + 1) / count;
                drafts.Add(new(start + length * i / count, next, next, []));
            }
        }
    }

    private static void SplitLine(FoliaPreparedLine[] lines, int index, List<Piece> pieces)
    {
        var prepared = lines[index];
        var line = prepared.Source;
        string text = line.Text;
        int visible = 0;
        foreach (string g in FoliaNativeStageText.Split(text))
            if (!FoliaLyricLayoutWords.Trim(g).IsEmpty) visible++;
        double duration = line.End - line.Start, end = FoliaShotParagraphs.RenderEnd(lines, index);
        if (visible > 18 || duration > 6)
        {
            List<Word> words = SegmentWords(prepared);
            int count = Math.Min(Math.Min(3, words.Count), Math.Max(2, (int)Math.Ceiling(Math.Max(visible / 18d, duration / 6))));
            if (count > 1)
            {
                int a = 0;
                for (int k = 1; k <= count; k++)
                {
                    int b = words.Count;
                    if (k < count)
                    {
                        double target = text.Length * (double)k / count;
                        b = a + 1;
                        for (int j = b + 1; j <= words.Count - (count - k); j++)
                            if (Math.Abs(words[j].From - target) < Math.Abs(words[b].From - target)) b = j;
                    }
                    pieces.Add(new(new(index, a == 0 ? 0 : words[a].From, k == count ? text.Length : words[b].From),
                        a == 0 ? line.Start : words[a].Start, k == count ? end : words[b - 1].End));
                    a = b;
                }
                return;
            }
        }
        pieces.Add(new(new(index, 0, text.Length), line.Start, end));
    }

    private static List<Word> SegmentWords(FoliaPreparedLine prepared)
    {
        var line = prepared.Source;
        string text = line.Text;
        var words = new List<Word>(line.Words.Length);
        int cursor = 0;
        foreach (var word in line.Words)
        {
            if (word.Text.Length == 0) continue;
            int pos = text.IndexOf(word.Text, cursor, StringComparison.Ordinal);
            if (pos < 0) { words.Clear(); break; }
            cursor = pos + word.Text.Length;
            words.Add(new(pos, cursor, word.Start, word.End));
        }
        if (words.Count >= 2) return words;
        words.Clear();
        if (prepared.Glyphs.Length == 0) return words;
        int[] cuts = FoliaWordSegmentation.Boundaries(text);
        double length = Math.Max(text.Length, 1);
        double TimeAt(int offset) => line.Start + (line.End - line.Start) * (offset / length);
        for (int i = 1; i < cuts.Length; i++)
        {
            int from = cuts[i - 1], to = cuts[i];
            if (to <= from) continue;
            bool wordLike = false;
            foreach (var rune in text.AsSpan(from, to - from).EnumerateRunes())
            {
                if (Rune.IsLetter(rune) || Rune.IsNumber(rune)) { wordLike = true; break; }
            }
            if (!wordLike && words.Count > 0)
                words[^1] = words[^1] with { To = to, End = TimeAt(to) };
            else
                words.Add(new(from, to, TimeAt(from), TimeAt(to)));
        }
        return words;
    }
}
