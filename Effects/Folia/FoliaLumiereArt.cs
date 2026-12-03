using System;
using System.Collections.Generic;
using System.Linq;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaLumiereArt
{
    internal readonly record struct ArtContext(double Aspect, Func<double> Random);
    internal readonly record struct BeamPosition(double X, double Y, double Angle);
    internal sealed record ArtSpec(RawPath[] Paths, RawNode[] Nodes);
    internal sealed record RawPath(double[][] Points, double Width, double Alpha, double Delay, double Span, double[]? Dash = null);
    internal sealed record RawNode(double[] At, double Size, double Delay, double TwinklePhase);
    private readonly record struct ArtStyle(double? Width = null, double? Alpha = null, double? Delay = null,
        double? Span = null, double[]? Dash = null)
    {
        internal ArtStyle Overlay(ArtStyle other) => new(other.Width ?? Width, other.Alpha ?? Alpha,
            other.Delay ?? Delay, other.Span ?? Span, other.Dash ?? Dash);
    }
    private readonly record struct ArtOptions(double X = 0, double Y = 0, double W = 0, double H = 0, double Cx = 0,
        double Cy = 0, double Radius = 0, double Slats = 0, double Size = 0, double Count = 0, double Aspect = 0,
        double Left = 0, double Top = 0, double Right = 0, double Bottom = 0, double BaseY = 0, double Width = 0,
        double Gap = 0, double Separation = 0, double? Alpha = null, double? Delay = null, double? Open = null,
        double? SpokeStep = null, double[]? Region = null, Func<double>? Random = null)
    {
        public static implicit operator ArtContext(ArtOptions value) => new(value.Aspect, value.Random!);
    }

    private static RawPath Path(double[][] points, ArtStyle style = default) =>
        new(points, style.Width ?? .0016, style.Alpha ?? .55, style.Delay ?? 0, style.Span ?? .4, style.Dash);

    private static ArtSpec Merge(params ArtSpec[] specs) =>
        new(specs.SelectMany(spec => spec.Paths).ToArray(), specs.SelectMany(spec => spec.Nodes).ToArray());

    private static ArtSpec MergeSpecs(params ArtSpec[] specs) => Merge(specs);

    private static void Each<T>(T[] items, Action<T, int> take)
    {
        for (int i = 0; i < items.Length; i++)
            take(items[i], i);
    }

    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
    private static double Nonzero(double value, double fallback) => value == 0 || double.IsNaN(value) ? fallback : value;

    private static void SortBy<T>(T[] items, Func<T, T, double> compare)
    {
        var ranked = items.Select((item, index) => (Item: item, Index: index)).ToArray();
        Array.Sort(ranked, (a, b) =>
        {
            double result = compare(a.Item, b.Item);
            return result == 0 ? a.Index.CompareTo(b.Index) : Math.Sign(result);
        });
        for (int i = 0; i < items.Length; i++)
            items[i] = ranked[i].Item;
    }
}
