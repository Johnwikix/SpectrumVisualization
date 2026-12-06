using System;
using System.Collections.Generic;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    private enum PhrasePrimitive { Rectangle, Ellipse, Triangle }

    private readonly record struct PhraseMark(PhrasePrimitive Primitive, bool Accent, float Opacity,
        Vector2 First, Vector2 Second, Vector2 Third = default);

    private sealed record PhraseStencil(PhraseMark[][] Marks, Vector2 TextPosition, float TextSize, bool Outline)
    {
        internal PhraseStencil(PhraseMark[][] marks) : this(marks, default, 0, false) { }
        internal PhraseStencil(float x, float y, float size, bool outline) : this([], new(x, y), size, outline) { }
    }

    private sealed record PhraseMotif(PhraseKind Kind, float Chance, float Along, float Side,
        float Twist, float[] Exposures, PhraseStencil[] Stencils);

    private readonly record struct PhraseGroup(PhraseMotif Motif, Vector2 Origin, float Size, float Rate, float Angle);

    private sealed record PhraseArt(PhraseGroup[] Groups, double[] Onsets, FoliaGlyph Lead, float LeadAnchorY,
        Vector3 Ink, Vector3 Accent);

    private struct PhrasePose
    {
        internal Vector2 Offset, Scale;
        internal float Angle, Alpha;
    }

    private static PhraseArt? PreparePhraseArt(Letter[] letters, Vector2 minimum, Vector2 maximum,
        float font, uint shotSeed, Vector3 accent, bool vertical = false)
    {
        double probability = 0;
        foreach (var motif in PhraseMotifs)
            probability += motif.Chance;
        double density = 1.41 / probability;
        var groups = new List<PhraseGroup>();
        for (int index = 0; index < PhraseMotifs.Length; index++)
        {
            var motif = PhraseMotifs[index];
            if (Roll(shotSeed, index, 2401) >= motif.Chance * density) continue;
            float padding = font * (.24f + .20f * F(shotSeed, index, 2407));
            Vector2 origin = vertical
                ? new(motif.Side < 0 ? maximum.X + padding : minimum.X - padding, float.Lerp(minimum.Y, maximum.Y, motif.Along))
                : new(float.Lerp(minimum.X, maximum.X, motif.Along), motif.Side < 0 ? minimum.Y - padding : maximum.Y + padding);
            groups.Add(new(motif, origin, Math.Clamp(font / 100, .24f, 1.8f),
                2.6f + 1.4f * F(shotSeed, index, 2423), vertical ? MathF.PI * .5f : 0));
        }
        if (groups.Count == 0) return null;
        Letter lead = letters[0];
        foreach (ref readonly var letter in letters.AsSpan())
        {
            if (!letter.IsLetterOrDigit) continue;
            lead = letter;
            break;
        }
        var onsets = new double[letters.Length];
        for (int i = 0; i < onsets.Length; i++) onsets[i] = letters[i].Start;
        Array.Sort(onsets);
        return new(groups.ToArray(), onsets, lead.Texture, lead.AnchorY, letters[0].Color, accent);
    }

    private static void DrawPhraseArt(ref FoliaPainter painter, in Camera camera, Shot shot, double time)
    {
        if (shot.Art is not { } art) return;
        double start = art.Onsets[0];
        float phase = Clamp(Math.Min((time - start) / .38, (shot.Exit + FlashWindow - time) / FlashWindow));
        if (phase <= 0) return;
        float age = Cycles(Math.Min(time, shot.Exit) - start, 1, 1.3f, .8f);
        double lyricTime = start + age;
        int low = 0, high = art.Onsets.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (art.Onsets[middle] <= lyricTime) low = middle + 1;
            else high = middle;
        }
        int last = Math.Max(0, low - 1);
        float beat = Clamp(1 - (lyricTime - art.Onsets[last]) / .24);
        beat *= beat;
        foreach (ref readonly var group in art.Groups.AsSpan())
        {
            var motif = group.Motif;
            float clock = age * group.Rate;
            for (int index = 0; index < motif.Stencils.Length; index++)
            {
                float delay = index * .075f;
                float progress = Math.Max(0, (phase - delay) / (1 - delay));
                float open = Smooth(progress);
                if (open <= .001f) continue;
                int exposure = Math.Min(motif.Exposures.Length - 1, (int)(progress * motif.Exposures.Length));
                var pose = new PhrasePose
                {
                    Offset = new(0, (1 - open) * motif.Side * 18),
                    Angle = (1 - open) * motif.Twist,
                    Scale = new(.45f + .55f * open, .18f + .82f * open),
                    Alpha = open * motif.Exposures[exposure] * (.8f * .85f)
                };
                AnimatePhraseStencil(motif.Kind, index, clock, open, beat, ref pose);
                if (pose.Alpha > .001f)
                    DrawPhraseStencil(ref painter, camera, group, motif.Stencils[index], art, index, pose);
            }
        }
    }

    private static void DrawPhraseStencil(ref FoliaPainter painter, in Camera camera, in PhraseGroup group,
        PhraseStencil stencil, PhraseArt art, int index, in PhrasePose pose)
    {
        // The source plate's anisotropic scale precedes both rotations. Shape
        // centers, triangles and borrowed type all use that same transform.
        Vector2 origin = camera.Project(group.Origin + Rotate(pose.Offset * group.Size, group.Angle));
        Vector2 scale = pose.Scale * (group.Size * camera.Zoom);
        float angle = pose.Angle + group.Angle + camera.Angle;
        var (sin, cos) = MathF.SinCos(angle);
        Vector2 Transform(Vector2 point)
        {
            point *= scale;
            return origin + new Vector2(point.X * cos - point.Y * sin, point.X * sin + point.Y * cos);
        }

        if (stencil.TextSize > 0)
        {
            Vector3 color = index % 2 == 0 ? art.Ink : art.Accent;
            painter.WenflashGlyph(art.Lead, Transform(stencil.TextPosition), scale * stencil.TextSize, angle,
                color, pose.Alpha, 0, 0, stencil.Outline, 1.5f * group.Size * camera.Zoom, anchorY: art.LeadAnchorY);
            return;
        }

        foreach (var marks in stencil.Marks)
        foreach (ref readonly var mark in marks.AsSpan())
        {
            Vector3 color = mark.Accent ? art.Accent : art.Ink;
            float alpha = mark.Opacity * pose.Alpha;
            if (mark.Primitive == PhrasePrimitive.Triangle)
                painter.Triangle(Transform(mark.First), Transform(mark.Second), Transform(mark.Third), color, alpha);
            else
            {
                Vector2 size = mark.Second * scale;
                Vector2 topLeft = Transform(mark.First) - size * .5f;
                int kind = mark.Primitive == PhrasePrimitive.Ellipse ? 12 : 1;
                painter.Shape(kind, topLeft.X, topLeft.Y, size.X, size.Y, color, alpha, angle);
            }
        }
    }

    private static PhraseMark[] PhraseRect(bool accent, float alpha, float x, float y, float width, float height) =>
        [new(PhrasePrimitive.Rectangle, accent, alpha, new(x + width * .5f, y + height * .5f), new(width, height))];

    private static PhraseMark[] PhraseCircle(bool accent, float alpha, float x, float y, float radius) =>
        [new(PhrasePrimitive.Ellipse, accent, alpha, new(x, y), new(radius * 2))];

    private static PhraseMark[] PhrasePolygon(bool accent, float alpha, double[] points)
    {
        var indices = FoliaEarcut.Triangulate(points, [], default);
        var marks = new PhraseMark[indices.Length / 3];
        for (int i = 0; i < marks.Length; i++)
        {
            Vector2 Read(int index) => new((float)points[index * 2], (float)points[index * 2 + 1]);
            marks[i] = new(PhrasePrimitive.Triangle, accent, alpha, Read(indices[i * 3]),
                Read(indices[i * 3 + 1]), Read(indices[i * 3 + 2]));
        }
        return marks;
    }

    private static PhraseMark[] PhrasePath(bool accent, float width, bool closed, float[] flat)
    {
        var points = new Vector2[flat.Length / 2];
        for (int i = 0; i < points.Length; i++) points[i] = new(flat[i * 2], flat[i * 2 + 1]);
        return PhraseStroke(accent, width, closed, points);
    }

    private static PhraseMark[] PhraseArc(bool accent, float width, float x, float y, float radius, float start, float end)
    {
        int segments = Math.Max(2, (int)MathF.Ceiling(Math.Abs(end - start) * MathF.Sqrt(radius) * 1.3f));
        var points = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            var (sin, cos) = MathF.SinCos(float.Lerp(start, end, (float)i / segments));
            points[i] = new(x + cos * radius, y + sin * radius);
        }
        return PhraseStroke(accent, width, false, points);
    }

    private static PhraseMark[] PhraseCubic(bool accent, float width, float[] flat)
    {
        const int samples = 16;
        int curves = (flat.Length - 2) / 6;
        var points = new Vector2[1 + curves * samples];
        points[0] = new(flat[0], flat[1]);
        for (int i = 0; i < curves; i++)
        {
            int first = i * 6;
            Vector2 begin = new(flat[first], flat[first + 1]), firstControl = new(flat[first + 2], flat[first + 3]);
            Vector2 secondControl = new(flat[first + 4], flat[first + 5]), end = new(flat[first + 6], flat[first + 7]);
            for (int j = 1; j <= samples; j++)
            {
                float t = (float)j / samples, remain = 1 - t;
                points[i * samples + j] = begin * (remain * remain * remain) + firstControl * (3 * remain * remain * t)
                    + secondControl * (3 * remain * t * t) + end * (t * t * t);
            }
        }
        return PhraseStroke(accent, width, false, points);
    }

    private static PhraseMark[] PhraseStroke(bool accent, float width, bool closed, ReadOnlySpan<Vector2> points)
    {
        // Tessellate straight joins at initialization, with the source path's
        // centered stroke and butt caps. The render thread only places triangles.
        int count = points.Length;
        int segments = closed ? count : count - 1;
        var normals = new Vector2[segments];
        var offsets = new Vector2[count];
        for (int i = 0; i < segments; i++)
        {
            var segment = points[(i + 1) % count] - points[i];
            normals[i] = new Vector2(-segment.Y, segment.X) / Math.Max(.0001f, segment.Length());
        }
        for (int i = 0; i < count; i++)
        {
            Vector2 before = normals[i == 0 ? closed ? segments - 1 : 0 : i - 1];
            Vector2 after = normals[i == count - 1 ? closed ? i : segments - 1 : i];
            Vector2 join = before + after;
            float length = join.Length();
            if (length <= .0001f) { offsets[i] = after * (width * .5f); continue; }
            join /= length;
            offsets[i] = join * (width * .5f / Math.Max(.1f, Vector2.Dot(join, after)));
        }
        var marks = new PhraseMark[segments * 2];
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % count;
            Vector2 left = points[i] + offsets[i], right = points[i] - offsets[i];
            Vector2 nextLeft = points[next] + offsets[next], nextRight = points[next] - offsets[next];
            marks[i * 2] = new(PhrasePrimitive.Triangle, accent, 1, left, right, nextLeft);
            marks[i * 2 + 1] = new(PhrasePrimitive.Triangle, accent, 1, right, nextRight, nextLeft);
        }
        return marks;
    }
}
