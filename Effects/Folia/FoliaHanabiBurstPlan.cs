using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Produces the native star and flash trajectories from a single authored Hanabi burst.</summary>
internal static class FoliaHanabiBurstPlan
{
    private const double Golden = .6180339887498949;
    private const double GoldenAngle = 2.399963229728653;
    private const int White = 0xffffff, Gold = 0xffc760, Ember = 0xff9a3c;

    internal static FoliaHanabiFireworks.Burst Create(in FoliaHanabiBurstEvent ev, in FoliaHanabiColorPalette palette,
        double unit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var burst = ev;
        var spec = burst.Spec;
        string kind = spec.Kind;
        uint state = FoliaShotTimeline.Seed(burst.Seed + ":" + kind);
        double burstRadius = Math.Max(4, spec.Radius * unit * (burst.Scale == 0 ? 1 : burst.Scale));
        double duration = Math.Max(.2, spec.Duration);
        double at = burst.At, end = at;
        int starCount = Math.Max(0, spec.Count);
        double trailK = Math.Clamp(spec.Trail, 0, 1), twinkleK = Math.Clamp(spec.Twinkle, 0, 1);
        double minSize = Math.Max(1.4, unit * .0022);
        double cosRotation = Math.Cos(burst.Rotation), sinRotation = Math.Sin(burst.Rotation);
        int[] sparks = palette.Sparks, colors = spec.Colors;
        var stars = new List<FoliaHanabiFireworks.Star>(starCount);
        var flashes = new List<FoliaHanabiFireworks.Flash>();

        double Random()
        {
            state = unchecked(state + 0x6d2b79f5);
            uint bits = unchecked((state ^ (state >> 15)) * (state | 1));
            bits = unchecked(bits + (bits ^ (bits >> 7)) * (bits | 61)) ^ bits;
            return (bits ^ (bits >> 14)) / 4294967296d;
        }

        int Spark(double i)
        {
            if (sparks.Length == 0) return White;
            double chosen = colors.Length == 0 ? i : colors[(int)((i % colors.Length + colors.Length) % colors.Length)];
            int index = (int)((Round(chosen) % sparks.Length + sparks.Length) % sparks.Length);
            return sparks[index];
        }

        void Add(double vx, double vy, double drag, double life, double size, int color,
            double x0 = 0, double y0 = 0, double fall = 0, double start = 0, int? endColor = null, double shift = 1,
            int? trailColor = null, double trail = 0, int segments = 3, double fadeTail = .3, double strobe = 0,
            double strobeFrom = 0, double twinkle = 0, double glitter = 0, double spiral = 0, double spin = 0,
            double? phase = null, double depth = 1, int tex = 0)
        {
            token.ThrowIfCancellationRequested();
            double lifetime = Math.Min(life, duration - start - .02);
            if (lifetime <= .05) return;
            double born = at + start;
            end = Math.Max(end, born + lifetime);
            double rank = (stars.Count + 1) * Golden % 1;
            double angle = phase ?? Random() * Math.Tau;
            stars.Add(new(
                new(PackedSingle(burst.X + x0), PackedSingle(burst.Y + y0)),
                new(PackedSingle(vx), PackedSingle(vy)),
                PackedSingle(drag), PackedSingle(fall), Packed(born), PackedSingle(lifetime), PackedSingle(Math.Max(minSize, size)),
                FoliaHanabiFireworks.Rgb(color), FoliaHanabiFireworks.Rgb(endColor ?? color), PackedSingle(shift),
                FoliaHanabiFireworks.Rgb(trailColor ?? MixColor(color, Ember, .3)), PackedSingle(trail),
                trail > 0 ? Math.Max(1, segments) : 0, PackedSingle(fadeTail), PackedSingle(strobe), PackedSingle(strobeFrom),
                PackedSingle(twinkle), PackedSingle(glitter), PackedSingle(spiral), PackedSingle(spin), PackedSingle(angle),
                PackedSingle(depth), PackedSingle(rank), tex));
        }

        void AddFlash(double x, double y, double delay, double size, int color, double life = .32)
        {
            if (delay >= duration) return;
            double born = at + delay, lifetime = Math.Min(life, duration - delay);
            end = Math.Max(end, born + lifetime);
            flashes.Add(new(new(FoliaPlanNumber.ToSingle(burst.X + x), FoliaPlanNumber.ToSingle(burst.Y + y)), born,
                FoliaPlanNumber.ToSingle(lifetime), FoliaPlanNumber.ToSingle(size), FoliaHanabiFireworks.Rgb(MixColor(color, White, .7))));
        }

        double tilt = Random() * Math.Tau;
        double tiltCos = Math.Cos(tilt), tiltSin = Math.Sin(tilt);
        (double X, double Y, double Z) Sphere(double i, double count, double jitter = .25)
        {
            double z = 1 - 2 * (i + .5) / count;
            double r = Math.Sqrt(Math.Max(0, 1 - z * z));
            double phi = i * GoldenAngle + (Random() - .5) * jitter;
            double x = r * Math.Cos(phi), y = r * Math.Sin(phi);
            return (x, y * tiltCos - z * tiltSin, y * tiltSin + z * tiltCos);
        }

        (double X, double Y) Planar(double x, double y)
        {
            double sy = y * burst.Squash;
            return (x * cosRotation - sy * sinRotation, x * sinRotation + sy * cosRotation);
        }
        static double DepthOf(double z) => .62 + .38 * (z + 1) / 2;
        double Life(double low, double high) => duration * Lerp(low, high, Random());

        int primarySpark = Spark(0), secondarySpark = Spark(1), tertiarySpark = Spark(2);

        // Each preset keeps its authored ordering of random draws and emitted stars.
        switch (kind)
        {
            case "kiku":
            {
                var core = Round(starCount * 0.2);
                var main = starCount - core;
                var k = 3.2;
                for (double i = 0d; i < main; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, main);
                    var speed = burstRadius * k * (0.94 + Random() * 0.12);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.3,
                        life: Life(0.78, 0.98),
                        size: burstRadius * 0.02,
                        color: primarySpark,
                        endColor: MixColor(primarySpark, White, 0.65),
                        shift: 0.7,
                        trail: 0.1 + trailK * 0.38,
                        segments: 3,
                        trailColor: MixColor(primarySpark, Ember, 0.3),
                        twinkle: twinkleK,
                        depth: DepthOf(dz));
                }
                for (double i = 0d; i < core; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, core);
                    var speed = burstRadius * 3.6 * 0.42 * (0.95 + Random() * 0.1);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: 3.6,
                        fall: burstRadius * 0.2,
                        life: Life(0.4, 0.55),
                        size: burstRadius * 0.017,
                        color: secondarySpark,
                        trail: 0.04 + trailK * 0.08,
                        segments: 1,
                        fadeTail: 0.2,
                        depth: DepthOf(dz));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 1.1, primarySpark, 0.36);
                break;
            }
            case "botan":
            {
                var core = Round(starCount * 0.22);
                var main = starCount - core;
                var k = 3.6;
                for (double i = 0d; i < main; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, main, 0.12);
                    var speed = burstRadius * k * (0.97 + Random() * 0.06);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.24,
                        life: Life(0.85, 0.97),
                        size: burstRadius * 0.034,
                        color: primarySpark,
                        endColor: secondarySpark,
                        shift: 0.48,
                        fadeTail: 0.12,
                        twinkle: twinkleK * 0.6,
                        depth: DepthOf(dz));
                }
                for (double i = 0d; i < core; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, core, 0.12);
                    var speed = burstRadius * k * 0.5;
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.2,
                        life: Life(0.6, 0.72),
                        size: burstRadius * 0.03,
                        color: tertiarySpark,
                        endColor: MixColor(tertiarySpark, White, 0.5),
                        shift: 0.55,
                        fadeTail: 0.12,
                        depth: DepthOf(dz));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 1.2, primarySpark, 0.3);
                break;
            }
            case "yanagi":
            {
                var k = 2.5;
                var gold = MixColor(primarySpark, Gold, 0.6);
                for (double i = 0d; i < starCount; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, starCount, 0.4);
                    var speed = burstRadius * k * 0.72 * (0.9 + Random() * 0.2);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed - burstRadius * 0.25,
                        drag: k,
                        fall: burstRadius * 0.95,
                        life: Life(0.88, 0.99),
                        size: burstRadius * 0.013,
                        color: gold,
                        endColor: MixColor(gold, Ember, 0.6),
                        shift: 0.6,
                        trail: 0.35 + trailK * 0.95,
                        segments: 4,
                        trailColor: MixColor(gold, Ember, 0.35),
                        fadeTail: 0.45,
                        glitter: 0.25 + twinkleK * 0.5,
                        depth: DepthOf(dz) * 0.9);
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.8, gold, 0.3);
                break;
            }
            case "kamuro":
            {
                var k = 3d;
                var gold = MixColor(primarySpark, Gold, 0.78);
                for (double i = 0d; i < starCount; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, starCount, 0.2);
                    var speed = burstRadius * k * 1.05 * (0.95 + Random() * 0.1);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed - burstRadius * 0.12,
                        drag: k,
                        fall: burstRadius * 0.55,
                        life: Life(0.9, 0.99),
                        size: burstRadius * 0.017,
                        color: gold,
                        endColor: MixColor(gold, Ember, 0.5),
                        shift: 0.55,
                        trail: 0.45 + trailK * 0.8,
                        segments: 4,
                        trailColor: MixColor(gold, Ember, 0.25),
                        fadeTail: 0.5,
                        glitter: 0.55 + twinkleK * 0.45,
                        depth: DepthOf(dz));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 1.3, gold, 0.42);
                break;
            }
            case "senrin":
            {
                var flowers = Math.Max(4d, Math.Min(10d, Round(starCount / 14d)));
                var per = Math.Max(6d, Round(starCount / flowers));
                var k = 4.4;
                for (double f = 0d; f < flowers; f += 1d)
                {
                    var angle = f * GoldenAngle + Random() * 0.6;
                    var dist = burstRadius * 0.78 * Math.Sqrt((f + 0.5) / flowers);
                    var ox = Math.Cos(angle) * dist;
                    var oy = Math.Sin(angle) * dist;
                    var delay = 0.06 + f / flowers * duration * 0.42 + Random() * 0.05;
                    var r = burstRadius * (0.2 + Random() * 0.08);
                    var color = Spark(f);
                    for (double i = 0d; i < per; i += 1d)
                    {
                        var (dx, dy, dz) = Sphere(i, per, 0.3);
                        var speed = r * k * (0.92 + Random() * 0.16);
                        Add(
                            x0: ox,
                            y0: oy,
                            start: delay,
                            vx: dx * speed,
                            vy: dy * speed,
                            drag: k,
                            fall: burstRadius * 0.16,
                            life: duration * (0.32 + Random() * 0.12),
                            size: burstRadius * 0.017,
                            color: color,
                            endColor: MixColor(color, White, 0.6),
                            shift: 0.65,
                            trail: trailK * 0.08,
                            segments: 1,
                            fadeTail: 0.25,
                            twinkle: 0.3 + twinkleK * 0.7,
                            depth: DepthOf(dz));
                    }
                    AddFlash(ox, oy, delay, r * 1.4, color, 0.22);
                }
                break;
            }
            case "ring":
            {
                var k = 3.4;
                var outer = Round(starCount * 0.7);
                var inner = Round(starCount * 0.2);
                var core = starCount - outer - inner;
                void Ring(double count, double reach, int color, double size, double lifeLow)
                {
                    for (double i = 0d; i < count; i += 1d)
                    {
                        var (dx, dy) = Planar(Math.Cos(Math.Tau * i / count), Math.Sin(Math.Tau * i / count));
                        var speed = burstRadius * k * reach * (0.99 + Random() * 0.02);
                        Add(
                            vx: dx * speed,
                            vy: dy * speed,
                            drag: k,
                            fall: burstRadius * 0.18,
                            life: Life(lifeLow, lifeLow + 0.12),
                            size: size,
                            color: color,
                            endColor: MixColor(color, White, 0.5),
                            shift: 0.75,
                            trail: 0.05 + trailK * 0.2,
                            segments: 2,
                            twinkle: twinkleK);
                    }
                }
                Ring(outer, 1d, primarySpark, burstRadius * 0.022, 0.85);
                Ring(inner, 0.58, secondarySpark, burstRadius * 0.018, 0.7);
                for (double i = 0d; i < core; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, Math.Max(1d, core));
                    var speed = burstRadius * k * 0.18;
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.15,
                        life: Life(0.45, 0.6),
                        size: burstRadius * 0.02,
                        color: tertiarySpark,
                        depth: DepthOf(dz));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.9, primarySpark, 0.3);
                break;
            }
            case "heart":
            case "star":
            {
                var k = 3.4;
                var outline = Math.Max(12d, Round(starCount * 0.88));
                for (double i = 0d; i < outline; i += 1d)
                {
                    var u = i / outline;
                    double x;
                    double y;
                    if (kind == "heart")
                    {
                        var t = u * Math.Tau;
                        x = 16d * Math.Pow(Math.Sin(t), 3d) / 17d;
                        y = -(13d * Math.Cos(t) - 5d * Math.Cos(2d * t) - 2d * Math.Cos(3d * t) - Math.Cos(4d * t)) / 17d;
                    }
                    else
                    {
                        var edge = u * 10d;
                        var e = Math.Floor(edge);
                        var f = edge - e;
                        (double X, double Y) Vertex(double index)
                        {
                            var radius = index % 2d == 0d ? 1d : 0.4;
                            var a = -Math.PI / 2d + index * Math.PI / 5d;
                            return (Math.Cos(a) * radius, Math.Sin(a) * radius);
                        }
                        var (ax, ay) = Vertex(e);
                        var (bx, by) = Vertex(e + 1d);
                        x = Lerp(ax, bx, f);
                        y = Lerp(ay, by, f);
                    }
                    var (dx, dy) = Planar(x, y);
                    var speed = burstRadius * k * (0.99 + Random() * 0.02);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.1,
                        life: Life(0.8, 0.92),
                        size: burstRadius * 0.024,
                        color: primarySpark,
                        endColor: MixColor(primarySpark, White, 0.55),
                        shift: 0.7,
                        trail: 0.04 + trailK * 0.1,
                        segments: 1,
                        fadeTail: 0.25,
                        twinkle: twinkleK);
                }
                var core = starCount - outline;
                for (double i = 0d; i < core; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, Math.Max(1d, core));
                    var speed = burstRadius * k * 0.15;
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.1,
                        life: Life(0.4, 0.55),
                        size: burstRadius * 0.018,
                        color: secondarySpark,
                        depth: DepthOf(dz));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.8, primarySpark, 0.28);
                break;
            }
            case "palm":
            {
                var branches = Math.Max(6d, Math.Min(14d, Round(starCount / 9d)));
                var crumbs = Math.Max(0d, Math.Min(6d, Math.Floor((starCount - branches) / branches)));
                var k = 2.3;
                var gold = MixColor(primarySpark, Gold, 0.45);
                for (double b = 0d; b < branches; b += 1d)
                {
                    var angle = Math.Tau * b / branches + (Random() - 0.5) * 0.35;
                    var up = -Math.Sin(angle);
                    var reach = 1d + up * 0.15 + (Random() - 0.5) * 0.1;
                    var dx = Math.Cos(angle);
                    var dy = Math.Sin(angle);
                    var speed = burstRadius * k * reach;
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.7,
                        life: Life(0.88, 0.98),
                        size: burstRadius * 0.05,
                        color: gold,
                        endColor: MixColor(gold, Ember, 0.55),
                        shift: 0.55,
                        trail: 0.4 + trailK * 0.55,
                        segments: 5,
                        trailColor: MixColor(gold, Ember, 0.3),
                        fadeTail: 0.4,
                        glitter: 0.3 + twinkleK * 0.4);
                    for (double j = 0d; j < crumbs; j += 1d)
                    {
                        var f = 0.9 - j * 0.1;
                        Add(
                            vx: dx * speed * f + (Random() - 0.5) * burstRadius * 0.3,
                            vy: dy * speed * f + (Random() - 0.5) * burstRadius * 0.3,
                            drag: k,
                            fall: burstRadius * 0.75,
                            life: Life(0.55, 0.85),
                            size: burstRadius * 0.014,
                            color: MixColor(gold, White, 0.3),
                            trail: 0.08,
                            segments: 1,
                            fadeTail: 0.5,
                            glitter: 0.8);
                    }
                }
                AddFlash(0d, 0d, 0d, burstRadius * 1d, gold, 0.4);
                break;
            }
            case "crossette":
            {
                var parents = Math.Max(6d, Math.Min(16d, Round(starCount / 5d)));
                var k = 2.8;
                var kc = 3.4;
                var fall = burstRadius * 0.32;
                for (double p = 0d; p < parents; p += 1d)
                {
                    var angle = Math.Tau * p / parents + (Random() - 0.5) * 0.4;
                    var speed = burstRadius * k * 0.72 * (0.9 + Random() * 0.2);
                    var vx = Math.Cos(angle) * speed;
                    var vy = Math.Sin(angle) * speed;
                    var split = duration * (0.28 + Random() * 0.08);
                    Add(
                        vx: vx,
                        vy: vy,
                        drag: k,
                        fall: fall,
                        life: split,
                        size: burstRadius * 0.024,
                        color: primarySpark,
                        trail: 0.08 + trailK * 0.2,
                        segments: 2,
                        fadeTail: 0.05);
                    var e = Math.Exp(-k * split);
                    var f = (1d - e) / k;
                    var sx = vx * f;
                    var sy = vy * f + fall * (split - f);
                    var svx = vx * e;
                    var svy = (vy - fall) * e + fall;
                    var turn = angle + Math.PI / 4d + (Random() - 0.5) * 0.3;
                    for (double q = 0d; q < 4d; q += 1d)
                    {
                        var a = turn + q * Math.PI / 2d;
                        var cs = burstRadius * kc * 0.36;
                        Add(
                            x0: sx,
                            y0: sy,
                            start: split,
                            vx: svx * 0.35 + Math.Cos(a) * cs,
                            vy: svy * 0.35 + Math.Sin(a) * cs,
                            drag: kc,
                            fall: burstRadius * 0.38,
                            life: duration * (0.45 + Random() * 0.12),
                            size: burstRadius * 0.018,
                            color: secondarySpark,
                            endColor: MixColor(secondarySpark, White, 0.5),
                            shift: 0.7,
                            trail: 0.06 + trailK * 0.18,
                            segments: 2,
                            twinkle: twinkleK);
                    }
                    AddFlash(sx, sy, split, burstRadius * 0.2, secondarySpark, 0.16);
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.8, primarySpark, 0.3);
                break;
            }
            case "strobe":
            {
                var k = 4d;
                var white = MixColor(primarySpark, White, 0.55);
                for (double i = 0d; i < starCount; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, starCount, 0.6);
                    var speed = burstRadius * k * 0.88 * (0.8 + Random() * 0.3);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: k,
                        fall: burstRadius * 0.12,
                        life: Life(0.85, 0.99),
                        size: burstRadius * 0.028,
                        color: white,
                        endColor: Spark(i),
                        shift: 0.25,
                        strobe: 7d + Random() * 7d,
                        strobeFrom: 0.3 + Random() * 0.25,
                        fadeTail: 0.15,
                        depth: DepthOf(dz),
                        tex: (int)(Random() < 0.3 ? 1d : 0d));
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.9, white, 0.3);
                break;
            }
            case "hachi":
            {
                var k = 2.5;
                var silver = MixColor(primarySpark, White, 0.7);
                for (double i = 0d; i < starCount; i += 1d)
                {
                    var angle = Random() * Math.Tau;
                    var speed = burstRadius * k * (0.3 + Random() * 0.6);
                    Add(
                        vx: Math.Cos(angle) * speed,
                        vy: Math.Sin(angle) * speed,
                        drag: k,
                        fall: burstRadius * 0.25,
                        life: Life(0.5, 0.98),
                        size: burstRadius * 0.013,
                        color: silver,
                        endColor: Spark(i),
                        shift: 0.6,
                        trail: 0.08 + trailK * 0.14,
                        segments: 2,
                        trailColor: MixColor(silver, Ember, 0.3),
                        spiral: burstRadius * (0.05 + Random() * 0.11),
                        spin: (Random() < 0.5 ? -1d : 1d) * (9d + Random() * 12d),
                        twinkle: 0.4 + twinkleK * 0.6,
                        fadeTail: 0.3);
                }
                AddFlash(0d, 0d, 0d, burstRadius * 0.6, silver, 0.24);
                break;
            }
            case "willow-ring":
            {
                var inner = Round(starCount * 0.35);
                var outer = starCount - inner;
                var gold = MixColor(secondarySpark, Gold, 0.7);
                for (double i = 0d; i < inner; i += 1d)
                {
                    var (dx, dy) = Planar(Math.Cos(Math.Tau * i / inner), Math.Sin(Math.Tau * i / inner));
                    var speed = burstRadius * 3.6 * 0.46;
                    Add(
                        vx: dx * speed,
                        vy: dy * speed,
                        drag: 3.6,
                        fall: burstRadius * 0.15,
                        life: Life(0.45, 0.55),
                        size: burstRadius * 0.03,
                        color: primarySpark,
                        endColor: MixColor(primarySpark, White, 0.5),
                        shift: 0.6,
                        fadeTail: 0.1);
                }
                for (double i = 0d; i < outer; i += 1d)
                {
                    var (dx, dy, dz) = Sphere(i, outer, 0.4);
                    var speed = burstRadius * 2.6 * (0.92 + Random() * 0.12);
                    Add(
                        vx: dx * speed,
                        vy: dy * speed - burstRadius * 0.2,
                        drag: 2.6,
                        fall: burstRadius * 0.9,
                        life: Life(0.88, 0.99),
                        size: burstRadius * 0.013,
                        color: gold,
                        endColor: MixColor(gold, Ember, 0.6),
                        shift: 0.6,
                        trail: 0.35 + trailK * 0.9,
                        segments: 4,
                        trailColor: MixColor(gold, Ember, 0.3),
                        fadeTail: 0.45,
                        glitter: 0.3 + twinkleK * 0.4,
                        depth: DepthOf(dz) * 0.9);
                }
                AddFlash(0d, 0d, 0d, burstRadius * 1d, primarySpark, 0.34);
                break;
            }
            case "mine":
            {
                var volleys = Math.Max(4d, Math.Min(8d, Round(duration * 2.6)));
                var per = Math.Max(4d, Round(starCount / volleys));
                var k = 1.7;
                for (double v = 0d; v < volleys; v += 1d)
                {
                    var delay = v / volleys * duration * 0.55;
                    var lean = (v % 2d == 0d ? -1d : 1d) * (0.12 + Random() * 0.2);
                    var color = Spark(v);
                    var lifeV = Math.Min(0.9 + Random() * 0.5, duration * 0.6);
                    for (double i = 0d; i < per; i += 1d)
                    {
                        var angle = -Math.PI / 2d + lean + ((i + 0.5) / per - 0.5) * 1.3 + (Random() - 0.5) * 0.12;
                        var speed = burstRadius * k * (1.45 + Random() * 0.45);
                        Add(
                            start: delay,
                            vx: Math.Cos(angle) * speed,
                            vy: Math.Sin(angle) * speed,
                            drag: k,
                            fall: burstRadius * 0.9,
                            life: lifeV * (0.8 + Random() * 0.2),
                            size: burstRadius * 0.02,
                            color: color,
                            endColor: MixColor(color, White, 0.6),
                            shift: 0.7,
                            trail: 0.1 + trailK * 0.3,
                            segments: 3,
                            fadeTail: 0.3,
                            twinkle: twinkleK);
                    }
                    AddFlash(0d, 0d, delay, burstRadius * 0.35, color, 0.18);
                }
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown Hanabi burst.");
        }
        return new(at, end, stars.ToArray(), flashes.ToArray());
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    internal static int MixColor(int first, int second, double amount)
    {
        if (amount <= 0) return first;
        if (amount >= 1) return second;
        int Channel(int shift)
        {
            int a = first >> shift & 255, b = second >> shift & 255;
            return (int)Round(a + (b - a) * amount);
        }
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    private static double Round(double value)
    {
        double down = Math.Floor(value);
        return value - down < .5 ? down : down + 1;
    }

    private static double Packed(double value)
    {
        double rounded = Round(value * 100000) / 100000;
        if (!double.IsFinite(rounded))
            throw new InvalidOperationException("Non-finite Hanabi star.");
        // The frozen adapter writes JSON, which does not retain a signed zero.
        return rounded == 0 ? 0 : rounded;
    }

    private static float PackedSingle(double value) => FoliaPlanNumber.ToSingle(Packed(value));
}
