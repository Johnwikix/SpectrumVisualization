using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private readonly record struct TextPlacement(TextSegment Segment, string Role, double FontScale, double X, double Y,
        double EnterX, double EnterY, double Rotation, double MeasuredWidth, double MeasuredHeight, bool Vertical, bool VerticalDirection);

    private sealed class TypeBox(TextSegment segment, int index, string[] glyphs)
    {
        internal readonly TextSegment Segment = segment;
        internal readonly int Index = index;
        internal readonly string[] Characters = glyphs;
        internal int Visible;
        internal double Score;
        internal bool Hero, Semi, Vertical, VerticalDirection;
        internal double Scale, Width, Height, Rotation, X, Y, EnterX, EnterY;
        internal double ColumnScale, ColumnWidth, ColumnHeight;
        internal TextPlacement Place(string role) => new(Segment, role, Scale, X, Y, EnterX, EnterY, Rotation, Width, Height, Vertical, VerticalDirection);
    }

    private static TextPlacement[] PlanTypography(FoliaTextAtlas atlas, TextSegment[][] groups, string shotKind, string paragraphKind,
        double width, double height, double baseFontSize, string family, int weight, CancellationToken token)
    {
        int total = 0;
        foreach (var row in groups) total += row.Length;
        if (total == 0) return [];
        var boxes = new TypeBox[total];
        var perLine = new Dictionary<int, string[]>();
        var localHeroes = new List<int>();
        int offset = 0, variantSeed = total;
        foreach (var row in groups)
        {
            token.ThrowIfCancellationRequested();
            for (int i = 0; i < row.Length; i++)
            {
                var segment = row[i];
                if (!perLine.TryGetValue(segment.Line, out var all))
                {
                    string text = atlas.Lines[segment.Line].Source.Text;
                    int[] offsets = StringInfo.ParseCombiningCharacters(text);
                    all = new string[offsets.Length];
                    for (int j = 0; j < all.Length; j++) all[j] = text[offsets[j]..(j + 1 < all.Length ? offsets[j + 1] : text.Length)];
                    perLine.Add(segment.Line, all);
                }
                var b = boxes[offset + i] = new(segment, offset + i, all[segment.FirstGlyph..segment.EndGlyph]);
                foreach (string ch in b.Characters) if (!FoliaLyricLayoutWords.Trim(ch).IsEmpty) b.Visible++;
                b.Score = Math.Min(b.Visible, 8) * 14 + Math.Min(2.5, Math.Max(0, segment.End - segment.Start)) * 18;
                variantSeed += Math.Max(1, FoliaLyricLayoutWords.Trim(segment.Text).Length);
            }
            var slice = boxes.AsSpan(offset, row.Length);
            int hero = HeroIndex(slice);
            localHeroes.Add(offset + hero);
            if (!slice.IsEmpty) PickSecondary(slice, hero);
            offset += row.Length;
        }
        foreach (int i in localHeroes) if (i < total) boxes[i].Hero = true;
        int main = HeroIndex(boxes), editorial = variantSeed % 5, secondary = -1;
        if (editorial == 3)
        {
            if (total > 2)
            {
                double score = double.NegativeInfinity;
                for (int i = 0; i < total; i++)
                {
                    var b = boxes[i];
                    if (i == main || !b.Segment.WordLike || b.Visible == 0) continue;
                    double s = b.Score + (Math.Abs(i - main) > 1 ? 50 : 0);
                    if (s > score) { score = s; secondary = i; }
                }
            }
            if (secondary < 0) editorial = 0;
        }
        else if (editorial == 4 && total < 2) editorial = 2;
        int ribbon = variantSeed % 3, tableau = variantSeed % 4, collage = variantSeed % 3;
        foreach (var b in boxes)
        {
            if (b.Index == secondary && shotKind == "editorial-column" && editorial == 3) b.Hero = true;
            if (b.Hero) b.Semi = false;
            MeasureBox(atlas, b, width, height, baseFontSize, shotKind, editorial, tableau);
        }
        if (shotKind == "poster-blocks")
        {
            var strings = Array.ConvertAll(boxes, static b => b.Segment.Text);
            PlacePoster(boxes, width, height, baseFontSize, FoliaShotParagraphs.Hash(string.Join("␟", strings)));
        }
        else PlaceFlow(boxes, main, width, height, baseFontSize, shotKind, editorial, secondary, ribbon, tableau, collage, token);

        boxes[main].EnterX = 0;
        boxes[main].EnterY = height * .15;
        var placements = new List<TextPlacement>(total * 2 + 1);
        if (shotKind is not ("quiet-tableau" or "poster-blocks"))
        {
            int n = 0;
            TypeBox? first = null;
            foreach (var b in boxes)
            {
                if (!b.Hero) continue;
                first ??= b;
                placements.Add(b.Place("decoration") with { FontScale = Math.Clamp(b.Scale * 3.5, 2.8, 5.5), Vertical = false,
                    X = b.X - width * (.1 - n * .03), Y = b.Y - height * (.05 - n * .02), Rotation = -.15 + (n % 2 == 0 ? 0 : .05),
                    EnterX = -width * .05, EnterY = -height * .05 });
                n++;
            }
            if (total > 1 && first is not null)
            {
                var last = boxes[^1].Hero ? boxes[0] : boxes[^1];
                placements.Add(last.Place("decoration") with { FontScale = Math.Clamp(first.Scale * 2.2, 1.8, 3.5), Vertical = false,
                    X = first.X + width * .25, Y = first.Y + height * .15, Rotation = .08,
                    EnterX = width * .05, EnterY = height * .05 });
            }
        }
        foreach (var b in boxes) placements.Add(b.Place(b.Hero ? "hero" : b.Semi ? "semi-hero" : "support"));
        return placements.ToArray();
    }

    private static int HeroIndex(ReadOnlySpan<TypeBox> boxes)
    {
        int hero = -1;
        double best = double.NegativeInfinity;
        for (int i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            if (!b.Segment.WordLike) continue;
            if (hero < 0) hero = i;
            if (b.Visible > 0 && b.Score > best) { best = b.Score; hero = i; }
        }
        return Math.Max(0, hero);
    }

    private static void PickSecondary(ReadOnlySpan<TypeBox> boxes, int hero)
    {
        int count = 0, left = -1, right = -1;
        double threshold = boxes[hero].Score * .35;
        for (int i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            if (!b.Segment.WordLike || b.Visible == 0) continue;
            count++;
            if (b.Visible < 2 || Math.Abs(i - hero) < 2 || b.Score < threshold) continue;
            ref int side = ref (i < hero ? ref left : ref right);
            if (side < 0 || boxes[side].Score < b.Score) side = i;
        }
        if (count < 4) return;
        bool early = hero <= (boxes.Length - 1) / 2d;
        int first = early ? right : left, second = early ? left : right;
        if (first < 0) first = second;
        if (first < 0) return;
        boxes[first].Semi = true;
        if (count < 9) return;
        // When all candidates fall on the same side, choose the next sufficiently distant one there.
        int remaining = -1;
        for (int i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            if ((early ? i >= hero : i <= hero) || Math.Abs(i - first) < 2 || Math.Abs(i - hero) < 2
                || !b.Segment.WordLike || b.Visible < 2 || b.Score < threshold) continue;
            if (remaining < 0 || boxes[remaining].Score < b.Score) remaining = i;
        }
        if (remaining >= 0) boxes[remaining].Semi = true;
    }

    private static void MeasureBox(FoliaTextAtlas atlas, TypeBox b, double width, double height, double baseFont,
        string kind, int editorial, int tableau)
    {
        bool emphasis = b.Hero || b.Semi;
        (double hero, double support, bool vertical) = kind switch
        {
            "editorial-column" when editorial == 3 => (3.8, 1.3, false),
            "editorial-column" when editorial == 4 => (4.2, 1.25, emphasis),
            "editorial-column" => (editorial == 2 ? 3.2 : 4, 1.2, emphasis && editorial != 2),
            "type-impact" => (5.5, 1.5, false), "tracking-ribbon" => (3.5, 1.5, false),
            "fragment-collage" => (3.2, 1.35, b.Semi || b.Index % 4 == 0),
            "mask-reveal" => (4.5, 1.6, emphasis), "poster-blocks" => (4.4, 1.15, false),
            _ => (3, 1.15, emphasis && tableau is 0 or 1)
        };
        b.Scale = b.Hero ? hero : b.Semi ? Math.Max(support * 1.35, hero * .72) : support;
        double font = baseFont * b.Scale;
        bool cjk = false;
        foreach (char c in b.Segment.Text)
            if (c is >= '\u4e00' and <= '\u9fff' or >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af') { cjk = true; break; }
        bool rotated = vertical && !cjk && b.Visible > 1;
        b.Vertical = vertical && !rotated;
        b.Rotation = rotated ? Math.PI / 2 : 0;
        string[] glyphs = b.Characters.Length > 0 ? b.Characters : FoliaNativeStageText.Split(b.Segment.Text);
        double largest = 0, sum = 0;
        if (vertical || kind == "poster-blocks" && cjk)
        {
            foreach (string ch in glyphs)
            {
                if (FoliaLyricLayoutWords.Trim(ch).IsEmpty) continue;
                double w = Measure(ch, font);
                largest = Math.Max(largest, w);
                sum += Math.Max(font * .2, w);
            }
        }
        if (b.Vertical)
        {
            b.Width = b.Visible == 0 ? font : Math.Max(font * .2, largest);
            b.Height = Math.Max(1, glyphs.Length) * font * .9;
        }
        else
        {
            b.Width = rotated ? font * 1.2 : Measure(b.Segment.Text, font);
            b.Height = rotated ? sum : font * 1.2;
        }
        double maxW = width * .82, maxH = height * .82;
        double fit = 1;
        if (b.Width > maxW) fit = Math.Min(fit, maxW / b.Width);
        if (b.Height > maxH) fit = Math.Min(fit, maxH / b.Height);
        if (fit < 1) { font *= fit; b.Scale *= fit; b.Width *= fit; b.Height *= fit; }
        if (kind == "poster-blocks" && cjk)
        {
            // The alternate column keeps the original font metrics after the horizontal box has fitted.
            double cw = b.Visible == 0 ? font : Math.Max(font * .2, largest);
            double ch = Math.Max(1, glyphs.Length) * font * .9;
            double vf = Math.Min(1, Math.Min(maxW / cw, maxH / ch));
            b.ColumnScale = b.Scale * vf; b.ColumnWidth = cw * vf; b.ColumnHeight = ch * vf;
        }
        double Measure(string text, double fs)
        {
            if (text.Length == 0) text = " ";
            double advance = 0;
            int i = 0;
            while (i < text.Length)
            {
                var tail = text.AsSpan(i);
                int size = FoliaLyricLayoutMetrics.SegmentLength(tail);
                var ch = tail[..size];
                if (ch.SequenceEqual("\n")) break;
                double next = FoliaLyricLayoutMetrics.Advance(atlas.CharacterGlyphs, ch) * fs;
                if (i > 0 && advance + next > 99999) break;
                advance += next;
                i += size;
            }
            return advance;
        }
    }
}
