using System;
using System.Collections.Generic;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private readonly record struct PosterItem(int First, int End, bool Zone);
    private readonly record struct PosterChip(TypeBox Box, double Scale, double USize, double VSize, bool Vertical);
    private readonly record struct PosterRect(TypeBox Box, double U, double V, double USize, double VSize, double Scale, bool Vertical);

    private static void PlacePoster(TypeBox[] boxes, double width, double height, double font, uint seed)
    {
        var items = new List<PosterItem>();
        int first = 0;
        for (int i = 0; i < boxes.Length; i++)
        {
            if (!boxes[i].Hero && !boxes[i].Semi) continue;
            if (first < i) items.Add(new(first, i, false));
            items.Add(new(i, i + 1, true));
            first = i + 1;
        }
        if (first < boxes.Length) items.Add(new(first, boxes.Length, false));
        double gap = Math.Clamp(font * .35, 16, 40), lineGap = gap * 1.15;
        double canvasX = -width * .42, canvasY = -height * .4, canvasW = width * .84, canvasH = height * .8;
        bool upright = (seed & 1) != 0;
        double u = upright ? canvasH : canvasW, v = upright ? canvasW : canvasH;
        var rects = new List<PosterRect>(boxes.Length);
        double extent = 0;
        ReadOnlySpan<double> sizes = [1, .92, .84, .76, .68, .6, .52];
        foreach (double globalScale in sizes)
        {
            if (rects.Count != 0 && extent <= v + .5) break;
            rects.Clear();
            bool endSide = ((seed >> 1) & 1) == 1;
            double nextV = 0, obstacleExtent = 0, obstacleBottom = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (obstacleBottom <= nextV) { obstacleBottom = 0; obstacleExtent = 0; }
                var item = items[i];
                if (item.Zone)
                {
                    nextV = Math.Max(nextV, Math.Max(0, obstacleBottom));
                    obstacleExtent = obstacleBottom = 0;
                    var chip = Measure(boxes[item.First], globalScale);
                    bool followedByGroup = i + 1 < items.Count && !items[i + 1].Zone;
                    double shrink = Math.Min(1, Math.Min(u * (followedByGroup ? .62 : .9) / chip.USize, v * .66 / chip.VSize));
                    double us = chip.USize * shrink, vs = chip.VSize * shrink;
                    double x = items.Count == 1 ? (u - us) / 2 : followedByGroup ? 0 : endSide ? u - us : 0;
                    rects.Add(new(chip.Box, x, nextV, us, vs, chip.Scale * globalScale * shrink, chip.Vertical));
                    if (followedByGroup) { obstacleExtent = us + gap; obstacleBottom = nextV + vs + lineGap; }
                    else { nextV += vs + lineGap; endSide = !endSide; }
                    continue;
                }
                double start = obstacleExtent, capacity = Math.Max(gap * 2, u - start);
                var line = new List<(PosterChip Chip, double Shrink)>();
                double used = 0;
                void Flush()
                {
                    if (line.Count == 0) return;
                    double lineV = 0;
                    foreach (var (chip, mult) in line) lineV = Math.Max(lineV, chip.VSize * mult);
                    double available = capacity - used;
                    double spread = line.Count > 1 && available > 0 ? Math.Min(available / (line.Count - 1), gap * 2.5) : 0;
                    double cursor = start;
                    foreach (var (chip, mult) in line)
                    {
                        rects.Add(new(chip.Box, cursor, nextV, chip.USize * mult, chip.VSize * mult, chip.Scale * globalScale * mult, chip.Vertical));
                        cursor += chip.USize * mult + gap + spread;
                    }
                    nextV += lineV + lineGap;
                    if (obstacleBottom <= nextV) { obstacleExtent = obstacleBottom = 0; }
                    line.Clear();
                    used = 0;
                }
                for (int k = item.First; k < item.End; k++)
                {
                    var chip = Measure(boxes[k], globalScale);
                    if (used + (line.Count > 0 ? gap : 0) + chip.USize > capacity && line.Count > 0) Flush();
                    if (chip.USize > capacity)
                    {
                        used = 0;
                        line.Add((chip, Math.Max(.5, capacity / chip.USize)));
                        Flush();
                    }
                    else
                    {
                        used += (line.Count > 0 ? gap : 0) + chip.USize;
                        line.Add((chip, 1));
                    }
                }
                Flush();
            }
            extent = 0;
            foreach (var rect in rects) extent = Math.Max(extent, rect.V + rect.VSize);
        }
        double fit = extent > v ? v / extent : 1;
        double shift = Math.Max(0, (v - (extent > v ? v : extent)) / 2);
        foreach (var r in rects)
        {
            double ru = r.U * fit, rv = r.V * fit + shift, us = r.USize * fit, vs = r.VSize * fit;
            double sx = upright ? canvasX + canvasW - rv - vs : canvasX + ru;
            double sy = upright ? canvasY + ru : canvasY + rv;
            var b = r.Box;
            b.Scale = r.Scale * fit;
            b.Width = upright ? vs : us; b.Height = upright ? us : vs;
            b.X = sx + b.Width / 2; b.Y = sy + b.Height / 2;
            b.Rotation = 0; b.Vertical = r.Vertical; b.VerticalDirection = upright;
            b.EnterX = upright ? Math.Min(18, font * .25) : (b.X < 0 ? -1 : 1) * Math.Min(28, font * .45);
            b.EnterY = upright ? (b.Y < 0 ? -1 : 1) * Math.Min(28, font * .45) : Math.Min(18, font * .25);
        }

        PosterChip Measure(TypeBox box, double global)
        {
            bool vertical = upright && box.ColumnScale != 0;
            double w = (vertical ? box.ColumnWidth : box.Width) * global;
            double h = (vertical ? box.ColumnHeight : box.Height) * global;
            return new(box, vertical ? box.ColumnScale : box.Scale, upright ? h : w, upright ? w : h, vertical);
        }
    }
}
