// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddCrossingLines()
        {
            var lines = BuildCrossingLines(_seed, 31d, _width, _height, _decor.CrossCount);
            if (lines.Length == 0d)
            {
                return;
            }
            Add(DrawLines(lines, _palette.Tone4, 1.3, .6), new ArtOptions(Delay: .14, Span: .6, EnterDX: _width * .25));
        }

        private void AddMotif()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var decor = _decor;
            var cornerX = Hash01(_seed, 61d, 7d) > .5 ? width * .14 : width * .86;
            var cornerY = Hash01(_seed, 63d, 7d) > .5 ? height * .18 : height * .82;
            switch (decor.Motif)
            {
                case "diamonds":
                {
                    Add(DrawConcentricDiamonds(cornerX, cornerY, 34d, 34d, 3d, palette.Tone4, .8), new ArtOptions(Delay: .34, Drift: true));
                    return;
                }
                case "hatch-twin":
                {
                    var spec = BuildHatchSpec(_seed, 67d) with { Angle = decor.HatchAngle };
                    var items2 = new double[] { 0d, 1d };
                    for (int itemIndex1 = 0; itemIndex1 < items2.Length; itemIndex1++)
                    {
                        var index = items2[itemIndex1];
                        var box = RectPolygon(cornerX - 34d + index * 46d, cornerY - 26d, 38d, 38d);
                        Add(DrawHatchFill(box, index == 0d ? spec : spec with { Spacing = spec.Spacing * .55 }, palette.Tone4, .75),
                            new ArtOptions(Delay: .34 + index * .05, Grow: true));
                        Add(DrawPolygonOutline(box, palette.Tone4, 1.2, .6), new ArtOptions(Delay: .38 + index * .05));
                    }
                    return;
                }
                case "band-cross":
                {
                    Add(DrawCrossMarks(BuildCrossRow(_seed, 71d, cornerX - width * .1, cornerY, 5d, width * .05, 8d, decor.HatchAngle * .4),
                        palette.Tone4, 2d, .8), new ArtOptions(Delay: .34, Span: .5));
                    return;
                }
                case "poster-diamond":
                {
                    Add(DrawPolygonFill(DiamondPolygon(cornerX < width / 2d ? -width * .04 : width * 1.04, cornerY, width * .14, height * .2),
                        palette.Tone3, .85), new ArtOptions(Delay: .32, Span: .55, EnterDX: (cornerX < width / 2d ? -1d : 1d) * width * .1));
                    return;
                }
                default:
                {
                    Add(DrawPolyline(BuildScribblePath(decor.ScribbleSeed, 73d, cornerX, cornerY, Math.Min(width, height) * .08, 3d),
                        palette.Tone4, 1.5, .72), new ArtOptions(Delay: .34, Span: .6));
                    break;
                }
            }
        }
    }
}
