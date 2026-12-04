// Arc subdivision follows Blink SVGPathNormalizer.
// https://chromium.googlesource.com/chromium/src/+/main/third_party/blink/renderer/core/svg/svg_path_parser.cc
// Copyright (C) 2002, 2003 The Karbon Developers
// Copyright (C) 2006 Alexander Kellett
// Copyright (C) 2006, 2007 Rob Buis
// Copyright (C) 2007, 2009 Apple Inc.
// Copyright (C) 2010 Research In Motion Limited
// SPDX-License-Identifier: LGPL-2.1-or-later
// See BLINK-LICENSE.txt.
using System.Numerics;

internal static class SvgArc
{
    internal static void Add(SvgPathTrace path, Vector2 from, Vector2 to, double radiusX, double radiusY,
        double rotation, bool large, bool sweep)
    {
        if (from == to || radiusX == 0 || radiusY == 0)
        {
            path.LineTo(to);
            return;
        }

        // Map the endpoints into an origin-centered unit circle. Grow the
        // radii if the requested ellipse cannot connect the two points.
        radiusX = Math.Abs(radiusX);
        radiusY = Math.Abs(radiusY);
        (double sin, double cos) = Math.SinCos(rotation * Math.PI / 180);
        Vector2 half = (from - to) * 0.5f;
        double x = (cos * half.X + sin * half.Y) / radiusX;
        double y = (-sin * half.X + cos * half.Y) / radiusY;
        double radiusScale = x * x + y * y;
        if (radiusScale > 1)
        {
            double factor = Math.Sqrt(radiusScale);
            radiusX *= factor;
            radiusY *= factor;
            x /= factor;
            y /= factor;
            radiusScale = 1;
        }

        double offset = (large == sweep ? -1 : 1) * Math.Sqrt(Math.Max(0, (1 - radiusScale) / radiusScale));
        double centerX = offset * y;
        double centerY = -offset * x;
        double angle = Math.Atan2(y - centerY, x - centerX);
        double span = Math.Atan2(-y - centerY, -x - centerX) - angle;
        if (sweep && span < 0)
            span += Math.Tau;
        if (!sweep && span > 0)
            span -= Math.Tau;
        // Blink allows a small angular margin at exact quarter turns.
        int pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(span) / (Math.PI / 2 + 0.001)));
        double pieceSpan = span / pieces;
        double tangent = 4d / 3 * Math.Tan(pieceSpan / 4);
        Vector2 midpoint = (from + to) * 0.5f;
        for (int i = 0; i < pieces; i++)
        {
            (double startSin, double startCos) = Math.SinCos(angle + i * pieceSpan);
            (double endSin, double endCos) = Math.SinCos(angle + (i + 1) * pieceSpan);
            path.CubicTo(
                Map(startCos - tangent * startSin, startSin + tangent * startCos),
                Map(endCos + tangent * endSin, endSin - tangent * endCos),
                i == pieces - 1 ? to : Map(endCos, endSin));
        }

        Vector2 Map(double u, double v)
        {
            double px = (u + centerX) * radiusX;
            double py = (v + centerY) * radiusY;
            return new((float)(midpoint.X + cos * px - sin * py), (float)(midpoint.Y + sin * px + cos * py));
        }
    }
}
