using System;
using System.Collections.Generic;
using System.Globalization;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Metrics for the reference Jint string iterator and its pretext adapter.</summary>
internal static class FoliaLyricLayoutMetrics
{
    // Array.from(string) in the frozen interpreter enumerates complete .NET text elements.
    internal static int SegmentLength(ReadOnlySpan<char> text) => StringInfo.GetNextTextElementLength(text);

    internal static double Advance(IReadOnlyDictionary<string, FoliaGlyph> glyphs, ReadOnlySpan<char> segment) =>
        Advance(glyphs, segment.ToString());

    internal static double Advance(IReadOnlyDictionary<string, FoliaGlyph> glyphs, string segment) =>
        glyphs.TryGetValue(segment, out var glyph) ? FoliaPlanNumber.FromSingle(glyph.Advance) : .6;
}
