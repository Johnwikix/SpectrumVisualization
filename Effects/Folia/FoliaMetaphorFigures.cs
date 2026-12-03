using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Rect = WinExSpectrumTest.Effects.Folia.FoliaMetaphorLayout.Rect;
using Shape = WinExSpectrumTest.Effects.Folia.FoliaMetaphorShapes.Shape;
using static WinExSpectrumTest.Effects.Folia.FoliaMetaphorShapes;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Metaphor diagram drawing commands from Folia 6ee9404f (AGPL-3.0).</summary>
internal static partial class FoliaMetaphorFigures
{
    private const double Stroke = .016, BlobCore = .55, ArcAt = .9, WaveAmp = .75, FigureReach = 1.35;
    private enum Diagram { Orbit, Starmap, Lattice, Cell, Molecule, Detector, Feynman, Paths, Draft,
        Shower, Decay, Bubble, Spectrum, Penguin, Box, Collider, Potential, Running, Cherenkov }
    private readonly record struct Point(double X, double Y);
    private readonly record struct Slot(double X, double Y, double Scale);
    private readonly record struct Note(string Text, double X, double Y, double Size, double Rotation, double Align, double Born);
    internal readonly record struct Glyph(string Text, double X, double Y, double Size, double Rotation, double Born);

    internal static (List<Shape> Backdrop, List<Shape> Figures, Glyph[] Notes) Plan(Rect bounds, bool interlude, double aspect,
        int lineIndex, double singStart, IReadOnlyDictionary<string, FoliaGlyph> advances, ref FoliaNativeStageText.Random rng,
        CancellationToken token)
    {
        var notes = new List<Note>();
        var backdrop = Backdrop(bounds, interlude, lineIndex, singStart, notes, ref rng);
        var figures = Figures(bounds, interlude, aspect, notes, ref rng, token);
        var glyphs = new List<Glyph>();
        foreach (var note in notes)
        {
            token.ThrowIfCancellationRequested();
            // Jint's Array.from uses the same text elements as the regular lyric splitter.
            string[] chars = FoliaNativeStageText.Split(note.Text);
            var widths = new double[chars.Length];
            double total = 0;
            for (int i = 0; i < chars.Length; i++)
            {
                widths[i] = FoliaMetaphorLayout.Advance(chars[i], advances) * note.Size;
                total += widths[i];
            }
            double cos = Math.Cos(note.Rotation), sin = Math.Sin(note.Rotation), pen = -total * note.Align;
            for (int i = 0; i < chars.Length; i++)
            {
                double along = pen + widths[i] / 2;
                pen += widths[i];
                if (FoliaLyricLayoutWords.Trim(chars[i]).IsEmpty) continue;
                glyphs.Add(new(chars[i], note.X + along * cos, note.Y + along * sin, note.Size, note.Rotation, note.Born));
            }
        }
        return (backdrop, figures, glyphs.ToArray());
    }

