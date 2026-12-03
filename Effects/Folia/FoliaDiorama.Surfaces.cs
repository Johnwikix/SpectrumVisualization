using System;
using System.Collections.Generic;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaDiorama
{
    private static Surface MakeSurface(Primitive kind, double stretch)
    {
        const int budget = 576;
        var points = new List<Vector3>(budget);
        switch (kind)
        {
            case Primitive.Box:
                int width = 2, height = 2;
                for (int x = 2; x <= 96; x++)
                {
                    int y = Math.Max(2, (int)Math.Floor(1 + (x - 1) * stretch + .5));
                    int shell = 2 * (x * y + y * x + x * x) - 4 * (x + y + x) + 8;
                    if (shell > budget) break;
                    width = x;
                    height = y;
                }
                static float Axis(int value, int count) => (float)(((double)value / (count - 1) - .5) * 2 * .55);
                for (int y = 0; y < height; y++)
                    for (int z = 0; z < width; z++)
                        for (int x = 0; x < width; x++)
                            if (x == 0 || x == width - 1 || y == 0 || y == height - 1 || z == 0 || z == width - 1)
                                points.Add(new(Axis(x, width), Axis(y, height), Axis(z, width)));
                break;
            case Primitive.Sphere:
                // This particle family uses an open ring grid in the original geometry.
                double aspect = Math.Tau * .58 / (2 * .75 * Math.Max(.2, stretch));
                int rows = Math.Max(2, (int)Math.Floor(Math.Sqrt(budget / Math.Max(.1, aspect)) + .5));
                int columns = Math.Max(3, budget / rows);
                for (int row = 0; row < rows; row++)
                {
                    double y = ((double)row / (rows - 1) - .5) * 2 * .75;
                    for (int column = 0; column < columns; column++)
                    {
                        double a = (double)column / columns * Math.Tau;
                        points.Add(new((float)(Math.Cos(a) * .58), (float)y, (float)(Math.Sin(a) * .58)));
                    }
                }
                break;
            case Primitive.Cone:
                ReadOnlySpan<Point3> corners = [new(0, .86, 0), new(-.81, -.5, .47), new(.81, -.5, .47), new(0, -.5, -.94)];
                ReadOnlySpan<int> faces = [0, 1, 2, 0, 2, 3, 0, 3, 1, 1, 3, 2];
                int steps = 1;
                while (4 * ((steps + 2) * (steps + 3) / 2) <= budget) steps++;
                for (int face = 0; face < faces.Length; face += 3)
                {
                    Point3 a = corners[faces[face]], b = corners[faces[face + 1]], c = corners[faces[face + 2]];
                    for (int i = 0; i <= steps; i++)
                        for (int j = 0; j <= steps - i; j++)
                        {
                            double wa = (double)i / steps, wb = (double)j / steps;
                            points.Add((a * wa + b * wb + c * (1 - wa - wb)).ToSingle());
                        }
                }
                break;
            case Primitive.Torus:
                const int minor = 12, major = budget / minor;
                for (int i = 0; i < major; i++)
                {
                    double a = (double)i / major * Math.Tau;
                    for (int j = 0; j < minor; j++)
                    {
                        double b = (double)j / minor * Math.Tau;
                        double radius = .68 + .12 * Math.Cos(b);
                        points.Add(new((float)(radius * Math.Cos(a)), (float)(.12 * Math.Sin(b)), (float)(radius * Math.Sin(a))));
                    }
                }
                break;
        }
        double total = 0;
        foreach (var p in points) total += new Point3(p.X, p.Y, p.Z).Length;
        return new((float)(total / points.Count), points.ToArray());
    }
}
