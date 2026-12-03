// Geometry adapted from Folia, licensed under AGPL-3.0. See External/Folia/NOTICE.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaTempera
{
    private sealed partial class Composition
    {
        private void AddCharmField(double color, double alpha = .92)
        {
            var width = _width;
            var height = _height;
            var bleed = _bleed;
            Add(DrawPolygonFill(RectPolygon(-bleed, -bleed, width + bleed * 2d, height + bleed * 2d), (int)(color), alpha),
                new ArtOptions(Span: .5));
        }

        private void BubbleDrift()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            AddCharmField(palette.Tone1);
            var big = BuildDiscField(_seed, 11d, width, height, 8d, unit * .115);
            var small = BuildDiscField(_seed, 17d, width, height, 13d, unit * .042);
            Add(DrawDiscs(big, palette.Tone3, .88), new ArtOptions(Delay: .05, Span: .6, EnterDY: height * .16, Drift: true));
            Add(DrawRings(big, palette.Ink, 2d, .55), new ArtOptions(Delay: .12, Span: .55, EnterDY: height * .12));
            Add(DrawDiscs(small, palette.Tone4, .7), new ArtOptions(Delay: .18, Span: .6, EnterDY: height * .22, Drift: true));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawDiscs(big[0..2].Select((disc) => new Disc(X: disc.X - disc.Radius * .36, Y: disc.Y - disc.Radius * .36,
                Radius: disc.Radius * .16)).ToArray(), palette.Paper, .85), new ArtOptions(Delay: .28, Drift: true));
        }

        private void CloudWindow()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width / 2d;
            var cy = height * .52;
            var rx = width * .3;
            var ry = height * .3;
            AddCharmField(palette.Tone3);
            var cloud = LobedPolygon(cx, cy, rx, ry, 9d, .1);
            Add(DrawPolygonFill(LobedPolygon(cx, cy + height * .025, rx * 1.05, ry * 1.05, 9d, .1), palette.Tone4, .5),
                new ArtOptions(Delay: .04, Span: .6));
            Add(DrawPolygonFill(cloud, palette.Paper, .96), new ArtOptions(Delay: .08, Span: .55));
            Add(DrawPolygonOutline(cloud, palette.Ink, 2.4, .85), new ArtOptions(Delay: .12, Span: .5));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawDiscs(new Disc[] { new Disc(X: cx - rx * 1.16, Y: cy + ry * .66, Radius: unit * .035),
                new Disc(X: cx - rx * 1.32, Y: cy + ry * .9, Radius: unit * .02) }, palette.Paper, .92),
                new ArtOptions(Delay: .22, Drift: true));
        }

        private void HeartBurst()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var lean = Hash01(_seed, 3d, 83d) > .5 ? 1d : -1d;
            var cx = width * .5;
            var cy = height * .52;
            var rx = width * .32;
            var ry = height * .4;
            AddCharmField(palette.Tone4, .94);
            var main = RotatePolygon(HeartPolygon(cx, cy, rx, ry), cx, cy, lean * .06);
            Add(DrawPolygonFill(RotatePolygon(HeartPolygon(cx + lean * width * .022, cy + height * .025, rx, ry), cx, cy, lean * .06),
                palette.Tone2, .6), new ArtOptions(Delay: .04, Span: .6));
            Add(DrawPolygonFill(main, palette.Paper, .95), new ArtOptions(Delay: .08, Span: .55, EnterDY: height * .1));
            Add(DrawPolygonOutline(main, palette.Ink, 3d, .9), new ArtOptions(Delay: .14, Span: .5, EnterDY: height * .08));
            var items1 = new double[] { .4, .24 };
            for (int index = 0; index < items1.Length; index++)
            {
                var scale = items1[index];
                var x = lean > 0d ? width * (.88 + index * .08) : width * (.12 - index * .08);
                var y = height * (.24 + index * .42);
                var group = CreateGroup(0d, x, y);
                Add(DrawPolygonFill(RotatePolygon(HeartPolygon(0d, 0d, rx * scale, ry * scale), 0d, 0d, -lean * .22), palette.Tone2, .9),
                    new ArtOptions(Delay: .2 + index * .06, Span: .5, EnterDX: lean * width * .12, Drift: true), group);
            }
        }

        private void SparkleField()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            AddCharmField(palette.Tone1, .88);
            var seeds = BuildDiscField(_seed, 23d, width, height, 9d, unit * .07);
            var items1 = seeds[0..5];
            for (int index = 0; index < items1.Length; index++)
            {
                var disc = items1[index];
                var star = StarPolygon(0d, 0d, disc.Radius, disc.Radius * .16, 4d, Hash01(_seed, index, 29d) * .9);
                var group = CreateGroup(0d, disc.X, disc.Y);
                Add(DrawPolygonFill(star, palette.Tone4, .9), new ArtOptions(Delay: .06 + index * .05, Span: .5, Drift: true), group);
            }
            Add(DrawDiscs(seeds[5..].Select((disc) => disc with { Radius = disc.Radius * .22 }).ToArray(), palette.Tone4, .7),
                new ArtOptions(Delay: .24, Span: .55, Drift: true));
            Add(DrawLines(new Line[] { new Line(X1: width * .08, Y1: height * .74, X2: width * .92, Y2: height * .72) }, palette.Tone4, 1.2,
                .5), new ArtOptions(Delay: .3, Span: .5, EnterDX: -width * .12));
        }

        private void PetalArc()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var fromLeft = Hash01(_seed, 5d, 89d) > .5;
            var hubX = fromLeft ? -width * .1 : width * 1.1;
            var hubY = height * .12;
            var rx = width * .26;
            var ry = height * .085;
            AddCharmField(palette.Tone2);
            for (double index = 0d; index < 5d; index += 1d)
            {
                var basis = EllipsePolygon(hubX + (fromLeft ? rx : -rx), hubY, rx, ry, 28d);
                var petal = RotatePolygon(basis, hubX, hubY, (fromLeft ? 1d : -1d) * (.18 + index * .3));
                Add(DrawPolygonFill(petal, (int)(index % 2d == 0d ? palette.Tone3 : palette.Tone1), .9),
                    new ArtOptions(Delay: index * .05, Span: .55, EnterDY: -height * .1));
                Add(DrawPolygonOutline(petal, palette.Ink, 1.6, .5), new ArtOptions(Delay: .06 + index * .05, Span: .5));
            }
            var hub = CreateGroup(0d, hubX, hubY);
            Add(DrawPolygonFill(LobedPolygon(0d, 0d, width * .11, width * .11, 6d, .34), palette.Tone4, .9),
                new ArtOptions(Delay: .28, Span: .5, Drift: true), hub);
            if (!_showDecor)
            {
                return;
            }
            Add(DrawDiscs(new double[] { 0d, 1d,
                2d }.Select((index) => new Disc(X: fromLeft ? width * (.78 + index * .07) : width * (.22 - index * .07),
                Y: height * (.7 + index * .1), Radius: height * (.03 - index * .006))).ToArray(), palette.Tone4, .75),
                new ArtOptions(Delay: .32, Span: .5, Drift: true));
        }

        private void ScallopBand()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            AddCharmField(palette.Tone1, .9);
            var top = ScallopBandPolygon(-bleed, width + bleed, -bleed, height * .28, 9d);
            var bottom = ScallopBandPolygon(-bleed, width + bleed, height + bleed, height * .72, 9d);
            Add(DrawPolygonFill(top, palette.Tone3, .92), new ArtOptions(Delay: .04, Span: .55, EnterDY: -height * .18));
            Add(DrawPolygonFill(bottom, palette.Tone4, .92), new ArtOptions(Delay: .1, Span: .55, EnterDY: height * .18));
            Add(DrawPolygonOutline(top, palette.Ink, 2d, .75), new ArtOptions(Delay: .14, Span: .5, EnterDY: -height * .12));
            Add(DrawPolygonOutline(bottom, palette.Ink, 2d, .75), new ArtOptions(Delay: .18, Span: .5, EnterDY: height * .12));
            if (!_showDecor)
            {
                return;
            }
            var pitch = (width + bleed * 2d) / 9d;
            var beads = Enumerable.Range(0, (int)(5d)).Select((index) => new Disc(X: -bleed + pitch * (index + 2d), Y: height * .28,
                Radius: Math.Min(width, height) * .018)).ToArray();
            Add(DrawDiscs(beads, palette.Ink, .7), new ArtOptions(Delay: .26, Drift: true));
        }

        private void RibbonLoop()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var bleed = _bleed;
            var sag = height * (.06 + Hash01(_seed, 7d, 97d) * .05) * (Hash01(_seed, 9d, 97d) > .5 ? 1d : -1d);
            AddCharmField(palette.Tone2);
            var band = ArcRibbonPolygon(-bleed, width + bleed, height * .5, height * .3, sag);
            var echo = ArcRibbonPolygon(-bleed, width + bleed, height * .68, height * .06, -sag);
            Add(DrawPolygonFill(echo, palette.Tone4, .7), new ArtOptions(Delay: .04, Span: .6, EnterDX: -width * .16));
            Add(DrawPolygonFill(band, palette.Paper, .95), new ArtOptions(Delay: .08, Span: .55, EnterDX: width * .18));
            Add(DrawPolygonOutline(band, palette.Ink, 2.6, .85), new ArtOptions(Delay: .14, Span: .5, EnterDX: width * .14));
            var knotX = width * (Hash01(_seed, 11d, 97d) > .5 ? .24 : .76);
            var knotY = height * .5 + Math.Sin((knotX + bleed) / (width + bleed * 2d) * Math.PI) * sag;
            var bow = CreateGroup(0d, knotX, knotY);
            var items1 = new double[] { -1d, 1d };
            for (int index = 0; index < items1.Length; index++)
            {
                var side = items1[index];
                var loop = RotatePolygon(EllipsePolygon(side * width * .055, 0d, width * .05, height * .07, 26d), 0d, 0d, side * .3);
                Add(DrawPolygonFill(loop, palette.Tone4, .92), new ArtOptions(Delay: .2 + index * .04, Span: .5, EnterDX: side * width * .06),
                    bow);
                Add(DrawPolygonOutline(loop, palette.Ink, 2d, .8), new ArtOptions(Delay: .24 + index * .04, Span: .5), bow);
            }
            var knot = RoundedRectPolygon(-width * .018, -height * .035, width * .036, height * .07, height * .02);
            Add(DrawPolygonFill(knot, palette.Tone4, .95), new ArtOptions(Delay: .28, Span: .5), bow);
            Add(DrawPolygonOutline(knot, palette.Ink, 2d, .85), new ArtOptions(Delay: .3, Span: .5), bow);
        }

        private void RoundPlate()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            AddCharmField(palette.Tone3);
            var plate = RoundedRectPolygon(width * .16, height * .24, width * .68, height * .52, unit * .11);
            var inner = RoundedRectPolygon(width * .19, height * .29, width * .62, height * .42, unit * .08);
            Add(DrawPolygonFill(plate, palette.Paper, .95), new ArtOptions(Delay: .05, Span: .55, EnterDY: height * .06));
            Add(DrawHatchFill(inner, BuildHatchSpec(_seed, 101d, 1.3), palette.Tone2, .35), new ArtOptions(Delay: .1, Span: .6, Grow: true));
            Add(DrawPolygonOutline(plate, palette.Ink, 3d, .9), new ArtOptions(Delay: .12, Span: .5));
            Add(DrawPolygonOutline(inner, palette.Tone4, 1.2, .55), new ArtOptions(Delay: .16, Span: .5));
            if (!_showDecor)
            {
                return;
            }
            Add(DrawDiscs(new Disc[] { new Disc(X: width * .22, Y: height * .3, Radius: unit * .016),
                new Disc(X: width * .78, Y: height * .3, Radius: unit * .016), new Disc(X: width * .22, Y: height * .7, Radius: unit * .016),
                new Disc(X: width * .78, Y: height * .7, Radius: unit * .016) }, palette.Ink, .75), new ArtOptions(Delay: .22, Span: .5));
        }

        private void HaloBurst()
        {
            var width = _width;
            var height = _height;
            var palette = _palette;
            var unit = Math.Min(width, height);
            var cx = width * (.44 + Hash01(_seed, 13d, 103d) * .12);
            var cy = height * .5;
            var reach = Length(width, height) * .7;
            var wedges = 14d;
            AddCharmField(palette.Tone1);
            for (double index = 0d; index < wedges; index += 2d)
            {
                var angle = index / wedges * Math.PI * 2d + Hash01(_seed, index, 107d) * .09;
                var spread = .11;
                Add(DrawPolygonFill(new double[] { cx, cy, cx + Math.Cos(angle - spread) * reach, cy + Math.Sin(angle - spread) * reach,
                    cx + Math.Cos(angle + spread) * reach, cy + Math.Sin(angle + spread) * reach }, palette.Tone3, .55),
                    new ArtOptions(Delay: .04 + index * .012, Span: .6));
            }
            Add(DrawPolygonFill(EllipsePolygon(cx, cy, unit * .34, unit * .34, 48d), palette.Paper, .94),
                new ArtOptions(Delay: .14, Span: .55));
            var items1 = new double[][] { new double[] { .34, 3d }, new double[] { .44, 1.4 } };
            for (int index = 0; index < items1.Length; index++)
            {
                var scale = items1[index][0];
                var stroke = items1[index][1];
                Add(DrawRings(new Disc[] { new Disc(X: cx, Y: cy, Radius: unit * scale) }, palette.Ink, stroke, .75),
                    new ArtOptions(Delay: .2 + index * .06, Span: .5, Drift: true));
            }
        }
    }
}
