using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Random = WinExSpectrumTest.Effects.Folia.FoliaNativeStageText.Random;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaMetaphorFigures
{
    private static void Draw(Diagram kind, Pen pen, ref Random rng)
    {
        switch (kind)
        {
            case Diagram.Orbit: DrawOrbit(pen, ref rng); break;
            case Diagram.Starmap: DrawStarmap(pen, ref rng); break;
            case Diagram.Lattice: DrawLattice(pen, ref rng); break;
            case Diagram.Cell: DrawCell(pen, ref rng); break;
            case Diagram.Molecule: DrawMolecule(pen, ref rng); break;
            case Diagram.Detector: DrawDetector(pen, ref rng); break;
            case Diagram.Feynman: DrawFeynman(pen, ref rng); break;
            case Diagram.Paths: DrawPaths(pen, ref rng); break;
            case Diagram.Draft: DrawDraft(pen, ref rng); break;
            case Diagram.Shower: DrawShower(pen, ref rng); break;
            case Diagram.Decay: DrawDecay(pen, ref rng); break;
            case Diagram.Bubble: DrawBubble(pen, ref rng); break;
            case Diagram.Spectrum: DrawSpectrum(pen, ref rng); break;
            case Diagram.Penguin: DrawPenguin(pen, ref rng); break;
            case Diagram.Box: DrawBox(pen, ref rng); break;
            case Diagram.Collider: DrawCollider(pen, ref rng); break;
            case Diagram.Potential: DrawPotential(pen, ref rng); break;
            case Diagram.Running: DrawRunning(pen, ref rng); break;
            case Diagram.Cherenkov: DrawCherenkov(pen, ref rng); break;
        }
    }

    private static void DrawOrbit(Pen pen, ref Random rng)
    {
        int rings = 3 + (int)(rng.Next() * 2);
        pen.Dot(0, 0, .085);
        for (int i = 0; i < rings; i++)
        {
            double radius = .3 + i * .7 / (rings - 1);
            pen.Arc(0, 0, radius);
            pen.Orbiter(0, 0, radius, rng.Between(.03, .055), (rng.Next() < .85 ? 1 : -1) * .1 / Math.Pow(radius, 1.5),
                rng.Next() * Math.Tau);
        }
        double angle = rng.Between(.2, 1.2);
        pen.Line(0, 0, Math.Cos(angle), Math.Sin(angle), 9);
        pen.Arc(0, 0, .16, angle / 2, angle / 2);
        pen.Write(Choose<string>(["T² ∝ a³", "a = 1.52 AU", "e = 0.0167", "v² = GM/r"], ref rng),
            Math.Cos(angle) * 1.08, Math.Sin(angle) * 1.08, .15);
        pen.Arc(rng.Between(-.4, .4), rng.Between(.9, 1.3), 1.5, -Math.PI / 2, .55);
    }

    private static void DrawStarmap(Pen pen, ref Random rng)
    {
        Span<Point> stars = stackalloc Point[7];
        int count = 0;
        for (int trial = 0; count < stars.Length && trial < 60; trial++)
        {
            double angle = rng.Next() * Math.Tau, radius = Math.Sqrt(rng.Next()) * .85;
            var star = new Point(Math.Cos(angle) * radius, Math.Sin(angle) * radius);
            bool distinct = true;
            foreach (var prior in stars[..count])
                if (double.Hypot(prior.X - star.X, prior.Y - star.Y) <= .32) { distinct = false; break; }
            if (distinct) stars[count++] = star;
        }
        for (int i = 1; i < count; i++)
        {
            Point star = stars[i];
            int j = i;
            while (j > 0 && stars[j - 1].X > star.X) { stars[j] = stars[j - 1]; j--; }
            stars[j] = star;
        }
        for (int i = 0; i < count; i++)
        {
            pen.Dot(stars[i], rng.Between(.03, .07));
            if (i > 0) pen.Line(stars[i - 1], stars[i]);
        }
        Point named = stars[Math.Min(1, count - 1)], crossed = stars[count - 1];
        pen.Arc(named.X, named.Y, .14);
        pen.Write(Choose<string>(["α", "β", "γ", "δ"], ref rng), named.X + .18, named.Y + .14, .17);
        ReadOnlySpan<Point> arms = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
        foreach (var arm in arms)
            pen.Line(crossed.X + arm.X * .1, crossed.Y + arm.Y * .1, crossed.X + arm.X * .24, crossed.Y + arm.Y * .24);
        double mid = rng.Between(.9, 2.2);
        pen.Arc(0, 0, 1.08, mid, .5);
        for (int tick = -2; tick <= 2; tick++)
        {
            double angle = mid + tick * .22;
            pen.Line(Math.Cos(angle) * 1.08, Math.Sin(angle) * 1.08, Math.Cos(angle) * 1.16, Math.Sin(angle) * 1.16);
        }
        pen.Write(Choose<string>(["δ −05° 23′", "RA 05h 35m", "z = 0.0073", "d = 4.2 ly"], ref rng), -.95, -1.05, .14);
    }

    private static void DrawLattice(Pen pen, ref Random rng)
    {
        double gamma = Choose<double>([Math.PI / 3, Math.PI / 2, 1.3], ref rng);
        const double pitch = .46;
        double bx = Math.Cos(gamma) * pitch, by = Math.Sin(gamma) * pitch;
        for (int row = 0; row < 3; row++)
        for (int column = 0; column < 4; column++)
        {
            Point at = At(column, row);
            if (column < 3) pen.Line(at, At(column + 1, row));
            if (row < 2) pen.Line(at, At(column, row + 1));
            pen.Dot(at, .045);
        }
        Point origin = At(1, 0);
        pen.Line(origin, At(2, 0), 0, 2.2);
        pen.Line(origin, At(1, 1), 0, 2.2);
        pen.Write("a", origin.X + pitch / 2, origin.Y - .14, .16, .5);
        pen.Write("b", origin.X + bx / 2 - .14, origin.Y + by / 2, .16, .5);
        for (int column = 0; column < 3; column++)
        {
            Point at = At(column, 1);
            pen.Arc(at.X + (pitch + bx) / 2, at.Y + by / 2, .05);
        }
        pen.Write(Choose<string>(["nλ = 2d sinθ", "a = 5.43 Å", "(1 1 1)", "G · R = 2πn"], ref rng), -.9, -.82, .15);

        Point At(int column, int row) => new((column - 1.5) * pitch + (row - 1) * bx, (row - 1) * by);
    }

    private static void DrawCell(Pen pen, ref Random rng)
    {
        const double h = .52;
        ReadOnlySpan<Point> front = [new(-h - .2, -h - .14), new(h - .2, -h - .14), new(h - .2, h - .14), new(-h - .2, h - .14)];
        Span<Point> back = stackalloc Point[4];
        for (int i = 0; i < front.Length; i++) back[i] = new(front[i].X + .44, front[i].Y + .32);
        for (int i = 0; i < front.Length; i++)
        {
            int next = (i + 1) % 4;
            pen.Line(front[i], front[next]);
            pen.Line(back[i], back[next], i is 0 or 3 ? 7 : 0);
            pen.Line(front[i], back[i], i == 0 ? 5 : 0);
            pen.Dot(front[i], .055);
            pen.Dot(back[i], .045);
        }
        bool face = rng.Next() < .5;
        if (face)
        {
            Center(front[0], front[2], .06);
            Center(back[0], back[2], .06);
            for (int i = 0; i < front.Length; i++)
                Center(front[i], back[(i + 1) % 4], .05);
        }
        else
        {
            pen.Dot(.02, .02, .075);
            pen.Line(front[0], back[2], 9);
        }
        pen.Write(face ? "fcc" : "bcc", -h - .2, h + .38, .18);
        pen.Write(Choose<string>(["a = 3.61 Å", "a = 2.87 Å", "[1 0 0]", "Z = 4"], ref rng), -h - .2, -h - .36, .14);

        void Center(Point a, Point b, double radius) => pen.Arc((a.X + b.X) / 2, (a.Y + b.Y) / 2, radius);
    }

    private static void DrawMolecule(Pen pen, ref Random rng)
    {
        if (rng.Next() < .55)
        {
            for (int i = 0; i < 6; i++)
            {
                pen.Line(Vertex(i, .5), Vertex(i + 1, .5));
                if (i % 2 != 0) continue;
                Point a = Vertex(i, .39), b = Vertex(i + 1, .39);
                pen.Line(a.X + (b.X - a.X) * .12, a.Y + (b.Y - a.Y) * .12, b.X + (a.X - b.X) * .12, b.Y + (a.Y - b.Y) * .12);
            }
            Span<string> groups = ["OH", "NH₂", "CH₃", "Cl", "COOH"];
            Span<int> vertices = [0, 1, 2, 3, 4, 5];
            Shuffle(groups, ref rng);
            Shuffle(vertices, ref rng);
            int count = 1 + (int)(rng.Next() * 2);
            for (int i = 0; i < count; i++)
            {
                int vertex = vertices[i];
                pen.Line(Vertex(vertex, .5), Vertex(vertex, .86));
                Point at = Vertex(vertex, 1.02);
                pen.Write(groups[i], at.X, at.Y, .16, .5);
            }
            pen.Write(Choose<string>(["C₆H₆", "sp²", "π", "1.39 Å"], ref rng), 0, -1.05, .15, .5);
            return;
        }
        var (arms, angle, formula) = Choose<(int, double, string)>([(2, 104.5, "H₂O"), (3, 120, "BF₃"), (4, 109.5, "CH₄"), (2, 180, "CO₂")], ref rng);
        double spread = arms == 2 ? angle * Math.PI / 180 : Math.Tau / arms;
        double start = Math.PI / 2 - (arms == 2 ? spread / 2 : 0);
        pen.Dot(0, 0, .13);
        for (int i = 0; i < arms; i++)
        {
            double direction = start + i * spread;
            double cos = Math.Cos(direction), sin = Math.Sin(direction);
            pen.Line(cos * .14, sin * .14, cos * .62, sin * .62, 0, 1.6);
            pen.Dot(cos * .7, sin * .7, .08);
        }
        if (angle < 180)
        {
            pen.Arc(0, 0, .3, start + spread / 2, spread / 2);
            pen.Write(angle.ToString(CultureInfo.InvariantCulture) + "°", Math.Cos(start + spread / 2) * .42,
                Math.Sin(start + spread / 2) * .42, .13, .5);
        }
        pen.Write(formula, 0, -.95, .18, .5);

        static Point Vertex(int i, double radius)
        {
            double radians = Math.PI / 6 + i * Math.PI / 3;
            return new(Math.Cos(radians) * radius, Math.Sin(radians) * radius);
        }
    }

    private static void DrawDetector(Pen pen, ref Random rng)
    {
        pen.Arc(0, 0, .32);
        pen.Arc(0, 0, .62);
        pen.Arc(0, 0, 1, 0, Math.PI, 1.6);
        pen.Dot(0, 0, .035);
        for (int track = 5 + (int)(rng.Next() * 4); track > 0; track--)
        {
            double bend = rng.Between(.55, 2.4), direction = rng.Next() * Math.Tau;
            int side = rng.Next() < .5 ? 1 : -1;
            double reach = rng.Next() < .3 ? .62 : 1;
            double center = direction + side * Math.PI / 2;
            double half = Math.Asin(Math.Min(1, reach / (2 * bend)));
            pen.Arc(Math.Cos(center) * bend, Math.Sin(center) * bend, bend, center + Math.PI + side * half, half);
        }
        ReadOnlySpan<double> jets = [rng.Next() * Math.Tau, rng.Next() * Math.Tau];
        for (int tower = 7 + (int)(rng.Next() * 4); tower > 0; tower--)
        {
            double angle = Choose(jets, ref rng) + rng.Between(-.35, .35), height = rng.Between(.05, .3);
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            pen.Line(cos * 1.04, sin * 1.04, cos * (1.04 + height), sin * (1.04 + height), 0, 2.4);
        }
        pen.Write(Choose<string>(["√s = 13 TeV", "pT > 20 GeV", "|η| < 2.5", "B = 3.8 T"], ref rng), -1, -1.3, .14);
    }

    private static void DrawFeynman(Pen pen, ref Random rng)
    {
        switch ((int)(rng.Next() * 3))
        {
            case 0:
                var (inA, inB, boson, outA, outB) = Choose<(string, string, string, string, string)>(
                    [("e⁻", "e⁺", "γ", "μ⁻", "μ⁺"), ("u", "d", "W", "e", "ν"), ("q", "q", "g", "t", "t")], ref rng);
                pen.Arrow(-1, .6, -.35, 0);
                pen.Arrow(-.35, 0, -1, -.6);
                pen.Wave(-.35, 0, .35, 0, 7, .07);
                pen.Arrow(.35, 0, 1, .6);
                pen.Arrow(1, -.6, .35, 0);
                pen.Dot(-.35, 0, .04);
                pen.Dot(.35, 0, .04);
                pen.Write(inA, -1.02, .78, .17, .5);
                pen.Write(inB, -1.02, -.78, .17, .5);
                pen.Write(boson, 0, .22, .17, .5);
                pen.Write(outA, 1.02, .78, .17, .5);
                pen.Write(outB, 1.02, -.78, .17, .5);
                break;
            case 1:
                foreach (double y in (ReadOnlySpan<double>)[.45, -.45])
                {
                    pen.Arrow(-1, y, 0, y);
                    pen.Arrow(0, y, 1, y);
                    pen.Dot(0, y, .04);
                }
                pen.Wave(0, .45, 0, -.45, 9, .07);
                pen.Write("e⁻", -1.02, .64, .17, .5);
                pen.Write("p", -1.02, -.66, .17, .5);
                pen.Write("γ", .2, 0, .17, .5);
                pen.Write("−ie γμ", .2, .68, .13);
                break;
            default:
                pen.Wave(-1, 0, -.4, 0, 7, .07);
                pen.Arc(0, 0, .4);
                pen.Wave(.4, 0, 1, 0, 7, .07);
                pen.Dot(-.4, 0, .04);
                pen.Dot(.4, 0, .04);
                pen.Line(0, .4, -.1, .46);
                pen.Line(0, .4, -.1, .34);
                pen.Line(0, -.4, .1, -.34);
                pen.Line(0, -.4, .1, -.46);
                pen.Write("γ", -.72, .2, .17, .5);
                pen.Write("k", 0, .6, .15, .5);
                pen.Write("O(α²)", .5, -.66, .14);
                break;
        }
        pen.Line(-.9, -1, .9, -1, 0, .8);
        pen.Line(.9, -1, .8, -.95, 0, .8);
        pen.Line(.9, -1, .8, -1.05, 0, .8);
        pen.Write("t", 1, -1, .14);
    }

    private static void DrawPaths(Pen pen, ref Random rng)
    {
        pen.Dot(-.9, 0, .06);
        pen.Dot(.9, 0, .06);
        pen.Line(-.9, 0, .9, 0, 0, 1.5);
        for (int i = 1; i <= 6; i++)
            pen.Wave(-.9, 0, .9, 0, i, rng.Between(.12, .6) / Math.Sqrt(i));
        pen.Write("A", -1.08, 0, .17, .5);
        pen.Write("B", 1.08, 0, .17, .5);
        pen.Write(Choose<string>(["Z = ∫Dφ exp(iS/ħ)", "δS = 0", "S = ∫ L dt", "⟨B|A⟩ = Σ exp(iS/ħ)"], ref rng), -.9, -.85, .15);
    }

    private static void DrawDraft(Pen pen, ref Random rng)
    {
        Span<string> formulas =
        [
            "E² = p²c² + m²c⁴", "S = ∫ L d⁴x", "∇·E = ρ/ε₀", "Δx Δp ≥ ħ/2", "r = 2GM/c²", "1/(p² − m² + iε)",
            "∫ d⁴k/(2π)⁴", "α ≈ 1/137", "Σ 1/n² = π²/6", "H ψ = E ψ", "∂μ Fμν = Jν", "T = 2.725 K",
            "F = G m₁m₂/r²", "dS ≥ 0", "β = −11 + 2n/3",
        ];
        Shuffle(formulas, ref rng);
        int struck = (int)(rng.Next() * 2);
        for (int row = 0; row < 4; row++)
        {
            double y = .85 - row * .3, width = formulas[row].Length * .085;
            pen.Write(formulas[row], -1, y, .16);
            if (row == struck) pen.Line(-1.04, y - .03, -1 + width + .04, y + .04);
            if (row == 2) pen.Line(-1, y - .12, -1 + width, y - .12);
            if (row == 3)
            {
                double x0 = -1.08, x1 = -1 + width + .08, y0 = y - .14, y1 = y + .14;
                pen.Line(x0, y0, x1, y0);
                pen.Line(x1, y0, x1, y1);
                pen.Line(x1, y1, x0, y1);
                pen.Line(x0, y1, x0, y0);
            }
        }
        const double ox = -.2, oy = -1.1;
        pen.Line(ox, oy, ox + 1.2, oy);
        pen.Line(ox, oy, ox, oy + .62);
        double peak = rng.Between(.45, .8);
        for (int i = 0; i < 11; i++)
        {
            double x = .08 + i * .1, offset = (x - peak) / .11;
            pen.Dot(ox + x, oy + .06 + .5 / (1 + offset * offset) + rng.Between(-.025, .025), .022);
        }
        pen.Line(ox + peak, oy, ox + peak, oy + .6, 7);
        pen.Write(Choose<string>(["m = 125 GeV", "Γ", "m₀", "σ(E)"], ref rng), ox + peak + .06, oy + .64, .13);
        pen.Write(Choose<string>(["∴", "= 0 ?", "→ ∞", "+ h.c.", "QED"], ref rng), .55, .55, .2);
    }
}
