using System;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Scores Nebbia's original font sizes and positions in the same order as the embedded planner.</summary>
internal static class FoliaNebbiaPlacement
{
    internal readonly record struct Bounds(double Left, double Top, double Right, double Bottom, double Weight);
    internal readonly record struct Result(double Score, double Size, double X, double Y);

    internal static Result Find(ReadOnlySpan<Bounds> busy, double fit, double minimum, double width, double height,
        double marginX, double marginY, double unitWidth, double unitHeight, double bias, double rotationPenalty,
        double fastPenalty, double blockPenalty, double repetitionPenalty, double prevX, double prevY,
        ref FoliaNativeStageText.Random rng)
    {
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
                foreach (ref readonly var prior in busy)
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
                score += rng.Next() * 8;
                if (score < best)
                {
                    best = score;
                    bestSize = size;
                    bestX = x;
                    bestY = y;
                }
            }
        }
        return new(best, bestSize, bestX, bestY);
    }
}
