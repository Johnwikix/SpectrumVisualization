// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void BandStrip()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var bandY = height * .37;
            var bandHeight = height * .3;
            Add(DrawPolygonFill(RectPolygon(-bleed, bandY, width + bleed * 2d, bandHeight), palette.Tone3, .96),
                new ArtOptions(Span: .55, EnterDX: -width * .5));
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: bandY - 10d, X2: width + bleed, Y2: bandY - 22d),
                new Line(X1: -bleed, Y1: bandY + bandHeight + 22d, X2: width + bleed, Y2: bandY + bandHeight + 10d) }, palette.Tone4, 1.4, .75),
                new ArtOptions(Delay: .12, EnterDX: width * .25));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawCrossMarks(BuildCrossRow(_seed, 17d, width * .06, bandY - height * .16, 4d, width * .055, 9d), palette.Ink, 2d, .8),
                new ArtOptions(Delay: .2, Span: .5));
            Add(DrawSquareMarks(BuildDotRow(_seed, 19d, width * .94, bandY + bandHeight + height * .06, 3d, height * .05, 6d), palette.Ink,
                .75), new ArtOptions(Delay: .26, Drift: true));
        }

        private void HorizonBand()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var waterline = height * (.5 + Hash01(_seed, 1d, 23d) * .12);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, waterline + bleed), palette.Tone1, .94),
                new ArtOptions(Span: .55, EnterDY: -height * .3));
            var water = RectPolygon(-bleed, waterline, width + bleed * 2d, height - waterline + bleed);
            Add(DrawPolygonFill(water, palette.Tone3, .95), new ArtOptions(Delay: .05, Span: .55, EnterDY: height * .3));
            Add(DrawHatchFill(water, BuildHatchSpec(_seed, 29d) with { Angle = 0d }, palette.Tone4, .55),
                new ArtOptions(Delay: .1, Span: .55, Grow: true));
            Add(DrawPolyline(BuildWavyPath(_seed, 31d, -bleed, width + bleed, waterline, height * .012, 30d), palette.Ink, 2.2, .85),
                new ArtOptions(Delay: .16, Span: .5));
        }

        private void DeepDive()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var tones = new double[] { palette.Tone1, palette.Tone2, palette.Tone3, palette.Tone4 };
            var bandHeight = (height + bleed * 2d) / tones.Length;
            for (int index = 0; index < tones.Length; index++)
            {
                var tone = tones[index];
                var top = -bleed + bandHeight * index;
                Add(DrawPolygonFill(RectPolygon(-bleed, top, width + bleed * 2d, bandHeight + 1d), (int)(tone), .95),
                    new ArtOptions(Delay: index * .06, Span: .55, EnterDY: height * .3));
                if (index == 0d)
                {
                    continue;
                }
                Add(DrawPolyline(BuildWavyPath(_seed, 37d + index, -bleed, width + bleed, top, height * .008, 24d), palette.Paper, 1.6, .5),
                    new ArtOptions(Delay: index * .06 + .05, Span: .5));
            }
        }

        private void ToneRamp()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var spec = BuildHatchSpec(_seed, 41d);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .92),
                new ArtOptions(Span: .5));
            var steps = 4d;
            for (double index = 0d; index < steps; index += 1d)
            {
                var columnWidth = (width + bleed * 2d) / steps;
                var column = RectPolygon(-bleed + columnWidth * index, -bleed, columnWidth, height + bleed * 2d);
                Add(DrawHatchFill(column, spec with { Spacing = spec.Spacing * (1.6 - index * .32) }, palette.Tone4, .6),
                    new ArtOptions(Delay: index * .06, Span: .55, Grow: true));
            }
        }

        private void DoubleBand()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var slot = height * (.2 + Hash01(_seed, 51d, 43d) * .08);
            var rail = height * .3;
            var top = (height - slot) / 2d - rail;
            Add(DrawPolygonFill(RectPolygon(-bleed, top, width + bleed * 2d, rail), palette.Tone3, .95),
                new ArtOptions(Span: .55, EnterDX: -width * .4));
            Add(DrawPolygonFill(RectPolygon(-bleed, top + rail + slot, width + bleed * 2d, rail), palette.Tone4, .95),
                new ArtOptions(Delay: .07, Span: .55, EnterDX: width * .4));
        }

        private void TiltBand()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var lean = height * (.14 + Hash01(_seed, 53d, 47d) * .14);
            var half = height * .17;
            var band = new double[] { -bleed, height / 2d + lean - half, width + bleed, height / 2d - lean - half, width + bleed,
                height / 2d - lean + half, -bleed, height / 2d + lean + half };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(band, palette.Tone4, .95), new ArtOptions(Delay: .06, Span: .55, EnterDX: -width * .35));
            Add(DrawHatchFill(band, BuildHatchSpec(_seed, 59d) with { Angle = Math.PI / 2d }, palette.Paper, .3),
                new ArtOptions(Delay: .12, Span: .55, Grow: true));
        }

        private void EdgeRails()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var rail = height * (.16 + Hash01(_seed, 61d, 53d) * .06);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, rail + bleed), palette.Tone3, .94),
                new ArtOptions(Span: .55, EnterDY: -height * .2));
            Add(DrawPolygonFill(RectPolygon(-bleed, height - rail, width + bleed * 2d, rail + bleed), palette.Tone3, .94),
                new ArtOptions(Delay: .06, Span: .55, EnterDY: height * .2));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: rail + 8d, X2: width + bleed, Y2: rail + 8d),
                new Line(X1: -bleed, Y1: height - rail - 8d, X2: width + bleed, Y2: height - rail - 8d) }, palette.Tone4, 1.2, .6),
                new ArtOptions(Delay: .16, Span: .5, EnterDX: width * .2));
        }

        private void GradientWall()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var spec = BuildHatchSpec(_seed, 67d);
            var downward = Hash01(_seed, 71d, 59d) > .5;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone2, .94),
                new ArtOptions(Span: .5));
            var steps = 5d;
            var bandHeight = height / steps;
            for (double index = 0d; index < steps; index += 1d)
            {
                var rank = downward ? index : 4d - index;
                var top = bandHeight * index - (index == 0d ? bleed : 0d);
                var bottom = bandHeight * (index + 1d) + (index == 4d ? bleed : 0d);
                Add(DrawHatchFill(RectPolygon(-bleed, top, width + bleed * 2d, bottom - top),
                    spec with { Spacing = spec.Spacing * (1.9 - rank * .34) }, palette.Tone4, .55),
                    new ArtOptions(Delay: index * .05, Span: .55, Grow: true));
            }
        }

        private void Terrace()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var tones = new double[] { palette.Tone1, palette.Tone2, palette.Tone3, palette.Tone4 };
            var bandHeight = height / tones.Length;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            for (int index = 0; index < tones.Length; index++)
            {
                var tone = tones[index];
                var left = width * index * .14 - bleed;
                var top = bandHeight * index - (index == 0d ? bleed : 0d);
                var bottom = bandHeight * (index + 1d) + (index == tones.Length - 1d ? bleed : 1d);
                Add(DrawPolygonFill(RectPolygon(left, top, width + bleed * 2d - left - bleed, bottom - top), (int)(tone), .94),
                    new ArtOptions(Delay: index * .06, Span: .55, EnterDX: -width * .25));
            }
        }
    }
}
