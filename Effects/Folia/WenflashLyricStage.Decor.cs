using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    private static void DrawLineBlock(ref FoliaPainter painter, in Camera camera, Shot shot, double time)
    {
        double age = time - shot.Letters[0].Start;
        if (age < 0 || age >= .45) return;
        float boundary = float.Lerp(shot.Minimum.X, shot.Maximum.X, Clamp(age / .45));
        Vector2 size = new(shot.Maximum.X - boundary, shot.Maximum.Y - shot.Minimum.Y);
        Vector2 center = new(boundary + size.X * .5f, shot.Minimum.Y + size.Y * .5f);
        float zoom = MathF.Pow(1 + F(shot.Seed, 0, 619) * 2,
            1 - Clamp(age / Math.Max(.08, Math.Min(.6, shot.Reveal - shot.Start))));
        Vector2 pivot = (shot.Maximum + shot.Minimum) * .5f;
        center = pivot + (center - pivot) * zoom;
        PaintAt(shot.Seed, 0, age, true, out float alpha);
        Rect(ref painter, camera, center, size * zoom, shot.Letters[0].Color, alpha);
    }

    private void DrawGlyphAccent(ref FoliaPainter painter, in Camera camera, Shot shot, in Letter letter,
        int index, Vector2 point, float rotation, Vector2 scale, double age, float alpha)
    {
        if (!letter.IsLetterOrDigit || Roll(shot.Seed, index, 1301) >= .35) return;
        float a = Clamp((age - .24) / .5) * alpha * .8f * .9f;
        if (a <= .005f) return;
        float size = letter.Font * .16f * 1.3f * (Math.Abs(scale.X) + Math.Abs(scale.Y)) * .5f;
        float phase = (float)age * 2.2f * 1.24f + F(shot.Seed, index, 1319) * MathF.Tau;
        int style = (int)(Roll(shot.Seed, index, 1307) * 4);
        Vector3 color = letter.Color;
        if (style == 0)
        {
            Vector2 center = camera.Project(point + Rotate(new(size * 1.25f, -size * 1.1f), rotation));
            float radius = size * (.28f + .16f * MathF.Sin(phase * 1.7f)) * camera.Zoom;
            for (int arm = 0; arm < 4; arm++)
            {
                Vector2 tip = Rotate(new(radius, 0), phase * .35f + arm * MathF.PI * .5f + camera.Angle);
                Vector2 side = new Vector2(-tip.Y, tip.X) * .18f;
                painter.Triangle(center + tip, center + side, center - side, color, a * .8f);
            }
        }
        else if (style == 1)
        {
            var corner = new Vector2(size * (.75f + .06f * MathF.Sin(phase * 1.2f)),
                size * (.85f + .06f * MathF.Cos(phase * 1.2f)));
            float arm = size * .55f;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                Vector2 c = point + Rotate(corner * sign, rotation);
                LineStroke(ref painter, camera, c, c - Rotate(new(sign * arm, 0), rotation), Math.Max(1, size * .11f), color, a * .75f);
                LineStroke(ref painter, camera, c, c - Rotate(new(0, sign * arm), rotation), Math.Max(1, size * .11f), color, a * .75f);
            }
        }
        else if (style == 2)
        {
            float radius = size * 1.5f;
            for (int dot = 0; dot < 3; dot++)
            {
                float angle = phase * (.8f + dot * .12f) + dot * MathF.Tau / 3;
                Vector2 offset = new(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius * .55f);
                Vector2 center = camera.Project(point + Rotate(offset, rotation));
                float d = 2 * size * (.1f + .04f * MathF.Sin(phase + dot)) * camera.Zoom;
                painter.Shape(12, center.X - d * .5f, center.Y - d * .5f, d, d, dot == 0 ? _accent : color, a * .7f);
            }
        }
        else
        {
            float half = size * (.95f + .175f * MathF.Sin(phase * 1.4f));
            float y = size * 1.15f;
            LineStroke(ref painter, camera, point + Rotate(new(-half, y), rotation), point + Rotate(new(half, y), rotation),
                Math.Max(1, size * .09f), color, a * .7f);
        }
    }

    private static float KineticPower(Shot shot, double time)
    {
        if (Roll(shot.Seed, 0, 1907) >= .36 || time < shot.Start || time >= shot.Exit + FlashWindow) return 0;
        PaintAt(shot.Seed, 0, time - shot.Start, true, out float entry);
        PaintAt(shot.Seed, 0, time - shot.Exit, true, out float exit);
        return Math.Min(.78f, Clamp((time - shot.Start) / .14)) * entry * exit;
    }

    private void DrawKineticDecor(ref FoliaPainter painter, in Camera camera, Shot shot, double time, float alpha)
    {
        double progressEnd = double.IsFinite(shot.Exit) ? Math.Max(shot.Finish, shot.Exit - .5) : shot.Finish;
        float progress = Clamp((time - shot.Start) / Math.Max(.01, progressEnd - shot.Start));
        float impact = 1 - Clamp((time - shot.Start) / .55);
        impact *= impact;
        float pad = Math.Clamp(Math.Min(shot.Maximum.X - shot.Minimum.X, shot.Maximum.Y - shot.Minimum.Y) * .16f, 8, 18);
        float left = shot.Minimum.X - pad, top = shot.Minimum.Y - pad;
        float right = shot.Maximum.X + pad, bottom = shot.Maximum.Y + pad;
        float span = right - left;
        float dash = Math.Clamp(span / 22, 5, 13);
        float head = left + span * progress;
        float railAlpha = (.14f + alpha * .34f + impact * .16f) * (1 + MathF.Sin((float)time * 1.2f) * .08f);
        Vector3 headColor = ColorNear(shot.Letters, head);
        // Off-screen dashed sections are omitted before producing sprites.
        float extent = (_viewport.X + _viewport.Y) / Math.Max(.55f, camera.Zoom);
        float start = Math.Max(0, MathF.Floor((camera.Focus.X - extent - left) / (dash + 4)) * (dash + 4));
        float end = Math.Min(span, camera.Focus.X + extent - left);
        for (float offset = start; offset < end; offset += dash + 4)
        {
            float a = left + offset, b = Math.Min(right, a + dash);
            bool filled = a <= head;
            Vector3 color = filled ? headColor : shot.DominantInk;
            float strength = filled ? railAlpha : railAlpha * .44f;
            LineStroke(ref painter, camera, new(a, top), new(b, top), filled ? 1.15f : .7f, color, alpha * strength);
            LineStroke(ref painter, camera, new(a, bottom), new(b, bottom), filled ? .9f : .6f, color, alpha * strength * .8f);
        }
        float cap = 3 + alpha * 4;
        LineStroke(ref painter, camera, new(left, top - cap), new(left, top + cap), .9f, shot.DominantInk, alpha * railAlpha * .8f);
        LineStroke(ref painter, camera, new(right, top - cap), new(right, top + cap), .9f, shot.DominantInk, alpha * railAlpha * .8f);
        int count = Math.Clamp((int)MathF.Floor(span / 23 + .5f), 5, 20);
        float width = Math.Max(2, (span - 3 * (count - 1)) / count);
        float height = 2.4f + alpha * 2.4f + impact * 1.8f;
        int lit = (int)(progress * count + .0001f);
        for (int i = 0; i < count; i++)
        {
            float x = left + i * (width + 3) + width * .5f;
            Vector3 color = ColorNear(shot.Letters, x);
            bool filled = i < lit;
            float cellWidth = filled && i == lit - 1 ? width * (1 + MathF.Sin((float)time * 4.2f) * .12f) : width;
            float cellHeight = filled ? height : Math.Max(1, height * .45f);
            Rect(ref painter, camera, new(x + (cellWidth - width) * .5f, bottom + 4 + cellHeight * .5f), new(cellWidth, cellHeight),
                color, alpha * (filled ? .34f + alpha * .5f + impact * .2f : .16f + alpha * .12f), filled ? 1 : 7);
        }
        float arm = Math.Clamp(Math.Min(right - left, bottom - top) * .12f, 7, 15);
        float bracketAlpha = alpha * (.2f + alpha * .4f + impact * .18f);
        for (int i = 0; i < 4; i++)
        {
            bool isRight = i is 1 or 2, isBottom = i >= 2;
            Vector2 corner = new(isRight ? right : left, isBottom ? bottom : top);
            float extentArm = arm * (1 + MathF.Sin((float)time * 1.9f + i * 1.7f) * .16f);
            LineStroke(ref painter, camera, corner, corner + new Vector2(isRight ? -extentArm : extentArm, 0),
                1.05f, shot.DominantInk, bracketAlpha);
            LineStroke(ref painter, camera, corner, corner + new Vector2(0, isBottom ? -extentArm : extentArm),
                1.05f, shot.DominantInk, bracketAlpha);
        }
        float pulse = .72f + .28f * MathF.Sin((float)time * 2.8f * 1.45f);
        LineStroke(ref painter, camera, new(head, top), new(head, bottom), 1.2f, headColor, alpha * (.3f + alpha * .5f + impact * .2f) * pulse);
        Rect(ref painter, camera, new(head, top), new(5), headColor, alpha * pulse);
    }

    private static void DrawKineticGlyphMarks(ref FoliaPainter painter, in Camera camera, uint seed, in Letter letter,
        int index, Vector2 position, double time, double age, float power)
    {
        float born = Smooth(Clamp(age / .28));
        float alpha = power * born;
        if (alpha <= .004f) return;
        var (_, size) = InkBounds(letter);
        float phase = F(seed, index, 211) * MathF.Tau;
        float breathe = .65f + .35f * MathF.Sin((float)time * 2.2f + phase);
        float length = (2.6f + power * 4.2f + (letter.Keyword ? 2 : 0)) * breathe;
        Vector2 pen = position - new Vector2(0, size.Y * .5f + 2);
        LineStroke(ref painter, camera, pen, pen - new Vector2(0, length), .9f, letter.Color, alpha * (.16f + power * .36f));
        float dot = 1.8f + power * 2.4f + (letter.Keyword ? 1.4f : 0);
        Rect(ref painter, camera, position - size * .5f, new(dot), letter.Color, alpha * (.2f + power * .42f));
    }

    private static Vector3 ColorNear(Letter[] letters, float x)
    {
        var closest = letters[0];
        foreach (ref readonly var letter in letters.AsSpan())
            if (Math.Abs(letter.Center.X - x) < Math.Abs(closest.Center.X - x))
                closest = letter;
        return closest.Color;
    }

    private static void LineStroke(ref FoliaPainter painter, in Camera camera, Vector2 start, Vector2 end,
        float width, Vector3 color, float alpha)
    {
        Vector2 a = camera.Project(start), b = camera.Project(end);
        width *= camera.Zoom;
        if (Math.Max(a.X, b.X) + width < 0 || Math.Min(a.X, b.X) - width > painter.Width
            || Math.Max(a.Y, b.Y) + width < 0 || Math.Min(a.Y, b.Y) - width > painter.Height)
            return;
        Vector2 middle = (a + b) * .5f;
        Vector2 vector = b - a;
        float length = vector.Length();
        painter.Shape(1, middle.X - length * .5f, middle.Y - width * .5f, length, width, color, alpha, MathF.Atan2(vector.Y, vector.X));
    }

    private static void Rect(ref FoliaPainter painter, in Camera camera, Vector2 point, Vector2 size,
        Vector3 color, float alpha, int kind = 1)
    {
        size *= camera.Zoom;
        Vector2 origin = camera.Project(point) - size * .5f;
        painter.Shape(kind, origin.X, origin.Y, size.X, size.Y, color, alpha, camera.Angle, .7f * camera.Zoom);
    }
}
