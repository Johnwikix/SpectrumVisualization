using System;
using System.Numerics;
using WinExSpectrumTest.Model;
using static WinExSpectrumTest.Effects.Folia.FoliaPainter;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaOverprint
{
    private readonly record struct Camera(Vector2 Origin, Vector2 Focus, float Font, float Roll, Vector2 Right,
        float Travel, float Follow, float Punch, float Recoil, float Exit);

    internal void Write(ref FoliaPainter painter, int anchor, double time, float scale, float stageHeight,
        FoliaCameraMotion camera, ReadOnlySpan<Vector3> palette)
    {
        if (anchor < 0) return;
        var current = _phrases[anchor];
        float travel = camera == FoliaCameraMotion.Reduced ? .16f : 1;
        if (anchor > 0 && time < current.Start + current.Handoff)
        {
            var previous = _phrases[anchor - 1];
            float exit = Departure(previous, current, time);
            if (exit < 1)
                DrawPhrase(ref painter, previous, time, scale, stageHeight, current.Flow, travel, exit, palette);
        }
        var next = anchor + 1 < _phrases.Length ? _phrases[anchor + 1] : null;
        float departure = next == null ? 0 : Departure(current, next, time);
        DrawPhrase(ref painter, current, time, scale, stageHeight, next?.Flow ?? default, travel, departure, palette);
    }

    private static float Departure(Phrase previous, Phrase next, double time)
    {
        // Borrow only the silent part of a gap and sample the same curve across the line change.
        double lead = Math.Clamp((next.Start - previous.Finish) * .8, 0, next.Handoff * .38);
        return Ease((float)((time - next.Start + lead) / (next.Handoff * .76)));
    }

    private static Camera Frame(Phrase phrase, double time, float width, float height, float scale,
        Vector2 exitFlow, float travel, float exit)
    {
        float duration = Math.Max(.1f, (float)(phrase.Finish - phrase.Start));
        float age = (float)(time - phrase.Start);
        float progress = Ease(age / duration);
        float enter = 1 - Ease(age / phrase.Handoff);
        float release = Math.Min(.65f, duration * .38f);
        float open = 1 - Ease((float)(time - phrase.Finish) / release + .84f);
        float follow = open * travel * (phrase.WordSynced ? 1 : .52f);
        ref readonly var accent = ref phrase.Words[phrase.Accent];
        float beat = (float)(time - accent.Start);
        float sustain = Math.Clamp((float)(accent.End - accent.Start), .22f, .94f);
        // Anticipate the accent, hit it quickly, then allow a smaller rebound before pulling out.
        float punch = Ease((beat + .06f) / .21f) * (1 - Ease((beat - sustain * .55f) / .47f))
            * follow * travel;
        float recoil = punch * (1 - Ease((beat - .15f) / .22f));
        Vector2 arrival = phrase.Flow * enter;
        Vector2 departure = exitFlow * exit;
        float sign = MathF.Sign(phrase.Tilt);
        float bank = phrase.Shot switch
        {
            Shot.Fold => -.86f * enter + .38f * open,
            Shot.Orbit => .34f * (1 - 2 * progress) * open,
            Shot.Rush => .74f * enter - .29f * open,
            _ => -.44f * enter
        };
        float roll = travel * (phrase.Tilt * (1 - progress * .81f) + sign * bank - departure.X * .91f)
            + sign * (.31f * recoil - .48f * punch);
        if (accent.Count > 1) roll *= 1 - .66f * punch;
        var (sin, cos) = MathF.SinCos(roll);
        Vector2 extent = phrase.Span * Math.Abs(cos) + new Vector2(phrase.Span.Y, phrase.Span.X) * Math.Abs(sin);
        float fit = Math.Min(width * .84f / extent.X, height * .75f / extent.Y);
        float font = Math.Min(fit * 1.1f, Math.Min(fit, Math.Min(width, height) * .5f) * scale);
        var target = follow > 0 ? Focus(phrase.Words, time) : default;
        float close = Math.Min(width * .76f / Math.Max(1.75f, target.Z), height * (phrase.Shot == Shot.Split ? .56f : .38f)) * scale;
        font = float.Lerp(font, Math.Clamp(close, font, font * 2.45f), follow);
        float accentFit = Math.Min(width * .59f / Math.Max(1, accent.Width), height * .58f / accent.Size);
        font = float.Lerp(font, accentFit * Math.Min(1.08f, scale), punch);
        font *= 1 + .14f * recoil + travel * (enter * .27f * (1 - punch) - exit * .38f);

        Vector2 focus = new Vector2(target.X, target.Y) * (.96f * follow);
        focus = Vector2.Lerp(focus, accent.Center, punch);
        Vector2 origin = new(width * .5f, height * .5f);
        origin += (arrival * .27f - departure * .96f) * new Vector2(width, height) * travel;
        origin.X += phrase.Flow.X * (width * (.08f * punch - .13f * recoil));
        origin.Y += .022f * height * punch;
        return new(origin, focus, font, roll, new(cos, sin), travel, follow, punch, recoil, exit);
    }

    private static void DrawPhrase(ref FoliaPainter painter, Phrase phrase, double time,
        float scale, float height, Vector2 exitFlow, float travel, float exit, ReadOnlySpan<Vector3> palette)
    {
        if (phrase.Words.Length == 0) return;
        // On very short cues the next lyric can start before a full entrance lands.
        travel *= .16f + .84f * Ease((phrase.Handoff - .075f) / .16f);
        var camera = Frame(phrase, time, painter.Width, height, scale, exitFlow, travel, exit);
        if (travel == 1 && camera.Punch > .001f)
            PrintAccent(ref painter, phrase, camera, time, palette);

        for (int i = 0; i < phrase.Words.Length; i++)
        {
            ref readonly var word = ref phrase.Words[i];
            float age = (float)(time - word.Start);
            if (age < 0) continue;
            float span = Math.Clamp((float)(word.End - word.Start), .03f, .55f);
            float sung = Ease(age / Math.Min(.55f * span, .1f)) * (1 - Ease((float)(time - word.End) / .28f));
            float peel = Ease((exit - .31f * i / phrase.Words.Length) / .69f);
            float alpha = Ease(age / Math.Min(.07f, span)) * (1 - peel);
            bool lead = i == phrase.Accent;
            if (!lead) alpha *= 1 - .69f * camera.Punch;
            if (alpha <= .001f) continue;

            var letters = phrase.Letters.AsSpan(word.First, word.Count);
            float landing = phrase.Shot == Shot.Split ? .2f + .18f * span : .26f + .32f * span;
            float phase = Math.Min(1, age / Math.Min(landing, phrase.Handoff));
            var pose = PoseAt(phrase, camera, i, phase, sung, peel, lead);
            if (travel == 1 && phase < 1)
            {
                // Earlier positions on the same curve leave a short two-colour exposure.
                for (int layer = 2; layer >= 1; layer--)
                {
                    float delayed = Math.Max(0, phase - layer * .14f);
                    var echo = PoseAt(phrase, camera, i, delayed, sung, peel, lead);
                    Project(ref painter, camera, letters, echo, layer == 1 ? palette[3] : palette[2],
                        alpha * (1 - phase) * (layer == 1 ? .77f : .52f), 0);
                }
            }
            Project(ref painter, camera, letters, pose, word.Color ?? palette[1], alpha, sung * .24f, true);
        }
    }

    private static Vector3 Focus(ReadOnlySpan<Word> words, double time)
    {
        // Overlapping camera moves anticipate the next syllable without any playback history.
        // Move the zoom target with the word width, especially in portrait layouts.
        Vector3 focus = new(words[0].Center, words[0].Width);
        for (int i = 1; i < words.Length; i++)
        {
            float t = (float)(time - words[i].Start);
            float blend = Ease((t + .24f) / .6f);
            focus += new Vector3(words[i].Center - words[i - 1].Center, words[i].Width - words[i - 1].Width) * blend;
        }
        return focus;
    }
}
