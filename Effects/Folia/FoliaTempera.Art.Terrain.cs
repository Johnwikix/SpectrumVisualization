// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void RidgeLine()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var lift = Hash01(_seed, 5d, 251d) * .06;
            AddGround(palette.Tone1);
            AddMass(new double[] { -bleed, height * (.68 + lift), width * .34, height * (.4 + lift), width * .62, height * (.58 + lift),
                width + bleed, height * (.34 + lift), width + bleed, height + bleed, -bleed, height + bleed }, palette.Tone3,
                new ArtOptions(EnterDY: height * .08));
            AddFaceRuling(new double[] { width * .34, height * (.42 + lift), width * .62, height * (.6 + lift), width * .62, height + bleed,
                width * .34, height + bleed }, 253d, palette.Tone4, .45);
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
            AddWireTrace(width * .1, height * .86, Math.Min(width, height) * .08);
        }

        private void Chasm()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var gap = RectPolygon(width * .46, -bleed, width * .1, height + bleed * 2d);
            AddCutField(palette.Tone1, new double[][] { gap }, new ArtOptions(Alpha: .94));
            AddMass(RectPolygon(-bleed, height * .3, width * .46 + bleed, height * .7 + bleed), palette.Tone3,
                new ArtOptions(EnterDX: -width * .1, EdgeWidth: 2d));
            AddMass(RectPolygon(width * .56, height * .2, width * .44 + bleed, height * .8 + bleed), palette.Tone4,
                new ArtOptions(Delay: .08, EnterDX: width * .1, EdgeWidth: 2d));
            AddSurveyLines(2d);
        }

        private void Overhang()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(-bleed, -bleed, width + bleed * 2d, height * .34 + bleed), palette.Tone4,
                new ArtOptions(EnterDY: -height * .1, EdgeWidth: 3d));
            AddMass(RectPolygon(width * .72, height * .34, width * .28 + bleed, height * .66 + bleed), palette.Tone3,
                new ArtOptions(Delay: .08, EnterDX: width * .1, Edge: false));
            Add(DrawPolygonFill(RectPolygon(-bleed, height * .34, width + bleed * 2d, height * .14), palette.Tone2, .5),
                new ArtOptions(Delay: .16, Span: .6));
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void StepWell()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var shaft = RectPolygon(width * .36, height * .6, width * .28, height * .4 + bleed);
            AddCutField(palette.Tone2, new double[][] { shaft }, new ArtOptions(Alpha: .94));
            var items1 = new double[][] { new double[] { .14, .3, .72, palette.Tone3 }, new double[] { .24, .44, .52, palette.Tone4 } };
            for (int index = 0; index < items1.Length; index++)
            {
                var x = items1[index][0];
                var y = items1[index][1];
                var w = items1[index][2];
                var tone = items1[index][3];
                Add(DrawPolygonFillWithHoles(RectPolygon(width * x, height * y, width * w, height * (1d - y) + bleed), new double[][] { shaft },
                    (int)(tone), .95), new ArtOptions(Delay: .06 + index * .06, Span: .6, EnterDY: height * .06));
            }
            AddHoleLip(shaft, 3d, .85, .18);
            AddSurveyLines(2d);
        }

        private void PierRow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var water = RectPolygon(-bleed, height * .46, width + bleed * 2d, height * .54 + bleed);
            AddCutField(palette.Tone1, new double[][] { water }, new ArtOptions(Alpha: .94));
            var items1 = new double[] { .04, .28, .52, .76 };
            for (int index = 0; index < items1.Length; index++)
            {
                var x = items1[index];
                AddMass(RectPolygon(width * x, height * .46, width * .14, height * .54 + bleed), palette.Tone4,
                    new ArtOptions(Delay: .06 + index * .04, EnterDY: height * .1, Edge: false));
            }
            AddMass(RectPolygon(-bleed, height * .32, width + bleed * 2d, height * .16), palette.Tone3,
                new ArtOptions(Delay: .02, EnterDX: -width * .12, EdgeWidth: 2d));
            AddSurveyLines(2d);
        }

        private void Revetment()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            var slope = new double[] { -bleed, height * .72, width * .62, height * .3, width + bleed, height * .34, width + bleed,
                height + bleed, -bleed, height + bleed };
            AddMass(slope, palette.Tone3, new ArtOptions(EnterDY: height * .1));
            var ribs = Enumerable.Range(0, (int)(9d)).Select((index) => {
    var x = width * (.04 + index * .11);
    var top = height * (.72 - x / (width * .62) * .42);
    return new Line(X1: x, Y1: Math.Max(top, height * .3) + height * .03, X2: x - width * .03, Y2: height + bleed);
}).ToArray();
            Add(DrawLines(ribs, palette.Tone4, 2.4, .5), new ArtOptions(Delay: .16, Span: .65));
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void TowerCrop()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(width * .58, height * .18, width * .42 + bleed, height * .82 + bleed), palette.Tone4,
                new ArtOptions(EnterDX: width * .08, EnterDY: height * .06, EdgeWidth: 3d));
            AddFaceRuling(RectPolygon(width * .62, height * .26, width * .12, height * .6), 257d, palette.Paper, .3);
            AddSurveyLines(2d);
            if (!_showDecor)
            {
                return;
            }
            AddWireTrace(width * .2, height * .7, Math.Min(width, height) * .1);
            AddCornerTicks();
        }

        private void Lintel()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            AddMass(RectPolygon(-bleed, height * .4, width + bleed * 2d, height * .2), palette.Tone3,
                new ArtOptions(EnterDX: -width * .16, EdgeWidth: 3d));
            var items1 = new double[] { .18, .66 };
            for (int index = 0; index < items1.Length; index++)
            {
                var x = items1[index];
                AddMass(RectPolygon(width * x, height * .6, width * .16, height * .12), palette.Tone4,
                    new ArtOptions(Delay: .12 + index * .04, EnterDY: height * .06, Edge: false));
            }
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
        }

        private void RubbleFan()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var hubX = -width * .12;
            var hubY = height * 1.12;
            AddGround(palette.Tone1);
            for (double index = 0d; index < 5d; index += 1d)
            {
                var angle = -1.24 + index * .19 + Hash01(_seed, index, 259d) * .05;
                var reach = Length(width, height) * (.5 + index * .09);
                var slab = RectPolygon(hubX + reach * .34, hubY - height * .06, reach * .5, height * .12 + index * 8d);
                AddMass(RotatePolygon(slab, hubX, hubY, angle), index % 2d == 0d ? palette.Tone3 : palette.Tone4,
                    new ArtOptions(Delay: .04 + index * .05, EnterDX: -width * .06, EnterDY: height * .06, EdgeWidth: 2d));
            }
            AddSurveyLines(2d);
        }

        private void Gnomon()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddGround(palette.Tone1);
            Add(DrawPolygonFill(new double[] { width * .42, height * .86, width + bleed, height * .6, width + bleed, height * .78, width * .46,
                height * .94 }, palette.Tone2, .6), new ArtOptions(Delay: .1, Span: .65, EnterDX: width * .1));
            AddMass(new double[] { width * .3, height + bleed, width * .36, height * .16, width * .42, height * .16, width * .46,
                height + bleed }, palette.Tone4, new ArtOptions(Delay: .04, EnterDY: height * .08, EdgeWidth: 2d));
            AddSurveyLines(3d);
            if (!_showDecor)
            {
                return;
            }
            AddCornerTicks();
            AddWireTrace(width * .8, height * .82, Math.Min(width, height) * .08);
        }
    }
}
