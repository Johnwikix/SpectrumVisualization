using System;
using System.Linq;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    // The press-proof timing mark from Zilux2's temperaPhraseScore.ts.
    private readonly record struct ScoreCell(double Start, double End, Vector3 Color);

    private static ScoreCell[] PrepareScore(Letter[] letters)
    {
        var ordered = letters.OrderBy(static letter => letter.Start).ToArray();
        var cells = new ScoreCell[Math.Min(8, ordered.Length)];
        for (int i = 0; i < cells.Length; i++)
        {
            ref readonly var first = ref ordered[i * ordered.Length / cells.Length];
            ref readonly var last = ref ordered[(i + 1) * ordered.Length / cells.Length - 1];
            cells[i] = new(first.Start, last.End, first.Color);
        }
        return cells;
    }

    private static void DrawPhraseScore(ref FoliaPainter painter, in Camera camera, Shot shot, double time)
    {
        if (shot.Score is not { Length: > 0 } cells) return;
        double age = time - cells[0].Start;
        if (age <= 0 || time >= shot.Exit + FlashWindow) return;
        float open = Smooth(Clamp(age / .25));
        if (open <= .002f) return;
        PaintAt(shot.Seed, 0, age, true, out float entryAlpha);
        PaintAt(shot.Seed, 0, time - shot.Exit, true, out float exitAlpha);
        float alpha = .8f * open * entryAlpha * exitAlpha;
        float unit = Math.Clamp(shot.MaximumFont * .045f, 1.4f, 6);
        float length = Math.Max(16 * unit, Math.Min(39 * unit, shot.Maximum.X - shot.Minimum.X));
        float tip = length * open;
        var origin = new Vector2(shot.Maximum.X - length, shot.Minimum.Y - 7 * unit);
        float cap = Math.Min(3 * unit, tip);
        Vector2 a = camera.Project(origin);
        Vector2 b = camera.Project(origin + new Vector2(cap, 0));
        Vector2 c = camera.Project(origin + new Vector2(Math.Max(0, cap - unit), 3 * unit));
        Vector2 d = camera.Project(origin + new Vector2(0, 3 * unit));
        Vector3 ink = cells[0].Color;
        painter.Triangle(a, b, c, ink, alpha);
        painter.Triangle(a, c, d, ink, alpha);
        Vector2 rail = origin - new Vector2(0, 1.25f * unit);
        LineStroke(ref painter, camera, rail, rail + new Vector2(tip, 0), Math.Max(1, unit * .32f), ink, alpha * .72f);

        float offset = 4.5f * unit;
        float stride = (length - offset) / cells.Length;
        float height = 2.4f * unit;
        for (int i = 0; i < cells.Length; i++)
        {
            float x = offset + i * stride;
            float width = Math.Min(stride * .82f, tip - x);
            if (width <= 0) break;
            ref readonly var cell = ref cells[i];
            Vector2 topLeft = origin + new Vector2(x, height * .5f);
            Rect(ref painter, camera, topLeft + new Vector2(width * .5f, 0), new(width, height), cell.Color, alpha * .2f);
            float progress = Clamp((time - cell.Start) / Math.Max(.06, cell.End - cell.Start));
            float filled = Math.Min(width, stride * .82f * progress);
            if (filled > 0)
                Rect(ref painter, camera, topLeft + new Vector2(filled * .5f, 0), new(filled, height), cell.Color, alpha * .88f);
        }
    }
}
