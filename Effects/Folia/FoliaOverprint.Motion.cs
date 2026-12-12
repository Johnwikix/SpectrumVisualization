using System;
using System.Numerics;
using static WinExSpectrumTest.Effects.Folia.FoliaPainter;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaOverprint
{
    private readonly record struct Pose(Vector3 Center, float Size, float Yaw, float Pitch, float Roll);

    private static Pose PoseAt(Phrase phrase, in Camera camera, int index, float phase, float sung, float peel, bool lead)
    {
        ref readonly var word = ref phrase.Words[index];
        Vector2 point = word.Center - camera.Focus;
        float swing = 0;
        if (phase < 1)
        {
            // Start at rest and shed velocity quickly. Only an accent carries
            // enough momentum to pass its resting position before settling.
            float x = 9 * phase;
            float response = (1 + x - (lead ? .37f : .10f) * x * x) * MathF.Exp(-x);
            // Timed words start closer to their resting pose, without a pre-roll.
            swing = response * Coast((phase - .7f) / .3f) * camera.Travel * (phrase.WordSynced ? .45f : 1);
        }
        float side = (index & 1) == 0 ? -1 : 1;
        float roll = word.Spin * swing;
        float yaw = 0, pitch = 0, z = 0;
        float size = word.Size * (1 + sung * (word.Count == 1 ? .065f : .027f) * camera.Travel);
        float bend = camera.Follow * (1 - camera.Punch) * .63f;
        switch (phrase.Shot)
        {
            case Shot.Orbit:
                // The ribbon wraps away from the viewer on either side of the active word.
                // Use the tangent for each face, then flatten the ribbon for the full line.
                const float curvature = .27f;
                float arc = Math.Clamp(point.X * curvature, -1.05f, 1.05f);
                var (sin, cos) = MathF.SinCos(arc);
                point.X += (sin - arc) / curvature * bend + swing * 1.24f;
                point.Y += swing * word.Spin * .55f;
                z = (1 - cos) / curvature * bend + swing;
                yaw = arc * bend + .87f * swing;
                break;
            case Shot.Fold:
                float edge = word.Center.Y < 0 ? -1 : 1;
                pitch = edge * (swing * 1.02f + .27f * bend);
                point.Y += edge * swing * 1.03f;
                point.X += swing * word.Spin * .6f;
                z = Math.Abs(point.Y) * .37f * bend - .38f * swing;
                roll += edge * swing * .26f;
                break;
            case Shot.Rush:
                point += phrase.Flow * (swing * .86f);
                z = -.72f * swing;
                size *= 1 + .36f * swing;
                yaw = -side * swing * .54f;
                roll += swing * .49f;
                break;
            case Shot.Split:
                point.X += side * swing * 1.64f;
                point.Y -= side * (swing * .58f + .16f * bend);
                yaw = side * swing * .95f;
                roll -= side * swing * .54f;
                z = -.58f * swing;
                break;
        }

        // The accented word pushes neighbouring words back through the plane.
        if (lead)
        {
            z -= .17f * camera.Punch;
            roll += word.Spin * camera.Recoil * .08f;
        }
        else
        {
            point *= 1 + .2f * camera.Punch;
            z += .68f * camera.Punch;
        }
        point.Y -= sung * .041f * camera.Travel * (1 - camera.Punch);
        float fling = peel * camera.Travel;
        point += new Vector2(word.Spin, side) * (fling * .83f);
        roll += fling * (word.Spin + side * .48f);
        yaw += fling * side * 1.32f;
        z -= 1.2f * fling;
        // Near the edges the viewing ray is already oblique. Limit the extra tilt
        // so a rolling word cannot pass edge-on and show its reversed face.
        float distance = Math.Max(.5f, FocalDistance + z);
        float tiltLimit = 1.32f / (1 + 1.42f * point.Length() / distance);
        float tilt = MathF.Sqrt(yaw * yaw + pitch * pitch);
        float limit = tilt > tiltLimit ? tiltLimit / tilt : 1;
        yaw *= limit / Math.Max(1, word.Width * .78f);
        return new(new(point, z), size, yaw, pitch * limit, roll);
    }

    private static void PrintAccent(ref FoliaPainter painter, Phrase phrase, in Camera camera,
        double time, ReadOnlySpan<Vector3> palette)
    {
        // Let the outline follow the shot: radiate from the curved ribbon, open
        // across the fold, or separate along the axis of the incoming word.
        ref readonly var accent = ref phrase.Words[phrase.Accent];
        float age = (float)(time - accent.Start);
        float t = 1 - Coast(age / .96f);
        float opacity = Ease(age / .12f) * camera.Emphasis * (1 - camera.Exit) * (1 - .65f * t) * .46f;
        if (opacity <= .001f) return;
        for (int layer = 0; layer < 2; layer++)
        {
            float side = layer == 0 ? 1 : -1;
            float angle = camera.Roll;
            Vector2 axis = camera.Right * side;
            Vector2 shift = default;
            float zoom = 1;
            switch (phrase.Shot)
            {
                case Shot.Orbit:
                    angle += phrase.Tilt * (.9f + t) * side;
                    zoom = 1.68f + t * 1.6f;
                    break;
                case Shot.Fold:
                    shift = new Vector2(-axis.Y, axis.X) * (.5f + t);
                    angle += side * t * .56f;
                    zoom = 1.25f;
                    break;
                case Shot.Rush:
                    shift = new Vector2(-axis.Y, axis.X) * 1.08f + axis * (.78f - t * 1.7f);
                    break;
                case Shot.Split:
                    shift = axis * (.76f + t * 1.15f);
                    zoom = 1.1f + .4f * t;
                    break;
            }
            var (sin, cos) = MathF.SinCos(angle);
            float font = camera.Font * zoom;
            Vector3 ink = layer == 0 ? accent.Color ?? palette[3] : palette[2];
            foreach (ref readonly var letter in phrase.Letters.AsSpan(accent.First, accent.Count))
            {
                Vector2 center = camera.Origin + shift * camera.Font + new Vector2(cos, sin) * (letter.Offset * font * accent.Size);
                painter.GlyphCentered(letter.Glyph, center.X, center.Y, font * accent.Size, ink, opacity,
                    angle, outline: true, outlineWidth: Math.Max(.8f, camera.Font * .008f));
            }
        }
    }

    private const float FocalDistance = 1 / .34f;

    // For a fast approach the near end of a word can start outside the frame.
    // Back the whole word away just enough to fit both ends of its baseline,
    // then release that constraint as it lands. Keep the trails free to overshoot.
    private static float EntranceDepth(Vector3 point, in Camera camera, float width)
    {
        float room = point.X < 0 ? camera.Origin.X : width - camera.Origin.X;
        float scale = Math.Abs(point.X) * camera.Font / Math.Max(1, room - width * .025f);
        return (scale - 1) * FocalDistance - point.Z;
    }

    private static void Project(ref FoliaPainter painter, in Camera camera, ReadOnlySpan<Letter> letters,
        in Pose pose, Vector3 ink, float alpha, float glow, bool face = false, float arrival = 0)
    {
        var (sy, cy) = MathF.SinCos(pose.Yaw);
        var (sp, cp) = MathF.SinCos(pose.Pitch);
        var (sr, cr) = MathF.SinCos(pose.Roll + camera.Roll);
        Vector3 right = new Vector3(cr * cy, sr * cy, sy) * pose.Size;
        Vector3 down = new Vector3(-sr * cp - cr * sy * sp, cr * cp - sr * sy * sp, cy * sp) * pose.Size;
        float sin = camera.Right.Y, cos = camera.Right.X;
        var center = new Vector3(cos * pose.Center.X - sin * pose.Center.Y,
            sin * pose.Center.X + cos * pose.Center.Y, pose.Center.Z);
        if (arrival > 0)
        {
            Vector3 left = center + right * (letters[0].Offset - letters[0].Glyph.Advance * .5f);
            Vector3 end = center + right * (letters[^1].Offset + letters[^1].Glyph.Advance * .5f);
            float depth = Math.Max(EntranceDepth(left, camera, painter.Width), EntranceDepth(end, camera, painter.Width));
            center.Z += Math.Max(0, depth) * arrival;
        }
        foreach (ref readonly var letter in letters)
        {
            var glyph = letter.Glyph;
            Vector3 a = center + right * (letter.Offset + glyph.BearingX - glyph.Advance * .5f)
                + down * (glyph.CanvasCenterY - glyph.Height * .5f);
            Vector3 b = a + right * glyph.Width;
            Vector3 d = a + down * glyph.Height;
            Vector3 c = d + right * glyph.Width;
            // Retain per-corner clip W for the stage shader's perspective-correct atlas lookup.
            Vector4 depth = Vector4.Max(new(.18f), Vector4.One + new Vector4(a.Z, b.Z, c.Z, d.Z) / FocalDistance);
            Vector2 tl = camera.Origin + new Vector2(a.X, a.Y) * (camera.Font / depth.X);
            Vector2 tr = camera.Origin + new Vector2(b.X, b.Y) * (camera.Font / depth.Y);
            Vector2 br = camera.Origin + new Vector2(c.X, c.Y) * (camera.Font / depth.Z);
            Vector2 bl = camera.Origin + new Vector2(d.X, d.Y) * (camera.Font / depth.W);
            if (tl.X < 0 && tr.X < 0 && br.X < 0 && bl.X < 0 ||
                tl.Y < 0 && tr.Y < 0 && br.Y < 0 && bl.Y < 0 ||
                tl.X > painter.Width && tr.X > painter.Width && br.X > painter.Width && bl.X > painter.Width ||
                tl.Y > painter.Height && tr.Y > painter.Height && br.Y > painter.Height && bl.Y > painter.Height) continue;
            painter.GlyphQuad(glyph, tl, tr, br, bl, depth, ink, alpha, glow, paperWhite: face ? 1 : 0);
        }
    }
}
