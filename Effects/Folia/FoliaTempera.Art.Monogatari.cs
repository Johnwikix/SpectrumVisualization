// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddField(double tone)
        {
            var width = _width;
            var height = _height;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), (int)(tone), 1d),
                new ArtOptions(Span: .45));
        }

        private int PickField()
        {
            return Hash01(_seed, 167d, 173d) > .5 ? _palette.Tone4 : _palette.Tone1;
        }

        private void MonogatariCard()
        {
            AddField(PickField());
            if (!_showDecor)
            {
                return;
            }
            Add(DrawLines(new Line[] { new Line(X1: _width * .12, Y1: _height * .9, X2: _width * .88, Y2: _height * .9) }, _palette.Paper, 1.2,
                .45), new ArtOptions(Delay: .22, Span: .6, EnterDX: _width * .15));
        }

        private void MonogatariRule()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddField(PickField());
            var y = height * (.62 + Hash01(_seed, 179d, 181d) * .08);
            Add(DrawPolygonFill(RectPolygon(-bleed, y, width + bleed * 2d, height * .012), palette.Paper, .85),
                new ArtOptions(Delay: .12, Span: .55, EnterDX: -width * .3));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: y + height * .05, X2: width + bleed, Y2: y + height * .05) }, palette.Paper, 1d,
                .35), new ArtOptions(Delay: .2, Span: .6, EnterDX: width * .2));
        }

        private void MonogatariEdge()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var field = PickField();
            AddField(field);
            var band = width * (.1 + Hash01(_seed, 191d, 193d) * .05);
            var fromLeft = Hash01(_seed, 197d, 199d) > .5;
            var spine = RectPolygon(fromLeft ? -bleed : width - band, -bleed, band + bleed, height + bleed * 2d);
            Add(DrawPolygonFill(spine, (int)(field == palette.Tone4 ? palette.Tone1 : palette.Tone4), .95),
                new ArtOptions(Delay: .1, Span: .55, EnterDX: (fromLeft ? -1d : 1d) * width * .2));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawHatchFill(spine, BuildHatchSpec(_seed, 211d), palette.Paper, .2), new ArtOptions(Delay: .18, Span: .6, Grow: true));
        }

        private void MonogatariStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddField(PickField());
            var column = width * .5;
            Add(DrawLines(new Line[] { new Line(X1: (width - column) / 2d, Y1: -bleed, X2: (width - column) / 2d, Y2: height + bleed),
                new Line(X1: (width + column) / 2d, Y1: -bleed, X2: (width + column) / 2d, Y2: height + bleed) }, palette.Paper, 1.1, .4),
                new ArtOptions(Delay: .14, Span: .6, EnterDY: height * .12));
        }

        private void MonogatariFlash()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            AddField(palette.Tone4);
            if (!_showDecor)
            {
                return;
            }
            Add(DrawCrossMarks(BuildCrossRow(_seed, 223d, width * .1, height * .18, 4d, width * .05, 10d), palette.Paper, 2.4, .6),
                new ArtOptions(Delay: .2, Span: .5, EnterDX: -width * .1));
        }
    }
}
