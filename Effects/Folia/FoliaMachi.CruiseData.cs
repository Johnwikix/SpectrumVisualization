using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaMachi
{
    private static readonly WeatherLayout CruiseWeather = new(
        18f, 0f, -1.48f, 0.16f,
        [
            new(-9.1f, -2.19f, -3.5f, 2.19f, 4.68f),
            new(-0.3f, -2.19f, 6.35f, 2.19f, 4.68f),
            new(7.1f, -1.95f, 9.32f, 1.95f, 4.64f),
            new(-8.87f, -1.1f, -8.0f, 1.1f, 5.56f)
        ],
        [
            new(8.98f, 2.12f, 4.58f, 3.96f, 0.96f, 0.00f),
            new(-8.42f, 1.27f, 5.48f, 4.68f, 1.04f, 0.17f),
            new(2.50f, -0.94f, 7.52f, 4.68f, 1.12f, 0.34f),
            new(-0.20f, 1.68f, 7.52f, 4.68f, 1.28f, 0.51f),
            new(1.10f, 0.85f, 7.52f, 4.68f, 1.18f, 0.73f),
            new(-6.40f, 2.86f, 2.24f, 0.02f, 1.42f, 0.11f),
            new(-3.20f, 2.86f, 2.24f, 0.02f, 1.56f, 0.44f),
            new(0.20f, 2.86f, 2.24f, 0.02f, 1.38f, 0.82f),
            new(3.60f, 2.86f, 2.24f, 0.02f, 1.49f, 0.29f),
            new(6.80f, 2.74f, 2.24f, 0.02f, 1.34f, 0.65f)
        ],
        [
            new(new Vector3(10.78f, 1.96f, 0f), 0.72f),
            new(new Vector3(-1.90f, 4.58f, 0f), 0.78f),
            new(new Vector3(-4.25f, 4.91f, 1.42f), 0.35f)
        ]);

    private static readonly SteamEmitter[] CruiseSteam =
    [
        new(new(-6.35f, 7.32f, -0.38f), 2.15f, 0.24f, 0.72f, 1.65f, 0.35f,
            new(-1.85f, 0.12f), 0.14f, 1.0f, new(-6.20f, 7.25f, -0.38f), new(0.32f, 0.20f, 0.10f)),
        new(new(-6.35f, 7.32f, 0.38f), 2.15f, 0.24f, 0.72f, 1.65f, 0.35f,
            new(-1.85f, 0.12f), 0.14f, 1.0f, new(-6.20f, 7.25f, 0.38f), new(0.32f, 0.20f, 0.10f))
    ];
}
