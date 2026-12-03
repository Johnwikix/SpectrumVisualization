// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddSignalField(double color, double alpha = .92)
        {
            var width = _width;
            var height = _height;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), (int)(color), alpha),
                new ArtOptions(Span: .5));
        }

        private void SightMark()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var cx = width * .5;
            var cy = height * .5;
            AddSignalField(palette.Tone1);
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: cy, X2: width + bleed, Y2: cy),
                new Line(X1: cx, Y1: -bleed, X2: cx, Y2: height + bleed) }, palette.Tone4, 1.4, .6),
                new ArtOptions(Delay: .04, Span: .55, EnterDX: width * .1));
            Add(DrawPolygonFill(RectPolygon(width * .24, height * .36, width * .52, height * .28), palette.Tone3, .94),
                new ArtOptions(Delay: .1, Span: .55, EnterDY: height * .06));
            Add(DrawPolygonOutline(RectPolygon(width * .2, height * .32, width * .6, height * .36), palette.Ink, 2.4, .85),
                new ArtOptions(Delay: .16, Span: .5));
            if (!_showDecor)
            {
                return;
            }
            var items1 = new double[][] { new double[] { .2, .32, 1d, 1d }, new double[] { .8, .32, -1d, 1d },
                new double[] { .2, .68, 1d, -1d }, new double[] { .8, .68, -1d, -1d } };
            for (int index = 0; index < items1.Length; index++)
            {
                var fx = items1[index][0];
                var fy = items1[index][1];
                var sx = items1[index][2];
                var sy = items1[index][3];
                var x = width * fx;
                var y = height * fy;
                Add(DrawLines(new Line[] { new Line(X1: x, Y1: y, X2: x + sx * width * .04, Y2: y),
                    new Line(X1: x, Y1: y, X2: x, Y2: y + sy * height * .05) }, palette.Ink, 3d, .8),
                    new ArtOptions(Delay: .2 + index * .03, Span: .5));
            }
        }

        private void DialScale()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width * .5;
            var cy = height * .5;
            AddSignalField(palette.Tone2);
            Add(DrawPolygonFill(AnnularSectorPolygon(cx, cy, unit * .34, unit * .44, 0d, Math.PI * 2d - .006, 60d), palette.Tone4, .92),
                new ArtOptions(Delay: .05, Span: .6));
            var ticks = Enumerable.Range(0, (int)(24d)).Select((index) => {
    var angle = index / 24d * Math.PI * 2d;
    var inner = unit * (index % 6d == 0d ? .46 : .475);
    return new Line(X1: cx + Math.Cos(angle) * inner, Y1: cy + Math.Sin(angle) * inner, X2: cx + Math.Cos(angle) * unit * .5,
        Y2: cy + Math.Sin(angle) * unit * .5);
}).ToArray();
            Add(DrawLines(ticks, palette.Ink, 1.6, .7), new ArtOptions(Delay: .14, Span: .55));
            var pointer = .4 + Hash01(_seed, 5d, 149d) * .5;
            Add(DrawPolygonFill(AxisRect(cx + Math.Cos(pointer * Math.PI * 2d) * unit * .2, cy + Math.Sin(pointer * Math.PI * 2d) * unit * .2,
                unit * .4, unit * .035, pointer * Math.PI * 2d), palette.Ink, .9), new ArtOptions(Delay: .2, Span: .5));
        }

        private void ChevronRun()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var focus = 2d;
            AddSignalField(palette.Tone1);
            for (double index = 0d; index < 5d; index += 1d)
            {
                var y = height * (.02 + index * .24);
                var rise = height * .12;
                var thickness = height * .07;
                var chevron = new double[] { -bleed, y, width * .5, y - rise, width + bleed, y, width + bleed, y + thickness, width * .5,
                    y - rise + thickness, -bleed, y + thickness };
                Add(DrawPolygonFill(chevron, (int)(index == focus ? palette.Tone4 : palette.Tone3), index == focus ? .95 : .7),
                    new ArtOptions(Delay: index * .04, Span: .55, EnterDY: -height * .12));
            }
        }

        private void TallyColumn()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var x = width * .82;
            AddSignalField(palette.Tone1);
            var marks = Enumerable.Range(0, (int)(11d)).Select((index) => {
    var longStroke = index % 4d == 0d;
    return new Line(X1: x, Y1: height * (.1 + index * .075), X2: x + width * (longStroke ? .12 : .06), Y2: height * (.1 + index * .075));
}).ToArray();
            Add(DrawLines(marks, palette.Tone4, 2.4, .75), new ArtOptions(Delay: .06, Span: .6, EnterDX: width * .1));
            Add(DrawPolygonFill(RectPolygon(x - width * .02, height * .4, width * .16, height * .12), palette.Tone4, .95),
                new ArtOptions(Delay: .16, Span: .55, EnterDX: width * .14));
            Add(DrawLines(new Line[] { new Line(X1: x, Y1: height * .06, X2: x, Y2: height * .92) }, palette.Ink, 1.6, .6),
                new ArtOptions(Delay: .2, Span: .5));
        }

        private void GridFocus()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var left = width * .08;
            var top = height * .12;
            var cellWidth = width * .84 / 4d;
            var cellHeight = height * .76 / 3d;
            double[] Cell(double column, double row) => RectPolygon(left + cellWidth * column, top + cellHeight * row, cellWidth, cellHeight);
            AddCutField(palette.Tone2, new double[][] { Cell(0d, 0d), Cell(3d, 2d) });
            AddHoleLip(Cell(0d, 0d), 2d, .7, .1);
            AddHoleLip(Cell(3d, 2d), 2d, .7, .14);
            Add(DrawPolygonFill(Cell(3d, 0d), palette.Tone4, .95), new ArtOptions(Delay: .08, Span: .55, EnterDX: width * .08));
            List<Line> lines = [];
            for (double column = 0d; column <= 4d; column += 1d)
            {
                lines.Add(new Line(X1: left + cellWidth * column, Y1: top, X2: left + cellWidth * column, Y2: top + cellHeight * 3d));
            }
            for (double row = 0d; row <= 3d; row += 1d)
            {
                lines.Add(new Line(X1: left, Y1: top + cellHeight * row, X2: left + cellWidth * 4d, Y2: top + cellHeight * row));
            }
            Add(DrawLines(lines.ToArray(), palette.Tone4, 1.2, .6), new ArtOptions(Delay: .16, Span: .55));
        }

        private void AxisCaps()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width * .5;
            var cy = height * .42;
            var bar = AxisRect(cx, cy, FlowSpan(), unit * .22, _flowAngle);
            var port = CirclePolygon(cx, cy, unit * .08, 32d);
            AddCutField(palette.Tone1, new double[][] { port }, new ArtOptions(Alpha: .92));
            Add(DrawPolygonFillWithHoles(bar, new double[][] { port }, palette.Tone4, .94), new ArtOptions(Delay: .05, Span: .6));
            Add(DrawRings(new Disc[] { new Disc(X: cx, Y: cy, Radius: unit * .08) }, palette.Ink, 2.4, .85),
                new ArtOptions(Delay: .12, Span: .5));
            var items1 = new double[] { 1d, -1d };
            for (int index = 0; index < items1.Length; index++)
            {
                var side = items1[index];
                var distance = unit * .46;
                var capX = cx + Math.Cos(_flowAngle) * distance * side;
                var capY = cy + Math.Sin(_flowAngle) * distance * side;
                Add(DrawPolygonFill(AxisRect(capX, capY, unit * .1, unit * .34, _flowAngle), palette.Ink, .85),
                    new ArtOptions(Delay: .16 + index * .04, Span: .5));
            }
        }

        private void StrobeSlats()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddSignalField(palette.Tone1);
            var widths = new double[] { .06, .03, .09, .04, .34, .04, .08, .03, .06 };
            var cursor = width * .03;
            for (int index = 0; index < widths.Length; index++)
            {
                var fraction = widths[index];
                var slat = RectPolygon(cursor, -bleed, width * fraction, height + bleed * 2d);
                var wide = fraction > .2;
                Add(DrawPolygonFill(slat, (int)(wide ? palette.Tone2 : palette.Tone4), wide ? .9 : .85),
                    new ArtOptions(Delay: index * .03, Span: .55, EnterDY: (index % 2d == 0d ? 1d : -1d) * height * .14));
                cursor += width * (fraction + .02);
            }
        }

        private void OffsetPlate()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var step = unit * .06;
            var holeX = width * .72;
            var holeY = height * .36;
            var hole = CirclePolygon(holeX, holeY, unit * .05, 28d);
            AddCutField(palette.Tone1, new double[][] { hole }, new ArtOptions(Alpha: .9));
            var items1 = new double[] { palette.Tone2, palette.Tone3, palette.Tone4 };
            for (int index = 0; index < items1.Length; index++)
            {
                var tone = items1[index];
                var plate = RectPolygon(width * .2 + step * index, height * .2 + step * index, width * .5, height * .5);
                Add(DrawPolygonFillWithHoles(plate, new double[][] { hole }, (int)(tone), index == 2d ? .95 : .8),
                    new ArtOptions(Delay: index * .06, Span: .55, EnterDX: -step * 2d, EnterDY: -step));
            }
            Add(DrawRings(new Disc[] { new Disc(X: holeX, Y: holeY, Radius: unit * .05) }, palette.Ink, 2d, .8),
                new ArtOptions(Delay: .22, Span: .5));
        }

        private void RadialComb()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var hubX = width * 1.06;
            var hubY = height * 1.1;
            var reach = Length(width, height) * 1.3;
            AddSignalField(palette.Tone2);
            var rays = Enumerable.Range(0, (int)(11d)).Select((index) => {
    var angle = Math.PI + .16 + index * .062;
    return new Line(X1: hubX, Y1: hubY, X2: hubX + Math.Cos(angle) * reach, Y2: hubY + Math.Sin(angle) * reach);
}).ToArray();
            Add(DrawLines(rays, palette.Tone4, 2.6, .8), new ArtOptions(Delay: .06, Span: .6));
            var start = Math.PI + .44;
            var end = Math.PI + .56;
            Add(DrawPolygonFill(new double[] { hubX, hubY, hubX + Math.Cos(start) * reach, hubY + Math.Sin(start) * reach,
                hubX + Math.Cos(end) * reach, hubY + Math.Sin(end) * reach }, palette.Tone4, .95), new ArtOptions(Delay: .14, Span: .6));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawHatchFill(RectPolygon(width * .06, height * .08, width * .2, height * .14), BuildHatchSpec(_seed, 151d), palette.Tone4, .4),
                new ArtOptions(Delay: .24, Span: .6, Grow: true));
        }

        private void BracketTarget()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var box = RectPolygon(width * .28, height * .54, width * .44, height * .34);
            AddCutField(palette.Tone3, new double[][] { box });
            AddHoleLip(box, 2.4, .85, .08);
            var arm = Math.Min(width, height) * .08;
            var items1 = new double[][] { new double[] { .28, .54, 1d, 1d }, new double[] { .72, .54, -1d, 1d },
                new double[] { .28, .88, 1d, -1d }, new double[] { .72, .88, -1d, -1d } };
            for (int index = 0; index < items1.Length; index++)
            {
                var fx = items1[index][0];
                var fy = items1[index][1];
                var sx = items1[index][2];
                var sy = items1[index][3];
                var x = width * fx + sx * width * .03;
                var y = height * fy + sy * height * .04;
                Add(DrawLines(new Line[] { new Line(X1: x, Y1: y, X2: x + sx * arm, Y2: y), new Line(X1: x, Y1: y, X2: x, Y2: y + sy * arm) },
                    palette.Ink, 3.5, .9), new ArtOptions(Delay: .12 + index * .04, Span: .5, EnterDX: sx * width * .05));
            }
            Add(DrawLines(new Line[] { new Line(X1: width * .1, Y1: height * .44, X2: width * .9, Y2: height * .44) }, palette.Tone4, 1.6, .6),
                new ArtOptions(Delay: .24, Span: .5, EnterDX: -width * .1));
        }
    }
}
