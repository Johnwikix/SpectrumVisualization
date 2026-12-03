// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private double[] FieldPolygon()
        {
            return RectPolygon(-_bleed, -_bleed, _width + _bleed * 2d, _height + _bleed * 2d);
        }

        private void AddCutField(double color, double[][] holes, ArtOptions? options = null)
        {
            Add(DrawPolygonFillWithHoles(FieldPolygon(), holes, (int)(color), options?.Alpha ?? .94),
                new ArtOptions(Delay: options?.Delay ?? 0d, Span: options?.Span ?? .5));
        }

        private void AddHoleLip(double[] hole, double width = 2.4, double alpha = .85, double delay = .1)
        {
            Add(DrawPolygonOutline(hole, _palette.Ink, width, alpha), new ArtOptions(Delay: delay, Span: .5));
        }

        private double[] AxisRect(double cx, double cy, double length, double width, double angle)
        {
            return RotatePolygon(RectPolygon(cx - length / 2d, cy - width / 2d, length, width), cx, cy, angle);
        }

        private double ChannelAxis()
        {
            var axis = (Math.Sin(_flowAngle) >= 0d ? 1d : -1d) * Math.PI / 2d;
            return axis + (_flowAngle - axis) * .5;
        }

        private Point AcrossFlow(double angle)
        {
            var across = angle + Math.PI / 2d;
            var sign = Math.Cos(across) >= 0d ? 1d : -1d;
            return new Point(X: Math.Cos(across) * sign, Y: Math.Sin(across) * sign);
        }

        private Point AcrossPoint(double offset)
        {
            var across = AcrossFlow(ChannelAxis());
            return new Point(X: _width / 2d + across.X * offset, Y: _height / 2d + across.Y * offset);
        }

        private Point FlowPoint(double distance, double offset)
        {
            var basis = AcrossPoint(offset);
            var angle = ChannelAxis();
            return new Point(X: basis.X + Math.Cos(angle) * distance, Y: basis.Y + Math.Sin(angle) * distance);
        }

        private double FlowSpan()
        {
            return Length(_width, _height) * 1.6;
        }

        private void IrisHole()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width * .68;
            var cy = height * .42;
            var radius = unit * .3;
            var hole = CirclePolygon(cx, cy, radius, 56d);
            AddCutField(palette.Tone3, new double[][] { hole });
            AddHoleLip(hole, 3d, .9, .08);
            Add(DrawPolygonFill(RectPolygon(-_bleed, cy - unit * .035, cx - radius * .7 + _bleed, unit * .07), palette.Tone4, .9),
                new ArtOptions(Delay: .14, Span: .55, EnterDX: -width * .12));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawRings(new Disc[] { new Disc(X: cx, Y: cy, Radius: radius * 1.14) }, palette.Tone4, 1.4, .6),
                new ArtOptions(Delay: .2, Span: .5, Drift: true));
        }

        private void SlotRail()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var top = height * .22;
            var slot = RectPolygon(-bleed, top, width + bleed * 2d, height * .16);
            AddCutField(palette.Tone4, new double[][] { slot });
            AddHoleLip(slot, 2.4, .8, .1);
            Add(DrawPolygonFill(RectPolygon(width * .66, top - height * .06, width * .12, height * .28), palette.Tone2, .95),
                new ArtOptions(Delay: .16, Span: .55, EnterDY: -height * .1));
            Add(DrawLines(new Line[] { new Line(X1: -bleed, Y1: top + height * .22, X2: width + bleed, Y2: top + height * .22) }, palette.Tone2,
                1.4, .55), new ArtOptions(Delay: .22, Span: .5, EnterDX: width * .14));
        }

        private void PunchRow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var radius = Math.Min(width, height) * .028;
            List<double[]> holes = [];
            for (double index = 0d; index < 9d; index += 1d)
            {
                var x = width * (.08 + index * .105);
                holes.Add(CirclePolygon(x, height * .14, radius, 20d));
                holes.Add(CirclePolygon(x, height * .86, radius, 20d));
            }
            AddCutField(palette.Tone3, holes.ToArray());
            var items1 = new double[] { .22, .78 };
            for (int index = 0; index < items1.Length; index++)
            {
                var y = items1[index];
                Add(DrawLines(new Line[] { new Line(X1: 0d, Y1: height * y, X2: width, Y2: height * y) }, palette.Tone4, 1.6, .6),
                    new ArtOptions(Delay: .12 + index * .04, Span: .5, EnterDX: (index == 0d ? 1d : -1d) * width * .12));
            }
        }

        private void FilmGate()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var gate = RectPolygon(width * .2, height * .1, width * .6, height * .52);
            List<double[]> holes = [gate];
            for (double index = 0d; index < 4d; index += 1d)
            {
                var y = height * (.14 + index * .13);
                holes.Add(RectPolygon(width * .08, y, width * .05, height * .06));
                holes.Add(RectPolygon(width * .87, y, width * .05, height * .06));
            }
            AddCutField(palette.Tone4, holes.ToArray());
            AddHoleLip(gate, 3d, .9, .08);
            Add(DrawHatchFill(RectPolygon(width * .2, height * .68, width * .6, height * .1), BuildHatchSpec(_seed, 131d, 1.2), palette.Tone2,
                .5), new ArtOptions(Delay: .18, Span: .6, Grow: true));
        }

        private void CrossVent()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var cx = width * .5;
            var cy = height * .38;
            var arm = Math.Min(width, height) * .3;
            var bar = Math.Min(width, height) * .1;
            var cross = new double[] { cx - bar, cy - arm, cx + bar, cy - arm, cx + bar, cy - bar, cx + arm, cy - bar, cx + arm, cy + bar,
                cx + bar, cy + bar, cx + bar, cy + arm, cx - bar, cy + arm, cx - bar, cy + bar, cx - arm, cy + bar, cx - arm, cy - bar,
                cx - bar, cy - bar };
            AddCutField(palette.Tone3, new double[][] { cross });
            AddHoleLip(cross, 2.6, .85, .1);
            if (!_showDecor)
            {
                return;
            }
            Add(DrawRings(new Disc[] { new Disc(X: cx, Y: cy, Radius: arm * 1.24) }, palette.Tone4, 1.2, .5),
                new ArtOptions(Delay: .2, Span: .5));
        }

        private void Louvre()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            List<double[]> holes = [];
            for (double index = 0d; index < 6d; index += 1d)
            {
                var y = height * (.08 + index * .1);
                var lean = height * .03;
                var thickness = height * (.05 - index * .004);
                holes.Add(new double[] { -bleed, y, width + bleed, y - lean, width + bleed, y - lean + thickness, -bleed, y + thickness });
            }
            AddCutField(palette.Tone4, holes.ToArray());
            Add(DrawPolygonFill(RectPolygon(width * .1, height * .72, width * .08, height * .2), palette.Tone2, .9),
                new ArtOptions(Delay: .2, Span: .55, EnterDY: height * .1));
        }

        private void RingEye()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width * .5;
            var cy = height * .5;
            var inner = unit * .31;
            var outer = unit * .44;
            var segments = 12d;
            var gap = .03;
            var holes = Enumerable.Range(0, (int)(segments)).Select((index) => {
    var start = index / segments * Math.PI * 2d + gap;
    var end = (index + 1d) / segments * Math.PI * 2d - gap;
    return AnnularSectorPolygon(cx, cy, inner, outer, start, end, 8d);
}).ToArray();
            AddCutField(palette.Tone3, holes);
            Add(DrawRings(new Disc[] { new Disc(X: cx, Y: cy, Radius: inner), new Disc(X: cx, Y: cy, Radius: outer) }, palette.Ink, 2.4, .85),
                new ArtOptions(Delay: .12, Span: .5));
        }

        private void NotchStack()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            List<double[]> holes = [];
            for (double index = 0d; index < 4d; index += 1d)
            {
                var size = unit * (.26 - index * .05);
                holes.Add(RectPolygon(width * (.6 + index * .06), height * (.1 + index * .19), size, size));
            }
            AddCutField(palette.Tone4, holes.ToArray());
            for (int index = 0; index < holes.Count; index++)
            {
                var hole = holes[index];
                AddHoleLip(hole, 2d, .75, .1 + index * .04);
            }
        }

        private void WedgeGap()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var apexX = width * (.4 + Hash01(_seed, 3d, 137d) * .2);
            var wedge = new double[] { width * .1, -bleed, width * .92, -bleed, apexX, height * .56 };
            AddCutField(palette.Tone3, new double[][] { wedge });
            AddHoleLip(wedge, 3d, .9, .08);
            Add(DrawLines(new Line[] { new Line(X1: apexX, Y1: height * .58, X2: apexX, Y2: height + bleed) }, palette.Tone4, 1.6, .6),
                new ArtOptions(Delay: .18, Span: .5, EnterDY: height * .12));
        }

        private void DotSieve()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            List<double[]> holes = [];
            for (double row = 0d; row < 6d; row += 1d)
            {
                for (double column = 0d; column < 5d; column += 1d)
                {
                    var density = 1d - column / 4.5;
                    if (Hash01(_seed, row * 9d + column, 139d) > density)
                    {
                        continue;
                    }
                    var x = width * (.06 + column * .105) + (row % 2d == 0d ? 0d : width * .05);
                    holes.Add(CirclePolygon(x, height * (.1 + row * .16), unit * .045 * density + unit * .012, 18d));
                }
            }
            AddCutField(palette.Tone2, holes.ToArray(), new ArtOptions(Alpha: .92));
        }
    }
}
