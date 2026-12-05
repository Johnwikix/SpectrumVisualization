using System;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal readonly record struct MachiObserver(double Latitude, double Longitude)
{
    // 系统时区的标准中央经线保留当地太阳时的量级。夏令时只改变民用时钟。
    internal static MachiObserver FromStandardOffset(TimeSpan offset) =>
        new(30, Math.IEEERemainder(15 * offset.TotalHours, 360));
}

internal struct MachiAstronomy
{
    private const double RadiansPerDegree = Math.PI / 180;
    internal const double CycleDurationSeconds = 240;
    private const double CycleStartHour = 21;
    private static readonly long J2000Ticks = new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;

    private long _ephemerisMinute;
    private Equatorial _minuteStart, _minuteEnd;

    private readonly record struct Equatorial(Vector3 Sun, Vector3 Moon);

    internal readonly record struct Directions(Vector3 SunDirection, Vector3 MoonDirection,
        float MoonIllumination, float SunEast);

    internal Directions GetDirections(DateTimeOffset now, MachiObserver observer, double? cycleSeconds = null,
        TimeSpan standardOffset = default)
    {
        double daysSinceJ2000 = (now.UtcTicks - J2000Ticks) / (double)TimeSpan.TicksPerDay;
        long minute = now.UtcTicks / TimeSpan.TicksPerMinute;
        long minuteTicks = minute * TimeSpan.TicksPerMinute;
        if (minute != _ephemerisMinute || _minuteStart.Sun == Vector3.Zero)
        {
            double minuteStart = (minuteTicks - J2000Ticks) / (double)TimeSpan.TicksPerDay;
            _minuteStart = minute == _ephemerisMinute + 1 && _minuteEnd.Sun != Vector3.Zero
                ? _minuteEnd : ComputeEphemeris(minuteStart);
            _minuteEnd = ComputeEphemeris((minuteTicks + TimeSpan.TicksPerMinute - J2000Ticks) / (double)TimeSpan.TicksPerDay);
            _ephemerisMinute = minute;
        }
        // 在相邻分钟的赤道坐标之间插值，移动时刻跨分钟或日期也能连续。
        float minuteFraction = (now.UtcTicks - minuteTicks) / (float)TimeSpan.TicksPerMinute;
        Vector3 sunEquatorial = Vector3.Normalize(Vector3.Lerp(_minuteStart.Sun, _minuteEnd.Sun, minuteFraction));
        Vector3 moonEquatorial = Vector3.Lerp(_minuteStart.Moon, _minuteEnd.Moon, minuteFraction);

        // USNO 近似格林威治平恒星时。实际天体方位需要 UTC 和真实经度。
        double siderealHours = 18.697374558 + 24.06570982441908 * daysSinceJ2000;
        if (cycleSeconds is double elapsed)
        {
            // 四分钟扫过当地标准时的一天，夏令时切换不会跳动。
            // 轨道仍来自设备当前日期。每圈只旋转观察方向，接缝没有月球日间漂移。
            double virtualHours = CycleStartHour + (elapsed % CycleDurationSeconds) * (24 / CycleDurationSeconds);
            double standardHours = now.UtcDateTime.TimeOfDay.TotalHours + standardOffset.TotalHours;
            siderealHours += virtualHours - standardHours;
        }
        var (sinSidereal, cosSidereal) = Math.SinCos(Math.IEEERemainder(siderealHours, 24) * (Math.Tau / 24)
            + observer.Longitude * RadiansPerDegree);
        var (sinLatitude, cosLatitude) = Math.SinCos(observer.Latitude * RadiansPerDegree);
        Vector3 east = new((float)-sinSidereal, (float)cosSidereal, 0);
        Vector3 meridian = new((float)cosSidereal, (float)sinSidereal, 0);
        Vector3 up = (float)cosLatitude * meridian + (float)sinLatitude * Vector3.UnitZ;
        Vector3 north = (float)cosLatitude * Vector3.UnitZ - (float)sinLatitude * meridian;

        float sunEast = Vector3.Dot(sunEquatorial, east);
        Vector3 sun = ToScene(sunEast, Vector3.Dot(sunEquatorial, up), Vector3.Dot(sunEquatorial, north));
        // 月球距离以地球半径计。减去观察者的一地球半径，校正近地平线的视差。
        Vector3 moon = ToScene(Vector3.Dot(moonEquatorial, east), Vector3.Dot(moonEquatorial, up) - 1,
            Vector3.Dot(moonEquatorial, north));
        float moonIllumination = Math.Clamp((1 - Vector3.Dot(sunEquatorial, Vector3.Normalize(moonEquatorial))) * .5f, 0, 1);
        return new(Vector3.Normalize(sun), Vector3.Normalize(moon), moonIllumination, sunEast);
    }

