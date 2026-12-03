using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Rest-pose clockwork geometry from Folia's Pendolo scene. Only transforms change during playback.</summary>
internal sealed partial class FoliaPendoloMesh
{
    internal readonly record struct Part(Vector2 Origin, Vector3 Orbit, bool Orbiting, float Base, Vector4 Coefficients);
    private readonly record struct Key(float ShortSide, float Height, int Primary, int Accent);
    private static readonly object Gate = new();
    private static FoliaPendoloMesh? _latest, _previous;
    private const int CacheBudget = 4 * 1024 * 1024;

    private readonly Key _key;
    internal Part[] Parts { get; }
    internal float[] Vertices { get; }
    private long ByteCount => Vertices.LongLength * sizeof(float) + Parts.LongLength * Unsafe.SizeOf<Part>();

    private FoliaPendoloMesh(Key key, CancellationToken token)
    {
        _key = key;
        var builder = new Builder(token);
        BuildClockwork(builder, FoliaPlanNumber.FromSingle(key.ShortSide) * .42, FoliaPlanNumber.FromSingle(key.Height),
            Unpack(key.Primary), Unpack(key.Accent));
        Parts = builder.Parts.ToArray();
        Vertices = builder.Vertices.ToArray();
    }

    internal static FoliaPendoloMesh Get(float width, float height, Vector3[]? palette, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = new Key(Math.Min(width, height), height, palette == null ? 0xb8d6cc : Pack(palette[1]),
            palette == null ? 0xc47a9c : Pack(palette[3]));
        lock (Gate)
        {
            if (_latest?._key == key) return _latest;
            if (_previous?._key == key)
            {
                (_latest, _previous) = (_previous, _latest);
                return _latest;
            }
        }
        var result = new FoliaPendoloMesh(key, token);
        token.ThrowIfCancellationRequested();
        lock (Gate)
        {
            if (_latest?._key == key) return _latest;
            if (result.ByteCount <= CacheBudget)
            {
                _previous = _latest != null && _latest.ByteCount + result.ByteCount <= CacheBudget ? _latest : null;
                _latest = result;
            }
        }
        return result;
    }

    internal static void Clear()
    {
        lock (Gate) _previous = _latest = null;
    }

    private static int Pack(Vector3 rgb) =>
        (int)MathF.Round(rgb.X * 255) << 16 | (int)MathF.Round(rgb.Y * 255) << 8 | (int)MathF.Round(rgb.Z * 255);

    private static Vector3 Unpack(int rgb) => new(
        (float)((rgb >> 16 & 255) / 255d), (float)((rgb >> 8 & 255) / 255d), (float)((rgb & 255) / 255d));

