using System;
using System.Threading;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Interop;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Scores Nebbia's original font sizes and positions in the same order as the embedded planner.</summary>
internal static class FoliaNebbiaPlacement
{
    private readonly record struct Bounds(double Left, double Top, double Right, double Bottom, double Weight);

    internal static void Install(Engine engine, CancellationToken token)
    {
        JsArray? lastBusy = null;
        Bounds[] bounds = [];
        engine.SetValue("nativeNebbiaPlacement", new ClrFunction(engine, "nativeNebbiaPlacement", (_, args) =>
        {
            token.ThrowIfCancellationRequested();
            var busy = args[0].AsArray();
            if (!ReferenceEquals(lastBusy, busy))
            {
                lastBusy = busy;
                bounds = new Bounds[busy.Length];
                for (uint i = 0; i < busy.Length; i++)
                {
                    var entry = busy.Get(i).AsObject();
                    var box = entry.Get("box").AsObject();
                    bounds[i] = new(Number(box, "x0"), Number(box, "y0"), Number(box, "x1"), Number(box, "y1"), Number(entry, "w"));
                }
            }
            return Find(engine, bounds, args);
        }));
    }

    private static JsArray Find(Engine engine, Bounds[] busy, JsValue[] args)
    {
        double fit = args[1].AsNumber(), minimum = args[2].AsNumber();
        double width = args[3].AsNumber(), height = args[4].AsNumber();
        double marginX = args[5].AsNumber(), marginY = args[6].AsNumber();
        double unitWidth = args[7].AsNumber(), unitHeight = args[8].AsNumber();
        double bias = args[9].AsNumber(), rotationPenalty = args[10].AsNumber();
        double fastPenalty = args[11].AsNumber(), blockPenalty = args[12].AsNumber(), repetitionPenalty = args[13].AsNumber();
        double prevX = args[14].AsNumber(), prevY = args[15].AsNumber();
        uint seed = (uint)args[16].AsNumber();
        int sampled = (int)args[17].AsNumber();
        uint rng = unchecked(seed + (uint)sampled * 0x6d2b79f5u);
        double best = double.PositiveInfinity, bestSize = 0, bestX = 0, bestY = 0;
        ReadOnlySpan<double> sizeFactors = [1, .8, .64, .5];
        ReadOnlySpan<double> horizontal = [.5, .3, .7];
        ReadOnlySpan<double> vertical = [.25, .42, .58, .75];
        foreach (double factor in sizeFactors)
        {
            double size = fit * factor;
            if (factor < 1 && size < minimum * .75) break;
            double boxWidth = unitWidth * size, boxHeight = unitHeight * size;
            double halfWidth = boxWidth / 2, halfHeight = boxHeight / 2, pad = size * .3;
            foreach (double fx in horizontal)
            foreach (double fy in vertical)
            {
                double x = Math.Max(marginX + halfWidth, Math.Min(width - marginX - halfWidth, fx * width));
                double y = Math.Max(marginY + halfHeight, Math.Min(height - marginY - halfHeight, fy * height));
                double left = x - halfWidth - pad, top = y - halfHeight - pad;
                double right = x + halfWidth + pad, bottom = y + halfHeight + pad;
                double score = 0;
                foreach (ref readonly var prior in busy.AsSpan())
                    score += Math.Max(0, Math.Min(right, prior.Right) - Math.Max(left, prior.Left))
                        * Math.Max(0, Math.Min(bottom, prior.Bottom) - Math.Max(top, prior.Top)) / (boxWidth * boxHeight) * 1000 * prior.Weight;
                score -= size / height * 100;
                if (size < minimum) score += 40 + (minimum - size) / minimum * 200;
                score += bias;
                score += rotationPenalty;
                score += fastPenalty;
                score += blockPenalty;
                score += repetitionPenalty;
                if (Math.Abs(prevX - x) < width * .08 && Math.Abs(prevY - y) < height * .08) score += 8;
                score += Math.Abs(y - height * .5) / height * 8;
                score += Next(ref rng) * 8;
                sampled++;
                if (score < best)
                {
                    best = score;
                    bestSize = size;
                    bestX = x;
                    bestY = y;
                }
            }
        }
        return new JsArray(engine, [(JsValue)best, (JsValue)bestSize, (JsValue)bestX, (JsValue)bestY, (JsValue)sampled]);
    }

    // Matches the planner's unsigned mulberry32 stream and resumes at the same draw.
    private static double Next(ref uint state)
    {
        unchecked
        {
            uint value = state += 0x6d2b79f5u;
            value = (value ^ (value >> 15)) * (1 | value);
            value = (value + (value ^ (value >> 7)) * (61 | value)) ^ value;
            return (value ^ (value >> 14)) / 4294967296d;
        }
    }

    private static double Number(ObjectInstance source, string name) => source.Get(name).AsNumber();
}
