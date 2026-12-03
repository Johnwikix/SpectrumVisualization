using System;
using System.Collections.Generic;
using System.Globalization;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct FoliaHanabiBounds(double X, double Y, double Width, double Height);
internal readonly record struct FoliaHanabiBurstEvent(double X, double Y, double At, FoliaHanabiBurstSpec Spec,
    double Scale, string Seed, double Squash, double Rotation);
internal readonly record struct FoliaHanabiLaunchEvent(double FromX, double FromY, double ToX, double ToY,
    double At, double Duration, int Color, string Seed);

/// <summary>Deterministic launch and burst events scheduled by Hanabi's cold stage adapter.</summary>
internal static class FoliaHanabiEvents
{
    private static readonly string[] Bridge = ["mine", "senrin", "kiku", "botan", "ring", "crossette", "willow-ring", "strobe"];

    internal static (FoliaHanabiBurstEvent[] Bursts, FoliaHanabiLaunchEvent[] Launches) Create(FoliaHanabiProfile profile,
        string chapterSeed, string shotId, int shotIndex, bool bridge, double start, double end, double width, double height, int glow,
        double worldY, double enter, Func<double, double> rise, FoliaHanabiBounds bounds)
    {
        string prefix = chapterSeed + ":" + shotId + ":";
        var rng = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(prefix + shotIndex.ToString(CultureInfo.InvariantCulture) + ":events"));
        var bursts = new List<FoliaHanabiBurstEvent>();
        var launches = new List<FoliaHanabiLaunchEvent>();
        if (bridge)
        {
            double from = start + .15, duration = Math.Max(0, end - .3 - from);
            int count = Math.Clamp(FoliaHanabiColor.Round(duration / .75), 1, 10);
            for (int i = 0; i < count; i++)
            {
                double at = from + (count == 1 ? 0 : (double)i / (count - 1) * duration * .85) + rng.Next() * .12;
                int choice = (int)(rng.Next() * (Bridge.Length + (profile.Burst.HasValue ? 1 : 0)));
                string kind = profile.Burst is { } baseBurst ? choice == 0 ? baseBurst.Kind : Bridge[choice - 1] : Bridge[choice];
                var spec = FoliaHanabiProfiles.BurstPreset(kind, [i % 5, (i + 1) % 5, (i + 2) % 5]);
                string key = "b" + i.ToString(CultureInfo.InvariantCulture);
                if (kind == "mine")
                    Spark(spec, at, width * (.2 + rng.Next() * .6), ScreenY(height * .94, at), .8 + rng.Next() * .3, key, false);
                else
                    Spark(spec, at, width * (.15 + rng.Next() * .7), ScreenY(height * (.14 + rng.Next() * .34), at),
                        .55 + rng.Next() * .4, key, true);
            }
        }
        else if (profile.Burst is { } spec)
        {
            var region = profile.Region;
            double radius = spec.Radius * Math.Min(width, height);
            double cx = bounds.X + bounds.Width / 2, cy = bounds.Y + bounds.Height / 2;
            double minY = height * .12;
            if (spec.Kind == "mine")
            {
                if (profile.BurstAt == "sides")
                {
                    Main(spec, 0, .25 * width, height * .94);
                    Main(spec, 1, .75 * width, height * .94);
                }
                else Main(spec, 0, (.3 + rng.Next() * .4) * width, height * .94);
            }
            else
            {
                switch (profile.BurstAt)
                {
                    case "above":
                        Main(spec, 0, cx + (rng.Next() - .5) * region.Width * width * .3,
                            Math.Max(minY, cy - region.Height * height / 2 - radius * .45));
                        break;
                    case "sides":
                        double offset = Math.Min(width * .42, region.Width * width / 2 + radius * .35);
                        double y = Math.Max(minY, cy - radius * .3);
                        Main(spec, 0, cx - offset, y);
                        Main(spec, 1, cx + offset, y);
                        break;
                    case "sky":
                        Main(spec, 0, width * (.2 + rng.Next() * .6), ScreenY(height * (.12 + rng.Next() * .22), enter + .6));
                        break;
                    default:
                        Main(spec, 0, cx + (rng.Next() - .5) * region.Width * width * .15, cy - radius * .15);
                        break;
                }
            }
        }
        return (bursts.ToArray(), launches.ToArray());

        double ScreenY(double y, double time) => y - worldY - rise(time);

        void Main(FoliaHanabiBurstSpec spec, int index, double x, double y) =>
            Spark(spec, enter + index * .15, Math.Min(width * .94, Math.Max(width * .06, x)), y, 1,
                "main" + index.ToString(CultureInfo.InvariantCulture), profile.Launch);

        void Spark(FoliaHanabiBurstSpec spec, double at, double x, double y, double scale, string key, bool launch)
        {
            bool shaped = spec.Kind is "ring" or "willow-ring" or "heart" or "star";
            double squash = spec.Kind == "ring" ? .4 + rng.Next() * .5 : 1;
            double rotation = shaped ? (rng.Next() - .5) * .6 : 0;
            bursts.Add(new(x, y, at, spec, scale, prefix + key, squash, rotation));
            if (launch && spec.Kind != "mine")
                launches.Add(new(x + (rng.Next() - .5) * width * .08, Math.Max(ScreenY(height * 1.03, at - .45), y + height * .2),
                    x, y, at - .45, .45, glow, prefix + key + ":launch"));
        }
    }
}
