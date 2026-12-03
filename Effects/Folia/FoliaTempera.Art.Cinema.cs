// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private Rect FitWindow(double width, double height, double aspect, double fill)
        {
            var maxWidth = width * fill;
            var maxHeight = height * fill;
            var windowWidth = Math.Min(maxWidth, maxHeight * aspect);
            var windowHeight = windowWidth / aspect;
            return new Rect(X: (width - windowWidth) / 2d, Y: (height - windowHeight) / 2d, Width: windowWidth, Height: windowHeight);
        }

        private void AddMatte(Rect hole, double tone)
        {
            var width = _width;
            var height = _height;
            var bleed = _bleed;
            var items1 = new Slot[] { new Slot(Polygon: RectPolygon(-bleed, -bleed, width + bleed * 2d, hole.Y + bleed), EnterDX: 0d,
                EnterDY: -height * .2), new Slot(Polygon: RectPolygon(-bleed, hole.Y + hole.Height, width + bleed * 2d,
                height - hole.Y - hole.Height + bleed), EnterDX: 0d, EnterDY: height * .2),
                new Slot(Polygon: RectPolygon(-bleed, hole.Y, hole.X + bleed, hole.Height), EnterDX: -width * .2, EnterDY: 0d),
                new Slot(Polygon: RectPolygon(hole.X + hole.Width, hole.Y, width - hole.X - hole.Width + bleed, hole.Height),
                EnterDX: width * .2, EnterDY: 0d) };
            for (int index = 0; index < items1.Length; index++)
            {
                var bar = items1[index];
                Add(DrawPolygonFill(bar.Polygon, (int)(tone), .96),
                    new ArtOptions(Delay: index * .04, Span: .5, EnterDX: bar.EnterDX, EnterDY: bar.EnterDY));
            }
            Add(DrawPolygonOutline(RectPolygon(hole.X, hole.Y, hole.Width, hole.Height), _palette.Ink, 1.6, .5),
                new ArtOptions(Delay: .2, Span: .5));
        }

        private void AddWindowWash(Rect hole, double alpha)
        {
            var polygon = RectPolygon(hole.X, hole.Y, hole.Width, hole.Height);
            Add(DrawPolygonFill(polygon, _palette.Tone1, alpha), new ArtOptions(Span: .55));
            Add(DrawHatchFill(polygon, BuildHatchSpec(_seed, 149d, 1.5), _palette.Tone4, .2), new ArtOptions(Delay: .1, Span: .6, Grow: true));
        }

        private void Matte(double aspect, double fill, double washAlpha = .35)
        {
            var hole = FitWindow(_width, _height, aspect, fill);
            AddWindowWash(hole, washAlpha);
            AddMatte(hole, _palette.Tone4);
            if (!_showDecor)
            {
                return;
            }
            Add(DrawLines(new Line[] { new Line(X1: hole.X, Y1: hole.Y - _height * .05, X2: hole.X, Y2: hole.Y - _height * .02),
                new Line(X1: hole.X + hole.Width, Y1: hole.Y + hole.Height + _height * .02, X2: hole.X + hole.Width,
                Y2: hole.Y + hole.Height + _height * .05) }, _palette.Paper, 2d, .6), new ArtOptions(Delay: .26, Span: .5));
        }

        private void CinemaTwin()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var inset = height * .16;
            var gutter = width * .04;
            var left = new Rect(X: width * .08, Y: inset, Width: width * .5, Height: height - inset * 2d);
            var right = new Rect(X: left.X + left.Width + gutter, Y: inset + height * .1, Width: width * .28,
                Height: height - inset * 2d - height * .2);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone4, .96),
                new ArtOptions(Span: .5));
            var items1 = new Rect[] { left, right };
            for (int index = 0; index < items1.Length; index++)
            {
                var hole = items1[index];
                var polygon = RectPolygon(hole.X, hole.Y, hole.Width, hole.Height);
                Add(DrawPolygonFill(polygon, palette.Tone1, index == 0d ? .4 : .85),
                    new ArtOptions(Delay: index * .08, Span: .55, EnterDX: (index == 0d ? -1d : 1d) * width * .14));
                Add(DrawPolygonOutline(polygon, palette.Ink, 1.6, .5), new ArtOptions(Delay: .16 + index * .05, Span: .5));
            }
            if (!_showDecor)
            {
                return;
            }
            Add(DrawHatchFill(RectPolygon(right.X, right.Y, right.Width, right.Height), BuildHatchSpec(_seed, 151d), palette.Tone4, .35),
                new ArtOptions(Delay: .24, Span: .6, Grow: true));
        }

        private double JitteredFill(double basis)
        {
            return basis + (Hash01(_seed, 157d, 163d) - .5) * .06;
        }
    }
}