    private static void BuildClockwork(Builder mesh, double radius, double height, Vector3 primary, Vector3 accent)
    {
        double cy = height * .5;
        var center = new Point(0, cy);
        Vector4 Primary(double alpha) => new(primary, (float)(alpha * .6));
        Vector4 Accent(double alpha) => new(accent, (float)(alpha * .6));

        mesh.StartPart(center);
        ReadOnlySpan<double> rings = [.3, .6, .85, 1.15, 1.4];
        foreach (double ring in rings) mesh.Circle(default, radius * ring, 1, Primary(.15));
        mesh.Circle(default, radius * .88, .8, Primary(.18));
        mesh.Circle(default, radius * .92, .8, Primary(.18));
        mesh.Jewel(4.5, 2.5, Accent(.65), Accent(.28), 1.2, .8);

        mesh.StartPart(center, coefficients: new(.2f, 0, 0, 0));
        double tickRadius = radius * 1.15;
        for (int i = 0; i < 60; i++)
        {
            double angle = i * Math.PI * 2 / 60;
            bool major = i % 5 == 0;
            mesh.Line(Point.Polar(tickRadius, angle), Point.Polar(tickRadius + (major ? 12 : 6), angle),
                major ? 1.5 : 1, major ? Accent(.35) : Primary(.15));
        }

        mesh.StartPart(center, coefficients: new(1, 0, 0, 0));
        mesh.Gear(radius + 8, 36, 10, Accent(.58), 2.2, Accent(.08));
        mesh.Wheel(radius * .2, radius * .85, 6, Primary(.42), 1.8);
        double inner = radius * .62, outer = radius * .83;
        for (int i = 0; i < 48; i++)
        {
            double angle = i * Math.PI * 2 / 48;
            bool even = (i & 1) == 0;
            mesh.Line(Point.Polar(even ? inner : inner + (outer - inner) * .3, angle),
                Point.Polar(outer, angle), .7, Primary(even ? .1 : .07));
        }
        for (int i = 0; i < 12; i++)
            mesh.Circle(Point.Polar(radius * .96, i * Math.PI * 2 / 12), 2.2, .8, Primary(.25), 16);

        mesh.StartPart(center, coefficients: new(-2.5f, 0, 0, 0));
        mesh.Gear(radius * .22, 12, 6, Accent(.72), 2.1);
        for (int i = 0; i < 3; i++)
        {
            double start = i * Math.PI * 2 / 3;
            Point origin = center + Point.Polar(radius * .52, start);
            Point next = center + Point.Polar(radius * .52, .4 + start);
            Vector3 orbit = default;
            bool orbiting = (next - origin).Length > 1e-5;
            if (orbiting)
            {
                Point relative = origin - center;
                double angle = Math.Atan2(relative.Y, relative.X);
                double speed = Math.Atan2(next.Y - cy, next.X) - angle;
                if (speed > Math.PI) speed -= Math.Tau;
                if (speed < -Math.PI) speed += Math.Tau;
                orbit = new((float)relative.Length, (float)angle, (float)speed);
            }
            mesh.StartPart(origin, (float)(i * .5), new(-3, 0, 0, 0), orbit, orbiting);
            mesh.Gear(radius * .16, 14, 5, Primary(.24), 1.7);
            mesh.StartPart(origin, orbit: orbit, orbiting: orbiting);
            mesh.Jewel(3.5, 1.8, Accent(.65), Accent(.28), 1, .7);
        }

        var balance = new Point(radius * .2, cy - radius * .75);
        double balanceRadius = radius * .28;
        mesh.StartPart(balance, coefficients: new(0, .1f, 0, 0));
        mesh.Gear(balanceRadius, 20, 7, Accent(.72), 2.1, Accent(.1));
        mesh.StartPart(balance);
        mesh.Circle(default, balanceRadius * .52, 1.8, Primary(.32));
        mesh.Jewel(3.5, 1.8, Accent(.65), Accent(.28), 1, .7);
        mesh.StartPart(balance, coefficients: new(0, .03f, .6f, 0));
        mesh.Spring(balanceRadius * .56, balanceRadius * .88, Accent(.3), .8);

        var transmission = new Point(radius * .32, cy + radius * .78);
        double transRadius = radius * .34;
        mesh.StartPart(transmission, coefficients: new(-1.4f, 0, 0, 0));
        mesh.Gear(transRadius, 24, 7, Primary(.42), 1.8);
        mesh.Wheel(transRadius * .25, transRadius * .85, 5, Primary(.32), 1.5);
        double span = transRadius * 1.6, step = span / 10, clip = transRadius * .8;
        for (int i = 1; i <= 9; i++)
        {
            double y = -span * .5 + i * step;
            double half = Math.Sqrt(Math.Max(0, clip * clip - y * y));
            if (half >= .5) mesh.Line(new(-half, y), new(half, y), .7, Primary(i % 2 == 0 ? .1 : .06));
        }
        mesh.StartPart(transmission);
        mesh.Jewel(3.5, 1.8, Accent(.65), Accent(.28), 1, .7);

        var second = new Point(radius * .68, cy + radius * .76);
        double secondRadius = radius * .16;
        mesh.StartPart(second, coefficients: new(0, 0, 0, 1));
        mesh.Gear(secondRadius, 15, 5, Accent(.58), 1.8, Accent(.06));
        mesh.StartPart(second, coefficients: new(0, 0, 0, -1));
        mesh.Wheel(secondRadius * .28, secondRadius * .76, 4, Primary(.32), 1.3);
        mesh.StartPart(second);
        mesh.Jewel(2.8, 1.5, Accent(.65), Accent(.28), .8, .6);

        var idler = new Point((transmission.X + second.X) * .5 + radius * .04,
            (transmission.Y + second.Y) * .5 - radius * .02);
        mesh.StartPart(idler, coefficients: new(2.2f, 0, 0, 0));
        mesh.Gear(radius * .08, 10, 3.5, Primary(.28), 1.3);
        mesh.StartPart(idler);
        mesh.Circle(default, radius * .08 * .45, .8, Primary(.18));
        mesh.Jewel(2.2, 1.2, Accent(.65), Accent(.28), .7, .5);

        mesh.StartPart(default);
        double tip = radius / .42 * .48 - Math.Max(14, radius * .025);
        mesh.Line(new(radius * .8, cy), new(tip, cy), 2, Accent(.72));
        mesh.Triangle(new(tip, cy - 4), new(tip + 8, cy), new(tip, cy + 4), Accent(.72));
    }
}
