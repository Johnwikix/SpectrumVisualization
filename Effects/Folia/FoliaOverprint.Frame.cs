using System;
using System.Numerics;
using WinExSpectrumTest.Model;
using static WinExSpectrumTest.Effects.Folia.FoliaPainter;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaOverprint
{
    private readonly record struct Camera(Vector2 Origin, Vector2 Focus, float Font, float Roll, Vector2 Right,
        float Travel, float Follow, float Emphasis, float Punch, float Recoil, float Exit);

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

    // Remaining distance after a short acceleration and a long coast.
    private static float Coast(float progress)
    {
        float t = Math.Clamp(progress, 0, 1);
        float square = (1 - t) * (1 - t);
        return square * square * (1 + 4 * t);
    }

    private static float Departure(Phrase previous, Phrase next, double time)
    {
        double lead = Math.Clamp((next.Start - previous.Finish) * .65, 0, next.Handoff * .33);
        float progress = (float)((time - next.Start + lead) / (next.Handoff * .62));
        return Ease(progress);
    }

    private static Camera Frame(Phrase phrase, double time, float width, float height, float scale,
        Vector2 exitFlow, float travel, float exit)
    {
        float duration = (float)(phrase.Settle - phrase.Start);
        float age = (float)(time - phrase.Start);
        float progress = Ease(age / (duration + .38f));
        float enter = Coast(age / phrase.Handoff);
        float release = Math.Min(.96f, duration * .49f);
        float open = 1 - Ease(1 + (float)(time - phrase.Settle) / release);
        float room = Ease((width / height - .58f) / .82f);
        float tracking = travel * (phrase.WordSynced ? 1 : .46f);
        float follow = open * tracking;
        ref readonly var accent = ref phrase.Words[phrase.Accent];
        float beat = (float)(time - accent.Start);
        float sustain = Math.Clamp((float)(accent.End - accent.Start), .16f, .98f);
        float attack = .13f + .115f * sustain;
        // Allow the outline to finish independently of the pullback on a final accent.
        float emphasis = Ease(beat / attack)
            * Coast((beat - sustain * .48f) / (.49f + .42f * sustain)) * tracking * travel;
        float punch = emphasis * (.26f + .74f * open) * (.48f + .52f * room);
        float recoil = punch * Coast((beat - .09f) / (.34f + .29f * sustain));

        float sign = MathF.Sign(phrase.Tilt);
        float bank = phrase.Shot switch
        {
            Shot.Fold => -.41f * enter + .08f * open,
            Shot.Orbit => .14f * (1 - 2 * progress) * open,
            Shot.Rush => .48f * enter - .15f * open,
            _ => -.24f * enter
        };
        float rest = phrase.Tilt * travel * .11f;
        float roll = rest + travel * (phrase.Tilt * .39f * (1 - progress) + sign * bank) * (.53f + .47f * room)
            - travel * exitFlow.X * exit * .61f
            + sign * (.11f * recoil - .2f * punch);

        // Fit once against the resting angle. Fitting against the instantaneous
        // camera roll made the type pulse each time the baseline crossed horizontal.
        var (sin, cos) = MathF.SinCos(rest);
        Vector2 extent = phrase.Span * cos + new Vector2(phrase.Span.Y, phrase.Span.X) * Math.Abs(sin);
        float fit = Math.Min(width * .86f / extent.X, height * .76f / extent.Y);
        float font = Math.Min(fit * 1.06f, Math.Min(fit, Math.Min(width, height) * .46f) * scale);
        var target = follow > 0 ? Focus(phrase, time) : default;
        float close = Math.Min(width * .7f / Math.Max(2.5f, target.Z), height * (phrase.Shot == Shot.Split ? .48f : .31f));
        font = float.Lerp(font, Math.Clamp(close * scale, font, font * 1.58f), follow * (.16f + .84f * room));
        float accentFit = Math.Min(width * .54f / Math.Max(1.45f, accent.Width), height * .44f / Math.Max(1, accent.Size));
        font = float.Lerp(font, Math.Max(font, accentFit * Math.Min(1.04f, scale)), punch);
        font *= 1 + .058f * recoil + travel * (enter * .13f - exit * .29f);

        // Leave room for neighbouring words, especially when crossing a row break.
        Vector2 focus = new Vector2(target.X * (.12f + .46f * room), target.Y * .34f) * follow;
        // Bias a close-up towards the preceding syllables on the same row.
        // Never pan so far that the accented word itself leaves the frame.
        int first = phrase.Accent;
        while (first > 0 && phrase.Accent - first < 2 && phrase.Words[first - 1].Center.Y == accent.Center.Y)
            first--;
        Vector2 closeUp = accent.Center;
        float margin = Math.Max(0, width * .4f / font - accent.Width * .5f);
        closeUp.X -= room * Math.Min(margin, (accent.Center.X - phrase.Words[first].Center.X) * .38f);
        focus = Vector2.Lerp(focus, closeUp, .86f * punch);
        Vector2 origin = new(width * .5f, height * .5f);
        origin += (phrase.Flow * (.15f * enter) - exitFlow * (.84f * exit)) * new Vector2(width, height) * travel;
        origin += phrase.Flow * (height * (.045f * punch - .075f * recoil));
        var (s, c) = MathF.SinCos(roll);
        return new(origin, focus, font, roll, new(c, s), travel, follow, emphasis, punch, recoil, exit);
    }

    private static void DrawPhrase(ref FoliaPainter painter, Phrase phrase, double time,
        float scale, float height, Vector2 exitFlow, float travel, float exit, ReadOnlySpan<Vector3> palette)
    {
        if (phrase.Words.Length == 0) return;
        // On very short cues the next lyric can start before a full entrance lands.
        travel *= .16f + .84f * Ease((phrase.Handoff - .075f) / .16f);
        var camera = Frame(phrase, time, painter.Width, height, scale, exitFlow, travel, exit);
        // All impressions go under the entire line. An incoming word's trail must
        // never cover a neighbour that has already landed.
        if (travel == 1)
        {
            if (camera.Emphasis > .001f)
                PrintAccent(ref painter, phrase, camera, time, palette);
            DrawWords(ref painter, phrase, camera, time, palette, echoes: true);
        }
        DrawWords(ref painter, phrase, camera, time, palette, echoes: false);
    }

    private static void DrawWords(ref FoliaPainter painter, Phrase phrase, in Camera camera, double time,
        ReadOnlySpan<Vector3> palette, bool echoes)
    {
        for (int i = 0; i < phrase.Words.Length; i++)
        {
            ref readonly var word = ref phrase.Words[i];
            // Camera tracking may look ahead. The face and both trails share
            // the exact media-time gate, including after a backwards seek.
            if (time < word.Start) continue;
            float age = (float)(time - word.Start);
            if (echoes && age >= word.Landing) continue;
            float phase = Math.Min(1, age / word.Landing);
            float peel = Ease((camera.Exit - .24f * i / phrase.Words.Length) / .76f);
            float opacity = phrase.WordSynced
                ? float.Lerp(.22f, 1, Ease(age / Math.Min(.045f, word.Landing * .22f)))
                : Ease(age / .055f);
            float alpha = opacity * (1 - peel);
            bool lead = i == phrase.Accent;
            if (!lead) alpha *= 1 - .29f * camera.Punch;
            if (alpha <= .001f) continue;

            float span = Math.Clamp((float)(word.End - word.Start), .03f, .55f);
            float sung = (1 - Coast(age / Math.Min(.8f * span, .16f))) * Coast((float)(time - word.End) / .38f);
            var letters = phrase.Letters.AsSpan(word.First, word.Count);
            if (echoes)
            {
                for (int layer = 2; layer >= 1; layer--)
                {
                    float delayed = Math.Max(0, phase - layer * .14f);
                    var echo = PoseAt(phrase, camera, i, delayed, sung, peel, lead);
                    Project(ref painter, camera, letters, echo, layer == 1 ? palette[3] : palette[2],
                        alpha * (1 - phase) * (layer == 1 ? .56f : .35f), 0);
                }
            }
            else
            {
                var pose = PoseAt(phrase, camera, i, phase, sung, peel, lead);
                float arrival = phrase.WordSynced ? 1 - Ease(phase) : 0;
                Project(ref painter, camera, letters, pose, word.Color ?? palette[1], alpha, sung * .16f, true, arrival);
            }
        }
    }

    private static Vector3 Focus(Phrase phrase, double time)
    {
        // Convolve the successive word targets with a smooth falloff. Its long
        // tails carry velocity through a run of syllables, with no frame history.
        ReadOnlySpan<Word> words = phrase.Words;
        float spread = phrase.FocusSpread;
        Vector3 focus = new(words[0].Center, words[0].Width);
        for (int i = 1; i < words.Length; i++)
        {
            ref readonly var current = ref words[i];
            ref readonly var previous = ref words[i - 1];
            float t = (float)(time - current.Start) - .025f;
            float blend = .5f + .5f * t / MathF.Sqrt(t * t + spread * spread);
            focus += new Vector3(current.Center - previous.Center, current.Width - previous.Width) * blend;
        }
        return focus;
    }
}
