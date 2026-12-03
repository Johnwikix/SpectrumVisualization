// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void PosterPanel()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var poster = CreateGroup(-.06, width / 2d, height / 2d);
            var solid = DiamondPolygon(-width * .12, 0d, width * .42, height * .66);
            var hatched = DiamondPolygon(width * .2, -height * .06, width * .3, height * .48);
            Add(DrawPolygonFill(solid, palette.Ink, .92), new ArtOptions(EnterDX: -width * .6, Span: .55), poster);
            Add(DrawHatchFill(hatched, BuildHatchSpec(_seed, 41d), palette.Tone4, .7), new ArtOptions(Delay: .08, Grow: true, Span: .55),
                poster);
            Add(DrawPolygonOutline(hatched, palette.Ink, 2d, .8), new ArtOptions(Delay: .12, Span: .55), poster);
            Add(DrawPolyline(BuildWavyPath(_seed, 43d, -width * .6, width * .6, height * .42, height * .02), palette.Tone4, 2d, .7),
                new ArtOptions(Delay: .2, EnterDY: height * .1), poster);
        }

        private void DiamondStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            var items1 = new double[] { palette.Ink, palette.Tone4, palette.Tone3 };
            for (int index = 0; index < items1.Length; index++)
            {
                var tone = items1[index];
                var scale = 1d - index * .28;
                var cx = width * (.34 + index * .24);
                var cy = height * (.52 - index * .14);
                Add(DrawPolygonFill(DiamondPolygon(cx, cy, width * .3 * scale, height * .46 * scale), (int)(tone), .93),
                    new ArtOptions(Delay: index * .07, Span: .55, EnterDX: width * .25, EnterDY: -height * .12));
            }
        }

        private void SlashPoster()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var lean = height * .34;
            var band = new double[] { -bleed, height * .24 + lean, width + bleed, height * .24 - lean, width + bleed, height * .72 - lean,
                -bleed, height * .72 + lean };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(band, palette.Tone4, .94), new ArtOptions(Delay: .05, Span: .55, EnterDX: -width * .4));
            Add(DrawHatchFill(band, BuildHatchSpec(_seed, 67d) with { Angle = Math.PI / 3d }, palette.Paper, .3),
                new ArtOptions(Delay: .1, Span: .55, Grow: true));
            Add(DrawPolygonOutline(band, palette.Ink, 2.2, .8), new ArtOptions(Delay: .14, Span: .5));
        }

        private void ArrowWedge()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var apex = height * (.24 + Hash01(_seed, 3d, 71d) * .14);
            var thickness = height * .2;
            var chevron = new double[] { -bleed, height + bleed, width * .5, apex, width + bleed, height + bleed, width + bleed, height + bleed,
                width * .5, apex + thickness, -bleed, height + bleed };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(new double[] { -bleed, height + bleed, width * .5, apex, width + bleed, height + bleed }, palette.Tone4, .94),
                new ArtOptions(Delay: .05, Span: .55, EnterDY: height * .3));
            Add(DrawHatchFill(chevron, BuildHatchSpec(_seed, 73d) with { Angle = -Math.PI / 4d }, palette.Paper, .35),
                new ArtOptions(Delay: .1, Span: .55, Grow: true));
            Add(DrawPolyline(new double[] { -bleed, height * .9, width * .5, apex - thickness * .4, width + bleed, height * .9 }, palette.Ink,
                2d, .7), new ArtOptions(Delay: .16, Span: .5, EnterDY: -height * .1));
        }

        private void EdgeBleed()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromLeft = Hash01(_seed, 4d, 79d) > .5;
            var cover = width * .42;
            var mass = fromLeft ? RectPolygon(-bleed, -bleed, cover + bleed, height + bleed * 2d) : RectPolygon(width - cover, -bleed,
                cover + bleed, height + bleed * 2d);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(mass, palette.Ink, .93), new ArtOptions(Delay: .05, Span: .55, EnterDX: (fromLeft ? -1d : 1d) * width * .4));
            Add(DrawHatchFill(mass, BuildHatchSpec(_seed, 83d), palette.Paper, .22), new ArtOptions(Delay: .12, Span: .55, Grow: true));
        }

        private void TriangleMass()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromLeft = Hash01(_seed, 91d, 89d) > .5;
            var apexX = fromLeft ? width * 1.02 : -width * .02;
            var triangle = new double[] { fromLeft ? -bleed : width + bleed, -bleed, fromLeft ? -bleed : width + bleed, height + bleed, apexX,
                height * (.3 + Hash01(_seed, 93d, 97d) * .3) };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(triangle, palette.Tone4, .94),
                new ArtOptions(Delay: .05, Span: .55, EnterDX: (fromLeft ? -1d : 1d) * width * .35));
            Add(DrawHatchFill(triangle, BuildHatchSpec(_seed, 101d), palette.Paper, .24), new ArtOptions(Delay: .12, Span: .55, Grow: true));
        }

        private void RibbonCross()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var half = height * .14;
            var lean = height * .3;
            double[] Ribbon(double sign) => new double[] { -bleed, height / 2d + sign * lean - half, width + bleed,
                height / 2d - sign * lean - half, width + bleed, height / 2d - sign * lean + half, -bleed, height / 2d + sign * lean + half };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(Ribbon(1d), palette.Tone3, .8), new ArtOptions(Delay: .05, Span: .55, EnterDX: -width * .3));
            Add(DrawPolygonFill(Ribbon(-1d), palette.Tone4, .8), new ArtOptions(Delay: .11, Span: .55, EnterDX: width * .3));
        }

        private void HalfDisc()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromRight = Hash01(_seed, 103d, 107d) > .5;
            var radius = Length(width, height) * .62;
            var disc = CirclePolygon(fromRight ? width + radius * .55 : -radius * .55, height * .5, radius, 64d);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(disc, palette.Tone4, .94), new ArtOptions(Delay: .05, Span: .55, EnterDX: (fromRight ? 1d : -1d) * width * .3));
            Add(DrawPolygonOutline(disc, palette.Ink, 2d, .6), new ArtOptions(Delay: .12, Span: .5));
        }

        private void StackedSlabs()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            var items1 = new double[] { palette.Tone2, palette.Tone3, palette.Tone4 };
            for (int index = 0; index < items1.Length; index++)
            {
                var tone = items1[index];
                var group = CreateGroup(-.09 + index * .08, width / 2d, height / 2d);
                var slab = RectPolygon(-width * (.42 - index * .05), -height * (.3 - index * .03), width * (.84 - index * .1),
                    height * (.6 - index * .06));
                Add(DrawPolygonFill(slab, (int)(tone), .93),
                    new ArtOptions(Delay: index * .07, Span: .55, EnterDX: width * .2, EnterDY: height * .12), group);
            }
        }

        private void WedgePair()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var waist = width * (.2 + Hash01(_seed, 109d, 113d) * .1);
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(new double[] { -bleed, -bleed, (width - waist) / 2d, height / 2d, -bleed, height + bleed }, palette.Tone4, .94),
                new ArtOptions(Delay: .05, Span: .55, EnterDX: -width * .25));
            Add(DrawPolygonFill(new double[] { width + bleed, -bleed, (width + waist) / 2d, height / 2d, width + bleed, height + bleed },
                palette.Tone4, .94), new ArtOptions(Delay: .11, Span: .55, EnterDX: width * .25));
        }
    }
}