    private static List<Shape> Figures(Rect bounds, bool interlude, double aspect, List<Note> notes,
        ref FoliaNativeStageText.Random rng, CancellationToken token)
    {
        double w = bounds.Width / 2, h = bounds.Height / 2, reach = Math.Max(Math.Max(w, h), 2);
        var slots = interlude ? [] : FreeCells(w, h, Math.Clamp(aspect, .25, 4), ref rng);
        double wanted = slots.Length > 0 ? slots.Length * .5 + rng.Next() * .6 : 1.6 + rng.Next() * .9;
        int total = interlude ? 2 : Math.Clamp(Round(wanted), 1, 4);
        Span<Diagram> kinds =
        [
            Diagram.Orbit, Diagram.Starmap, Diagram.Lattice, Diagram.Cell, Diagram.Molecule, Diagram.Detector, Diagram.Feynman,
            Diagram.Paths, Diagram.Draft, Diagram.Shower, Diagram.Decay, Diagram.Bubble, Diagram.Spectrum, Diagram.Penguin,
            Diagram.Box, Diagram.Collider, Diagram.Potential, Diagram.Running, Diagram.Cherenkov,
        ];
        Span<int> sides = [0, 1, 2, 3];
        Shuffle(kinds, ref rng);
        Shuffle(sides, ref rng);
        var shapes = new List<Shape>();
        var under = new Pen(shapes, null, rng.Between(-.35, .35) * w, rng.Between(-.35, .35) * h,
            reach * (interlude ? .6 : .85) * rng.Between(.85, 1.2), rng.Between(-.3, .3), 0, 0, .75, 2.6);
        Draw(kinds[total], under, ref rng);

        ReadOnlySpan<Point> stageSlots = [new(-.72, .3), new(.72, -.3), new(0, -.1)];
        for (int i = 0; i < total; i++)
        {
            token.ThrowIfCancellationRequested();
            double scale = (interlude ? 1.2 : Math.Clamp(reach * .36, 1, 2)) * rng.Between(.85, 1.15);
            double x, y;
            if (interlude)
            {
                var slot = stageSlots[i % stageSlots.Length];
                x = slot.X * w + rng.Between(-.25, .25);
                y = slot.Y * h + rng.Between(-.3, .3);
            }
            else if (i < slots.Length)
            {
                var slot = slots[i];
                double fit = rng.Between(.7, .95);
                scale = Math.Max(.8, slot.Scale * fit);
                x = slot.X + rng.Between(-1, 1) * slot.Scale * (1 - fit) * FigureReach;
                y = slot.Y + rng.Between(-1, 1) * slot.Scale * (1 - fit) * FigureReach;
            }
            else
            {
                double outward = scale * FigureReach + .2;
                int side = sides[i];
                double along = rng.Between(-.7, .7);
                x = side < 2 ? along * w : (side == 2 ? -1 : 1) * (w + outward);
                y = side < 2 ? (side == 0 ? 1 : -1) * (h + outward) : along * h;
            }
            var pen = new Pen(shapes, notes, x, y, scale, rng.Between(-.12, .12), .3 + i * .7);
            Draw(kinds[i], pen, ref rng);
        }
        if (shapes.Count > 240) shapes.RemoveRange(240, shapes.Count - 240);
        return shapes;
    }

    private static Slot[] FreeCells(double w, double h, double aspect, ref FoliaNativeStageText.Random rng)
    {
        double frameH = Math.Max(Math.Max(h, .6), Math.Max(w, .8) / aspect) * 1.1 * 1.15;
        double frameW = frameH * aspect;
        double cell = Math.Clamp(Math.Min(frameW, frameH) / 1.1, 2.4, 5);
        int columns = Math.Max(1, Round(frameW * 2 / cell));
        int rows = Math.Max(1, Round(frameH * 2 / cell));
        double cellW = frameW * 2 / columns, cellH = frameH * 2 / rows;
        var cells = new List<Slot>();
        for (int row = 0; row < rows; row++)
        for (int column = 0; column < columns; column++)
        {
            double x = -frameW + column * cellW, y = -frameH + row * cellH;
            if (x < w + .15 && x + cellW > -w - .15 && y < h + .15 && y + cellH > -h - .15) continue;
            cells.Add(new(x + cellW / 2, y + cellH / 2, Math.Min(2.4, Math.Min(cellW, cellH) / (2 * FigureReach))));
        }
        Slot[] result = cells.ToArray();
        Shuffle(result.AsSpan(), ref rng);
        return result;
    }

