namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class WenflashLyricStage
{
    // Static paths from Zilux2 wenflashPhraseArt.ts and wenflashPvMotifs.ts.
    // The order is part of the phrase selection seed.
    private static readonly PhraseMotif[] PhraseMotifs =
    [
        new(PhraseKind.PleatedFan, 0.15f, 0.03f, -1f, -0.9f,
            [0.65f, 0.15f, 0.95f, 0.32f, 1f],
            [
                new([
                    PhrasePolygon(true, 0.72f, [0f, 0f, -54.65809614f, -29.26589356f, -46.13490465f, -41.41944679f]),
                ]),
                new([
                    PhrasePath(false, 1.8f, true, [0f, 0f, -47.55610128f, -47.19552131f, -34.97454774f, -57.14701226f]),
                ]),
                new([
                    PhrasePolygon(true, 0.72f, [0f, 0f, -34.46831118f, -63.21341254f, -18.45438539f, -69.59479621f]),
                ]),
                new([
                    PhrasePath(false, 1.8f, true, [0f, 0f, -13.91462711f, -65.53917266f, 2.06302776f, -66.96823065f]),
                ]),
                new([
                    PhrasePolygon(true, 0.72f, [0f, 0f, 5.0039238f, -61.79774063f, 19.54998647f, -58.8370464f]),
                ]),
            ]),
        new(PhraseKind.HalftoneWedge, 0.16f, 0.82f, 1f, 0f,
            [1f, 0.22f, 0.75f, 0.14f, 0.85f, 1f],
            [
                new([
                    PhraseCircle(true, 1f, -27f, 0f, 3.95f),
                    PhraseCircle(true, 1f, -18f, 0f, 3.95f),
                    PhraseCircle(true, 1f, -9f, 0f, 3.95f),
                    PhraseCircle(true, 1f, 0f, 0f, 3.95f),
                    PhraseCircle(true, 1f, 9f, 0f, 3.95f),
                    PhraseCircle(true, 1f, 18f, 0f, 3.95f),
                    PhraseCircle(true, 1f, 27f, 0f, 3.95f),
                ]),
                new([
                    PhraseCircle(false, 1f, -24f, 8f, 3.48f),
                    PhraseCircle(false, 1f, -15f, 8f, 3.48f),
                    PhraseCircle(false, 1f, -6f, 8f, 3.48f),
                    PhraseCircle(false, 1f, 3f, 8f, 3.48f),
                    PhraseCircle(false, 1f, 12f, 8f, 3.48f),
                    PhraseCircle(false, 1f, 21f, 8f, 3.48f),
                ]),
                new([
                    PhraseCircle(false, 1f, -21f, 16f, 3.01f),
                    PhraseCircle(false, 1f, -12f, 16f, 3.01f),
                    PhraseCircle(false, 1f, -3f, 16f, 3.01f),
                    PhraseCircle(false, 1f, 6f, 16f, 3.01f),
                    PhraseCircle(false, 1f, 15f, 16f, 3.01f),
                ]),
                new([
                    PhraseCircle(false, 1f, -18f, 24f, 2.54f),
                    PhraseCircle(false, 1f, -9f, 24f, 2.54f),
                    PhraseCircle(false, 1f, 0f, 24f, 2.54f),
                    PhraseCircle(false, 1f, 9f, 24f, 2.54f),
                ]),
                new([
                    PhraseCircle(false, 1f, -15f, 32f, 2.07f),
                    PhraseCircle(false, 1f, -6f, 32f, 2.07f),
                    PhraseCircle(false, 1f, 3f, 32f, 2.07f),
                ]),
            ]),
        new(PhraseKind.ConcentricDial, 0.13f, 1f, -1f, 1.2f,
            [0.25f, 1f, 0.3f, 0.35f, 1f],
            [
                new([
                    PhraseArc(false, 1.6f, 0f, 0f, 19f, -2.7f, 1.54115008f),
                    PhraseCircle(true, 1f, -17.1773707f, -8.12021772f, 2.4f),
                ]),
                new([
                    PhraseArc(true, 5f, 0f, 0f, 28f, -2.06f, 2.18115008f),
                    PhraseCircle(true, 1f, -13.15784718f, -24.71580582f, 2.4f),
                ]),
                new([
                    PhraseArc(false, 1.6f, 0f, 0f, 37f, -1.42f, 2.82115008f),
                    PhraseCircle(true, 1f, 5.55834239f, -36.58011523f, 2.4f),
                ]),
            ]),
        new(PhraseKind.TornRibbon, 0.14f, 0.13f, 1f, -0.13f,
            [1f, 0.08f, 0.9f, 0.9f, 0.18f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [-22f, 0f, 48f, -5f, 38f, 0f, 44f, 2f, -19f, 7f]),
                ]),
                new([
                    PhrasePolygon(false, 0.82f, [-15f, 9f, 43f, 4f, 33f, 9f, 39f, 11f, -12f, 16f]),
                ]),
                new([
                    PhrasePolygon(true, 0.64f, [-8f, 18f, 38f, 13f, 28f, 18f, 34f, 20f, -5f, 25f]),
                ]),
            ]),
        new(PhraseKind.IsometricSteps, 0.12f, 0.95f, 1f, 0.15f,
            [0.22f, 0.8f, 0.35f, 0.9f, 0.55f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [-20f, 0f, -9f, -5f, 3f, 0f, -8f, 5f]),
                    PhrasePolygon(false, 0.72f, [-20f, 0f, -8f, 5f, -8f, 12f, -20f, 7f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-9f, -6f, 2f, -11f, 14f, -6f, 3f, -1f]),
                    PhrasePolygon(false, 0.72f, [-9f, -6f, 3f, -1f, 3f, 6f, -9f, 1f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [2f, -12f, 13f, -17f, 25f, -12f, 14f, -7f]),
                    PhrasePolygon(false, 0.72f, [2f, -12f, 14f, -7f, 14f, 0f, 2f, -5f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [13f, -18f, 24f, -23f, 36f, -18f, 25f, -13f]),
                    PhrasePolygon(false, 0.72f, [13f, -18f, 25f, -13f, 25f, -6f, 13f, -11f]),
                ]),
            ]),
        new(PhraseKind.Constellation, 0.14f, 0.48f, -1f, -0.36f,
            [0.85f, 0.15f, 0.4f, 1f, 0.2f, 0.6f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [-40f, -12.05f, -39.31f, -8.72f, -37f, -8f, -39.31f, -7.28f, -40f, -3.95f, -40.69f, -7.28f, -43f, -8f, -40.69f, -8.72f]),
                ]),
                new([
                    PhrasePath(false, 1.6f, false, [-40f, -8f, -16f, -23f]),
                    PhrasePolygon(true, 1f, [-16f, -27.05f, -15.31f, -23.72f, -13f, -23f, -15.31f, -22.28f, -16f, -18.95f, -16.69f, -22.28f, -19f, -23f, -16.69f, -23.72f]),
                ]),
                new([
                    PhrasePath(false, 1.6f, false, [-16f, -23f, 9f, -11f]),
                    PhrasePolygon(true, 1f, [9f, -25.85f, 11.53f, -13.64f, 20f, -11f, 11.53f, -8.36f, 9f, 3.85f, 6.47f, -8.36f, -2f, -11f, 6.47f, -13.64f]),
                ]),
                new([
                    PhrasePath(false, 1.6f, false, [9f, -11f, 37f, -29f]),
                    PhrasePolygon(true, 1f, [37f, -33.05f, 37.69f, -29.72f, 40f, -29f, 37.69f, -28.28f, 37f, -24.95f, 36.31f, -28.28f, 34f, -29f, 36.31f, -29.72f]),
                ]),
            ]),
        new(PhraseKind.Iris, 0.09f, 0.29f, -1f, -0.8f,
            [0.4f, 1f, 0.12f, 0.8f, 0.35f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [28f, 0f, 15.12846456f, 23.56118757f, 1.95293111f, 12.85247292f, 7.32490611f, 5.22931644f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [14f, 24.24871131f, -12.8403547f, 24.88222842f, -10.15410249f, 8.11752441f, -0.86626783f, 8.95821299f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [-14f, 24.24871131f, -27.96881927f, 1.32104085f, -12.1070336f, -4.73494851f, -8.19117394f, 3.72889655f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-28f, 0f, -15.12846456f, -23.56118757f, -1.95293111f, -12.85247292f, -7.32490611f, -5.22931644f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [-14f, -24.24871131f, 12.8403547f, -24.88222842f, 10.15410249f, -8.11752441f, 0.86626783f, -8.95821299f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [14f, -24.24871131f, 27.96881927f, -1.32104085f, 12.1070336f, 4.73494851f, 8.19117394f, -3.72889655f]),
                ]),
            ]),
        new(PhraseKind.FilmStrip, 0.1f, 0.37f, 1f, -0.25f,
            [1f, 0.14f, 0.14f, 1f, 0.26f, 1f],
            [
                new([
                    PhrasePath(false, 2f, true, [-33f, 0f, -13f, 0f, -13f, 16f, -33f, 16f]),
                    PhrasePath(true, 2f, false, [-30f, 13f, -16f, 3f]),
                    PhraseRect(false, 1f, -31f, -5f, 3f, 3f),
                    PhraseRect(false, 1f, -23f, -5f, 3f, 3f),
                    PhraseRect(false, 1f, -16f, -5f, 3f, 3f),
                ]),
                new([
                    PhrasePath(false, 2f, true, [-10f, -4f, 10f, -4f, 10f, 12f, -10f, 12f]),
                    PhrasePath(true, 2f, false, [-7f, 9f, 7f, -1f]),
                    PhraseRect(false, 1f, -8f, -9f, 3f, 3f),
                    PhraseRect(false, 1f, 0f, -9f, 3f, 3f),
                    PhraseRect(false, 1f, 7f, -9f, 3f, 3f),
                ]),
                new([
                    PhrasePath(false, 2f, true, [13f, -8f, 33f, -8f, 33f, 8f, 13f, 8f]),
                    PhrasePath(true, 2f, false, [16f, 5f, 30f, -5f]),
                    PhraseRect(false, 1f, 15f, -13f, 3f, 3f),
                    PhraseRect(false, 1f, 23f, -13f, 3f, 3f),
                    PhraseRect(false, 1f, 30f, -13f, 3f, 3f),
                ]),
            ]),
        new(PhraseKind.Oscilloscope, 0.11f, 0.6f, 1f, 0.1f,
            [0.25f, 1f, 0.09f, 0.9f, 0.3f, 0.8f, 1f],
            [
                new([
                    PhrasePath(false, 2.4f, false, [-36f, 0f, -31f, 0f, -28f, -5f, -24f, 3f, -21f, 0f, -18f, 0f]),
                ]),
                new([
                    PhrasePath(true, 2.4f, false, [-18f, 0f, -13f, 0f, -10f, -20f, -6f, 12f, -3f, 0f, 0f, 0f]),
                ]),
                new([
                    PhrasePath(false, 2.4f, false, [0f, 0f, 5f, 0f, 8f, -11f, 12f, 6.6f, 15f, 0f, 18f, 0f]),
                ]),
                new([
                    PhrasePath(false, 2.4f, false, [18f, 0f, 23f, 0f, 26f, -4f, 30f, 2.4f, 33f, 0f, 36f, 0f]),
                ]),
            ]),
        new(PhraseKind.PaperPlanes, 0.08f, 0.75f, -1f, 0.48f,
            [0.5f, 0.12f, 1f, 0.42f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [-42f, 0f, -8f, -17f, -25f, 3f]),
                    PhrasePolygon(false, 1f, [-25f, 3f, -8f, -17f, -22f, 11.05f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-19f, -10f, 9f, -24f, -5f, -7f]),
                    PhrasePolygon(false, 1f, [-5f, -7f, 9f, -24f, -2f, -0.9f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [4f, -20f, 26f, -31f, 15f, -17f]),
                    PhrasePolygon(false, 1f, [15f, -17f, 26f, -31f, 18f, -12.85f]),
                ]),
            ]),
        new(PhraseKind.Fingerprint, 0.09f, 0.02f, 1f, -0.5f,
            [0.15f, 0.7f, 0.2f, 1f, 0.48f, 1f],
            [
                new([
                    PhraseCubic(false, 2.2f, [-23f, 10f, -31.05f, -23f, 18.4f, -32.2f, 23f, 0f, 25f, 12.65f, 18f, 23f, 15f, 28f]),
                ]),
                new([
                    PhraseCubic(false, 2.2f, [-18.5f, 10f, -24.975f, -18.5f, 14.8f, -25.9f, 18.5f, 0f, 20.5f, 10.175f, 13.5f, 18.5f, 10.5f, 23.5f]),
                ]),
                new([
                    PhraseCubic(true, 2.2f, [-14f, 10f, -18.9f, -14f, 11.2f, -19.6f, 14f, 0f, 16f, 7.7f, 9f, 14f, 6f, 19f]),
                ]),
                new([
                    PhraseCubic(false, 2.2f, [-9.5f, 10f, -12.825f, -9.5f, 7.6f, -13.3f, 9.5f, 0f, 11.5f, 5.225f, 4.5f, 9.5f, 1.5f, 14.5f]),
                ]),
            ]),
        new(PhraseKind.Lightning, 0.1f, 0.99f, -1f, 0.38f,
            [1f, 0.08f, 1f, 0.12f, 0.12f, 1f],
            [
                new([
                    PhrasePolygon(false, 1f, [-9f, -17f, 0f, -17f, -9f, -3f, -2f, -4f, -19f, 19f, -14f, 2f, -20f, 3f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [3f, -8f, 12f, -8f, 3f, 6f, 10f, 5f, -7f, 28f, -2f, 11f, -8f, 12f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [15f, -17f, 24f, -17f, 15f, -3f, 22f, -4f, 5f, 19f, 10f, 2f, 4f, 3f]),
                ]),
            ]),
        new(PhraseKind.ColorRegistration, 0.16f, 0.12f, -1f, 0.12f,
            [1f, 0.12f, 0.76f, 0.18f, 1f],
            [
                new(0f, 0f, 42f, false),
                new(0f, 0f, 42f, false),
                new(0f, 0f, 42f, false),
            ]),
        new(PhraseKind.OutlineEchoes, 0.14f, 0.84f, 1f, -0.18f,
            [0.4f, 1f, 0.16f, 0.84f, 1f],
            [
                new(-15f, 0f, 37f, false),
                new(-6f, 4f, 33f, true),
                new(3f, 8f, 29f, true),
                new(12f, 12f, 25f, true),
            ]),
        new(PhraseKind.FlipbookType, 0.13f, 0.56f, -1f, 0f,
            [0.8f, 0.25f, 1f, 0.14f, 1f],
            [
                new(0f, 0f, 28f, false),
                new(0f, 0f, 28f, false),
                new(0f, 0f, 28f, false),
            ]),
        new(PhraseKind.Counterprint, 0.13f, 0.03f, 1f, 0.25f,
            [1f, 0.3f, 0.12f, 0.9f, 1f],
            [
                new(0f, 0f, 57f, true),
                new(0f, 0f, 20f, false),
            ]),
        new(PhraseKind.TypeStack, 0.12f, 1f, -1f, -0.14f,
            [0.24f, 1f, 0.32f, 0.15f, 1f],
            [
                new(0f, 0f, 17f, false),
                new(0f, 0f, 17f, false),
                new(0f, 0f, 17f, true),
            ]),
        new(PhraseKind.CinemaMattes, 0.15f, 0.5f, 1f, 0f,
            [1f, 0.12f, 1f, 0.24f, 1f],
            [
                new([
                    PhraseRect(false, 1f, -36f, -9f, 72f, 6f),
                ]),
                new([
                    PhraseRect(true, 1f, -36f, 4f, 72f, 3f),
                ]),
            ]),
        new(PhraseKind.Viewfinder, 0.15f, 0.93f, -1f, 0.18f,
            [0.28f, 0.94f, 0.18f, 0.72f, 1f],
            [
                new([
                    PhrasePath(true, 2.8f, false, [-10f, -13f, -21f, -13f, -21f, -4f]),
                ]),
                new([
                    PhrasePath(false, 2.8f, false, [10f, -13f, 21f, -13f, 21f, -4f]),
                ]),
                new([
                    PhrasePath(true, 2.8f, false, [-10f, 13f, -21f, 13f, -21f, 4f]),
                ]),
                new([
                    PhrasePath(false, 2.8f, false, [10f, 13f, 21f, 13f, 21f, 4f]),
                ]),
            ]),
        new(PhraseKind.DiagonalWipe, 0.15f, 0.22f, 1f, -0.12f,
            [1f, 0.1f, 0.6f, 0.23f, 1f],
            [
                new([
                    PhrasePolygon(false, 1f, [-29f, 0f, 9f, 0f, 3f, 4f, -35f, 4f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-29f, 5f, 13f, 5f, 7f, 9f, -35f, 9f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [-29f, 10f, 17f, 10f, 11f, 14f, -35f, 14f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [-29f, 15f, 21f, 15f, 15f, 19f, -35f, 19f]),
                ]),
            ]),
        new(PhraseKind.ShutterLeaves, 0.12f, 0.66f, -1f, 0f,
            [0.3f, 1f, 0.18f, 1f, 0.35f, 1f],
            [
                new([
                    PhraseRect(false, 1f, -22f, -10f, 44f, 3f),
                ]),
                new([
                    PhraseRect(false, 1f, -22f, -6f, 44f, 3f),
                ]),
                new([
                    PhraseRect(true, 1f, -22f, -2f, 44f, 3f),
                ]),
                new([
                    PhraseRect(false, 1f, -22f, 2f, 44f, 3f),
                ]),
                new([
                    PhraseRect(false, 1f, -22f, 6f, 44f, 3f),
                ]),
            ]),
        new(PhraseKind.EditCursor, 0.13f, 0.4f, 1f, 0f,
            [0.2f, 0.85f, 0.13f, 0.68f, 1f],
            [
                new([
                    PhraseRect(false, 1f, -32f, 0f, 64f, 1.4f),
                    PhraseRect(false, 1f, -32f, 1f, 1.5f, 8f),
                    PhraseRect(false, 1f, -24f, 1f, 1.5f, 4f),
                    PhraseRect(false, 1f, -16f, 1f, 1.5f, 4f),
                    PhraseRect(false, 1f, -8f, 1f, 1.5f, 8f),
                    PhraseRect(false, 1f, 0f, 1f, 1.5f, 4f),
                    PhraseRect(false, 1f, 8f, 1f, 1.5f, 4f),
                    PhraseRect(false, 1f, 16f, 1f, 1.5f, 8f),
                    PhraseRect(false, 1f, 24f, 1f, 1.5f, 4f),
                    PhraseRect(false, 1f, 32f, 1f, 1.5f, 4f),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-4f, -14f, 4f, -14f, 0f, -8f]),
                    PhraseRect(true, 1f, -1f, -8f, 2f, 17f),
                ]),
            ]),
        new(PhraseKind.SubtitleBrackets, 0.14f, 0.15f, -1f, -0.16f,
            [1f, 0.23f, 0.8f, 0.12f, 1f],
            [
                new([
                    PhrasePath(false, 4f, false, [-5f, -12f, -18f, 0f, -5f, 12f]),
                ]),
                new([
                    PhrasePath(true, 4f, false, [5f, -12f, 18f, 0f, 5f, 12f]),
                ]),
            ]),
        new(PhraseKind.SpeedLines, 0.14f, 0.91f, 1f, 0.08f,
            [0.6f, 0.2f, 1f, 0.15f, 1f],
            [
                new([
                    PhrasePolygon(true, 1f, [0f, 0f, -39f, -1f, 0f, -3f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [0f, 5f, -33f, 4f, 0f, 2f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [0f, 10f, -27f, 9f, 0f, 7f]),
                ]),
                new([
                    PhrasePolygon(false, 1f, [0f, 15f, -21f, 14f, 0f, 12f]),
                ]),
            ]),
        new(PhraseKind.ExposureLadder, 0.12f, 0.44f, -1f, 0.05f,
            [1f, 0.16f, 0.5f, 0.87f, 1f],
            [
                new([
                    PhraseRect(true, 1f, -22f, -8f, 8f, 16f),
                ]),
                new([
                    PhraseRect(false, 1f, -13f, -8f, 8f, 16f),
                ]),
                new([
                    PhraseRect(true, 1f, -4f, -8f, 8f, 16f),
                ]),
                new([
                    PhraseRect(false, 1f, 5f, -8f, 8f, 16f),
                ]),
                new([
                    PhraseRect(true, 1f, 14f, -8f, 8f, 16f),
                ]),
            ]),
        new(PhraseKind.OpposingTrapezoids, 0.13f, 0.8f, -1f, 0.22f,
            [0.85f, 0.12f, 0.8f, 0.32f, 1f],
            [
                new([
                    PhrasePolygon(false, 1f, [-20f, -12f, 18f, -12f, -20f, 12f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [-18f, 12f, 20f, -12f, 20f, 12f]),
                ]),
            ]),
        new(PhraseKind.WordBalloon, 0.1f, 0.06f, -1f, -0.08f,
            [0.2f, 0.7f, 0.14f, 1f, 0.45f, 1f],
            [
                new([
                    PhrasePath(false, 2f, true, [-22f, -12f, 22f, -12f, 22f, 8f, -4f, 8f, -11f, 15f, -10f, 8f, -22f, 8f]),
                ]),
                new([
                    PhraseCircle(true, 1f, -9f, -2f, 2.5f),
                ]),
                new([
                    PhraseCircle(true, 1f, 0f, -2f, 2.5f),
                ]),
                new([
                    PhraseCircle(true, 1f, 9f, -2f, 2.5f),
                ]),
            ]),
        new(PhraseKind.JumpCutChecker, 0.12f, 0.68f, 1f, 0f,
            [1f, 0.11f, 0.94f, 0.28f, 1f],
            [
                new([
                    PhraseRect(true, 1f, -28f, 0f, 7f, 7f),
                    PhraseRect(true, 1f, -14f, 0f, 7f, 7f),
                    PhraseRect(true, 1f, 0f, 0f, 7f, 7f),
                    PhraseRect(true, 1f, 14f, 0f, 7f, 7f),
                ]),
                new([
                    PhraseRect(false, 1f, -21f, 7f, 7f, 7f),
                    PhraseRect(false, 1f, -7f, 7f, 7f, 7f),
                    PhraseRect(false, 1f, 7f, 7f, 7f, 7f),
                    PhraseRect(false, 1f, 21f, 7f, 7f, 7f),
                ]),
            ]),
        new(PhraseKind.TapeSplice, 0.11f, 0.32f, -1f, 0.22f,
            [0.55f, 1f, 0.12f, 0.45f, 1f],
            [
                new([
                    PhraseRect(false, 1f, -1f, -14f, 2f, 3f),
                    PhraseRect(false, 1f, -1f, -8f, 2f, 3f),
                    PhraseRect(false, 1f, -1f, -2f, 2f, 3f),
                    PhraseRect(false, 1f, -1f, 4f, 2f, 3f),
                    PhraseRect(false, 1f, -1f, 10f, 2f, 3f),
                ]),
                new([
                    PhrasePolygon(false, 1f, [-3f, -3f, -24f, -9f, -25f, 0f, -3f, 6f]),
                ]),
                new([
                    PhrasePolygon(true, 1f, [3f, -3f, 24f, -9f, 25f, 0f, 3f, 6f]),
                ]),
            ]),
        new(PhraseKind.LoadingWheel, 0.1f, 0.96f, 1f, 0.3f,
            [0.3f, 1f, 0.22f, 0.85f, 1f],
            [
                new([
                    PhrasePath(true, 5f, false, [10f, 0f, 20f, 0f]),
                ]),
                new([
                    PhrasePath(false, 2.5f, false, [5f, 8.66025404f, 10f, 17.32050808f]),
                ]),
                new([
                    PhrasePath(false, 2.5f, false, [-5f, 8.66025404f, -10f, 17.32050808f]),
                ]),
                new([
                    PhrasePath(false, 2.5f, false, [-10f, 0f, -20f, 0f]),
                ]),
                new([
                    PhrasePath(false, 2.5f, false, [-5f, -8.66025404f, -10f, -17.32050808f]),
                ]),
                new([
                    PhrasePath(false, 2.5f, false, [5f, -8.66025404f, 10f, -17.32050808f]),
                ]),
            ]),
        new(PhraseKind.ContourTunnel, 0.13f, 0.55f, -1f, -0.17f,
            [0.75f, 0.15f, 1f, 0.36f, 1f],
            [
                new([
                    PhrasePath(false, 1.7f, true, [-22f, -14f, 22f, -9f, 22f, 13f, -22f, 9f]),
                ]),
                new([
                    PhrasePath(false, 1.7f, true, [-22f, -14f, 22f, -9f, 22f, 13f, -22f, 9f]),
                ]),
                new([
                    PhrasePath(true, 1.7f, true, [-22f, -14f, 22f, -9f, 22f, 13f, -22f, 9f]),
                ]),
            ]),
        new(PhraseKind.MoireGrid, 0.12f, 0.29f, 1f, -0.2f,
            [1f, 0.18f, 0.62f, 0.2f, 1f],
            [
                new([
                    PhrasePath(false, 1.5f, false, [-23f, -12f, -16f, 12f]),
                    PhrasePath(false, 1.5f, false, [-18f, -12f, -11f, 12f]),
                    PhrasePath(false, 1.5f, false, [-13f, -12f, -6f, 12f]),
                    PhrasePath(false, 1.5f, false, [-8f, -12f, -1f, 12f]),
                    PhrasePath(false, 1.5f, false, [-3f, -12f, 4f, 12f]),
                    PhrasePath(false, 1.5f, false, [2f, -12f, 9f, 12f]),
                    PhrasePath(false, 1.5f, false, [7f, -12f, 14f, 12f]),
                    PhrasePath(false, 1.5f, false, [12f, -12f, 19f, 12f]),
                ]),
                new([
                    PhrasePath(true, 1.5f, false, [-23f, -12f, -16f, 12f]),
                    PhrasePath(true, 1.5f, false, [-18f, -12f, -11f, 12f]),
                    PhrasePath(true, 1.5f, false, [-13f, -12f, -6f, 12f]),
                    PhrasePath(true, 1.5f, false, [-8f, -12f, -1f, 12f]),
                    PhrasePath(true, 1.5f, false, [-3f, -12f, 4f, 12f]),
                    PhrasePath(true, 1.5f, false, [2f, -12f, 9f, 12f]),
                    PhrasePath(true, 1.5f, false, [7f, -12f, 14f, 12f]),
                    PhrasePath(true, 1.5f, false, [12f, -12f, 19f, 12f]),
                ]),
            ]),
    ];

    private enum PhraseKind
    {
        PleatedFan,
        HalftoneWedge,
        ConcentricDial,
        TornRibbon,
        IsometricSteps,
        Constellation,
        Iris,
        FilmStrip,
        Oscilloscope,
        PaperPlanes,
        Fingerprint,
        Lightning,
        ColorRegistration,
        OutlineEchoes,
        FlipbookType,
        Counterprint,
        TypeStack,
        CinemaMattes,
        Viewfinder,
        DiagonalWipe,
        ShutterLeaves,
        EditCursor,
        SubtitleBrackets,
        SpeedLines,
        ExposureLadder,
        OpposingTrapezoids,
        WordBalloon,
        JumpCutChecker,
        TapeSplice,
        LoadingWheel,
        ContourTunnel,
        MoireGrid,
    }
}
