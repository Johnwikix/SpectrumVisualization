// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private double[] Channel(double offset, double width)
        {
            var centre = AcrossPoint(offset);
            return AxisRect(centre.X, centre.Y, FlowSpan(), width, ChannelAxis());
        }

        private void AddRails(double offset, double width, double alpha = .55)
        {
            var angle = ChannelAxis();
            var half = FlowSpan() / 2d;
            var items1 = new double[] { -1d, 1d };
            for (int index = 0; index < items1.Length; index++)
            {
                var side = items1[index];
                var start = FlowPoint(-half, offset + side * width);
                var end = FlowPoint(half, offset + side * width);
                Add(DrawLines(new Line[] { new Line(X1: start.X, Y1: start.Y, X2: end.X, Y2: end.Y) }, _palette.Tone4, 1.4, alpha),
                    new ArtOptions(Delay: .18 + index * .03, Span: .5, EnterDX: Math.Cos(angle) * _width * .08,
                    EnterDY: Math.Sin(angle) * _height * .08));
            }
        }

        private void FlowChannel()
        {
            var width = _width;
            var palette = _palette;
            var unit = Math.Min(width, _height);
            var slot = Channel(width * .26, unit * .3);
            AddCutField(palette.Tone3, new double[][] { slot });
            AddHoleLip(slot, 2.6, .85, .08);
            AddRails(width * .26, unit * .19);
        }

        private void TwinChannel()
        {
            var width = _width;
            var palette = _palette;
            var unit = Math.Min(width, _height);
            var slots = new double[][] { Channel(-width * .34, unit * .16), Channel(width * .34, unit * .16) };
            AddCutField(palette.Tone4, slots);
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = slots[index];
                AddHoleLip(slot, 2.4, .8, .1 + index * .04);
            }
        }

        private void ReedRun()
        {
            var width = _width;
            var palette = _palette;
            var unit = Math.Min(width, _height);
            List<double[]> slots = [];
            var items2 = new double[] { -1d, 1d };
            for (int itemIndex1 = 0; itemIndex1 < items2.Length; itemIndex1++)
            {
                var side = items2[itemIndex1];
                for (double index = 0d; index < 4d; index += 1d)
                {
                    slots.Add(Channel(side * width * (.22 + index * .08), unit * .035));
                }
            }
            AddCutField(palette.Tone2, slots.ToArray(), new ArtOptions(Alpha: .9));
            AddRails(0d, width * .17, .4);
        }

        private void TaperChannel()
        {
            var width = _width;
            var palette = _palette;
            var unit = Math.Min(width, _height);
            var half = FlowSpan() / 2d;
            var wide = unit * .24;
            var narrow = unit * .06;
            var offset = width * .24;
            var slot = new Point[] { FlowPoint(-half, offset - wide), FlowPoint(-half, offset + wide), FlowPoint(half, offset + narrow),
                FlowPoint(half, offset - narrow) }.SelectMany((point) => new double[] { point.X, point.Y }).ToArray();
            AddCutField(palette.Tone3, new double[][] { slot });
            AddHoleLip(slot, 2.6, .85, .08);
        }

        private void ChainPorts()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var offset = width * .28;
            var spacing = height * .26;
            var ports = new double[] { -1.5, -.5, .5, 1.5 }.Select((step) => FlowPoint(step * spacing, offset)).ToArray();
            AddCutField(palette.Tone4, ports.Select((port) => CirclePolygon(port.X, port.Y, unit * .11, 40d)).ToArray());
            Add(DrawRings(ports.Select((port) => new Disc(X: port.X, Y: port.Y, Radius: unit * .11)).ToArray(), palette.Ink, 2.4, .85),
                new ArtOptions(Delay: .1, Span: .55));
            var head = FlowPoint(-spacing * 2.4, offset);
            var tail = FlowPoint(spacing * 2.4, offset);
            Add(DrawLines(new Line[] { new Line(X1: head.X, Y1: head.Y, X2: tail.X, Y2: tail.Y) }, palette.Tone2, 1.6, .6),
                new ArtOptions(Delay: .18, Span: .5));
        }

        private void DashChannel()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var offset = width * .24;
            var step = height * .32;
            var angle = ChannelAxis();
            var slots = new double[] { -1.5, -.5, .5, 1.5 }.Select((index) => {
    var centre = FlowPoint(index * step, offset);
    return AxisRect(centre.X, centre.Y, step * .72, unit * .22, angle);
}).ToArray();
            AddCutField(palette.Tone3, slots);
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = slots[index];
                AddHoleLip(slot, 2.2, .8, .08 + index * .03);
            }
        }

        private void WindowRun()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var offset = width * .27;
            var step = height * .36;
            var angle = ChannelAxis();
            var slots = new double[] { -1.5, -.5, .5, 1.5 }.Select((index) => {
    var centre = FlowPoint(index * step, offset);
    var size = unit * .2;
    return RotatePolygon(RoundedRectPolygon(centre.X - size, centre.Y - size * .62, size * 2d, size * 1.24, size * .3), centre.X, centre.Y,
        angle + Math.PI / 2d);
}).ToArray();
            AddCutField(palette.Tone4, slots);
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = slots[index];
                AddHoleLip(slot, 2.4, .85, .08 + index * .03);
            }
        }

        private void BridgeSpan()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var slot = Channel(0d, Math.Min(width, height) * .62);
            AddCutField(palette.Tone4, new double[][] { slot });
            AddHoleLip(slot, 2.6, .8, .08);
            var band = AxisRect(width / 2d, height / 2d, FlowSpan(), height * .46, ChannelAxis() + Math.PI / 2d);
            Add(DrawPolygonFill(band, palette.Tone3, .95), new ArtOptions(Delay: .12, Span: .6, EnterDX: -width * .16));
            Add(DrawPolygonOutline(band, palette.Ink, 2d, .7), new ArtOptions(Delay: .2, Span: .5, EnterDX: width * .1));
        }

        private void BraidChannel()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var angle = ChannelAxis();
            var pitch = height * .42;
            List<double[]> slots = [];
            var items2 = new double[] { -1d, 1d };
            for (int itemIndex1 = 0; itemIndex1 < items2.Length; itemIndex1++)
            {
                var side = items2[itemIndex1];
                for (double index = -1d; index <= 1d; index += 1d)
                {
                    var centre = FlowPoint(index * pitch + side * pitch * .5, side * width * .32);
                    slots.Add(AxisRect(centre.X, centre.Y, pitch * .78, unit * .16, angle));
                }
            }
            AddCutField(palette.Tone3, slots.ToArray());
            for (int index = 0; index < slots.Count; index++)
            {
                var slot = slots[index];
                AddHoleLip(slot, 2.2, .8, .08 + index * .025);
            }
        }

        private void PortLadder()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var offset = width * .3;
            var slot = Channel(offset, unit * .14);
            AddCutField(palette.Tone2, new double[][] { slot });
            AddHoleLip(slot, 2.2, .8, .08);
            var rungs = Enumerable.Range(0, (int)(9d)).Select((index) => {
    var distance = (index - 4d) * height * .13;
    var longStroke = index % 3d == 0d;
    var inner = FlowPoint(distance, offset - unit * .09);
    var outer = FlowPoint(distance, offset - unit * (longStroke ? .22 : .15));
    return new Line(X1: inner.X, Y1: inner.Y, X2: outer.X, Y2: outer.Y);
}).ToArray();
            Add(DrawLines(rungs, palette.Tone4, 2d, .7), new ArtOptions(Delay: .14, Span: .6));
        }
    }
}
