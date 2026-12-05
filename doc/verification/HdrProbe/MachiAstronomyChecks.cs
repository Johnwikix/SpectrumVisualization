using System;
using System.Numerics;
using WinExSpectrumTest.Effects.Folia;

internal static class MachiAstronomyChecks
{
    internal static int Run()
    {
        var astronomy = new MachiAstronomy();
        MachiObserver london = new(51.5072, -.1276), sydney = new(-33.8688, 151.2093), tromso = new(69.6492, 18.9553);
        TimeSpan utc = TimeSpan.Zero, bst = TimeSpan.FromHours(1), aedt = TimeSpan.FromHours(11), cest = TimeSpan.FromHours(2);
        var londonSummer = new DateTimeOffset(2026, 6, 21, 13, 2, 0, bst);
        var londonWinter = new DateTimeOffset(2026, 12, 21, 11, 58, 0, utc);
        // 中天高度对照，公开读数包含大气折射并四舍五入。
        // https://www.timeanddate.com/sun/uk/london?month=6&year=2026
        // https://www.timeanddate.com/sun/uk/london?month=12&year=2026
        // https://www.timeanddate.com/sun/australia/sydney?month=12&year=2026
        // https://www.timeanddate.com/sun/norway/tromso?month=6&year=2026
        // https://www.timeanddate.com/sun/norway/tromso?month=12&year=2026
        Near("London June Sun elevation", Elevation(astronomy.GetDirections(londonSummer, london, null).SunDirection), 61.9, .3);
        Near("London December Sun elevation", Elevation(astronomy.GetDirections(londonWinter, london, null).SunDirection), 15.1, .3);
        var sydneyTransit = astronomy.GetDirections(new(2026, 12, 21, 12, 53, 0, aedt), sydney, null);
        Near("Sydney December Sun elevation", Elevation(sydneyTransit.SunDirection), 79.6, .3);
        Near("Sydney December Sun true azimuth", Azimuth(sydneyTransit.SunDirection), 0, 1.2, true);
        var tromsoWinter = new DateTimeOffset(2026, 12, 21, 11, 42, 0, bst);
        var tromsoSummer = new DateTimeOffset(2026, 6, 21, 12, 45, 0, cest);
        // 冬至极夜使用太阳赤纬推导不含大气折射的几何中天高度。
        const double solsticeDeclination = -23.44;
        double geometricSunElevation = 90 - (tromso.Latitude - solsticeDeclination);
        Near("Tromsø December Sun geometric elevation", Elevation(astronomy.GetDirections(tromsoWinter, tromso, null).SunDirection), geometricSunElevation, .15);
        Near("Tromsø June Sun elevation", Elevation(astronomy.GetDirections(tromsoSummer, tromso, null).SunDirection), 43.8, .3);
        for (int i = 0; i < 24; i++)
        {
            Require(astronomy.GetDirections(tromsoWinter.AddHours(i), tromso, null).SunDirection.Y < 0, "Tromsø December polar night");
            Require(astronomy.GetDirections(tromsoSummer.AddHours(i), tromso, null).SunDirection.Y > 0, "Tromsø June midnight Sun");
        }

        // https://www.timeanddate.com/moon/uk/london?month=12&year=2026
        // https://www.timeanddate.com/moon/australia/sydney?month=12&year=2026
        var waning = astronomy.GetDirections(new(2026, 12, 5, 8, 57, 0, utc), london, null);
        Near("London Moon elevation Dec 5", Elevation(waning.MoonDirection), 21.0, .9);
        Near("London Moon illumination Dec 5", waning.MoonIllumination, .124, .025);
        Near("London Moon true azimuth at transit", Azimuth(waning.MoonDirection), 180, 1.5, true);
        Require(waning.SunDirection.Y > 0 && waning.MoonDirection.Y > 0, "December 5 in London is a daytime Moon");
        var waxing = astronomy.GetDirections(new(2026, 12, 21, 22, 12, 0, aedt), sydney, null);
        Near("Sydney Moon elevation Dec 21", Elevation(waxing.MoonDirection), 31.8, .9);
        Near("Sydney Moon illumination Dec 21", waxing.MoonIllumination, .901, .025);
        Near("Sydney Moon true azimuth at transit", Azimuth(waxing.MoonDirection), 0, 1.5, true);
        Require(astronomy.GetDirections(new(2026, 12, 9, 0, 51, 0, utc), london, null).MoonIllumination < .02, "December new Moon");
        Require(astronomy.GetDirections(new(2026, 12, 24, 1, 28, 0, utc), london, null).MoonIllumination > .98, "December full Moon");

        // https://www.timeanddate.com/time/change/usa/new-york?year=2026
        MachiObserver newYork = new(40.7128, -74.006);
        TimeSpan edt = TimeSpan.FromHours(-4), est = TimeSpan.FromHours(-5);
        var first = new DateTimeOffset(2026, 11, 1, 1, 30, 0, edt);
        var second = new DateTimeOffset(2026, 11, 1, 1, 30, 0, est);
        var a = astronomy.GetDirections(first, newYork, null);
        var b = astronomy.GetDirections(second, newYork, null);
        var universal = astronomy.GetDirections(first.ToUniversalTime(), newYork, null);
        Require(Angle(a.SunDirection, universal.SunDirection) < .001 && Angle(a.MoonDirection, universal.MoonDirection) < .001,
            "same physical instant gives the same sky in UTC and EDT");
        Require(Angle(a.SunDirection, b.SunDirection) is > 10 and < 16 && Angle(a.MoonDirection, b.MoonDirection) is > 10 and < 16,
            "the repeated DST hour corresponds to positions one hour apart");


        var beforeFallback = new DateTimeOffset(2026, 11, 1, 1, 59, 59, 750, edt);
        var afterFallback = new DateTimeOffset(2026, 11, 1, 1, 0, 0, 250, est);
        var beforeDstCycle = astronomy.GetDirections(beforeFallback, newYork, 89.0, est);
        var afterDstCycle = astronomy.GetDirections(afterFallback, newYork, 89.0, est);
        Require(Angle(beforeDstCycle.SunDirection, afterDstCycle.SunDirection) < .01
            && Angle(beforeDstCycle.MoonDirection, afterDstCycle.MoonDirection) < .01,
            "four-minute path remains continuous across the DST fall-back boundary");
        var sameCycleUtc = astronomy.GetDirections(beforeFallback.ToUniversalTime(), newYork, 89.0, est);
        Require(Angle(beforeDstCycle.SunDirection, sameCycleUtc.SunDirection) < .001
            && Angle(beforeDstCycle.MoonDirection, sameCycleUtc.MoonDirection) < .001,
            "cycle uses the standard meridian independently of the instant's display offset");

        var localMidnight = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.FromHours(8));
        foreach (var instant in new[] { localMidnight, new DateTimeOffset(2027, 1, 1, 0, 0, 0, utc) })
        {
            var before = astronomy.GetDirections(instant.AddMilliseconds(-250), london, null);
            var after = astronomy.GetDirections(instant.AddMilliseconds(250), london, null);
            Require(Angle(before.SunDirection, after.SunDirection) < .01 && Angle(before.MoonDirection, after.MoonDirection) < .01,
                "real-time sky remains continuous across midnight");
            before = astronomy.GetDirections(instant.AddMilliseconds(-250), london, 99.0);
            after = astronomy.GetDirections(instant.AddMilliseconds(250), london, 99.0);
            Require(Angle(before.SunDirection, after.SunDirection) < .01 && Angle(before.MoonDirection, after.MoonDirection) < .01,
                "four-minute path remains continuous at real midnight");
        }
        var fallback = MachiObserver.FromStandardOffset(TimeSpan.FromHours(8));
        Require(fallback.Latitude == 30 && fallback.Longitude == 120, "fallback uses 30° N and UTC+8 standard meridian");
        Require(MachiObserver.FromStandardOffset(TimeSpan.FromMinutes(330)).Longitude == 82.5, "fractional time zones retain correct meridian");
        TimeSpan chinaStandard = TimeSpan.FromHours(8);
        var evening = new DateTimeOffset(2026, 12, 5, 21, 0, 0, chinaStandard);
        var cycleEnd = astronomy.GetDirections(evening, fallback, MachiAstronomy.CycleDurationSeconds - .001, chinaStandard);
        var cycleStart = astronomy.GetDirections(evening, fallback, 0, chinaStandard);
        var actualEvening = astronomy.GetDirections(evening, fallback);
        Require(Angle(cycleStart.SunDirection, actualEvening.SunDirection) < .001
            && Angle(cycleStart.MoonDirection, actualEvening.MoonDirection) < .001, "cycle begins at 21:00 standard time");
        Require(Angle(cycleEnd.SunDirection, cycleStart.SunDirection) < .01 && Angle(cycleEnd.MoonDirection, cycleStart.MoonDirection) < .01,
            "four-minute cycle closes smoothly");
        var summer = astronomy.GetDirections(londonSummer, fallback, 150);
        var winter = astronomy.GetDirections(londonWinter, fallback, 150);
        Require(Angle(summer.SunDirection, winter.SunDirection) > 35 && Angle(summer.MoonDirection, winter.MoonDirection) > 10,
            "four-minute cycle responds to the real date");
        var moved = astronomy.GetDirections(londonSummer, new(fallback.Latitude, fallback.Longitude + 45));
        var original = astronomy.GetDirections(londonSummer, fallback);
        Require(Angle(moved.SunDirection, original.SunDirection) > 30 && Angle(moved.MoonDirection, original.MoonDirection) > 30,
            "both bodies respond to a change of longitude");
        Console.WriteLine("PASS astronomical positions, phase, polar day/night, DST, fallback, and midnight/cycle continuity.");
        return 0;
    }

    internal static double Angle(Vector3 left, Vector3 right)
        => 2 * Math.Asin(Math.Min(1, Vector3.Distance(Vector3.Normalize(left), Vector3.Normalize(right)) * .5)) * (180 / Math.PI);

    internal static double Elevation(Vector3 direction) => Math.Asin(Math.Clamp(direction.Y, -1, 1)) * (180 / Math.PI);
    private static double Azimuth(Vector3 direction)
        => Math.Atan2(Vector3.Dot(direction, new(.8f, 0, .6f)), Vector3.Dot(direction, new(.6f, 0, -.8f))) * (180 / Math.PI);

    private static void Near(string label, double measured, double expected, double tolerance, bool wrap = false)
    {
        double error = Math.Abs(wrap ? Math.IEEERemainder(measured - expected, 360) : measured - expected);
        Console.WriteLine($"{label}: measured {measured:F4}, reference {expected:F4}, error {error:F4}, limit {tolerance:F4}");
        Require(error <= tolerance, label);
    }

    internal static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}