    private static List<Shape> Backdrop(Rect bounds, bool interlude, int lineIndex, double time, List<Note> notes,
        ref FoliaNativeStageText.Random rng)
    {
        double w = bounds.Width / 2, h = bounds.Height / 2, reach = Math.Max(Math.Max(w, h), 2);
        var shapes = new List<Shape>();
        switch ((int)(rng.Next() * 6))
        {
            case 0 or 1:
                bool upright = rng.Next() < .3;
                double half = (upright ? w : h) * rng.Between(.3, .75);
                double shift = (upright ? w : h) * rng.Between(-.7, .7);
                double tone = rng.Between(.3, .5);
                double roll = (upright ? Math.PI / 2 : 0) + (rng.Next() < .4 ? rng.Between(-.2, .2) : 0);
                shapes.Add(new(Bar, upright ? shift : 0, upright ? 0 : shift, reach * 9, half, Rotation: roll, Tone: tone));
                break;
            case 2:
                double pitch = Math.Max(1, reach / 3.5);
                int columns = (int)Math.Min(7, Math.Ceiling((w + pitch * 2) / pitch));
                int rows = (int)Math.Min(5, Math.Ceiling((h + pitch * 2) / pitch));
                for (int column = -columns; column <= columns; column++)
                    shapes.Add(new(Bar, X: column * pitch, SizeX: rows * pitch, SizeY: .022, Rotation: Math.PI / 2, Tone: column == 0 ? .8 : .4));
                for (int row = -rows; row <= rows; row++)
                    shapes.Add(new(Bar, Y: row * pitch, SizeX: columns * pitch, SizeY: .022, Tone: row == 0 ? .8 : .4));
                break;
            case 3:
                double cx = rng.Sign() * (w + reach * .6), cy = rng.Sign() * (h + reach * .4);
                for (int ring = 1; ring <= 5; ring++)
                    shapes.Add(new(Arc, cx, cy, reach * .7 * ring / ArcAt, 2.5, Parameter: 1, Tone: .55));
                break;
            case 4:
                double spacing = Math.Max(.9, reach / 3);
                double skew = rng.Next() < .5 ? .5 : 0;
                for (int row = -2; row <= 2; row++)
                for (int column = -3; column <= 3; column++)
                    shapes.Add(new(Blob, (column + (row % 2 == 0 ? 0 : skew)) * spacing, row * spacing * .87, .2, .2, Tone: 1));
                break;
        }
        if (interlude) return shapes;

        var pen = new Pen(shapes, notes, 0, 0, 1, 0, 0);
        double left = -w - .1, right = w + .1, size = Math.Clamp(reach * .07, .2, .34);
        switch ((int)(rng.Next() * 5))
        {
            case 0 or 1:
                pen.Line(left, h + .3, right, h + .3, 0, 2.6);
                pen.Line(left, -h - .3, right, -h - .3);
                pen.Write(Pad(lineIndex), left, h + .3 + size * .95, size);
                pen.Write(Timecode(time), right, -h - .3 - size * .95, size, 1);
                break;
            case 2:
                ReadOnlySpan<int> signs = [-1, 1];
                foreach (int sx in signs)
                foreach (int sy in signs)
                {
                    double x = sx * (w + .3), y = sy * (h + .3);
                    pen.Line(x + sx * .12, y, x + sx * .5, y);
                    pen.Line(x, y + sy * .12, x, y + sy * .5);
                }
                pen.Write(Pad(lineIndex) + " — " + Timecode(time), 0, -h - .3 - size * 1.1, size, .5);
                break;
            case 3:
                double border = left - .3;
                pen.Line(border, -h, border, h, 0, 1.8);
                for (int tick = 0; tick <= 4; tick++)
                {
                    double y = -h + tick * h / 2;
                    pen.Line(border, y, border + (tick % 2 == 0 ? .22 : .12), y);
                }
                pen.Write(Pad(lineIndex) + " / " + Timecode(time), border - size * .9, h, size, 1, Math.PI / 2);
                break;
        }
        return shapes;
    }

    private static string Timecode(double seconds) => Pad(seconds / 60) + ":" + Pad(seconds % 60);
    private static string Pad(double value) => Math.Max(0, Math.Floor(value)).ToString("00", CultureInfo.InvariantCulture);

    private static int Round(double value)
    {
        double lower = Math.Floor(value);
        return (int)(value - lower >= .5 ? lower + 1 : lower);
    }

    private static T Choose<T>(ReadOnlySpan<T> values, ref FoliaNativeStageText.Random rng) =>
        values[Math.Min(values.Length - 1, (int)(rng.Next() * values.Length))];