    private static Equatorial ComputeEphemeris(double daysSinceJ2000)
    {
        // Paul Schlyter 的低精度轨道公式，历元为 1999-12-31 00:00 UTC。
        // https://stjarnhimlen.se/comp/ppcomp.html
        double days = daysSinceJ2000 + 1.5;
        var (sinObliquity, cosObliquity) = Math.SinCos((23.4393 - 3.563e-7 * days) * RadiansPerDegree);
        double sunPerihelion = 282.9404 + 4.70935e-5 * days;
        double sunAnomaly = NormalizeDegrees(356.0470 + .9856002585 * days);
        var (sunTrueAnomaly, _) = Orbit(sunAnomaly, .016709 - 1.151e-9 * days);
        double sunLongitude = (sunPerihelion + sunTrueAnomaly) * RadiansPerDegree;
        Vector3 sun = ToEquatorial(sunLongitude, 0, 1, sinObliquity, cosObliquity);

        double moonNode = NormalizeDegrees(125.1228 - .0529538083 * days);
        double moonPerigee = NormalizeDegrees(318.0634 + .1643573223 * days);
        double moonAnomaly = NormalizeDegrees(115.3654 + 13.0649929509 * days);
        var (moonTrueAnomaly, moonRadius) = Orbit(moonAnomaly, .0549);
        var (sinArgument, cosArgument) = Math.SinCos((moonTrueAnomaly + moonPerigee) * RadiansPerDegree);
        var (sinInclination, cosInclination) = Math.SinCos(5.1454 * RadiansPerDegree);
        double elongation = moonNode + moonPerigee + moonAnomaly - sunPerihelion - sunAnomaly;
        double latitudeArgument = moonPerigee + moonAnomaly;
        double longitudeCorrection = -1.274 * Sin(moonAnomaly - 2 * elongation) + .658 * Sin(2 * elongation)
            - .186 * Sin(sunAnomaly) - .059 * Sin(2 * moonAnomaly - 2 * elongation)
            - .057 * Sin(moonAnomaly - 2 * elongation + sunAnomaly) + .053 * Sin(moonAnomaly + 2 * elongation)
            + .046 * Sin(2 * elongation - sunAnomaly) + .041 * Sin(moonAnomaly - sunAnomaly)
            - .035 * Sin(elongation) - .031 * Sin(moonAnomaly + sunAnomaly)
            - .015 * Sin(2 * latitudeArgument - 2 * elongation) + .011 * Sin(moonAnomaly - 4 * elongation);
        double latitudeCorrection = -.173 * Sin(latitudeArgument - 2 * elongation)
            - .055 * Sin(moonAnomaly - latitudeArgument - 2 * elongation)
            - .046 * Sin(moonAnomaly + latitudeArgument - 2 * elongation)
            + .033 * Sin(latitudeArgument + 2 * elongation) + .017 * Sin(2 * moonAnomaly + latitudeArgument);
        double moonLongitude = Math.Atan2(sinArgument * cosInclination, cosArgument)
            + (moonNode + longitudeCorrection) * RadiansPerDegree;
        double moonLatitude = Math.Asin(sinArgument * sinInclination) + latitudeCorrection * RadiansPerDegree;
        double distance = 60.2666 * moonRadius - .58 * Cos(moonAnomaly - 2 * elongation) - .46 * Cos(2 * elongation);
        Vector3 moon = ToEquatorial(moonLongitude, moonLatitude, distance, sinObliquity, cosObliquity);
        return new(sun, moon);
    }

    private static (double TrueAnomalyDegrees, double Radius) Orbit(double meanAnomaly, double eccentricity)
    {
        double mean = meanAnomaly * RadiansPerDegree;
        var (sinMean, cosMean) = Math.SinCos(mean);
        double eccentric = mean + eccentricity * sinMean * (1 + eccentricity * cosMean);
        var (sinEccentric, cosEccentric) = Math.SinCos(eccentric);
        double x = cosEccentric - eccentricity;
        double y = Math.Sqrt(1 - eccentricity * eccentricity) * sinEccentric;
        return (Math.Atan2(y, x) / RadiansPerDegree, Math.Sqrt(x * x + y * y));
    }

    private static Vector3 ToEquatorial(double longitude, double latitude, double radius,
        double sinObliquity, double cosObliquity)
    {
        var (sinLongitude, cosLongitude) = Math.SinCos(longitude);
        var (sinLatitude, cosLatitude) = Math.SinCos(latitude);
        double y = sinLongitude * cosLatitude;
        return new((float)(radius * cosLongitude * cosLatitude),
            (float)(radius * (y * cosObliquity - sinLatitude * sinObliquity)),
            (float)(radius * (y * sinObliquity + sinLatitude * cosObliquity)));
    }

    // 沿用四个布景原先的世界东向 (+.8, 0, +.6)，正北为其水平正交方向。
    private static Vector3 ToScene(float east, float up, float north) =>
        new(.8f * east + .6f * north, up, .6f * east - .8f * north);

    private static double NormalizeDegrees(double degrees) => Math.IEEERemainder(degrees, 360);
    private static double Sin(double degrees) => Math.Sin(degrees * RadiansPerDegree);
    private static double Cos(double degrees) => Math.Cos(degrees * RadiansPerDegree);
}
