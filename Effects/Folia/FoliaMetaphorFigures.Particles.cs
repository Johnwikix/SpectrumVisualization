using System;
using Random = WinExSpectrumTest.Effects.Folia.FoliaNativeStageText.Random;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaMetaphorFigures
{
    private static void DrawShower(Pen pen, ref Random rng)
    {
        pen.Arrow(-1.05, 0, -.6, 0);
        pen.Write("e⁻", -1.05, .16, .16);
        Span<(double X, double Y, bool Photon)> layer = stackalloc (double, double, bool)[16];
        Span<(double X, double Y, bool Photon)> next = stackalloc (double, double, bool)[16];
        layer[0] = (-.6, 0, false);
        int count = 1;
        for (int generation = 0; generation < 4; generation++)
        {
            double spread = .42 / (1 << generation);
            if (generation > 0) pen.Line(layer[0].X, -.95, layer[0].X, .95, 11);
            int written = 0;
            foreach (var node in layer[..count])
            {
                pen.Dot(node.X, node.Y, .022);
                for (int side = 1; side >= -1; side -= 2)
                {
                    var child = (X: node.X + .38, Y: node.Y + side * spread * rng.Between(.8, 1.15), Photon: !node.Photon && side > 0);
                    if (child.Photon) pen.Wave(node.X, node.Y, child.X, child.Y, 5, .028);
                    else pen.Line(node.X, node.Y, child.X, child.Y);
                    next[written++] = child;
                }
            }
            next[..written].CopyTo(layer);
            count = written;
        }
        pen.Write("X₀", -.22, -1.08, .15, .5);
        pen.Write(Choose<string>(["N ≈ 2ⁿ", "E/2ⁿ < Ec", "tmax ∝ ln E"], ref rng), .2, 1.1, .14);
    }

    private static void DrawDecay(Pen pen, ref Random rng)
    {
        var (parent, boson, a, b, c, d, tail) = Choose<(string, string, string, string, string, string, string)>(
            [("H", "Z", "μ⁺", "μ⁻", "e⁺", "e⁻", "m = 125 GeV"), ("H", "W", "ℓ", "ν", "q", "q", "BR ≈ 21%"),
             ("t t", "W", "b", "ℓν", "b", "jj", "m = 173 GeV")], ref rng);
        pen.Dot(-.95, 0, .07);
        pen.Line(-.95, 0, -.4, 0, 5);
        pen.Dot(-.4, 0, .035);
        pen.Write(parent, -.95, .2, .18, .5);
        ReadOnlySpan<string> leaves = [a, b, c, d];
        int leaf = 0;
        for (int side = 1; side >= -1; side -= 2)
        {
            double y = side * .52;
            pen.Wave(-.4, 0, .2, y, 7, .045);
            pen.Dot(.2, y, .035);
            pen.Write(boson, -.16, y * .5 + side * .2, .16, .5);
            for (int fork = 1; fork >= -1; fork -= 2)
            {
                double end = y + fork * .3;
                pen.Arrow(.2, y, .9, end);
                pen.Write(leaves[leaf++], 1.04, end, .16, .5);
            }
        }
        pen.Write(tail, -1, -1, .14);
    }

    private static void DrawBubble(Pen pen, ref Random rng)
    {
        double x = rng.Between(-.15, .15), y = rng.Between(-.25, .05);
        pen.Line(-1.1, y - .25, x, y, 9);
        pen.Dot(x, y, .03);
        Spiral(rng.Between(.3, .42), .07, -1, 1);
        Spiral(rng.Between(.36, .5), .085, 1, -1);
        for (int track = 2 + (int)(rng.Next() * 2); track > 0; track--)
        {
            double angle = rng.Between(-.5, .5);
            pen.Line(x, y, x + Math.Cos(angle) * 1.1, y + Math.Sin(angle) * 1.1);
        }
        for (int bubble = 0; bubble < 7; bubble++)
            pen.Dot(-.95 + bubble * (.2 - bubble * .012), .75 + bubble * .03, .02);
        ReadOnlySpan<Point> crosses = [new(-.85, -.85), new(.85, .8)];
        foreach (var at in crosses)
        {
            pen.Line(at.X - .1, at.Y, at.X + .1, at.Y);
            pen.Line(at.X, at.Y - .1, at.X, at.Y + .1);
        }
        pen.Write("γ → e⁺e⁻", x - .5, y - .62, .15);
        pen.Write(Choose<string>(["B = 2 T", "p = 0.3 B r", "Λ → p π⁻"], ref rng), .3, -1, .14);

        void Spiral(double radius, double shrink, int direction, int flip)
        {
            for (int turn = 0; turn < 5 && radius - turn * shrink > .03; turn++)
            {
                double center = x + direction * (radius - (turn % 2 == 0 ? 0 : shrink));
                pen.Arc(center, y, radius - turn * shrink, (turn % 2 == 0 ? 1 : -1) * flip * (Math.PI / 2), Math.PI / 2);
            }
        }
    }

    private static void DrawSpectrum(Pen pen, ref Random rng)
    {
        const double ox = -.9, oy = -.8;
        pen.Line(ox, oy, 1, oy);
        pen.Line(ox, oy, ox, .85);
        int peak = 6 + (int)(rng.Next() * 4);
        const int bins = 14;
        const double width = 1.8 / bins;
        for (int bin = 0; bin < bins; bin++)
        {
            double offset = (bin - peak) / .9;
            double height = 1.35 * Math.Exp(-bin * .2) + .3 * Math.Exp(-offset * offset) + .05;
            double x = ox + .05 + bin * width;
            pen.Line(x, oy + height, x + width, oy + height);
            double point = oy + height + rng.Between(-.06, .06);
            pen.Dot(x + width / 2, point, .022);
            pen.Line(x + width / 2, point - .07, x + width / 2, point + .07);
        }
        double px = ox + .05 + (peak + .5) * width;
        pen.Line(px, oy, px, oy + .95, 7);
        pen.Write(Choose<string>(["125", "91.2", "3.1"], ref rng), px, oy - .14, .14, .5);
        pen.Write(Choose<string>(["m(γγ)  GeV", "m(μμ)  GeV", "m(4ℓ)  GeV"], ref rng), 1, oy - .14, .14, 1);
        pen.Write("Events", ox - .14, .85, .14, 1, Math.PI / 2);
        pen.Write(Choose<string>(["5σ", "S/√B", "χ²/ndf = 1.1"], ref rng), px + .12, oy + 1.02, .16);
    }

    private static void DrawPenguin(Pen pen, ref Random rng)
    {
        pen.Arrow(-1.05, .15, -.45, .15);
        pen.Arrow(-.45, .15, .45, .15, .3);
        pen.Arrow(.45, .15, 1.05, .15);
        pen.Arc(0, .15, .45, Math.PI / 2, Math.PI / 2);
        pen.Dot(-.45, .15, .035);
        pen.Dot(.45, .15, .035);
        pen.Dot(0, .15, .035);
        pen.Wave(0, .15, 0, -.5, 9, .05);
        pen.Dot(0, -.5, .035);
        pen.Arrow(0, -.5, .75, -.3);
        pen.Arrow(.75, -.8, 0, -.5);
        pen.Write("b", -1.05, .33, .17, .5);
        pen.Write("s", 1.05, .33, .17, .5);
        pen.Write("W", 0, .76, .17, .5);
        pen.Write(Choose<string>(["t", "u, c, t"], ref rng), -.22, .02, .14, .5);
        pen.Write("g", .18, -.2, .16, .5);
        pen.Write("q", .88, -.28, .15, .5);
        pen.Write("q", .88, -.84, .15, .5);
        pen.Write(Choose<string>(["b → s g", "Vtb V*ts", "O(GF αs)"], ref rng), -1, -.95, .14);
    }

    private static void DrawBox(Pen pen, ref Random rng)
    {
        var (meson, upper, lower) = Choose<(string, string, string)>([("K⁰", "s", "d"), ("B⁰", "b", "d"), ("D⁰", "c", "u")], ref rng);
        pen.Arrow(-1.05, .38, -.42, .38);
        pen.Arrow(-.42, .38, .42, .38);
        pen.Arrow(.42, .38, 1.05, .38);
        pen.Arrow(1.05, -.38, .42, -.38);
        pen.Arrow(.42, -.38, -.42, -.38);
        pen.Arrow(-.42, -.38, -1.05, -.38);
        pen.Wave(-.42, .38, -.42, -.38, 7, .05);
        pen.Wave(.42, .38, .42, -.38, 7, .05);
        ReadOnlySpan<double> columns = [-.42, .42];
        foreach (double x in columns)
        {
            pen.Dot(x, .38, .035);
            pen.Dot(x, -.38, .035);
        }
        pen.Write(upper, -.75, .56, .16, .5);
        pen.Write(lower, -.75, -.58, .16, .5);
        pen.Write(lower, .75, .56, .16, .5);
        pen.Write(upper, .75, -.58, .16, .5);
        pen.Write("u, c, t", 0, .56, .13, .5);
        pen.Write("W", -.62, 0, .16, .5);
        pen.Write("W", .62, 0, .16, .5);
        pen.Write(meson, -1.25, 0, .18, .5);
        pen.Write(Choose<string>(["Δm", "ΔF = 2", "ε ≈ 2.2×10⁻³"], ref rng), -.3, -1, .15);
    }

    private static void DrawCollider(Pen pen, ref Random rng)
    {
        pen.Arc(.15, .1, .85, 0, Math.PI, 1.4);
        pen.Arc(.15, .1, .79);
        pen.Arc(-.52, -.68, .27);
        pen.Arc(-.92, -.9, .1);
        pen.Line(-1.3, -1.02, -1, -.96, 0, 2.2);
        pen.Line(-.84, -.84, -.72, -.86);
        pen.Line(-.33, -.49, -.42, -.52);
        double turn = rng.Next() * .6;
        ReadOnlySpan<string> names = ["IP1", "IP2", "IP5", "IP8"];
        for (int i = 0; i < names.Length; i++)
        {
            double angle = turn + i * Math.PI / 2;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            pen.Dot(.15 + cos * .82, .1 + sin * .82, .05);
            pen.Line(.15 + cos * .7, .1 + sin * .7, .15 + cos * .95, .1 + sin * .95, 0, 1.6);
            pen.Write(names[i], .15 + cos * 1.12, .1 + sin * 1.12, .13, .5);
        }
        SetDirection(turn + .8, .85, 1);
        SetDirection(turn + .8 + Math.PI, .79, -1);
        pen.Write(Choose<string>(["27 km", "C = 26.7 km", "2808 bunches"], ref rng), .15, .1, .16, .5);
        pen.Write(Choose<string>(["√s = 13.6 TeV", "L = 2×10³⁴", "B = 8.3 T"], ref rng), .15, -.14, .13, .5);
        pen.Write("LINAC", -1.3, -1.18, .12);

        void SetDirection(double angle, double radius, int direction)
        {
            double x = .15 + Math.Cos(angle) * radius, y = .1 + Math.Sin(angle) * radius;
            double along = angle + direction * Math.PI / 2;
            pen.Line(x, y, x - Math.Cos(along + .5) * .12, y - Math.Sin(along + .5) * .12);
            pen.Line(x, y, x - Math.Cos(along - .5) * .12, y - Math.Sin(along - .5) * .12);
        }
    }

    private static void DrawPotential(Pen pen, ref Random rng)
    {
        pen.Line(-1.15, -.78, 1.15, -.78);
        pen.Line(0, -.9, 0, .9);
        for (int step = 0; step < 22; step++)
        {
            double x0 = -1.05 + step * 2.1 / 22, x1 = -1.05 + (step + 1) * 2.1 / 22;
            pen.Line(x0, Curve(x0), x1, Curve(x1), 0, 1.3);
        }
        int side = rng.Next() < .5 ? 1 : -1;
        double valley = side * .7071067811865476;
        pen.Arc(0, Curve(0) + .07, .06);
        pen.Dot(valley, Curve(valley) + .07, .065);
        pen.Line(side * .1, Curve(0) + .02, valley - side * .12, Curve(valley) + .24, 6);
        pen.Line(valley, -.78, valley, Curve(valley), 5);
        pen.Write("V(φ)", .08, .92, .16);
        pen.Write("φ", 1.2, -.92, .16, .5);
        pen.Write("v", valley, -.92, .15, .5);
        pen.Write(Choose<string>(["v = 246 GeV", "μ² < 0", "V = μ²φ² + λφ⁴", "mH² = 2λv²"], ref rng), -1.1, -1.12, .14);

        static double Curve(double x) => 3.2 * Math.Pow(x * x - .5, 2) - .6;
    }

    private static void DrawRunning(Pen pen, ref Random rng)
    {
        const double ox = -.9, oy = -.8;
        pen.Line(ox, oy, 1.05, oy);
        pen.Line(ox, oy, ox, .85);
        for (int tick = 1; tick <= 6; tick++)
            pen.Line(ox + tick * .28, oy, ox + tick * .28, oy + (tick % 2 == 0 ? .08 : .05));
        double meet = rng.Between(.5, .7);
        double gap = rng.Next() < .5 ? .09 : .02;
        ReadOnlySpan<double> starts = [.62, .05, -.5];
        ReadOnlySpan<string> symbols = ["α₁⁻¹", "α₂⁻¹", "α₃⁻¹"];
        for (int i = 0; i < starts.Length; i++)
        {
            double start = starts[i], end = -.02 + (i - 1) * -gap;
            double slope = (end - start) / (meet - ox);
            pen.Line(ox, start, 1, start + slope * (1 - ox), 0, i == 2 ? 1.6 : 1);
            pen.Write(symbols[i], ox + .08, start + .13, .15);
        }
        pen.Line(meet, oy, meet, .6, 9);
        pen.Write(Choose<string>(["10¹⁶ GeV", "MGUT", "Λ"], ref rng), meet, oy - .14, .14, .5);
        pen.Write("log Q", 1.05, oy - .14, .14, 1);
        pen.Write(Choose<string>(["β₀ = 11 − 2n/3", "dα/d ln Q = β(α)", "SUSY ?"], ref rng), 0, .92, .14);
    }

    private static void DrawCherenkov(Pen pen, ref Random rng)
    {
        double sine = rng.Between(.42, .6), angle = Math.Asin(sine);
        pen.Arrow(-1.1, 0, 1.05, 0, .92);
        for (int wave = 0; wave < 6; wave++)
        {
            double x = -.85 + wave * .3;
            pen.Arc(x, 0, (.9 - x) * sine);
            pen.Dot(x, 0, .02);
        }
        double cos = Math.Cos(angle), sin = Math.Sin(angle), reach = 1.75 * cos;
        for (int side = 1; side >= -1; side -= 2)
        {
            pen.Line(.9, 0, .9 - cos * reach, side * sin * reach, 0, 1.5);
            double x = .9 - cos * reach * .55, y = side * sin * reach * .55;
            pen.Wave(x, y, x + sin * .5, y + side * cos * .5, 6, .035);
        }
        pen.Arc(.9, 0, .3, Math.PI - angle / 2, angle / 2);
        pen.Write("θ", .5, .1, .15, .5);
        pen.Write("cos θ = 1/nβ", -1.1, -1.12, .15);
        pen.Write(Choose<string>(["β > 1/n", "n = 1.33", "v > c/n"], ref rng), .35, 1.02, .14);
    }
}
