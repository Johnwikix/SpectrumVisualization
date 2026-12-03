// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddMass(double[] polygon, double color, ArtOptions? options = null)
        {
            Add(DrawPolygonFill(polygon, (int)(color), options?.Alpha ?? .95),
                new ArtOptions(Delay: options?.Delay ?? .04, Span: options?.Span ?? .6, EnterDX: options?.EnterDX ?? 0d,
                EnterDY: options?.EnterDY ?? 0d));
            if (options?.Edge == false)
            {
                return;
            }
            Add(DrawPolygonOutline(polygon, _palette.Ink, options?.EdgeWidth ?? 2.4, .8),
                new ArtOptions(Delay: (options?.Delay ?? .04) + .06, Span: .5, EnterDX: (options?.EnterDX ?? 0d) * .6,
                EnterDY: (options?.EnterDY ?? 0d) * .6));
        }

        private void AddGround(double color, double alpha = .94)
        {
            Add(DrawPolygonFill(RectPolygon(-_bleed, -_bleed, _width + _bleed * 2d, _height + _bleed * 2d), (int)(color), alpha),
                new ArtOptions(Span: .5));
        }

        private void AddFaceRuling(double[] face, double salt, double? colorOverride = null, double alpha = .5)
        {
            double color = colorOverride ?? _palette.Tone4;
            Add(DrawHatchFill(face, BuildHatchSpec(_seed, salt, .7), (int)(color), alpha), new ArtOptions(Delay: .16, Span: .65, Grow: true));
        }

        private void AddSurveyLines(double count = 3d, double salt = 211d)
        {
            var width = _width;
            var height = _height;
            var bleed = _bleed;
            var lines = Enumerable.Range(0, (int)(Math.Max(1d, count))).Select((index) => {
    var anchor = height * (.16 + (index * .31 + _seed % 7d * .04) % .7);
    var lean = height * (index % 2d == 0d ? .22 : -.16);
    return new Line(X1: -bleed, Y1: anchor - lean, X2: width + bleed, Y2: anchor + lean);
}).ToArray();
            Add(DrawLines(lines, _palette.Paper, 1d, .45), new ArtOptions(Delay: .2 + salt % 3d * .02, Span: .7, EnterDX: width * .2));
        }

        private void AddCornerTicks()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var inset = Math.Min(width, height) * .06;
            var arm = Math.Min(width, height) * .05;
            var items1 = new double[][] { new double[] { 1d, 1d }, new double[] { -1d, -1d } };
            for (int index = 0; index < items1.Length; index++)
            {
                var sx = items1[index][0];
                var sy = items1[index][1];
                var x = sx > 0d ? inset : width - inset;
                var y = sy > 0d ? inset : height - inset;
                Add(DrawLines(new Line[] { new Line(X1: x, Y1: y, X2: x + sx * arm, Y2: y), new Line(X1: x, Y1: y, X2: x, Y2: y + sy * arm) },
                    palette.Paper, 1.6, .6), new ArtOptions(Delay: .26 + index * .04, Span: .5));
            }
        }

        private void AddWireTrace(double cx, double cy, double radius)
        {
            var group = CreateGroup(0d, cx, cy);
            Add(DrawPolyline(BuildScribblePath(_decor.ScribbleSeed, 199d, 0d, 0d, radius, 1d), _palette.Paper, 1.2, .4),
                new ArtOptions(Delay: .3, Span: .6, Drift: true), group);
        }

        private void ApexMass()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var apexX = width * (.46 + Hash01(_seed, 3d, 227d) * .12);
            var apexY = height * .38;
            AddGround(palette.Tone1);
            var mass = new double[] { -bleed, height + bleed, apexX, apexY, width + bleed, height + bleed };
            AddMass(mass, palette.Tone3, new ArtOptions(EnterDY: height * .1));
            AddFaceRuling(new double[] { apexX, apexY, width + bleed, height + bleed, apexX + width * .24, height + bleed }, 229d);
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
            AddWireTrace(width * .12, height * .84, Math.Min(width, height) * .09);
        }

        private void Ziggurat()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            var tones = new double[] { palette.Tone4, palette.Tone3, palette.Tone3, palette.Tone2 };
            for (double course = 0d; course < 4d; course += 1d)
            {
                var half = width * (.44 - course * .09);
                var top = height * (.9 - course * .13) - height * .13;
                AddMass(RectPolygon(width / 2d - half, top, half * 2d, height * .13 + bleed), tones[(int)(course)],
                    new ArtOptions(Delay: .04 + course * .05, EnterDY: height * .08, EdgeWidth: 2d));
            }
            AddSurveyLines(2d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void SlabWall()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var edge = width * .36;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(edge, -bleed, width - edge + bleed, height + bleed * 2d), palette.Tone3, new ArtOptions(Edge: false));
            Add(DrawLines(new Line[] { new Line(X1: edge, Y1: -bleed, X2: edge, Y2: height + bleed) }, palette.Ink, 3.5, .9),
                new ArtOptions(Delay: .1, Span: .55, EnterDX: width * .06));
            AddFaceRuling(RectPolygon(width * .62, height * .1, width * .3, height * .8), 233d);
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddWireTrace(width * .16, height * .24, Math.Min(width, height) * .08);
        }

        private void Cantilever()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(.16 * width, height * .5, width * .1, height * .5 + bleed), palette.Tone4,
                new ArtOptions(Delay: .02, EnterDY: height * .1, Edge: false));
            AddMass(RectPolygon(-bleed, height * .34, width * .78 + bleed, height * .16), palette.Tone3,
                new ArtOptions(Delay: .08, EnterDX: -width * .14));
            AddFaceRuling(RectPolygon(width * .3, height * .36, width * .44, height * .12), 239d, palette.Paper, .35);
            AddSurveyLines(2d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void PylonPair()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var bay = RectPolygon(width * .26, height * .3, width * .48, height * .7 + bleed);
            AddCutField(palette.Tone1, new double[][] { bay }, new ArtOptions(Alpha: .94));
            AddHoleLip(bay, 2d, .6, .12);
            var items1 = new double[] { .1, .74 };
            for (int index = 0; index < items1.Length; index++)
            {
                var x = items1[index];
                AddMass(RectPolygon(width * x, height * .28, width * .16, height * .72 + bleed), palette.Tone4,
                    new ArtOptions(Delay: .04 + index * .05, EnterDY: height * .08, EdgeWidth: 2d));
            }
            AddMass(RectPolygon(width * .04, height * .14, width * .92, height * .16), palette.Tone3,
                new ArtOptions(Delay: .14, EnterDY: -height * .1));
            AddSurveyLines(2d);
        }

        private void BunkerSlit()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var slit = RectPolygon(-bleed, height * .62, width + bleed * 2d, height * .06);
            AddCutField(palette.Tone1, new double[][] { slit }, new ArtOptions(Alpha: .94));
            Add(DrawPolygonFill(RectPolygon(-bleed, height * .34, width + bleed * 2d, height * .28), palette.Tone4, .95),
                new ArtOptions(Delay: .05, Span: .6, EnterDY: -height * .08));
            Add(DrawPolygonFill(RectPolygon(-bleed, height * .68, width + bleed * 2d, height * .32 + bleed), palette.Tone4, .95),
                new ArtOptions(Delay: .08, Span: .6, EnterDY: height * .1));
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: height * .34, X2: width + bleed, Y2: height * .34) }, palette.Ink, 3d, .85),
                new ArtOptions(Delay: .14, Span: .5));
            AddFaceRuling(RectPolygon(width * .08, height * .72, width * .36, height * .2), 241d, palette.Paper, .3);
            AddSurveyLines(2d);
        }

        private void PlinthStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(width * .06, height * .72, width * .88, height * .28 + bleed), palette.Tone4, new ArtOptions(EdgeWidth: 2d));
            AddMass(RectPolygon(width * .16, height * .52, width * .68, height * .2), palette.Tone3, new ArtOptions(Delay: .08, EdgeWidth: 2d));
            AddMass(RectPolygon(width * .28, height * .34, width * .44, height * .18), palette.Tone2,
                new ArtOptions(Delay: .14, EnterDY: height * .06));
            AddFaceRuling(RectPolygon(width * .2, height * .76, width * .6, height * .16), 243d);
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void ButtressRun()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var band = RectPolygon(-bleed, height * .42, width + bleed * 2d, height * .58 + bleed);
            AddCutField(palette.Tone1, new double[][] { band }, new ArtOptions(Alpha: .94));
            for (double index = 0d; index < 5d; index += 1d)
            {
                var left = width * (index * .2 + .01);
                AddMass(new double[] { left, height + bleed, left + width * .09, height * .42, left + width * .17, height + bleed },
                    index % 2d == 0d ? palette.Tone4 : palette.Tone3,
                    new ArtOptions(Delay: .04 + index * .04, EnterDY: height * .12, EdgeWidth: 2d));
            }
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: height * .42, X2: width + bleed, Y2: height * .42) }, palette.Ink, 2.4, .8),
                new ArtOptions(Delay: .2, Span: .5, EnterDX: -width * .1));
            AddSurveyLines(2d);
        }

        private void VoidCore()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var core = RectPolygon(width * .22, height * .34, width * .56, height * .46);
            AddCutField(palette.Tone3, new double[][] { core }, new ArtOptions(Alpha: .95));
            AddHoleLip(core, 3.5, .9, .08);
            AddFaceRuling(RectPolygon(width * .04, height * .36, width * .14, height * .42), 247d, palette.Tone4, .45);
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
            AddWireTrace(width * .86, height * .86, Math.Min(width, height) * .08);
        }

        private void ShearBlock()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var left = width * .14;
            var right = width * .86;
            var top = height * .2;
            var bottom = height * .8;
            var cutTop = width * .56;
            var cutBottom = width * .44;
            AddGround(palette.Tone1);
            AddMass(new double[] { left, top, cutTop, top, cutBottom, bottom, left, bottom }, palette.Tone3,
                new ArtOptions(EnterDX: -width * .08, EnterDY: -height * .03, EdgeWidth: 2d));
            AddMass(new double[] { cutTop + width * .03, top + height * .04, right, top + height * .04, right, bottom + height * .04,
                cutBottom + width * .03, bottom + height * .04 }, palette.Tone4,
                new ArtOptions(Delay: .1, EnterDX: width * .08, EnterDY: height * .03, EdgeWidth: 2d));
            AddSurveyLines(2d);
            if (!_showDecor)
            {
                return;
            }
            Add(DrawPolygonOutline(RectPolygon(width * .1, height * .16, width * .8, height * .68), palette.Paper, 1.2, .35),
                new ArtOptions(Delay: .28, Span: .55));
        }
    }
}
