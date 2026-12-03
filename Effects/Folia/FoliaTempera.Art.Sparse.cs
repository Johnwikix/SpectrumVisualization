// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void QuietLine()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var gridWidth = width * .7;
            var gridX = (width - gridWidth) / 2d;
            var items1 = new double[] { .38, .5, .62 };
            for (int index = 0; index < items1.Length; index++)
            {
                var ratio = items1[index];
                Add(DrawPolygonFill(RectPolygon(gridX, height * ratio, gridWidth, 1d), palette.Line, 1d),
                    new ArtOptions(Delay: index * .08, Span: .6, EnterDX: (index % 2d == 0d ? -1d : 1d) * width * .2));
            }
            if (!_showDecor)
            {
                return;
            }
            Add(DrawPolyline(BuildScribblePath(_decor.ScribbleSeed, 47d, width * .2, height * .26, Math.Min(width, height) * .09, 2d),
                palette.Tone4, 1.6, .7), new ArtOptions(Delay: .24, Span: .6));
            var tuftX = width * .82;
            var tuftY = height * .74;
            Add(DrawLines(Enumerable.Range(0, (int)(6d)).Select((index) => {
    var lean = (Hash01(_decor.ScribbleSeed, index, 59d) - .5) * 34d;
    return new Line(X1: tuftX + index * 7d, Y1: tuftY, X2: tuftX + index * 7d + lean, Y2: tuftY - 24d - index * 3d);
}).ToArray(), palette.Tone4, 1.4, .7), new ArtOptions(Delay: .3, Span: .55));
        }

        private void StarfieldDots()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var spacing = Math.Max(24d, Math.Sqrt(width * height / 900d));
            var marks = BuildDotGrid(width + bleed, height + bleed, spacing, 2.6);
            var dense = marks.Where((mark) => mark.Y > height * .45).ToArray();
            var sparse = marks.Where((mark) => mark.Y <= height * .45 && (mark.X + mark.Y) % 3d < 1d).ToArray();
            Add(DrawSquareMarks(dense, palette.Tone4, .45), new ArtOptions(Span: .6, EnterDY: height * .2));
            Add(DrawSquareMarks(sparse, palette.Tone4, .25), new ArtOptions(Delay: .08, Span: .6, EnterDY: -height * .15));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: height * .45, X2: width + bleed, Y2: height * .45) }, palette.Tone4, 1.2, .5),
                new ArtOptions(Delay: .2, Span: .5, EnterDX: width * .2));
        }

        private void RippleLines()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var count = 7d;
            for (double index = 0d; index < count; index += 1d)
            {
                var y = height * (.16 + index * .11);
                var amplitude = height * (.006 + index * .004);
                Add(DrawPolyline(BuildWavyPath(_seed, 89d + index, -bleed, width + bleed, y, amplitude, 26d), palette.Tone4,
                    index % 3d == 0d ? 2d : 1.1, .55), new ArtOptions(Delay: index * .045, Span: .6,
                    EnterDX: (index % 2d == 0d ? -1d : 1d) * width * .15));
            }
        }

        private void HairGrid()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var columns = 6d;
            var rows = 4d;
            var vertical = Enumerable.Range(0, (int)(7d)).Select((index) => new Line(X1: width / columns * index, Y1: -bleed,
                X2: width / columns * index, Y2: height + bleed)).ToArray();
            var horizontal = Enumerable.Range(0,
                (int)(5d)).Select((index) => new Line(X1: -bleed, Y1: height / rows * index, X2: width + bleed,
                Y2: height / rows * index)).ToArray();
            Add(DrawLines(vertical, palette.Line, 1d, .8), new ArtOptions(Span: .6, EnterDY: -height * .1));
            Add(DrawLines(horizontal, palette.Line, 1d, .8), new ArtOptions(Delay: .08, Span: .6, EnterDX: width * .1));
        }

        private void MarginRule()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromLeft = Hash01(_seed, 121d, 127d) > .5;
            var x = fromLeft ? width * .12 : width * .88;
            Add(DrawPolygonFill(RectPolygon(x - 3d, -bleed, 6d, height + bleed * 2d), palette.Tone4, .9),
                new ArtOptions(Span: .6, EnterDY: height * .15));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawSquareMarks(new double[] { 0d, 1d,
                2d }.Select((index) => new Mark(X: x + (fromLeft ? 22d : -22d), Y: height * (.32 + index * .18), Size: 7d,
                Rotation: 0d)).ToArray(), palette.Tone4, .8), new ArtOptions(Delay: .22, Drift: true));
        }

        private void DotDrift()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var spacing = Math.Max(22d, Math.Sqrt(width * height / 1200d));
            var marks = BuildDotGrid(width + bleed, height + bleed, spacing, 2.4);
            var span = width + height;
            var near = marks.Where((mark) => mark.X + mark.Y > span * .5).ToArray();
            var far = marks.Where((mark) => mark.X + mark.Y <= span * .5 && (mark.X + mark.Y) % 2d < 1d).ToArray();
            Add(DrawSquareMarks(near, palette.Tone4, .5), new ArtOptions(Span: .6, EnterDX: width * .12));
            Add(DrawSquareMarks(far, palette.Tone4, .24), new ArtOptions(Delay: .08, Span: .6, EnterDX: -width * .12));
        }

        private void ArcSweep()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var cx = width * (Hash01(_seed, 131d, 137d) > .5 ? 1.15 : -.15);
            var cy = height * 1.05;
            var basis = Length(width, height) * .42;
            for (double index = 0d; index < 5d; index += 1d)
            {
                Add(DrawPolygonOutline(CirclePolygon(cx, cy, basis + index * basis * .22, 72d), palette.Tone4, index % 2d == 0d ? 1.8 : 1d,
                    .55), new ArtOptions(Delay: index * .05, Span: .6, EnterDY: height * .08));
            }
        }

        private void BlankPage()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            Add(DrawLines(new Line[] { new Line(X1: width * .18, Y1: height * .7, X2: width * .36, Y2: height * .7) }, palette.Line, 1.4, .8),
                new ArtOptions(Span: .6, EnterDX: -width * .12));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawPolyline(BuildScribblePath(_decor.ScribbleSeed, 139d, width * .82, height * .26, Math.Min(width, height) * .06, 2d),
                palette.Tone4, 1.4, .6), new ArtOptions(Delay: .28, Span: .6));
        }
    }
}
