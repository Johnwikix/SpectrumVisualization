using System;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    // Plate transforms from Zilux2 wenflashPhraseArt.ts and wenflashPvMotifs.ts.
    // A plate never changes geometry. Its stepped exposure, scale, position
    // and rotation are sampled from the same eased lyric clock as the source.
    private static void AnimatePhraseStencil(PhraseKind kind, int index, float clock, float open, float beat, ref PhrasePose pose)
    {
        switch (kind)
        {
            case PhraseKind.PleatedFan:
                pose.Angle += (index - 2) * .17f * MathF.Sin(clock) * open;
                break;
            case PhraseKind.HalftoneWedge:
                float wave = MathF.Sin(clock * 2 - index * .85f) * open;
                pose.Offset.X += wave * 5;
                pose.Scale.X *= 1 + wave * .2f;
                break;
            case PhraseKind.ConcentricDial:
                pose.Angle += (index % 2 == 0 ? 1 : -1) * clock * (.48f + index * .09f) * open;
                break;
            case PhraseKind.TornRibbon:
                float flutter = MathF.Sin(clock * 2.3f - index * .8f) * open;
                pose.Offset.Y += flutter * (3 + index * 2);
                pose.Angle += flutter * .12f;
                break;
            case PhraseKind.IsometricSteps:
                float lift = Math.Max(0, MathF.Cos(clock * 2 - index * 1.5f));
                pose.Offset.Y -= lift * lift * lift * open * 11;
                break;
            case PhraseKind.Constellation:
                float drift = MathF.Sin(clock * .72f) * open;
                pose.Offset.X += drift * 8;
                pose.Offset.Y += MathF.Sin(clock * 1.44f) * 4 * open;
                pose.Angle += drift * .15f;
                break;
            case PhraseKind.Iris:
                float mount = index * MathF.PI / 3;
                float turn = .46f * MathF.Sin(clock * 1.25f) * open;
                var (mountSin, mountCos) = MathF.SinCos(mount);
                var (openSin, openCos) = MathF.SinCos(mount + turn);
                pose.Offset.X += 28 * (mountCos - openCos);
                pose.Offset.Y += 28 * (mountSin - openSin);
                pose.Angle += turn;
                break;
            case PhraseKind.FilmStrip:
                float frame = MathF.Floor((1 - MathF.Cos(clock * 1.5f)) * 1.49f);
                pose.Offset.X -= frame * 8 * open;
                pose.Offset.Y += frame * 1.4f * open;
                break;
            case PhraseKind.Oscilloscope:
                pose.Scale.Y *= 1 + .56f * MathF.Sin(clock * 3 - index * 1.1f) * open;
                break;
            case PhraseKind.PaperPlanes:
                float flight = clock * .95f - index * .28f;
                pose.Offset.X += MathF.Sin(flight) * 24 * open;
                pose.Offset.Y += MathF.Sin(flight * 2) * 8 * open;
                pose.Angle += MathF.Cos(flight) * .25f * open;
                break;
            case PhraseKind.Fingerprint:
                float swell = MathF.Sin(clock * 1.8f + index * .64f) * open;
                pose.Scale.X *= 1 + swell * .18f;
                pose.Scale.Y *= 1 + swell * .12f;
                break;
            case PhraseKind.Lightning:
                float discharge = (clock * 1.3f + index * .12f) % 1;
                float jolt = (discharge < .12f ? 1 : discharge < .23f ? -.45f : 0) * open;
                pose.Offset.X += jolt * 10;
                pose.Offset.Y -= jolt * 7;
                break;
            case PhraseKind.ColorRegistration:
                pose.Offset.X += (index - 1) * (2 + 14 * beat) * open;
                pose.Alpha *= .7f;
                break;
            case PhraseKind.OutlineEchoes:
                pose.Offset.X += index * (3 * MathF.Sin(clock) + 5 * beat) * open;
                break;
            case PhraseKind.FlipbookType:
                pose.Offset.X += (index - 1) * 25 * open;
                pose.Scale.X *= 1 - open * (1 - Math.Abs(MathF.Cos(clock - index * .7f))) * .92f;
                break;
            case PhraseKind.Counterprint:
                pose.Offset.X += (index == 0 ? -1 : 1) * MathF.Sin(clock * .8f) * 11 * open;
                pose.Offset.Y += (index == 0 ? -3 : 8) * beat * open;
                break;
            case PhraseKind.TypeStack:
                float slot = (index + MathF.Floor(clock * 1.15f)) % 3;
                pose.Offset.Y += (slot - 1) * 18 * open;
                pose.Alpha *= 1 - slot * .19f;
                break;
            case PhraseKind.CinemaMattes:
                pose.Offset.Y += (index == 0 ? -1 : 1) * (6 + 3 * MathF.Sin(clock) - 6 * beat) * open;
                pose.Scale.X *= 1 + .24f * beat * open;
                break;
            case PhraseKind.Viewfinder:
                pose.Offset.X += (index % 2 == 0 ? -1 : 1) * 10 * (1 - beat) * open;
                pose.Offset.Y += (index < 2 ? -1 : 1) * 5 * (1 - beat) * open;
                break;
            case PhraseKind.DiagonalWipe:
                pose.Offset.X += (10 * MathF.Sin(clock * 1.3f - index * .5f) + (index - 1.5f) * 10 * beat) * open;
                break;
            case PhraseKind.ShutterLeaves:
                pose.Offset.X += (index % 2 == 0 ? -1 : 1) * 15 * (.5f + .5f * MathF.Sin(clock)) * open;
                break;
            case PhraseKind.EditCursor:
                if (index != 0) pose.Offset.X += MathF.Sin(clock * .86f) * 29 * open;
                break;
            case PhraseKind.SubtitleBrackets:
                pose.Offset.X += (index == 0 ? -1 : 1) * (11 * beat + 3 * MathF.Sin(clock)) * open;
                break;
            case PhraseKind.SpeedLines:
                pose.Scale.X *= 1 + open * (.6f * beat + .23f * MathF.Sin(clock * 1.4f - index));
                break;
            case PhraseKind.ExposureLadder:
                pose.Alpha *= 1 - open * .72f * (.5f + .5f * MathF.Cos(clock * 2 - index));
                break;
            case PhraseKind.OpposingTrapezoids:
                float split = (index == 0 ? -1 : 1) * (5 + 4 * MathF.Sin(clock) + 9 * beat) * open;
                pose.Offset.X += split;
                pose.Offset.Y += split * .48f;
                break;
            case PhraseKind.WordBalloon:
                if (index != 0) pose.Offset.Y -= Math.Max(0, MathF.Sin(clock * 2 - index)) * 5 * open;
                break;
            case PhraseKind.JumpCutChecker:
                pose.Offset.X += (index == 0 ? -1 : 1) * MathF.Floor((1 + MathF.Sin(clock)) * 1.49f) * 7 * open;
                break;
            case PhraseKind.TapeSplice:
                if (index != 0) pose.Angle += (index == 1 ? -1 : 1) * (.28f * MathF.Sin(clock) + .38f * beat) * open;
                break;
            case PhraseKind.LoadingWheel:
                pose.Angle += MathF.Floor(clock * 1.8f) * MathF.PI / 3 * open;
                break;
            case PhraseKind.ContourTunnel:
                float depth = (clock * .23f + index / 3f) % 1;
                float magnification = .3f + .9f * depth;
                pose.Scale *= 1 + (magnification - 1) * open;
                pose.Alpha *= MathF.Sin(MathF.PI * depth);
                break;
            case PhraseKind.MoireGrid:
                int direction = index == 0 ? -1 : 1;
                pose.Angle += direction * (.14f + .22f * MathF.Sin(clock * .84f)) * open;
                pose.Offset.X += direction * 3 * MathF.Cos(clock) * open;
                break;
        }
    }
}
