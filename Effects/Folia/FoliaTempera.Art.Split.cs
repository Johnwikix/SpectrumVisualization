// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddPanels(Panel[] panels, double hatchIndex)
        {
            var hatch = BuildHatchSpec(_seed, 5d);
            for (int index = 0; index < panels.Length; index++)
            {
                var panel = panels[index];
                Add(DrawPolygonFill(panel.Polygon, panel.Tone, .96),
                    new ArtOptions(Delay: index * .05, Span: .5, EnterDX: panel.EnterDX, EnterDY: panel.EnterDY));
                if (index != hatchIndex)
                {
                    continue;
                }
                Add(DrawHatchFill(panel.Polygon, hatch, _palette.Tone4, .5), new ArtOptions(Delay: index * .05 + .06, Span: .5, Grow: true));
            }
        }

        private void AddSeam(double[] polygon, double delay)
        {
            Add(DrawPolygonFill(polygon, _palette.Ink, .85), new ArtOptions(Delay: delay, Span: .5));
        }

        private void DuoSplit()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var horizontal = Hash01(_seed, 1d, 3d) > .5;
            AddPanels(horizontal ? new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, width + bleed * 2d, height * .52 + bleed),
                Tone: palette.Tone1, EnterDX: 0d, EnterDY: -height * .55),
                new Panel(Polygon: RectPolygon(-bleed, height * .52, width + bleed * 2d, height * .48 + bleed), Tone: palette.Tone3,
                EnterDX: 0d, EnterDY: height * .55) } : new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, width * .5 + bleed,
                height + bleed * 2d), Tone: palette.Tone1, EnterDX: -width * .5, EnterDY: 0d),
                new Panel(Polygon: RectPolygon(width * .5, -bleed, width * .5 + bleed, height + bleed * 2d), Tone: palette.Tone3,
                EnterDX: width * .5, EnterDY: 0d) }, 0d);
            AddSeam(horizontal ? RectPolygon(-bleed, height * .52 - 1.5, width + bleed * 2d, 3d) : RectPolygon(width * .5 - 1.5, -bleed, 3d,
                height + bleed * 2d), .16);
        }

        private void QuadSplit()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var splitX = width * (.42 + Hash01(_seed, 2d, 7d) * .16);
            var splitY = height * (.42 + Hash01(_seed, 3d, 11d) * .16);
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, splitX + bleed, splitY + bleed), Tone: palette.Tone1,
                EnterDX: -width * .3, EnterDY: -height * .3),
                new Panel(Polygon: RectPolygon(splitX, -bleed, width - splitX + bleed, splitY + bleed), Tone: palette.Tone4,
                EnterDX: width * .3, EnterDY: -height * .3),
                new Panel(Polygon: RectPolygon(-bleed, splitY, splitX + bleed, height - splitY + bleed), Tone: palette.Tone3,
                EnterDX: -width * .3, EnterDY: height * .3),
                new Panel(Polygon: RectPolygon(splitX, splitY, width - splitX + bleed, height - splitY + bleed), Tone: palette.Tone2,
                EnterDX: width * .3, EnterDY: height * .3) }, 3d);
            AddSeam(RectPolygon(splitX - 1.5, -bleed, 3d, height + bleed * 2d), .2);
            AddSeam(RectPolygon(-bleed, splitY - 1.5, width + bleed * 2d, 3d), .24);
        }

        private void TriColumn()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var edge = width * (.26 + Hash01(_seed, 4d, 13d) * .06);
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, edge + bleed, height + bleed * 2d), Tone: palette.Tone1,
                EnterDX: -width * .25, EnterDY: 0d),
                new Panel(Polygon: RectPolygon(edge, -bleed, width - edge * 2d, height + bleed * 2d), Tone: palette.Tone4, EnterDX: 0d,
                EnterDY: -height * .3), new Panel(Polygon: RectPolygon(width - edge, -bleed, edge + bleed, height + bleed * 2d),
                Tone: palette.Tone1, EnterDX: width * .25, EnterDY: 0d) }, 0d);
        }

        private void ThirdsStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var band = height * .34;
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, width + bleed * 2d, band + bleed), Tone: palette.Tone2,
                EnterDX: -width * .2, EnterDY: 0d), new Panel(Polygon: RectPolygon(-bleed, band, width + bleed * 2d, band), Tone: palette.Tone4,
                EnterDX: width * .2, EnterDY: 0d), new Panel(Polygon: RectPolygon(-bleed, band * 2d, width + bleed * 2d,
                height - band * 2d + bleed), Tone: palette.Tone1, EnterDX: -width * .2, EnterDY: 0d) }, 0d);
        }

        private void CheckerQuad()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var splitX = width * .5;
            var splitY = height * .5;
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, splitX + bleed, splitY + bleed), Tone: palette.Tone4,
                EnterDX: 0d, EnterDY: -height * .35),
                new Panel(Polygon: RectPolygon(splitX, -bleed, width - splitX + bleed, splitY + bleed), Tone: palette.Tone1, EnterDX: 0d,
                EnterDY: -height * .35), new Panel(Polygon: RectPolygon(-bleed, splitY, splitX + bleed, height - splitY + bleed),
                Tone: palette.Tone1, EnterDX: 0d, EnterDY: height * .35),
                new Panel(Polygon: RectPolygon(splitX, splitY, width - splitX + bleed, height - splitY + bleed), Tone: palette.Tone4,
                EnterDX: 0d, EnterDY: height * .35) }, 1d);
        }

        private void CornerWedge()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromLeft = Hash01(_seed, 5d, 17d) > .5;
            var apexX = fromLeft ? width * .78 : width * .22;
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d),
                Tone: palette.Tone1, EnterDX: 0d, EnterDY: 0d),
                new Panel(Polygon: fromLeft ? new double[] { -bleed, -bleed, apexX, -bleed, -bleed,
                height + bleed } : new double[] { width + bleed, -bleed, apexX, -bleed, width + bleed, height + bleed }, Tone: palette.Tone4,
                EnterDX: fromLeft ? -width * .4 : width * .4, EnterDY: 0d) }, 1d);
        }

        private void DiagonalHalves()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var lean = height * (.2 + Hash01(_seed, 6d, 19d) * .3);
            AddPanels(new Panel[] { new Panel(Polygon: new double[] { -bleed, -bleed, width + bleed, -bleed, width + bleed, lean, -bleed,
                height - lean }, Tone: palette.Tone2, EnterDX: 0d, EnterDY: -height * .4),
                new Panel(Polygon: new double[] { -bleed, height - lean, width + bleed, lean, width + bleed, height + bleed, -bleed,
                height + bleed }, Tone: palette.Tone4, EnterDX: 0d, EnterDY: height * .4) }, 1d);
        }

        private void CrossAxis()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var barX = width * .11;
            var barY = height * .13;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            Add(DrawPolygonFill(RectPolygon((width - barX) / 2d, -bleed, barX, height + bleed * 2d), palette.Tone4, .95),
                new ArtOptions(Delay: .06, Span: .5, EnterDY: -height * .5));
            Add(DrawPolygonFill(RectPolygon(-bleed, (height - barY) / 2d, width + bleed * 2d, barY), palette.Tone3, .95),
                new ArtOptions(Delay: .12, Span: .5, EnterDX: width * .5));
        }

        private void OffsetHalves()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var step = height * (.06 + Hash01(_seed, 7d, 23d) * .06);
            var seam = width * .48;
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, seam + bleed, height * .5 + step + bleed),
                Tone: palette.Tone1, EnterDX: -width * .3, EnterDY: 0d),
                new Panel(Polygon: RectPolygon(seam, -bleed, width - seam + bleed, height * .5 - step + bleed), Tone: palette.Tone3,
                EnterDX: width * .3, EnterDY: 0d), new Panel(Polygon: RectPolygon(-bleed, height * .5 + step, seam + bleed,
                height * .5 - step + bleed), Tone: palette.Tone4, EnterDX: -width * .2, EnterDY: 0d),
                new Panel(Polygon: RectPolygon(seam, height * .5 - step, width - seam + bleed, height * .5 + step + bleed), Tone: palette.Tone2,
                EnterDX: width * .2, EnterDY: 0d) }, 2d);
        }

        private void StairBlocks()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var tones = new double[] { palette.Tone1, palette.Tone2, palette.Tone3, palette.Tone4 };
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            for (int index = 0; index < tones.Length; index++)
            {
                var tone = tones[index];
                var left = width * (.06 + index * .2);
                var top = height * (.1 + index * .16);
                Add(DrawPolygonFill(RectPolygon(left, top, width * .3, height * .34), (int)(tone), .94),
                    new ArtOptions(Delay: index * .06, Span: .5, EnterDX: -width * .2, EnterDY: height * .12));
            }
        }

        private void PillarGap()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var side = (width - width * (.26 + Hash01(_seed, 8d, 29d) * .08)) / 2d;
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, side + bleed, height + bleed * 2d), Tone: palette.Tone4,
                EnterDX: -width * .3, EnterDY: 0d), new Panel(Polygon: RectPolygon(width - side, -bleed, side + bleed, height + bleed * 2d),
                Tone: palette.Tone4, EnterDX: width * .3, EnterDY: 0d) }, 1d);
        }

        private void CornerQuad()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var splitX = width * (.6 + Hash01(_seed, 9d, 31d) * .12);
            var splitY = height * (.62 + Hash01(_seed, 10d, 37d) * .1);
            AddPanels(new Panel[] { new Panel(Polygon: RectPolygon(-bleed, -bleed, splitX + bleed, splitY + bleed), Tone: palette.Tone2,
                EnterDX: 0d, EnterDY: -height * .25),
                new Panel(Polygon: RectPolygon(splitX, -bleed, width - splitX + bleed, splitY + bleed), Tone: palette.Tone4,
                EnterDX: width * .25, EnterDY: 0d), new Panel(Polygon: RectPolygon(-bleed, splitY, splitX + bleed, height - splitY + bleed),
                Tone: palette.Tone1, EnterDX: -width * .25, EnterDY: 0d),
                new Panel(Polygon: RectPolygon(splitX, splitY, width - splitX + bleed, height - splitY + bleed), Tone: palette.Tone3,
                EnterDX: 0d, EnterDY: height * .25) }, 0d);
        }

        private void SliverStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var fromLeft = Hash01(_seed, 11d, 41d) > .5;
            var slabWidth = width * .46;
            var left = fromLeft ? -bleed : width - slabWidth;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), palette.Tone1, .9),
                new ArtOptions(Span: .5));
            var count = 9d;
            var sliver = (height + bleed * 2d) / count;
            for (double index = 0d; index < count; index += 1d)
            {
                if (index % 2d == 1d)
                {
                    continue;
                }
                Add(DrawPolygonFill(RectPolygon(left, -bleed + sliver * index, slabWidth + bleed, sliver), palette.Tone4, .92),
                    new ArtOptions(Delay: index * .02, Span: .5, EnterDX: (fromLeft ? -1d : 1d) * width * .2));
            }
        }
    }
}
