// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void FrameWindow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var cx = width / 2d;
            var cy = height / 2d;
            var rx = width * .42;
            var ry = height * .44;
            Add(DrawHatchFill(DiamondPolygon(cx, cy, rx * .78, ry * .78), BuildHatchSpec(_seed, 23d, 1.4), palette.Tone2, .45),
                new ArtOptions(Grow: true, Span: .6));
            Add(DrawConcentricDiamonds(cx, cy, rx, ry, 3d, palette.Ink, .9), new ArtOptions(Delay: .08, EnterDY: height * .06, Span: .55));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawCrossMarks(BuildCrossRow(_seed, 29d, width * .08, height * .14, 3d, width * .045, 8d), palette.Tone4, 1.8, .85),
                new ArtOptions(Delay: .22));
            Add(DrawSquareMarks(BuildDotRow(_seed, 37d, width * .92, height * .62, 4d, height * .06, 7d), palette.Tone4, .8),
                new ArtOptions(Delay: .28));
        }

        private void DoubleFrame()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var offset = width * .05;
            var box = RectPolygon(width * .16, height * .2, width * .68, height * .6);
            var shifted = RectPolygon(width * .16 + offset, height * .2 + offset * .6, width * .68, height * .6);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(shifted, palette.Tone3, .8), new ArtOptions(Delay: .06, Span: .55, EnterDX: offset * 3d));
            Add(DrawHatchFill(shifted, BuildHatchSpec(_seed, 43d), palette.Tone4, .4), new ArtOptions(Delay: .1, Span: .55, Grow: true));
            Add(DrawPolygonOutline(box, palette.Ink, 3.5, .9), new ArtOptions(Delay: .14, Span: .5, EnterDY: -height * .08));
        }

        private void CircleWindow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var radius = Math.Min(width, height) * .34;
            var circle = CirclePolygon(width / 2d, height / 2d, radius);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone3, .92),
                new ArtOptions(Span: .5));
            Add(DrawHatchFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), BuildHatchSpec(_seed, 47d), palette.Tone4,
                .4), new ArtOptions(Delay: .04, Span: .6, Grow: true));
            Add(DrawPolygonFill(circle, palette.Paper, .95), new ArtOptions(Delay: .08, Span: .55));
            Add(DrawPolygonOutline(circle, palette.Ink, 3d, .9), new ArtOptions(Delay: .14, Span: .5));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawPolygonOutline(CirclePolygon(width / 2d, height / 2d, radius * 1.12), palette.Ink, 1.2, .55),
                new ArtOptions(Delay: .2, Drift: true));
        }

        private void LadderFrame()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var left = width * .14;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            var steps = 5d;
            for (double index = 0d; index < steps; index += 1d)
            {
                var y = height * (.18 + index * .14);
                var run = width * (.06 + index * .03);
                Add(DrawLines(new Line[] { new Line(X1: left, Y1: y, X2: left + run, Y2: y),
                    new Line(X1: left, Y1: y, X2: left, Y2: y + height * .14) }, palette.Tone4, index % 2d == 0d ? 3d : 1.4, .85),
                    new ArtOptions(Delay: index * .05, Span: .5, EnterDX: -width * .1));
            }
            Add(DrawLines(new Line[] { new Line(X1: width * .9, Y1: -bleed, X2: width * .9, Y2: height + bleed) }, palette.Tone4, 1.4, .6),
                new ArtOptions(Delay: .28, Span: .5, EnterDY: height * .2));
        }

        private void CornerBrackets()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var inset = Math.Min(width, height) * .12;
            var arm = Math.Min(width, height) * .16;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone2, .9),
                new ArtOptions(Span: .5));
            var items1 = new double[][] { new double[] { inset, inset, 1d, 1d }, new double[] { width - inset, inset, -1d, 1d },
                new double[] { inset, height - inset, 1d, -1d }, new double[] { width - inset, height - inset, -1d, -1d } };
            for (int index = 0; index < items1.Length; index++)
            {
                var x = items1[index][0];
                var y = items1[index][1];
                var sx = items1[index][2];
                var sy = items1[index][3];
                Add(DrawLines(new Line[] { new Line(X1: x, Y1: y, X2: x + sx * arm, Y2: y), new Line(X1: x, Y1: y, X2: x, Y2: y + sy * arm) },
                    palette.Ink, 3.5, .9), new ArtOptions(Delay: index * .05, Span: .5, EnterDX: sx * width * .06, EnterDY: sy * height * .06));
            }
            if (!_showDecor)
            {
                return;
            }
            var dotted = Hash01(_seed, 2d, 53d) > .5;
            Add(dotted ? DrawSquareMarks(BuildDotRow(_seed, 59d, width * .5, height * .16, 3d, width * .03, 6d, 0d), palette.Tone4,
                .8) : DrawCrossMarks(BuildCrossRow(_seed, 61d, width * .44, height * .84, 3d, width * .04, 7d), palette.Tone4, 1.8, .8),
                new ArtOptions(Delay: .24, Drift: true));
        }

        private void InsetBox()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var box = RectPolygon(width * .14, height * .2, width * .72, height * .6);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(box, palette.Tone3, .55), new ArtOptions(Delay: .05, Span: .55, EnterDY: height * .06));
            Add(DrawPolygonOutline(box, palette.Ink, 2.4, .85), new ArtOptions(Delay: .1, Span: .5));
        }

        private void BracketPair()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var inset = width * .16;
            var arm = width * .09;
            var top = height * .26;
            var bottom = height * .74;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone2, .9),
                new ArtOptions(Span: .5));
            var items1 = new double[] { 1d, -1d };
            for (int index = 0; index < items1.Length; index++)
            {
                var side = items1[index];
                var x = side == 1d ? inset : width - inset;
                Add(DrawLines(new Line[] { new Line(X1: x, Y1: top, X2: x + side * arm, Y2: top), new Line(X1: x, Y1: top, X2: x, Y2: bottom),
                    new Line(X1: x, Y1: bottom, X2: x + side * arm, Y2: bottom) }, palette.Ink, 4d, .9),
                    new ArtOptions(Delay: index * .07, Span: .5, EnterDX: side * width * .08));
            }
        }

        private void ArchWindow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var radius = width * .24;
            var cx = width / 2d;
            var shoulder = height * .42;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone3, .92),
                new ArtOptions(Span: .5));
            var arch = CirclePolygon(cx, shoulder, radius, 48d);
            var body = RectPolygon(cx - radius, shoulder, radius * 2d, height * .4);
            Add(DrawPolygonFill(arch, palette.Paper, .95), new ArtOptions(Delay: .05, Span: .55, EnterDY: -height * .08));
            Add(DrawPolygonFill(body, palette.Paper, .95), new ArtOptions(Delay: .05, Span: .55, EnterDY: height * .08));
            Add(DrawPolygonOutline(arch, palette.Ink, 2.4, .8), new ArtOptions(Delay: .12, Span: .5));
            Add(DrawPolygonOutline(body, palette.Ink, 2.4, .8), new ArtOptions(Delay: .12, Span: .5));
        }

        private void GridCells()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            var left = width * .12;
            var top = height * .18;
            var cellWidth = width * .76 / 3d;
            var cellHeight = height * .64 / 3d;
            for (double row = 0d; row < 3d; row += 1d)
            {
                for (double column = 0d; column < 3d; column += 1d)
                {
                    var cell = RectPolygon(left + cellWidth * column, top + cellHeight * row, cellWidth, cellHeight);
                    var index = row * 3d + column;
                    if (row == 1d && column == 1d)
                    {
                        Add(DrawPolygonFill(cell, palette.Tone4, .75), new ArtOptions(Delay: index * .03, Span: .5));
                    }
                    Add(DrawPolygonOutline(cell, palette.Tone4, 1.2, .6), new ArtOptions(Delay: index * .03, Span: .5));
                }
            }
        }

        private void Keyhole()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var radius = Math.Min(width, height) * .19;
            var cx = width / 2d;
            var cy = height * .36;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone4, .94),
                new ArtOptions(Span: .5));
            var head = CirclePolygon(cx, cy, radius, 48d);
            var shaft = RectPolygon(cx - radius * .55, cy, radius * 1.1, height * .46);
            Add(DrawPolygonFill(head, palette.Paper, .96), new ArtOptions(Delay: .05, Span: .55));
            Add(DrawPolygonFill(shaft, palette.Paper, .96), new ArtOptions(Delay: .08, Span: .55, EnterDY: height * .1));
            Add(DrawPolygonOutline(head, palette.Ink, 2d, .7), new ArtOptions(Delay: .14, Span: .5));
        }
    }
}