    private static void Shuffle<T>(Span<T> values, ref FoliaNativeStageText.Random rng)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int other = (int)(rng.Next() * (i + 1));
            (values[i], values[other]) = (values[other], values[i]);
        }
    }

    private sealed class Pen(List<Shape> shapes, List<Note>? notes, double cx, double cy, double scale, double roll,
        double delay, double ink = 1, double tone = 0, double heavy = 1)
    {
        private readonly double _cos = Math.Cos(roll), _sin = Math.Sin(roll);
        private int _stroke;

        private Point At(double x, double y) => new(cx + (x * _cos - y * _sin) * scale, cy + (x * _sin + y * _cos) * scale);
        private double Born() => delay + (_stroke++ / 3) * .2;

        internal void Line(Point a, Point b, double dashes = 0, double weight = 1) => Line(a.X, a.Y, b.X, b.Y, dashes, weight);
        internal void Line(double x0, double y0, double x1, double y1, double dashes = 0, double weight = 1)
        {
            Point a = At(x0, y0), b = At(x1, y1);
            shapes.Add(new(Bar, (a.X + b.X) / 2, (a.Y + b.Y) / 2, double.Hypot(b.X - a.X, b.Y - a.Y) / 2,
                Stroke * weight * heavy, dashes, Born(), Math.Atan2(b.Y - a.Y, b.X - a.X), ink, tone));
        }

        internal void Wave(double x0, double y0, double x1, double y1, int halfWaves, double amplitude)
        {
            Point a = At(x0, y0), b = At(x1, y1);
            shapes.Add(new(FoliaMetaphorShapes.Wave, (a.X + b.X) / 2, (a.Y + b.Y) / 2, double.Hypot(b.X - a.X, b.Y - a.Y) / 2,
                amplitude * scale / WaveAmp + Stroke * 3, halfWaves, Born(), Math.Atan2(b.Y - a.Y, b.X - a.X), ink,
                tone + (heavy > 1 ? .2 : 0)));
        }

        internal void Arc(double x, double y, double radius, double mid = 0, double half = Math.PI, double weight = 1)
        {
            Point at = At(x, y);
            shapes.Add(new(FoliaMetaphorShapes.Arc, at.X, at.Y, radius * scale / ArcAt, weight * heavy, Math.Min(1, half / Math.PI),
                Born(), mid + roll, ink, tone));
        }

        internal void Dot(Point point, double radius) => Dot(point.X, point.Y, radius);
        internal void Dot(double x, double y, double radius)
        {
            Point at = At(x, y);
            double size = radius * scale / BlobCore;
            shapes.Add(new(Blob, at.X, at.Y, size, size, Born: Born(), Ink: ink, Tone: tone));
        }

        internal void Orbiter(double x, double y, double orbit, double radius, double speed, double phase)
        {
            Point at = At(x, y);
            double size = radius * scale / BlobCore;
            shapes.Add(new(Blob, at.X, at.Y, size, size, Born: Born(), Ink: ink, Tone: tone, PhaseX: phase,
                Orbit: orbit * scale, OrbitSpeed: speed, Steady: true));
        }

        internal void Arrow(double x0, double y0, double x1, double y1, double at = .55)
        {
            Line(x0, y0, x1, y1);
            double angle = Math.Atan2(y1 - y0, x1 - x0);
            double x = x0 + (x1 - x0) * at, y = y0 + (y1 - y0) * at;
            Line(x, y, x - Math.Cos(angle + .45) * .11, y - Math.Sin(angle + .45) * .11);
            Line(x, y, x - Math.Cos(angle - .45) * .11, y - Math.Sin(angle - .45) * .11);
        }

        internal void Write(string text, double x, double y, double size, double align = 0, double rotation = 0)
        {
            Point at = At(x, y);
            double born = Born();
            notes?.Add(new(text, at.X, at.Y, size * scale, rotation + roll, align, born));
        }
    }
}
