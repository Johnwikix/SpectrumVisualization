using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaHanabiTextLayout
{
    private struct PositionedGlyph
    {
        internal double X, Y, Size, Advance, Angle, Rotation, BoxWidth, BoxHeight;
        internal int Row;
    }

    private readonly record struct Unit(int[] Glyphs, bool Space, double Length, double Thickness);
    private readonly record struct BlockLayout(double Tracking, double WordGap, double LineHeight, double MinimumAdvance,
        double StairStep, double Padding)
    {
        internal static BlockLayout From(FoliaHanabiTextStyle style)
        {
            BlockLayout layout = style.Block switch
            {
                "none" => new(.02, .12, 1.12, 0, 0, .1),
                "tile" => new(.14, .12, 1.3, .86, 0, .1),
                "band" => new(.04, .14, 1.42, 0, 0, .3),
                "slant" => new(.04, .72, 1.42, 0, 0, .36),
                "double" => new(.04, .68, 1.5, 0, 0, .4),
                "pill" => new(.04, .6, 1.42, 0, 0, .4),
                "split" => new(.04, .58, 1.42, 0, 0, .3),
                "ticket" => new(.05, .72, 1.48, 0, 0, .45),
                "marker" => new(.03, .14, 1.3, 0, 0, .14),
                "outline" => new(.04, .3, 1.55, 0, 0, .32),
                "circle" => new(.24, .14, 1.4, .95, 0, .12),
                "stair" => new(.06, .12, 1.6, .82, .16, .3),
                _ => throw new ArgumentOutOfRangeException(nameof(style)),
            };
            return style.HardShadow ? layout with { Padding = layout.Padding + .08 } : layout;
        }
    }

    private sealed class Arrangement
    {
        private readonly InputGlyph[] _glyphs;
        private readonly FoliaHanabiTextStyle _style;
        private readonly BlockLayout _block;
        private readonly Unit[] _units;
        private readonly double[] _gaps, _penalties, _sizes, _advances;
        private readonly bool[] _turned;
        private readonly double _width, _height, _font;
        private readonly bool _vertical;
        private readonly CancellationToken _token;
        private FoliaNativeStageText.Random _rng;
        internal PositionedGlyph[] Work { get; }

        internal Arrangement(InputGlyph[] glyphs, TextWord[] words, FoliaHanabiTextStyle style, double width, double height,
            double font, string seed, CancellationToken token)
        {
            _glyphs = glyphs;
            _style = style;
            _block = BlockLayout.From(style);
            _width = width;
            _height = height;
            _font = font;
            _vertical = style.Layout is "vertical" or "vertical-split";
            _token = token;
            _rng = new(FoliaShotTimeline.Seed(seed + ":layout"));
            _sizes = new double[glyphs.Length];
            _advances = new double[glyphs.Length];
            _turned = new bool[glyphs.Length];
            Work = new PositionedGlyph[glyphs.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                var glyph = glyphs[i];
                double size = font * (glyph.Word < words.Length ? words[glyph.Word].Scale : 1);
                bool turned = _vertical && (!glyph.Upright || (glyph.Text.Length == 1 && "ー—―─～〜…‥－-_=~".Contains(glyph.Text[0])));
                double advance = glyph.Blank ? glyph.Advance * size : _vertical && !turned ? size * (1 + _block.Tracking * .6)
                    : (Math.Max(glyph.Advance, _vertical ? 0 : _block.MinimumAdvance) + _block.Tracking) * size;
                _sizes[i] = Work[i].Size = size;
                _advances[i] = Work[i].Advance = advance;
                _turned[i] = turned;
            }
            _units = Units(words);
            _gaps = new double[_units.Length];
            _penalties = new double[_units.Length];
            for (int i = 0; i < _units.Length; i++)
            {
                _gaps[i] = i > 0 && !_units[i].Space && !_units[i - 1].Space ? _block.WordGap * _font : 0;
                int first = _units[i].Glyphs.Length == 0 ? 0 : _units[i].Glyphs[0];
                if (first < glyphs.Length && glyphs[first].Text[0] is >= '\u3040' and <= '\u30ff' or '、' or '。' or '，' or '．' or '！' or '？')
                    _penalties[i] = _font * 1.2;
            }
        }

        internal FoliaHanabiBounds Arrange()
        {
            string layout = _style.Layout;
            switch (layout)
            {
                case "arc": Arc(); break;
                case "vertical": Vertical(); break;
                case "vertical-split": VerticalSplit(); break;
                case "scatter": Scatter(); break;
                default: Horizontal(layout); break;
            }
            if (layout is "scatter" or "vertical-split")
            {
                foreach (var unit in _units)
                {
                    if (!unit.Space) continue;
                    foreach (int index in unit.Glyphs)
                    {
                        ref PositionedGlyph glyph = ref Work[index];
                        var previous = Work[Math.Max(0, index - 1)];
                        glyph.X = previous.X;
                        glyph.Y = previous.Y;
                        glyph.Angle = previous.Angle;
                        glyph.Rotation = previous.Rotation;
                        glyph.Advance = 0;
                        glyph.Row = previous.Row;
                    }
                }
            }
            for (int i = 0; i < Work.Length; i++)
            {
                ref var glyph = ref Work[i];
                bool upright = _vertical && !_turned[i];
                glyph.BoxWidth = upright ? glyph.Size * 1.12 : Math.Max(glyph.Advance, .01);
                glyph.BoxHeight = upright ? Math.Max(glyph.Advance, .01) : glyph.Size * 1.12;
                if (layout == "diagonal") glyph.BoxWidth = Math.Max(glyph.Advance * Math.Cos(glyph.Angle), .01);
                if (_style.Tilt != 0)
                {
                    (glyph.X, glyph.Y) = Rotate(glyph.X, glyph.Y, _style.Tilt);
                    glyph.Angle += _style.Tilt;
                    glyph.Rotation += _style.Tilt;
                }
            }

            var (left, top, right, bottom) = Measure();
            double fit = Math.Min(Math.Min(1, _width / Math.Max(1e-6, right - left)), _height / Math.Max(1e-6, bottom - top));
            if (fit < 1)
            {
                foreach (ref var glyph in Work.AsSpan())
                {
                    glyph.X *= fit;
                    glyph.Y *= fit;
                    glyph.Size *= fit;
                    glyph.Advance *= fit;
                    glyph.BoxWidth *= fit;
                    glyph.BoxHeight *= fit;
                }
                (left, top, right, bottom) = Measure();
            }
            double shiftX = layout == "left" ? -_width / 2 - left : layout == "right" ? _width / 2 - right : -(left + right) / 2;
            double shiftY = -(top + bottom) / 2;
            foreach (ref var glyph in Work.AsSpan())
            {
                glyph.X += shiftX;
                glyph.Y += shiftY;
            }
            return new(left + shiftX, top + shiftY, right - left, bottom - top);
        }

        private (double Left, double Top, double Right, double Bottom) Measure()
        {
            double left = double.PositiveInfinity, top = double.PositiveInfinity;
            double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
            for (int i = 0; i < Work.Length; i++)
            {
                if (_glyphs[i].Blank) continue;
                ref readonly var glyph = ref Work[i];
                double pad = _block.Padding * glyph.Size;
                double halfWidth = glyph.BoxWidth / 2 + pad, halfHeight = glyph.BoxHeight / 2 + pad;
                double c = Math.Abs(Math.Cos(glyph.Rotation)), s = Math.Abs(Math.Sin(glyph.Rotation));
                double x = halfWidth * c + halfHeight * s, y = halfWidth * s + halfHeight * c;
                left = Math.Min(left, glyph.X - x);
                top = Math.Min(top, glyph.Y - y);
                right = Math.Max(right, glyph.X + x);
                bottom = Math.Max(bottom, glyph.Y + y);
            }
            return double.IsFinite(left) ? (left, top, right, bottom) : (0, 0, 0, 0);
        }

        private Unit[] Units(ReadOnlySpan<TextWord> words)
        {
            var grouped = new List<(List<int> Words, bool Space)>();
            for (int i = 0; i < words.Length; i++)
            {
                ref readonly var word = ref words[i];
                if (word.End <= word.Start) continue;
                if (word.Blank && !word.Space && grouped.Count > 0 && !grouped[^1].Space)
                    grouped[^1].Words.Add(i);
                else grouped.Add(([i], word.Space));
            }
            if (grouped.Count > 1 && !grouped[0].Space)
            {
                bool blank = true;
                foreach (int index in grouped[0].Words) blank &= words[index].Blank;
                if (blank)
                {
                    grouped[1].Words.InsertRange(0, grouped[0].Words);
                    grouped[1] = (grouped[1].Words, false);
                    grouped.RemoveAt(0);
                }
            }
            var result = new Unit[grouped.Count];
            for (int i = 0; i < result.Length; i++)
            {
                var (indices, space) = grouped[i];
                var glyphs = new List<int>();
                double length = 0, thickness = 0;
                foreach (int index in indices)
                {
                    for (int g = words[index].Start; g < words[index].End && g < Work.Length; g++)
                    {
                        glyphs.Add(g);
                        length += _advances[g];
                        if (!_glyphs[g].Blank) thickness = Math.Max(thickness, _sizes[g]);
                    }
                }
                result[i] = new(glyphs.ToArray(), space, length, thickness == 0 ? _font : thickness);
            }
            return result;
        }

        private static int CountSolid(ReadOnlySpan<Unit> units)
        {
            int count = 0;
            foreach (var unit in units)
                if (!unit.Space) count++;
            return count;
        }

        private static int[][] Partition(Unit[] units, double[] gaps, int wanted, ReadOnlySpan<double> penalty, CancellationToken token)
        {
            int n = units.Length;
            if (n == 0) return [];
            int solid = CountSolid(units);
            int parts = Math.Max(1, Math.Min(wanted, solid == 0 ? 1 : solid));
            var best = new double[parts + 1, n + 1];
            var cut = new int[parts + 1, n + 1];
            var counts = new int[n + 1];
            for (int i = 0; i < n; i++) counts[i + 1] = counts[i] + (units[i].Space ? 0 : 1);
            for (int p = 0; p <= parts; p++)
            for (int j = 0; j <= n; j++)
                best[p, j] = double.PositiveInfinity;
            best[0, 0] = 0;
            for (int p = 1; p <= parts; p++)
            for (int j = 1; j <= n; j++)
            {
                if ((j & 15) == 1) token.ThrowIfCancellationRequested();
                for (int i = p - 1; i < j; i++)
                {
                    if (double.IsPositiveInfinity(best[p - 1, i]) || counts[j] == counts[i]) continue;
                    double length = SpanLength(i, j - 1);
                    double value = Math.Max(best[p - 1, i], length + (i > 0 && !penalty.IsEmpty ? penalty[i] : 0));
                    if (value < best[p, j] - 1e-9)
                    {
                        best[p, j] = value;
                        cut[p, j] = i;
                    }
                }
            }
            while (parts > 1 && double.IsPositiveInfinity(best[parts, n])) parts--;
            var result = new int[parts][];
            int end = n;
            for (int p = parts; p >= 1; p--)
            {
                int start = cut[p, end];
                var run = new int[end - start];
                for (int i = 0; i < run.Length; i++) run[i] = start + i;
                result[p - 1] = run;
                end = start;
            }
            return result;

            double SpanLength(int from, int to)
            {
                while (from <= to && units[from].Space) from++;
                while (to >= from && units[to].Space) to--;
                double length = 0;
                for (int i = from; i <= to; i++) length += units[i].Length + (i > from ? gaps[i] : 0);
                return length;
            }
        }

        private void Flow(int[] unitIndices, int row, Action<int, double, double> place)
        {
            int first = 0, last = unitIndices.Length - 1;
            Trim(unitIndices, ref first, ref last);
            double thickness = RunThickness(unitIndices), along = 0;
            for (int i = 0; i < unitIndices.Length; i++)
            {
                var unit = _units[unitIndices[i]];
                bool outside = i < first || i > last;
                if (i > first && i <= last) along += _gaps[unitIndices[i]];
                int wordStart = -1, step = 0;
                foreach (int index in unit.Glyphs)
                {
                    double size = _sizes[index], advance = outside ? 0 : _advances[index];
                    int word = _glyphs[index].Word;
                    if (word != wordStart) { wordStart = word; step = 0; }
                    double settle = _vertical ? 0 : (thickness - size) * .42;
                    double stair = _glyphs[index].Blank ? 0 : -_block.StairStep * size * (step % 3);
                    if (!_glyphs[index].Blank) step++;
                    Work[index].Row = row;
                    Work[index].Advance = advance;
                    place(index, along + advance / 2, settle + stair);
                    along += advance;
                }
            }
        }

        private void Trim(ReadOnlySpan<int> run, ref int first, ref int last)
        {
            while (first <= last && _units[run[first]].Space) first++;
            while (last >= first && _units[run[last]].Space) last--;
        }

        private double RunLength(ReadOnlySpan<int> run)
        {
            int first = 0, last = run.Length - 1;
            Trim(run, ref first, ref last);
            double length = 0;
            for (int i = first; i <= last; i++)
                length += _units[run[i]].Length + (i > first ? _gaps[run[i]] : 0);
            return length;
        }

        private double RunThickness(ReadOnlySpan<int> run)
        {
            double thickness = 0;
            foreach (int index in run)
                if (!_units[index].Space) thickness = Math.Max(thickness, _units[index].Thickness);
            return thickness == 0 ? _font : thickness;
        }

        private int[][] Choose(int minimum, int maximum, double main, double cross, double pitch)
        {
            int[][] best = [];
            double bestFit = -1;
            for (int k = minimum; k <= maximum; k++)
            {
                int[][] runs = Partition(_units, _gaps, k, _penalties, _token);
                if (runs.Length < Math.Min(k, minimum)) continue;
                double longest = 1, across = 0;
                foreach (var run in runs)
                {
                    longest = Math.Max(longest, RunLength(run));
                    across += RunThickness(run) * pitch;
                }
                double fit = Math.Min(Math.Min(1, main / longest), cross / across);
                if (fit > bestFit * 1.08 || best.Length == 0)
                {
                    bestFit = fit;
                    best = runs;
                }
                if (fit >= 1) break;
            }
            return best;
        }

        private int[][] Chunks()
        {
            var chunks = new List<List<int>>();
            int lastLength = 0;
            for (int i = 0; i < _units.Length; i++)
            {
                var unit = _units[i];
                if (unit.Space) continue;
                bool kana = unit.Glyphs.Length == 1 && _glyphs[unit.Glyphs[0]].Text is { Length: 1 } text &&
                    text[0] is >= '\u3040' and <= '\u30ff';
                if (chunks.Count > 0 && kana && lastLength < 5)
                {
                    chunks[^1].Add(i);
                    lastLength += unit.Glyphs.Length;
                }
                else
                {
                    chunks.Add([i]);
                    lastLength = unit.Glyphs.Length;
                }
            }
            var result = new int[chunks.Count][];
            for (int i = 0; i < result.Length; i++) result[i] = chunks[i].ToArray();
            return result;
        }

        private void Horizontal(string layout)
        {
            int minimum = 1, maximum = layout == "diagonal" ? 2 : 3;
            if (layout == "stagger")
            {
                int solid = CountSolid(_units);
                minimum = Math.Max(1, Math.Min(solid, solid >= 5 ? 3 : 2));
                maximum = Math.Max(minimum, Math.Min(solid, 3));
            }
            bool diagonal = layout == "diagonal";
            double slope = diagonal ? -Math.Clamp(Math.Atan2(_height * .7, _width), .2, .42) : 0;
            var runs = Choose(minimum, maximum, diagonal ? _width * .95 : _width, _height, _block.LineHeight);
            double pitch = layout == "stagger" ? _block.LineHeight * .94 : _block.LineHeight;
            var lengths = Lengths(runs, out double longest);
            double cursorY = 0, amplitude = _font * (.9 + _rng.Next() * .6);
            for (int row = 0; row < runs.Length; row++)
            {
                var run = runs[row];
                double thickness = RunThickness(run);
                if (row > 0) cursorY += thickness * pitch * .5;
                double length = lengths[row];
                double start = layout switch
                {
                    "left" => 0,
                    "right" => -length,
                    "stagger" => -length / 2 + (row % 2 == 0 ? -1 : 1) *
                        Math.Max(amplitude, Math.Max(0, (longest - length) / 2) * .9) * (runs.Length == 1 ? 0 : 1),
                    _ => -length / 2,
                };
                double rowY = cursorY;
                Flow(run, row, (index, along, normal) =>
                {
                    ref var g = ref Work[index];
                    double x = start + along;
                    g.X = x;
                    g.Y = rowY + normal;
                    if (diagonal)
                    {
                        g.Y += (x - (start + length / 2)) * Math.Tan(slope);
                        g.Advance /= Math.Cos(slope);
                        g.Angle = slope;
                        g.Rotation = slope * .3;
                    }
                });
                cursorY += thickness * pitch * .5;
            }
        }

        private void Arc()
        {
            var runs = Choose(1, 2, _width * .95, _height, _block.LineHeight);
            var lengths = Lengths(runs, out double longest);
            double radius0 = Math.Max(longest / 1.3, _width * .62), depth = 0;
            for (int row = 0; row < runs.Length; row++)
            {
                var run = runs[row];
                double halfPitch = RunThickness(run) * _block.LineHeight * .5;
                if (row > 0) depth += halfPitch;
                double radius = Math.Max(radius0 - depth, longest / 2.6), length = lengths[row];
                Flow(run, row, (index, along, normal) =>
                {
                    ref var g = ref Work[index];
                    double a = (along - length / 2) / radius, r = radius - normal;
                    g.X = r * Math.Sin(a);
                    g.Y = radius0 - r * Math.Cos(a);
                    g.Angle = g.Rotation = a;
                });
                depth += halfPitch;
            }
        }

        private void Vertical()
        {
            var runs = Choose(1, 4, _height, _width, _block.LineHeight);
            double cursor = 0;
            for (int column = 0; column < runs.Length; column++)
            {
                var run = runs[column];
                double halfPitch = RunThickness(run) * _block.LineHeight * .5;
                if (column > 0) cursor -= halfPitch;
                PlaceColumn(run, column, cursor, 0);
                cursor -= halfPitch;
            }
        }

        private void PlaceColumn(int[] run, int index, double x, double top)
        {
            Flow(run, index, (glyph, along, normal) =>
            {
                ref var g = ref Work[glyph];
                g.X = x - normal;
                g.Y = top + along;
                g.Angle = Math.PI / 2;
                g.Rotation = _turned[glyph] ? Math.PI / 2 : 0;
            });
        }

        private void VerticalSplit()
        {
            var chunks = Chunks();
            double[] lengths = Lengths(chunks, out _);
            int groups = 1;
            while (groups < 3 && Estimate(groups) > _height && chunks.Length > groups * 2) groups++;
            int per = Math.Max(1, (int)Math.Ceiling((double)chunks.Length / groups));
            double cursorX = 0;
            int runIndex = 0;
            var tops = new double[per];
            var ends = new double[per];
            for (int group = 0; group < groups; group++)
            {
                int first = group * per, count = Math.Min(per, chunks.Length - first);
                if (count <= 0) continue;
                double thickness = 0;
                for (int i = 0; i < count; i++) thickness = Math.Max(thickness, RunThickness(chunks[first + i]));
                double pitch = thickness * _block.LineHeight;
                if (group > 0) cursorX -= pitch * 1.1;
                for (int k = 0; k < count; k++)
                {
                    double side = k % 2 == 0 ? .5 : -.5, top = 0;
                    if (k >= 1) top = Math.Max(top, tops[k - 1] + lengths[first + k - 1] * .5);
                    if (k >= 2) top = Math.Max(top, ends[k - 2] + _font * .2);
                    tops[k] = top;
                    ends[k] = top + lengths[first + k];
                    double x = cursorX + side * pitch * (count > 1 ? 1 : 0) - pitch * .5;
                    PlaceColumn(chunks[first + k], runIndex++, x, top);
                }
                cursorX -= pitch;
            }

            double Estimate(int groupCount)
            {
                int perGroup = (int)Math.Ceiling((double)chunks.Length / groupCount);
                double longest = 1;
                for (int g = 0; g < groupCount; g++)
                {
                    double length = 0;
                    for (int i = g * perGroup; i < Math.Min(chunks.Length, (g + 1) * perGroup); i++) length += lengths[i] * .6;
                    longest = Math.Max(longest, length);
                }
                return longest;
            }
        }

        private void Scatter()
        {
            var chunks = Chunks();
            int count = chunks.Length;
            var extra = new double[count];
            var rotations = new double[count];
            var gaps = new double[count];
            var jitter = new double[count];
            var widths = new double[count];
            var heights = new double[count];
            var units = new Unit[count];
            double pad = _block.Padding * _font;
            for (int i = 0; i < count; i++) extra[i] = .8 + _rng.Next() * .5;
            for (int i = 0; i < count; i++) rotations[i] = (_rng.Next() - .5) * .16;
            for (int i = 0; i < count; i++) gaps[i] = _font * (.35 + _rng.Next() * .8);
            for (int i = 0; i < count; i++) jitter[i] = _rng.Next() * 2 - 1;
            for (int i = 0; i < count; i++)
            {
                double w = RunLength(chunks[i]) * extra[i] + pad * 2;
                double h = RunThickness(chunks[i]) * extra[i] * (1.12 + _block.StairStep * 4) + pad * 2;
                double c = Math.Abs(Math.Cos(rotations[i])), s = Math.Abs(Math.Sin(rotations[i]));
                widths[i] = w * c + h * s;
                heights[i] = w * s + h * c;
                units[i] = new([], false, widths[i], 0);
            }
            var runGaps = new double[count];
            if (count > 1) gaps.AsSpan(0, count - 1).CopyTo(runGaps.AsSpan(1));
            int[][] bestRows = [];
            double bestScore = double.NegativeInfinity;
            for (int r = 1; r <= Math.Min(4, count); r++)
            {
                int[][] rows = Partition(units, runGaps, r, [], _token);
                double maxWidth = double.NegativeInfinity, totalHeight = 0;
                foreach (var row in rows)
                {
                    var (w, h) = Dimensions(row);
                    maxWidth = Math.Max(maxWidth, w);
                    totalHeight += h * 1.5;
                }
                double fit = Math.Min(Math.Min(1, _width / maxWidth), _height / totalHeight);
                double score = fit + (count >= 3 && rows.Length >= 2 ? .08 : 0) + (rows.Length == Math.Min(3, count) ? .04 : 0);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestRows = rows;
                }
            }
            var rowWidths = new double[bestRows.Length];
            var rowHeights = new double[bestRows.Length];
            double widest = 1;
            for (int i = 0; i < bestRows.Length; i++)
            {
                (rowWidths[i], rowHeights[i]) = Dimensions(bestRows[i]);
                widest = Math.Max(widest, rowWidths[i]);
            }
            double cursorY = 0;
            for (int r = 0; r < bestRows.Length; r++)
            {
                var row = bestRows[r];
                double rowHeight = rowHeights[r], offset = rowHeight * .22;
                if (r > 0) cursorY += rowHeights[r - 1] / 2 + rowHeight / 2 + (rowHeights[r - 1] * .22 + offset) + _font * .1;
                double slack = Math.Max(0, widest - rowWidths[r]);
                double cursorX = -rowWidths[r] / 2 + (_rng.Next() - .5) * (slack + _font * 1.2) * (bestRows.Length > 1 ? 1 : 0);
                for (int i = 0; i < row.Length; i++)
                {
                    int k = row[i];
                    if (i > 0) cursorX += gaps[k - 1];
                    double cx = cursorX + widths[k] / 2;
                    double cy = cursorY + jitter[k] * (offset + (rowHeight - heights[k]) * .5);
                    cursorX += widths[k];
                    var chunk = chunks[k];
                    double scale = extra[k], length = RunLength(chunk) * scale, angle = rotations[k];
                    Flow(chunk, k, (index, along, normal) =>
                    {
                        ref var g = ref Work[index];
                        var (x, y) = Rotate(along * scale - length / 2, normal * scale, angle);
                        g.X = cx + x;
                        g.Y = cy + y;
                        g.Angle = g.Rotation = angle;
                        g.Size = _sizes[index] * scale;
                        g.Advance *= scale;
                    });
                }
            }

            (double Width, double Height) Dimensions(ReadOnlySpan<int> row)
            {
                double w = 0, h = double.NegativeInfinity;
                for (int i = 0; i < row.Length; i++)
                {
                    int k = row[i];
                    // Match the left-to-right summation because near ties influence row choice.
                    w = w + widths[k] + (i > 0 ? gaps[k - 1] : 0);
                    h = Math.Max(h, heights[k]);
                }
                return (w, h);
            }
        }

        private double[] Lengths(int[][] runs, out double longest)
        {
            var lengths = new double[runs.Length];
            longest = 1;
            for (int i = 0; i < runs.Length; i++)
            {
                lengths[i] = RunLength(runs[i]);
                longest = Math.Max(longest, lengths[i]);
            }
            return lengths;
        }

        private static (double X, double Y) Rotate(double x, double y, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return (x * c - y * s, x * s + y * c);
        }
    }
}
