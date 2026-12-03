using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaDiorama
{
    private enum Shot { PushIn, PullBack, Orbit, Track, Crane, Hold, Swell, Spiral, Pendulum, Flyby, Arc, Float, Glide }
    private enum Primitive { Box, Sphere, Cone, Torus }
    private static readonly string[] ShotNames =
        ["pushIn", "pullBack", "orbit", "track", "crane", "hold", "swell", "spiral", "pendulum", "flyby", "arc", "float", "glide"];

    private readonly record struct Point3(double X, double Y, double Z)
    {
        internal double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        internal Point3 Normalized()
        {
            double length = Length;
            return length == 0 ? this : new(X / length, Y / length, Z / length);
        }
        internal Vector3 ToSingle() => new((float)(X == 0 ? 0 : X), (float)(Y == 0 ? 0 : Y), (float)(Z == 0 ? 0 : Z));
        internal Point3 Cross(Point3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public static Point3 operator +(Point3 a, Point3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Point3 operator -(Point3 a, Point3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Point3 operator *(Point3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    }

    // These are the fields actually consumed from the original cameraPath.ts song input.
    // Chorus and block metadata were absent in this planner even when available in the text atlas.
    private static (Line[], Surface[]) PlanSong(FoliaPreparedLine[] lyrics, int seed, CancellationToken token)
    {
        var lines = new Line[lyrics.Length];
        var surfaces = new List<Surface>();
        var indices = new Dictionary<(Primitive, double), int>();
        var shared = new Dictionary<(Primitive, int), Surface>();
        var specs = new Formation[7];
        Point3 position = default;
        int previous = -1, previous2 = -1;
        for (int i = 0; i < lyrics.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            double yaw = .5 * (Math.Sin(i * .23 + seed * .017) * .62 + Math.Sin(i * .11 + seed * .041 + 1.3) * .38);
            double pitch = .32 * Math.Sin(i * .17 + seed * .029 + .7);
            double cp = Math.Cos(pitch);
            var direction = new Point3(Math.Sin(yaw) * cp, Math.Sin(pitch), -Math.Cos(yaw) * cp);
            Point3 next = position + direction * 8;
            Point3 forward = (next - position).Normalized();
            Point3 right = forward.Cross(new(0, 1, 0)).Normalized();
            Point3 up = right.Cross(forward).Normalized();
            double salt = seed + i * 11d;
            double offsetR = (Math.Sin(i * .47 + seed * .019) * .7 + (Unit(salt + 2) - .5) * .6) * 1.8;
            double offsetU = (Math.Sin(i * .29 + seed * .027 + .9) * .7 + (Unit(salt + 4) - .5) * .6) * 1.2;
            int picked = PickShot(lyrics[i].Source.Words, Unit(seed + i * 101d + 7));
            var shot = (Shot)picked;
            if (picked == previous || picked == previous2)
            {
                int pool = ShotNames.Length - 1 - (previous >= 0 && previous != picked ? 1 : 0)
                    - (previous2 >= 0 && previous2 != picked && previous2 != previous ? 1 : 0);
                int alternate = (int)(Unit(seed + i * 53d + 19) * pool) % pool;
                for (int k = 0; k < ShotNames.Length; k++)
                    if (k != picked && k != previous && k != previous2 && alternate-- == 0) { shot = (Shot)k; break; }
            }
            previous2 = previous;
            previous = picked;
            float side = Unit(seed + i * 7d + 3) < .5 ? -1 : 1;
            int count = Form(specs, shot, seed + i * 97d, side);
            ResolveClearance(specs.AsSpan(0, count));
            var clusters = new Cluster[count];
            for (int j = 0; j < count; j++)
            {
                ref readonly var spec = ref specs[j];
                var key = (spec.Kind, spec.Stretch);
                if (!indices.TryGetValue(key, out int surface))
                {
                    int quarters = (int)Math.Floor(Math.Max(.2, spec.Stretch) * 4 + .5);
                    if (!shared.TryGetValue((spec.Kind, quarters), out var geometry))
                    {
                        geometry = MakeSurface(spec.Kind, quarters / 4d);
                        shared.Add((spec.Kind, quarters), geometry);
                    }
                    surface = surfaces.Count;
                    indices.Add(key, surface);
                    surfaces.Add(geometry);
                }
                var world = position + right * (offsetR + spec.R) + up * (offsetU + spec.U) + forward * spec.D;
                clusters[j] = new(world.ToSingle(), (float)spec.Scale, (float)spec.Stretch, surface, spec.Color, spec.D > 3.5);
            }
            Vector3 r = right.ToSingle(), u = up.ToSingle();
            // Text placement used Single arithmetic after field decoding. Cluster placement used double.
            lines[i] = new(position.ToSingle() + r * (float)offsetR + u * (float)offsetU, r, u, forward.ToSingle(),
                (float)(.82 + Unit(salt + 5) * .46), (float)((Unit(salt + 6) - .5) * 2 * .2),
                (float)((Unit(salt + 7) - .5) * 2 * .16), (float)((Unit(salt + 8) - .5) * 2 * 1.1),
                ShotNames[(int)shot], side, clusters);
            position = next;
        }
        return (lines, surfaces.ToArray());
    }

    private static double Unit(double seed)
    {
        double x = Math.Sin(seed * 12.9898) * 43758.5453;
        return x - Math.Floor(x);
    }

    private static int PickShot(FoliaWord[] words, double unit)
    {
        int notes = 0;
        double longest = 0, sum = 0;
        foreach (var word in words)
        {
            double duration = word.End - word.Start;
            if (duration <= 0) continue;
            longest = Math.Max(longest, duration);
            sum += duration;
            notes++;
        }
        Span<double> weights = [1, 1, 1, 1 + 1.1, 1 + .9, 1 + .9, .85, .9, 1 + .8, .9, 1 + .4, .9 + .8, 1 + .6];
        if (words.Length >= 8)
        {
            weights[(int)Shot.Track] += 1.6;
            weights[(int)Shot.PullBack]++;
            weights[(int)Shot.Orbit] -= .4;
            weights[(int)Shot.PushIn] -= .3;
        }
        else if (words.Length <= 3)
        {
            weights[(int)Shot.PushIn] += 1.4;
            weights[(int)Shot.Orbit] += .9;
            weights[(int)Shot.Hold] += .5;
            weights[(int)Shot.Track] -= .8;
        }
        if (longest >= 1.3)
        {
            weights[(int)Shot.Swell] += 2.4;
            weights[(int)Shot.Spiral]++;
            weights[(int)Shot.Float] += 1.2;
            weights[(int)Shot.Pendulum] += .6;
            weights[(int)Shot.Orbit] += .8;
            weights[(int)Shot.Arc] += .6;
            weights[(int)Shot.Hold] += .3;
            weights[(int)Shot.Track] -= .5;
        }
        if (notes >= 4 && sum / notes <= .34)
        {
            weights[(int)Shot.Track] += 1.4;
            weights[(int)Shot.Flyby] += 1.5;
            weights[(int)Shot.PushIn] += .8;
            weights[(int)Shot.Swell] -= 1.6;
            weights[(int)Shot.Hold] -= .8;
            weights[(int)Shot.Crane] -= .4;
        }
        double total = 0;
        foreach (ref var weight in weights) { weight = Math.Max(.05, weight); total += weight; }
        double remaining = unit * total;
        for (int i = 0; i < weights.Length; i++)
            if ((remaining -= weights[i]) <= 0) return i;
        return (int)Shot.Hold;
    }

    private struct Formation(Primitive kind, double r, double u, double d, double scale, double stretch, int color)
    {
        internal Primitive Kind = kind;
        internal double R = r, U = u, D = d, Scale = scale, Stretch = stretch;
        internal int Color = color;
        internal readonly double Radius => Scale * Math.Max(Kind switch
            { Primitive.Box => .5, Primitive.Sphere => .74, Primitive.Cone => .68, _ => .9 }, Stretch * .55);
    }

    private static int Form(Formation[] specs, Shot shot, double seed, double direction)
    {
        int count = 0;
        double Rnd(int key) => Unit(seed + key);
        void Add(Primitive kind, double r, double u, double d, double size, double stretch = 1, int color = -1)
        {
            specs[count] = new(kind, r, u, d, size, stretch, color < 0 ? count % 2 : color);
            count++;
        }
        void Pair(Primitive kind, double r, double u, double d, double size, double stretch, int color)
        {
            Add(kind, -Math.Abs(r), u, d, size, stretch, color);
            Add(kind, Math.Abs(r), u, d, size, stretch, color);
        }
        switch (shot)
        {
            case Shot.Orbit:
                double radius = 4.4 + Rnd(1) * .6;
                for (int j = 0; j < 6; j++)
                {
                    double a = j / 6d * Math.PI * 2 + Rnd(2) * .6;
                    Add(j == 0 ? Primitive.Torus : Primitive.Sphere, Math.Cos(a) * radius, Math.Sin(a) * radius,
                        .6 + Rnd(10 + j) * 1.4, .42 + Rnd(20 + j) * .32);
                }
                break;
            case Shot.PushIn:
                double gate = 4.3 + Rnd(1) * .5;
                for (int i = 0; i < 2; i++)
                {
                    int side = 2 * i - 1;
                    Add(Primitive.Box, side * gate, -.6, .5 + Rnd(i) * .5, .55 + Rnd(2 + i) * .2, 2.8 + Rnd(6 + i) * .8);
                    Add(Primitive.Box, side * (gate + 1.6), .6, 4.5 + Rnd(3 + i) * 2, .7 + Rnd(4 + i) * .3, 3.4);
                }
                break;
            case Shot.Track:
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 3; j++)
                        Add(Primitive.Box, (2 * i - 1) * (4.2 + Rnd(i * 5 + j) * .4), -.4 + (Rnd(i * 7 + j) - .5) * .6,
                            .5 + j * 2.4, .5 + Rnd(i * 3 + j) * .15, 2.6 + Rnd(i + j) * .6);
                break;
            case Shot.Crane:
                double arch = 3.6 + Rnd(1) * .5;
                for (int j = 0; j < 5; j++)
                {
                    double a = Math.PI * (.15 + .7 * (j / 4d));
                    Add(Primitive.Box, Math.Cos(a) * arch, Math.Abs(Math.Sin(a)) * arch + 1.2,
                        .6 + Rnd(30 + j) * .8, .45 + Rnd(40 + j) * .25, 1.4);
                }
                break;
            case Shot.Swell:
                double lateral = 4.2 + Rnd(2) * .5;
                for (int j = 0; j < 2; j++) Pair(Primitive.Box, lateral, -1.5 + j * 2.1, 1 + j * 1.2, .48 - j * .06, 1.45, j % 2);
                Pair(Primitive.Sphere, lateral, 2.65, 3.4, .5, 1, 0);
                break;
            case Shot.Spiral:
                for (int j = 0; j < 7; j++)
                {
                    double f = j / 6d, a = direction * f * Math.PI * 2.2 + Rnd(1) * .5;
                    Add(Primitive.Sphere, Math.Cos(a) * 4.3, -2.2 + f * 5.2, .5 + f * 2.2, .32 + Rnd(20 + j) * .2);
                }
                break;
            case Shot.Pendulum:
                for (int j = 0; j < 4; j++)
                    Add(Primitive.Box, -3.9 + j * 2.6 + (Rnd(j) - .5) * .5, 3 + Rnd(j * 2) * 1.2,
                        .5 + Rnd(j * 3) * 1.2, .3 + Rnd(j * 4) * .12, 2.2 + Rnd(j * 5) * .8);
                break;
            case Shot.Flyby:
                for (int j = 0; j < 3; j++) Pair(Primitive.Box, 4.25 + Rnd(j) * .25, -.45 + j * .45,
                    1 + j * 2.1, .42 + Rnd(j * 3) * .1, 2.2, j % 2);
                break;
            case Shot.PullBack:
                Pair(Primitive.Sphere, 5.8 + Rnd(9) * .5, 1.25, 6.8 + Rnd(11), 1.25 + Rnd(12) * .25, 1, 0);
                for (int j = 0; j < 2; j++) Pair(j == 0 ? Primitive.Box : Primitive.Cone, 4.4 + j * 1.15,
                    -1.4 + j * 2.2, 2.2 + j * 2.1, .58 + Rnd(j * 4) * .18, j == 0 ? 1.5 : 1, 1);
                break;
            case Shot.Arc:
                double arc = 5.2 + Rnd(1) * .6;
                for (int j = 0; j < 5; j++)
                {
                    double a = (-.5 + j / 4d) * 1.5 * direction;
                    Add(j == 2 ? Primitive.Torus : Primitive.Sphere, Math.Sin(a) * arc, .3 + Math.Cos(a) * .7,
                        1 + Rnd(20 + j) * 1.6, .45 + Rnd(30 + j) * .32);
                }
                break;
            case Shot.Float:
                for (int j = 0; j < 3; j++) Pair(Primitive.Sphere, 4.1 + j * .85, -1.2 + j * 1.35,
                    1.2 + j * 1.55, .42 + Rnd(j * 4) * .22, 1, j % 2);
                break;
            case Shot.Glide:
                for (int j = 0; j < 3; j++) Pair(Primitive.Box, 4.25 + Rnd(j) * .3, -1.5 + j * 1.7,
                    1 + j * 1.7, .46 + Rnd(j * 2) * .12, 1.85, j % 2);
                break;
            default:
                Pair(Primitive.Torus, 5.6, 1.55, 7.2 + Rnd(1), 1.05 + Rnd(2) * .2, 1, 0);
                Pair(Primitive.Sphere, 4.45, -1.1, 2.1 + Rnd(4), .58 + Rnd(5) * .16, 1, 1);
                break;
        }
        return count;
    }

    private static void ResolveClearance(Span<Formation> specs)
    {
        ClearRailAndText(specs);
        for (int pass = 0; pass < 6; pass++)
            for (int a = 0; a < specs.Length; a++)
                for (int b = a + 1; b < specs.Length; b++)
                {
                    ref var first = ref specs[a];
                    ref var second = ref specs[b];
                    double minimum = (first.Radius + second.Radius) * 1.3;
                    var delta = new Point3(second.R - first.R, second.U - first.U, second.D - first.D);
                    double distance = delta.Length;
                    if (distance >= minimum) continue;
                    if (distance < .001) { delta = new(1, .5, .25); distance = delta.Length; }
                    delta *= (minimum - distance) / 2 / distance;
                    first.R -= delta.X;
                    first.U -= delta.Y;
                    first.D -= delta.Z;
                    second.R += delta.X;
                    second.U += delta.Y;
                    second.D += delta.Z;
                }
        foreach (ref var spec in specs) spec.D = Math.Max(spec.D, 1);
        ClearRailAndText(specs);
    }

    private static void ClearRailAndText(Span<Formation> specs)
    {
        for (int i = 0; i < specs.Length; i++)
        {
            ref var s = ref specs[i];
            double radius = s.Radius * 1.44, minimum = 2.8 + radius;
            double distance = Math.Sqrt(s.R * s.R + s.U * s.U);
            if (distance < minimum)
            {
                double angle = (i % 2 == 0 ? 1 : -1) * Math.PI * .16;
                s.R = (distance > .001 ? s.R / distance : Math.Cos(angle)) * minimum;
                s.U = (distance > .001 ? s.U / distance : Math.Sin(angle)) * minimum;
            }
            if (Math.Abs(s.U) - radius < 1.4 && Math.Abs(s.R) - radius < 5.2)
                s.R = (s.R == 0 ? (i % 2 == 0 ? 1 : -1) : Math.Sign(s.R)) * (5.2 + radius + .35);
        }
    }
}
