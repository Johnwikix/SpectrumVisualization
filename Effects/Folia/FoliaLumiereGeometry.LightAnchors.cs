using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiereGeometry
{
    internal readonly record struct LightAnchors(Vector2 Upper, Vector2 Lower);

    private static IReadOnlyDictionary<FoliaGlyph, LightAnchors> PlanLightAnchors(FoliaTextAtlas atlas, CancellationToken token)
    {
        if (atlas.PrivateLumiereAnchors is { } privateAnchors)
            return privateAnchors;
        var anchors = new Dictionary<FoliaGlyph, LightAnchors>(atlas.CharacterGlyphs.Count);
        foreach (var cached in atlas.SharedGlyphs)
        {
            token.ThrowIfCancellationRequested();
            var source = cached.Source;
            if (source.Outline.Edges.Length > 0)
                anchors.TryAdd(cached.Glyph, ChooseAnchors(source.Outline.Edges, new(source.Width, source.Height), new(source.X, source.Y)));
        }
        return anchors;
    }

    internal static LightAnchors FindTileLightAnchors(ReadOnlySpan<Half> distances, int width, int height, int padding)
    {
        // Private atlas tiles already contain the exact signed distance in alpha. Retain
        // its zero crossings before the CPU buffer is handed to the uploader.
        Vector2 size = new(width, height);
        var upper = new NearestOutlinePoint(size * new Vector2(.77f, .32f));
        var lower = new NearestOutlinePoint(size * new Vector2(.77f, .68f));
        int inset = padding - 2;
        int stride = width * 4;
        for (int y = inset; y < height - inset - 1; y++)
        for (int x = inset; x < width - inset - 1; x++)
        {
            int at = y * stride + x * 4 + 3;
            float d = (float)distances[at] - .5f;
            float right = (float)distances[at + 4] - .5f;
            float down = (float)distances[at + stride] - .5f;
            if ((d < 0) != (right < 0))
            {
                Vector2 p = new(x + .5f + d / (d - right), y + .5f);
                upper.Consider(p);
                lower.Consider(p);
            }
            if ((d < 0) != (down < 0))
            {
                Vector2 p = new(x + .5f, y + .5f + d / (d - down));
                upper.Consider(p);
                lower.Consider(p);
            }
        }
        return new(upper.Point / size, lower.Point / size);
    }

    private static LightAnchors ChooseAnchors(ReadOnlySpan<FoliaGpuEdge> edges, Vector2 size, Vector2 offset)
    {
        // Sample positions on the same curves that generate the glyph distance field.
        // Choose two locations so a repeated glyph need not flash at the same point.
        var upper = new NearestOutlinePoint(size * new Vector2(.77f, .32f));
        var lower = new NearestOutlinePoint(size * new Vector2(.77f, .68f));
        foreach (ref readonly var edge in edges)
        {
            Vector2 a = new(edge.Points.X, edge.Points.Y), b = new(edge.Points.Z, edge.Points.W);
            Vector2 c = new(edge.Control.X, edge.Control.Y), d = new(edge.Control.Z, edge.Control.W);
            for (int i = 0; i <= 4; i++)
            {
                float t = i * .25f;
                var ab = Vector2.Lerp(a, b, t);
                Vector2 point = ab;
                if (edge.Meta.Y >= 2)
                {
                    var bc = Vector2.Lerp(b, c, t);
                    point = Vector2.Lerp(ab, bc, t);
                    if (edge.Meta.Y >= 3)
                        point = Vector2.Lerp(point, Vector2.Lerp(bc, Vector2.Lerp(c, d, t), t), t);
                }
                point += offset;
                upper.Consider(point);
                lower.Consider(point);
            }
        }
        return new(upper.Point / size, lower.Point / size);
    }

    private struct NearestOutlinePoint(Vector2 target)
    {
        private float _distance = float.PositiveInfinity;
        internal Vector2 Point { get; private set; }

        internal void Consider(Vector2 point)
        {
            float distance = Vector2.DistanceSquared(point, target);
            if (distance < _distance)
            {
                _distance = distance;
                Point = point;
            }
        }
    }

    internal Vector2 LightAnchor(int glyph) => _lines[_activeLine].Glyphs[glyph].LightAnchor;

    private static Vector2 LightAnchorPosition(in Pose pose, in FoliaGlyph glyph, Vector2 uv)
    {
        // Match FoliaPainter.GlyphCentered, including its advance-based center and letter spacing.
        float x = (glyph.BearingX + glyph.Width * uv.X - (glyph.Advance + LetterSpacing) * .5f) * pose.Font;
        float y = (glyph.CanvasCenterY + glyph.Height * (uv.Y - .5f)) * pose.Font;
        float c = MathF.Cos(pose.Rotation), s = MathF.Sin(pose.Rotation);
        return pose.Position + new Vector2(x * c - y * s, x * s + y * c);
    }

    internal Vector2 LightAnchorPosition(int glyph, in Pose pose)
        => LightAnchorPosition(pose, _lyrics[_activeLine].Glyphs[glyph].Glyph, LightAnchor(glyph));
}
