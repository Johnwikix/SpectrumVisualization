// Adapted from Blink PathTraversalState, Copyright (C) 2006, 2007 Eric Seidel.
// https://chromium.googlesource.com/chromium/src/+/main/third_party/blink/renderer/platform/graphics/path_traversal_state.cc
// SPDX-License-Identifier: LGPL-2.1-or-later
// See BLINK-LICENSE.txt.
using System.Numerics;

internal sealed class SvgPathTrace
{
    private readonly List<Chord> _chords = [];
    private Vector2 _current;
    private Vector2 _subpathStart;

    private readonly record struct Chord(Vector2 Start, Vector2 End, float Distance);

    internal float Length { get; private set; }

    internal void MoveTo(Vector2 point)
    {
        _chords.Add(new(point, point, Length));
        _subpathStart = _current = point;
    }

    internal void LineTo(Vector2 point)
    {
        Length += Distance(_current, point);
        _chords.Add(new(_current, point, Length));
        _current = point;
    }

    internal void Close() => LineTo(_subpathStart);

    internal void CubicTo(Vector2 first, Vector2 second, Vector2 end)
    {
        double scale = (MagnitudeSquared(_current) + MagnitudeSquared(first) +
            MagnitudeSquared(second) + MagnitudeSquared(end)) / 16;
        if (scale < 1e-16)
        {
            _current = end;
            return;
        }

        // Keep the subdivision sum in segment-relative floats. This preserves
        // the rounding when a path chains multiple cubic curves and straight lines.
        float segmentStart = Length;
        float segmentLength = 0;
        Split(_current, first, second, end, 0);
        _current = end;
        Length = segmentStart + segmentLength;

        void Split(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int depth)
        {
            float perimeter = Distance(a, b) + Distance(b, c) + Distance(c, d);
            double error = perimeter - Distance(a, d);
            if (depth < 20 && error * error > scale * 1e-16)
            {
                Vector2 ab = (a + b) * 0.5f;
                Vector2 bc = (b + c) * 0.5f;
                Vector2 cd = (c + d) * 0.5f;
                Vector2 leftInner = (ab + bc) * 0.5f;
                Vector2 rightInner = (bc + cd) * 0.5f;
                Vector2 middle = (leftInner + rightInner) * 0.5f;
                Split(a, ab, leftInner, middle, depth + 1);
                Split(middle, rightInner, cd, d, depth + 1);
                return;
            }
            segmentLength += perimeter;
            _chords.Add(new(a, d, segmentStart + segmentLength));
        }
    }

    internal Vector2 PointAt(float distance)
    {
        foreach (Chord chord in _chords)
        {
            if (chord.Distance < distance)
                continue;

            Vector2 span = chord.End - chord.Start;
            float angle = MathF.Atan2(span.Y, span.X);
            return chord.End + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (distance - chord.Distance);
        }
        return _current;
    }

    private static double MagnitudeSquared(Vector2 point) =>
        (double)point.X * point.X + (double)point.Y * point.Y;

    private static float Distance(Vector2 a, Vector2 b) => (float)Math.Sqrt(MagnitudeSquared(b - a));
}
